using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Pal98Timer
{
    // A single background loop owns disk/network state. Timing publishes values
    // through a short scalar-only lock, never waiting on disk, HTTP or the UI.
    internal sealed partial class CompetitionClient : IDisposable
    {
        private readonly CompetitionStorage storage;
        private readonly ICompetitionTransport transport;
        private readonly ICompetitionAuth authentication;
        private sealed class Approval { internal bool? Approved; internal DateTime NextCheck; internal string CandidateProtocol; internal string[] CandidateProtocols; }
        private readonly Dictionary<string, Approval> approvals = new Dictionary<string, Approval>(StringComparer.Ordinal);
        private sealed class CandidateAttempt { internal DateTime NextCheck; internal bool Accepted; internal int Failures; }
        private readonly Dictionary<string, CandidateAttempt> candidates = new Dictionary<string, CandidateAttempt>(StringComparer.Ordinal);
        private volatile string activationText = "仅本地保存";
        private string localDeviceId = "";
        private volatile bool deviceIdentityReady;
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private readonly ConcurrentQueue<CompetitionObservation> completions = new ConcurrentQueue<CompetitionObservation>();
        private readonly ConcurrentQueue<Action> commands = new ConcurrentQueue<Action>();
        private readonly List<CompetitionPending> pending = new List<CompetitionPending>();
        private readonly HashSet<string> completed = new HashSet<string>(StringComparer.Ordinal);
        private readonly object publication = new object(); // scalar publication only, never IO/HTTP
        private CompetitionRunContext lease;
        private volatile CompetitionSettings settings = new CompetitionSettings();
        private volatile bool enabled;
        private bool closing; // guarded by publication
        private volatile CompetitionView view = new CompetitionView();
        private CompetitionObservation latest, current;
        private CompetitionCredential credential;
        private string activeToken = "", publishedStart = "", registeredKey = "", contextToken = "", contextRunId, route;
        private CompetitionSettings contextSettings;
        private DateTimeOffset started;
        private DateTime nextRegister, nextQuery;
        private bool registrationRejected, beganHere;
        private string registrationFailure = "无法连接联机服务器";
        private int registrationStatus;
        private bool serverSupportsV2;
        private bool serverSupportsWealth;
        private bool serverSupportsRunStatistics, serverSupportsRestartTime, serverSupportsMaintenance, serverSupportsContentEffects, serverSupportsOriginalChallenges, serverSupportsMaintenanceLive;
        private DateTime capabilityExpires;
        private long generation, querySerial;
        private int publishedStep = int.MinValue, publishedFade, publishedSpeed;
        private readonly Task worker;
        private readonly bool gameManaged;
        private readonly Func<Process, CompetitionGameResolution> resolveGame;
        private volatile Process observedGame;
        private volatile string gameSettingsError = "";
        private volatile bool readingGameSettings;
        private long nextGameSettingsRetryTick;
        private int gameSettingsFailures;
        private long gameGeneration;
        private bool observedGameOnce;
        private readonly string timerVersion;
        private long requestedTarget;
        private Process ownedTarget;
        private int launchProcessId;
        private long launchCreatedAt, serverRetryNotBeforeTick;
        private volatile bool waitingForGameRestart;
        private bool scoresAvailableWithoutLive;
        internal CompetitionClient(CompetitionStorage storage = null, ICompetitionTransport transport = null, ICompetitionAuth authentication = null, bool gameManaged = false, Func<Process, CompetitionSettings> readGameSettings = null, string timerVersion = null, Func<Process, CompetitionGameResolution> resolveGame = null)
        {
            this.storage = storage ?? new CompetitionStorage();
            this.transport = transport ?? new CompetitionHttpTransport();
            this.authentication = authentication ?? new NativeCompetitionAuth();
            this.gameManaged = gameManaged;
            this.resolveGame = resolveGame ?? (readGameSettings == null ? CompetitionGameSettings.Resolve :
                new Func<Process, CompetitionGameResolution>(p => new CompetitionGameResolution { Settings = readGameSettings(p),
                    ProcessId = p.Id, CreatedAt = p.StartTime.ToUniversalTime().ToFileTimeUtc() }));
            this.timerVersion = timerVersion ?? System.Reflection.Assembly.GetEntryAssembly().GetName().Version.ToString(4);
            worker = Task.Run((Func<Task>)Loop);
        }
        internal CompetitionSettings Settings { get { return settings.Copy(); } }
        internal CompetitionView View { get { return view; } }
        internal string DataDirectory { get { return storage.Root; } }
        internal bool Enabled { get { return enabled && (!gameManaged || observedGame != null); } }
        internal string ActivationText { get { return enabled ? activationText : "仅本地保存"; } }
        internal bool DeviceIdentityReady { get { return deviceIdentityReady; } }
        // Configuration errors are presentation state, never a timing gate.
        internal string GameSettingsError { get { return gameSettingsError; } }
        internal void ObserveTarget(int pid, long generation)
        {
            long request = Interlocked.Increment(ref requestedTarget);
            commands.Enqueue(() => {
                if (request != Interlocked.Read(ref requestedTarget)) return;
                Process next = null;
                try { if (pid > 0) next = Process.GetProcessById(pid); } catch { }
                var previous = ownedTarget; ownedTarget = next;
                ObserveGameCore(next, request); previous?.Dispose();
            });
        }
        internal void ObserveGame(Process process)
        {
            if (!gameManaged || observedGameOnce && ReferenceEquals(observedGame, process)) return;
            ObserveGameCore(process, Interlocked.Increment(ref requestedTarget));
        }
        private void ObserveGameCore(Process process, long targetRequest, bool retry = false)
        {
            if (!gameManaged) return;
            identityTarget = null;
            observedGameOnce = true; observedGame = process; gameSettingsError = "";
            readingGameSettings = process != null;
            nextGameSettingsRetryTick = 0;
            if (!retry) gameSettingsFailures = 0;
            long epoch = Interlocked.Increment(ref gameGeneration);
            if (process == null) {
                // Completed records retain their authorized destination and may
                // finish/retry after PAL closes. A process gap is not a timer
                // Reset: keep this run's immutable start and sticky evidence.
                // Enabled and CaptureLiveObservation stop advertising gameplay
                // until the new target's settings have been loaded. Reset/core
                // changes still call Invalidate, and endpoint changes clear it.
                lock (publication) InvalidateLive();
                Interlocked.Increment(ref generation);
                return;
            }
            enabled = false; Interlocked.Increment(ref generation);
            commands.Enqueue(() => {
                if (epoch != Interlocked.Read(ref gameGeneration)) return;
                CompetitionSettings next; CompetitionGameResolution resolved = null; string error = "";
                try { resolved = resolveGame(process); next = resolved.Settings; }
                catch (Exception ex) {
                    next = null;
                    error = ex is System.IO.InvalidDataException ? ex.Message : "联机配置无法读取，请检查游戏目录的访问权限及配套组件。";
                    error = "联机配置读取失败：" + error.Substring(0, Math.Min(512, error.Length));
                    storage.LogNetwork("game-upload-settings-unavailable", 0);
                }
                if (epoch != Interlocked.Read(ref gameGeneration)) return;
                // A transient read error must not replace the last authorized
                // settings or discard the current run's immutable evidence.
                if (error.Length == 0) {
                    next.CopyAppearance(settings);
                    if (ApplyConfiguration(next, null, epoch)) {
                        ObserveLaunch(resolved);
                        InstallIdentityTarget(resolved, epoch, targetRequest);
                    }
                    else error = "联机设置未能保存，请检查本机记录目录的访问权限。";
                }
                if (epoch == Interlocked.Read(ref gameGeneration)) {
                    gameSettingsError = error; readingGameSettings = false;
                    if (error.Length == 0) gameSettingsFailures = 0;
                    else {
                        gameSettingsFailures = Math.Min(4, gameSettingsFailures + 1);
                        int seconds = gameSettingsFailures == 1 ? 5 : gameSettingsFailures == 2 ? 10 : gameSettingsFailures == 3 ? 20 : 30;
                        nextGameSettingsRetryTick = Stopwatch.GetTimestamp() + Stopwatch.Frequency * seconds;
                    }
                }
            });
        }
        private void ObserveLaunch(CompetitionGameResolution game)
        {
            if (game.ProcessId <= 0 || game.CreatedAt <= 0 ||
                (game.ProcessId == launchProcessId && game.CreatedAt == launchCreatedAt)) return;
            launchProcessId = game.ProcessId;
            launchCreatedAt = game.CreatedAt;
            nextLiveDueTick = 0;
            if (!waitingForGameRestart) return;
            waitingForGameRestart = false;
            scoresAvailableWithoutLive = false;
            registrationRejected = false; registeredKey = ""; nextRegister = DateTime.MinValue;
            approvals.Clear();
            RetryLiveConnection();
            clockWarning = null;
            liveConnection = new CompetitionLiveConnection { Id = liveConnection.Id };
        }
        private bool ConnectionAttemptAllowed => !waitingForGameRestart && Stopwatch.GetTimestamp() >= serverRetryNotBeforeTick;
        private void HonorServerRetryAfter(CompetitionHttpResult response)
        {
            if (gameManaged && response.RetryAfterSeconds > 0)
                serverRetryNotBeforeTick = Math.Max(serverRetryNotBeforeTick,
                    Stopwatch.GetTimestamp() + Stopwatch.Frequency * Math.Min(86400, response.RetryAfterSeconds));
        }
        internal void ConfigureAppearance(CompetitionSettings requested, string replacementSecret = null)
        {
            var copy = requested.Copy(); string error = copy.ValidateAppearance();
            if (error.Length != 0) throw new ArgumentException(error);
            if (replacementSecret != null && !CompetitionProtocol.Digest(replacementSecret)) throw new ArgumentException("设备凭据应为 64 位小写十六进制。");
            commands.Enqueue(() => {
                var next = settings.Copy(); next.CopyAppearance(copy);
                ApplyConfiguration(next, replacementSecret);
            });
        }
        internal void Invalidate(string token)
        {
            lock (publication)
            {
                InvalidateLive();
                Volatile.Write(ref activeToken, token ?? ""); lease = null;
                publishedStep = int.MinValue;
                Interlocked.Increment(ref querySerial);
                Interlocked.Exchange(ref latest, null);
                view = new CompetitionView { Status = settings.Enabled ? "等待本轮节点" : "联机未开启", Hwid = view.Hwid, Pending = view.Pending };
            }
        }
        internal void Publish(CompetitionObservation observation)
        {
            if (observation == null || !Enabled) return;
            lock (publication)
            {
                if (!Enabled) return;
                // Only Reset/core binding advances the token. A late tick can never resurrect the old run.
                if (activeToken != "" && activeToken != observation.Token) return;
                if (activeToken == "") activeToken = observation.Token;
                if (lease == null)
                    lease = new CompetitionRunContext { Token = observation.Token, RunId = Guid.NewGuid().ToString("D"), Settings = settings.Copy(),
                        StartedAt = observation.ObservedAt, BeganHere = observation.BeganHere && observation.Step <= 0 && !observation.Finished,
                        Fade = observation.FadeMilliseconds, Speed = observation.MapSpeedTicks, TimelineId = observation.TimelineId, ConfigurationId = observation.Ranking?.configuration_id,
                        InitialGameplay = observation.Gameplay?.Copy(), InitialRanking = observation.Ranking?.Copy(), InitialHardcore = observation.Hardcore };
                if (observation.Step <= 0 && !lease.Started)
                {
                    lease = lease.Copy(); lease.TimelineId = observation.TimelineId; lease.ConfigurationId = observation.Ranking?.configuration_id;
                    lease.Fade = observation.FadeMilliseconds; lease.Speed = observation.MapSpeedTicks;
                    lease.InitialGameplay = observation.Gameplay?.Copy(); lease.InitialRanking = observation.Ranking?.Copy(); lease.InitialHardcore = observation.Hardcore;
                }
                if (observation.Step == 0 && !lease.Started)
                { lease = lease.Copy(); lease.Started = true; lease.StartedAt = observation.ObservedAt; }
                if (observation.Step <= 0 && lease.Fade == 0)
                { lease = lease.Copy(); lease.Fade = observation.FadeMilliseconds; lease.Speed = observation.MapSpeedTicks; }
                if (observation.Finished && lease.FinishedAt == default(DateTimeOffset))
                { lease = lease.Copy(); lease.FinishedAt = observation.FinishedAt.HasValue && observation.FinishedAt >= lease.StartedAt &&
                    observation.FinishedAt <= observation.ObservedAt ? observation.FinishedAt.Value : observation.ObservedAt; }
                // Latch observed changes even if the settings later return to
                // their initial values. Only bounded scalar comparisons here.
                if (lease.Started) {
                    if (!(observation.Ranking?.SpeedIndependent == true && lease.InitialRanking?.SpeedIndependent == true) &&
                        (observation.FadeMilliseconds != lease.Fade || observation.MapSpeedTicks != lease.Speed)) LatchIssue("speed-changed");
                    if (lease.ConfigurationId != observation.Ranking?.configuration_id || lease.TimelineId != observation.TimelineId) LatchIssue("rules-changed");
                    if (!string.IsNullOrEmpty(observation.ValidationError)) LatchIssue("timing-validation: " + observation.ValidationError.Substring(0, Math.Min(270, observation.ValidationError.Length)));
                }
                observation.Context = lease;
                if (publishedStep != observation.Step || publishedFade != observation.FadeMilliseconds || publishedSpeed != observation.MapSpeedTicks)
                {
                    publishedStep = observation.Step; publishedFade = observation.FadeMilliseconds; publishedSpeed = observation.MapSpeedTicks;
                    var previous = view;
                    view = new CompetitionView { Hwid = previous.Hwid, Pending = previous.Pending, Status = "联机实时参考",
                        NodeName = observation.Step <= 0 ? "" : observation.Splits[Math.Min(observation.Step, observation.Splits.Length) - 1].checkpoint_id,
                        Reply = new CompetitionReply { track_id = CompetitionProtocol.TrackFor(publishedFade, publishedSpeed), player = previous.Reply == null ? null : previous.Reply.player } };
                }
                Interlocked.Increment(ref querySerial);
                Interlocked.Exchange(ref latest, observation);
                if (observation.Finished || observation.Step == 0 && Interlocked.Exchange(ref publishedStart, observation.Token) != observation.Token) completions.Enqueue(observation);
            }
        }
        private void LatchIssue(string issue)
        {
            if (lease.Issues.Length >= 32 || lease.Issues.Contains(issue)) return;
            lease = lease.Copy(); lease.Issues = lease.Issues.Concat(new[] { issue }).ToArray();
        }
        internal void Configure(CompetitionSettings requested, string replacementSecret = null)
        {
            var copy = requested.Copy(); string error = copy.Validate();
            if (error.Length != 0) throw new ArgumentException(error);
            if (replacementSecret != null && !CompetitionProtocol.Digest(replacementSecret)) throw new ArgumentException("设备凭据应为 64 位小写十六进制。");
            // Pause publication while changing endpoint/credentials. Previously
            // accepted completions retain their immutable original destination.
            bool changingNetwork = settings.Server != copy.Server || settings.CustomCompetitionId != copy.CustomCompetitionId || settings.Enabled != copy.Enabled || replacementSecret != null;
            if (changingNetwork) enabled = false;
            Interlocked.Increment(ref generation);
            commands.Enqueue(() => ApplyConfiguration(copy, replacementSecret));
        }
        private bool ApplyConfiguration(CompetitionSettings copy, string replacementSecret, long? gameEpoch = null)
        {
                bool boardChanged = settings.ReferenceBoard != copy.ReferenceBoard || settings.ReferenceScope != copy.ReferenceScope;
                bool networkChanged = settings.Server != copy.Server || settings.CustomCompetitionId != copy.CustomCompetitionId || settings.Enabled != copy.Enabled || replacementSecret != null;
                CompetitionCredential preparedCredential;
                List<CompetitionPending> preparedPending;
                try
                {
                    // An explicitly entered replacement must survive saving
                    // before PAL is detected, when game-owned upload is off.
                    // Persist it only for this endpoint; saving grants no upload.
                    preparedCredential = networkChanged ? (copy.Enabled || replacementSecret != null ? storage.Credential(copy.Server, replacementSecret) : null) : credential;
                    preparedPending = networkChanged ? storage.LoadPending(copy).ToList() : null;
                    var stored = copy.Copy();
                    if (gameManaged) { stored.Enabled = false; stored.Server = new CompetitionSettings().Server; stored.Event = "wuqiang"; stored.Ruleset = "wuqiang-2026-v1"; stored.CustomCompetitionId = null; stored.ConfigurationId = null; }
                    storage.SaveSettings(stored);
                }
                catch {
                    enabled = false;
                    if (gameManaged && observedGame != null) {
                        gameSettingsError = "联机设置未能保存，请检查本机记录目录的访问权限。";
                        nextGameSettingsRetryTick = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 5;
                    }
                    SetStatus("比赛设置未能保存，联机已停止；请检查本机记录目录权限", true); return false;
                }
                // Publish endpoint and credential together, only after all preparation succeeded.
                lock (publication)
                {
                    if (gameEpoch.HasValue && gameEpoch != Interlocked.Read(ref gameGeneration)) return false;
                    if (settings.Server != copy.Server) serverRetryNotBeforeTick = 0;
                    settings = copy; credential = preparedCredential;
                    if (boardChanged) {
                        Interlocked.Increment(ref querySerial); nextQuery = DateTime.MinValue;
                        var old = view; view = new CompetitionView { Hwid = old.Hwid, Pending = old.Pending, NodeName = old.NodeName,
                            Reply = new CompetitionReply { board = copy.ReferenceBoard, track_id = old.Reply?.track_id, player = old.Reply?.player } };
                    }
                    // A queued appearance save must not re-enable the previous
                    // game's endpoint while a new target is still being read.
                    enabled = copy.Enabled && !closing && (!gameManaged || gameEpoch.HasValue || enabled);
                    if (networkChanged)
                    {
                        lease = null; publishedStep = int.MinValue; Interlocked.Exchange(ref latest, null); Interlocked.Increment(ref querySerial);
                        view = new CompetitionView { Hwid = credential == null ? localDeviceId : credential.Hwid };
                    }
                }
                if (!networkChanged) return true;
                pending.Clear(); pending.AddRange(preparedPending);
                registeredKey = ""; registrationRejected = false; nextRegister = DateTime.MinValue;
                serverSupportsWealth = false;
                serverSupportsV2 = serverSupportsRunStatistics = serverSupportsRestartTime = serverSupportsMaintenance = serverSupportsContentEffects = serverSupportsOriginalChallenges = serverSupportsMaintenanceLive = false;
                registrationStatus = 0; registrationFailure = "无法连接联机服务器";
                if (replacementSecret != null) storage.LogNetwork("device-credential-replaced", 0);
                approvals.Clear(); candidates.Clear(); activationText = "仅本地保存";
                ResetLiveConnection();
                contextToken = ""; current = null; contextSettings = null; route = null; contextRunId = null; nextQuery = DateTime.MinValue;
                SetStatus(copy.Enabled ? "已启用；从下一轮完整计时开始自动上传" : "联机未开启");
                return true;
        }
        private void SetStatus(string status, bool stale = false, CompetitionReply reply = null, string node = null)
        {
            lock (publication)
            {
                var previous = view;
                view = new CompetitionView { Status = status, Hwid = credential == null ? localDeviceId : credential.Hwid,
                    Pending = pending.Count, Stale = stale, Reply = reply ?? previous.Reply,
                    NodeName = node ?? previous.NodeName, ReceivedAt = reply == null ? previous.ReceivedAt : DateTimeOffset.Now };
            }
        }
        private void PublishResponse(long epoch, long serial, string token, string status, bool stale = false, CompetitionReply reply = null, string node = null)
        {
            // Validation and publication are atomic with Reset/core switching.
            lock (publication)
                if (epoch == Interlocked.Read(ref generation) && serial == Interlocked.Read(ref querySerial) && token == activeToken &&
                    (reply == null || (reply.board ?? "overall") == settings.ReferenceBoard))
                    SetStatus(status, stale, reply, node);
        }
        private async Task Loop()
        {
            try
            {
                try { localDeviceId = storage.ReadDeviceIdentity(); }
                catch { storage.LogNetwork("device-identity-unavailable", 0); }
                finally { SetStatus("联机未开启"); deviceIdentityReady = true; }
                try
                {
                    settings = storage.LoadSettings();
                    if (gameManaged) { var local = settings; settings = new CompetitionSettings(); settings.CopyAppearance(local); }
                    lock (publication) enabled = settings.Enabled && !closing;
                    if (settings.Enabled) credential = storage.Credential(settings.Server);
                    pending.AddRange(storage.LoadPending(settings));
                    SetStatus(settings.Enabled ? "联机实时参考" : "联机未开启");
                }
                catch { SetStatus("本机比赛设置或凭据不可读取；本地计时不受影响"); }
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        CompetitionObservation finish;
                        while (completions.TryPeek(out finish)) { ProcessObservation(finish); completions.TryDequeue(out finish); }
                        Action command; while (commands.TryDequeue(out command)) command();
                        if (gameManaged && observedGame != null && !readingGameSettings && nextGameSettingsRetryTick > 0 &&
                            Stopwatch.GetTimestamp() >= nextGameSettingsRetryTick)
                            ObserveGameCore(observedGame, Interlocked.Read(ref requestedTarget), true);
                        var update = Interlocked.Exchange(ref latest, null);
                        if (update != null) ProcessObservation(update);
                        if (enabled && settings.Enabled && Stopwatch.GetTimestamp() >= serverRetryNotBeforeTick)
                            await ServiceConnection().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { }
                    catch {
                        LiveFailure("联机后台处理失败，本地计时继续。", 0, true);
                        storage.LogNetwork("background-retry", 0);
                    }
                    await Task.Delay(250, stop.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                // Cancellation aborts HTTP first; only local queued evidence is drained.
                DrainCompletions();
                ownedTarget?.Dispose(); ownedTarget = null;
                transport.Dispose();
            }
        }
        private async Task ServiceConnection()
        {
            if (waitingForGameRestart && !scoresAvailableWithoutLive) return;
            if (credential == null) credential = storage.Credential(settings.Server);
            PrepareLocalIdentitySync();
            if (!await EnsureRegistered().ConfigureAwait(false)) {
                LiveFailure(registrationFailure, registrationStatus, registrationRejected);
                return;
            }
            if (!waitingForGameRestart) {
                var identity = authentication.Identity();
                bool approved = identity != null && await Approved(settings, identity.key_id, identity.timer_exe_sha256, true).ConfigureAwait(false);
                if (identity != null && !approved && ConnectionAttemptAllowed)
                    await RegisterBuildCandidate(settings, identity).ConfigureAwait(false);
                await PumpLive(identity, approved).ConfigureAwait(false);
            }
            // Older servers can authorize scores and standings without a live protocol.
            if (enabled && (ConnectionAttemptAllowed || scoresAvailableWithoutLive)) {
                await UploadOne().ConfigureAwait(false);
                await QueryLatest().ConfigureAwait(false);
            }
        }
        private void ProcessObservation(CompetitionObservation observation)
        {
            string track = CompetitionProtocol.TrackFor(observation.FadeMilliseconds, observation.MapSpeedTicks);
            if (contextToken != observation.Token)
            {
                contextToken = observation.Token;
                route = CompetitionProtocol.RouteHash(observation.Splits.Select(s => CompetitionProtocol.CheckpointId(s.checkpoint_id)));
            }
            var bound = observation.Context;
            if (bound == null) return;
            contextRunId = bound.RunId; contextSettings = bound.Settings.Copy();
            contextSettings.Track = CompetitionProtocol.TrackFor(bound.Fade, bound.Speed) ?? "wuqiang";
            contextSettings.ConfigurationId = bound.ConfigurationId;
            contextSettings.FadeMilliseconds = bound.Fade; contextSettings.MapSpeedTicks = bound.Speed;
            started = bound.StartedAt; beganHere = bound.BeganHere;
            current = observation;
            nextLiveDueTick = 0;
            nextQuery = DateTime.MinValue;
            if (!observation.Finished || completed.Contains(observation.Token)) return;
            var boundCredential = storage.Credential(contextSettings.Server);
            var issues = new List<string>(bound.Issues);
            if (!beganHere) issues.Add("start-evidence-missing");
            if (!(observation.Ranking?.SpeedIndependent == true && bound.InitialRanking?.SpeedIndependent == true) &&
                (observation.FadeMilliseconds != bound.Fade || observation.MapSpeedTicks != bound.Speed)) issues.Add("speed-changed");
            if (bound.ConfigurationId != observation.Ranking?.configuration_id || bound.TimelineId != observation.TimelineId) issues.Add("rules-changed");
            if (!string.IsNullOrEmpty(observation.ValidationError)) issues.Add("timing-validation: " + observation.ValidationError.Substring(0, Math.Min(270, observation.ValidationError.Length)));
            var run = new CompetitionRun {
                protocol = CompetitionProtocol.OnlineV2,
                ranking = observation.Ranking?.Copy(), custom_competition_id = contextSettings.CustomCompetitionId,
                gameplay = observation.Gameplay?.Copy(), hardcore = observation.Hardcore,
                // Legacy speed cores publish an opaque change token, not a
                // timeline hash. Derive the same identity off the timing thread
                // only when the actual rule facts are known.
                timeline_id = CompetitionProtocol.Digest(observation.Gameplay?.rules_sha256) && observation.Hardcore != null ?
                    TimelineIdentity.Create(observation.Gameplay.rules_sha256, route, observation.Hardcore.requested) : null,
                run_id = contextRunId, hwid = boundCredential.Hwid, track_id = contextSettings.Track, ruleset_id = contextSettings.Ruleset,
                route_sha256 = route, started_at = started.ToString("o"), finished_at = bound.FinishedAt.ToString("o"),
                total_ms = observation.TotalMilliseconds, restart_ms = observation.RestartMilliseconds, timer_version = timerVersion,
                release_revision = observation.ReleaseRevision,
                game_version = string.IsNullOrEmpty(observation.GameVersion) ? null : observation.GameVersion,
                pal_dll_sha256 = CompetitionProtocol.Digest(observation.DllHash) ? observation.DllHash : null,
                observations = new CompetitionRunObservations { began_here = beganHere, finished = observation.Finished, issues = issues.Distinct(StringComparer.Ordinal).Take(32).ToArray(),
                    initial_gameplay = bound.InitialGameplay, initial_ranking = bound.InitialRanking, initial_hardcore = bound.InitialHardcore, final_statistics = observation.FinalStatistics?.Copy() },
                splits = observation.Splits.Select(s => new CompetitionSplit { checkpoint_id = CompetitionProtocol.CheckpointId(s.checkpoint_id), elapsed_ms = s.elapsed_ms, status = s.status }).ToArray()
            };
            string error = CompetitionProtocol.Validate(run);
            var item = new CompetitionPending { Settings = contextSettings.Copy(), Run = run,
                Payload = CompetitionProtocol.SerializeRun(run), Rejected = error.Length != 0, LocalRejected = error.Length != 0, LastStatus = error, Token = observation.Token };
            if (error.Length == 0)
            {
                // Seal only when this process first produces the completed record.
                // Loading an old outbox can never acquire a new producer identity.
                item.SealAttempted = true;
                string sealedJson = authentication.Seal(item.Settings.Server, CompetitionProtocol.Scope, item.Payload);
                if (sealedJson != null)
                {
                    item.SealedRun = CompetitionAuthProtocol.Encode(sealedJson);
                    try { CompetitionAuthProtocol.ReadSeal(item.SealedRun, item.Settings, item.Run, item.Payload); }
                    catch { item.SealedRun = null; }
                }
                if (item.SealedRun == null) storage.LogNetwork("run-local-no-seal", 0);
                else
                {
                    // Prepare the additive-field compatibility variant now, never
                    // re-sign or rewrite a historical run during upload/retry.
                    string legacyPayload = CompetitionProtocol.SerializeRun(run, false);
                    string legacySeal = authentication.Seal(item.Settings.Server, CompetitionProtocol.Scope, legacyPayload);
                    if (legacySeal != null)
                    {
                        try {
                            string encoded = CompetitionAuthProtocol.Encode(legacySeal);
                            CompetitionAuthProtocol.ReadSeal(encoded, item.Settings, run, legacyPayload);
                            item.LegacyPayload = legacyPayload; item.LegacySealedRun = encoded;
                            item.UploadFormat = CompetitionPending.Unselected;
                        } catch { storage.LogNetwork("run-local-no-compatible-seal", 0); }
                    }
                }
            }
            storage.SavePending(item); // Commit the original bytes/run_id before first POST.
            pending.RemoveAll(p => p.Run.run_id == item.Run.run_id); pending.Add(item);
            completed.Add(observation.Token);
            SetStatus(error.Length == 0 ? "联机实时参考" : error);
        }
        private CompetitionReply Parse(CompetitionHttpResult response, CompetitionSettings expected)
        {
            if (!response.Success) return null;
            try
            {
                var result = CompetitionProtocol.Json().Deserialize<CompetitionReply>(response.Body);
                if (result != null && result.protocol == CompetitionProtocol.Online && result.scope == CompetitionProtocol.Scope) return result;
            }
            catch { }
            return null;
        }
        private async Task<bool> EnsureRegistered()
        {
            var cfg = settings; long epoch = Interlocked.Read(ref generation), serial = Interlocked.Read(ref querySerial);
            string token = Volatile.Read(ref activeToken);
            if (registeredKey == cfg.Server + "|" + CompetitionProtocol.Scope && DateTime.UtcNow < capabilityExpires) return true;
            if (registrationRejected || DateTime.UtcNow < nextRegister) return false;
            var identityRequest = CaptureIdentityRequest(cfg);
            var response = await transport.Send("POST", cfg.Endpoint + "/devices", credential.Hwid, credential.Secret,
                CompetitionProtocol.Json().Serialize(new { protocol = CompetitionProtocol.Online, hwid = credential.Hwid }), 5000, stop.Token).ConfigureAwait(false);
            if (epoch != Interlocked.Read(ref generation)) return false;
            var reply = Parse(response, cfg);
            if (reply != null)
            {
                serverSupportsWealth = reply.supported_features?.Contains(WealthChannel.Feature) == true;
                identityBehaviorCapability = reply.supported_features?.Contains(IdentityBehaviorSnapshot.Feature) == true;
                PublishLocalIdentity(identityRequest, response.Body);
                registeredKey = cfg.Server + "|" + CompetitionProtocol.Scope; capabilityExpires = DateTime.UtcNow.AddMinutes(5);
                serverSupportsV2 = reply.supported_run_protocols?.Contains(CompetitionProtocol.OnlineV2) == true;
                serverSupportsRunStatistics = reply.supported_features?.Contains(CompetitionProtocol.RunStatisticsFeature) == true;
                serverSupportsRestartTime = reply.supported_features?.Contains(CompetitionProtocol.RestartTimeFeature) == true;
                serverSupportsMaintenance = reply.supported_features?.Contains(CompetitionProtocol.MaintenanceFeature) == true;
                serverSupportsContentEffects = reply.supported_features?.Contains(CompetitionProtocol.ContentEffectsFeature) == true;
                serverSupportsOriginalChallenges = reply.supported_features?.Contains("original-challenge-ranking.v1") == true;
                serverSupportsMaintenanceLive = reply.supported_features?.Contains(CompetitionProtocol.MaintenanceLiveFeature) == true;
                PublishResponse(epoch, serial, token, reply.player != null && reply.player.bound ? "联机实时参考" : "等待主办方绑定玩家名字", false, reply);
                return true;
            }
            registrationRejected = !response.Retryable && !response.Success;
            HonorServerRetryAfter(response);
            registrationStatus = response.Status;
            registrationFailure = response.Status == 401
                ? "设备凭据被服务器拒绝（HTTP 401），请保存主办方重置后的凭据。"
                : response.Status == 403 ? "服务器拒绝设备注册（HTTP 403）；请联系主办方检查设备权限。"
                : "无法连接联机服务器";
            nextRegister = DateTime.UtcNow.AddSeconds(Math.Max(30, response.RetryAfterSeconds));
            storage.LogNetwork("device-register-retry", response.Status);
            return false;
        }
        private async Task<bool> Approved(CompetitionSettings cfg, string key, string exe, bool currentBuild)
        {
            string cacheKey = cfg.Server + "|" + CompetitionProtocol.Scope + "|" + key + "|" + exe;
            Approval approval;
            if (!approvals.TryGetValue(cacheKey, out approval)) approvals[cacheKey] = approval = new Approval();
            if (DateTime.UtcNow >= approval.NextCheck)
            {
                long epoch = Interlocked.Read(ref generation);
                var response = await transport.Send("GET", cfg.Endpoint + "/auth/status?timer_exe_sha256=" + exe + "&key_id=" + key,
                    credential.Hwid, credential.Secret, null, 3000, stop.Token).ConfigureAwait(false);
                if (epoch != Interlocked.Read(ref generation)) return false;
                approval.NextCheck = DateTime.UtcNow.AddSeconds(Math.Max(30, response.RetryAfterSeconds));
                bool accepted = false;
                if (response.Success)
                {
                    try {
                        var status = CompetitionProtocol.Json().Deserialize<CompetitionAuthStatus>(response.Body);
                        if (status != null && status.protocol == CompetitionAuthProtocol.Name && status.scope == CompetitionProtocol.Scope && status.server_origin == cfg.Server &&
                            status.key_id == key && status.timer_exe_sha256 == exe && status.approved.HasValue)
                        { approval.Approved = status.approved; approval.CandidateProtocol = status.candidate_registration_protocol; approval.CandidateProtocols = status.supported_candidate_protocols;
                            if (currentBuild) serverLiveProtocol = status.live_protocol;
                            approval.NextCheck = DateTime.UtcNow.AddMinutes(5); accepted = true; }
                    } catch { }
                }
                if (!accepted) {
                    if (currentBuild && gameManaged) {
                        HonorServerRetryAfter(response);
                        LiveFailure("无法核对服务器的构建批准状态。", response.Status, true);
                    }
                    storage.LogNetwork("activation-check-failed", response.Status);
                }
            }
            if (currentBuild && approval.Approved.HasValue)
                activationText = approval.Approved.Value ? "联机上传：已激活" : "未激活，仅本地保存";
            return approval.Approved == true;
        }
        private async Task RegisterBuildCandidate(CompetitionSettings cfg, CompetitionAuthIdentity identity)
        {
            string key = cfg.Server + "|" + CompetitionProtocol.Scope + "|" + identity.key_id + "|" + identity.timer_exe_sha256;
            Approval approval;
            if (!approvals.TryGetValue(key, out approval) ||
                approval.CandidateProtocol != CompetitionBuildRegistration.Protocol && approval.CandidateProtocol != CompetitionBuildRegistration.LegacyProtocol &&
                approval.CandidateProtocols?.Any(p => p == CompetitionBuildRegistration.Protocol || p == CompetitionBuildRegistration.LegacyProtocol) != true) return;
            var provider = authentication as ICompetitionBuildRegistration;
            if (provider == null) return;
            CandidateAttempt attempt;
            if (!candidates.TryGetValue(key, out attempt)) candidates[key] = attempt = new CandidateAttempt();
            if (attempt.Accepted || DateTime.UtcNow < attempt.NextCheck) return;
            // Set the deadline before file/native/transport calls: a thrown error
            // cannot create a 250 ms retry loop. No view/title/OBS notifications.
            attempt.NextCheck = DateTime.UtcNow.AddSeconds(Math.Min(3600, 300 * (1 << Math.Min(4, attempt.Failures))));
            attempt.Failures++;
            var registration = provider.Registration();
            if (registration == null || !registration.Matches(identity) ||
                registration.protocol != approval.CandidateProtocol && approval.CandidateProtocols?.Contains(registration.protocol) != true) {
                storage.LogNetwork("build-candidate-local-unavailable", 0); return;
            }
            long epoch = Interlocked.Read(ref generation);
            var response = await transport.Send("POST", cfg.Endpoint + "/auth/candidates", credential.Hwid, credential.Secret,
                CompetitionProtocol.Json().Serialize(new { hwid = credential.Hwid, release = registration }), 3000, stop.Token).ConfigureAwait(false);
            if (epoch != Interlocked.Read(ref generation)) return;
            attempt.NextCheck = DateTime.UtcNow.AddSeconds(Math.Max(300, Math.Max(response.RetryAfterSeconds,
                Math.Min(3600, 300 * (1 << Math.Min(4, attempt.Failures - 1))))));
            if (response.Success)
            {
                try {
                    var receipt = CompetitionProtocol.Json().Deserialize<CompetitionBuildReceipt>(response.Body);
                    if (receipt != null && receipt.protocol == registration.protocol &&
                        receipt.server_origin == cfg.Server && receipt.key_id == identity.key_id &&
                        receipt.timer_exe_sha256 == identity.timer_exe_sha256 &&
                        (receipt.status == "pending" || receipt.status == "approved"))
                    {
                        attempt.Accepted = true;
                        // Approval is still learned through auth/status; a candidate
                        // receipt itself never enables uploads.
                        storage.LogNetwork("build-candidate-registered", response.Status);
                        return;
                    }
                } catch { }
            }
            storage.LogNetwork("build-candidate-retry", response.Status);
        }
        private static bool AwaitingApproval(CompetitionHttpResult response)
        {
            if (response.Status != 403) return false;
            try {
                var data = CompetitionProtocol.Json().Deserialize<System.Collections.Generic.Dictionary<string, object>>(response.Body);
                object value;
                if (data != null && data.TryGetValue("code", out value) && Convert.ToString(value) == "build_not_approved") return true;
                object detail;
                var nested = data != null && data.TryGetValue("detail", out detail) ? detail as System.Collections.Generic.Dictionary<string, object> : null;
                return nested != null && nested.TryGetValue("code", out value) && Convert.ToString(value) == "build_not_approved";
            } catch { return false; }
        }
        private async Task UploadOne()
        {
            var cfg = settings;
            var item = pending.FirstOrDefault(p => !p.Rejected && p.Settings.Server == cfg.Server && (p.Run.protocol == CompetitionProtocol.Online || p.Run.protocol == CompetitionProtocol.OnlineV2) && p.NextAttemptUtc <= DateTime.UtcNow);
            if (item == null) return;
            if (item.Run.protocol == CompetitionProtocol.OnlineV2 && !serverSupportsV2) {
                item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5); storage.SavePending(item);
                storage.LogNetwork("awaiting-v2-server", 0); return;
            }
            if (string.IsNullOrEmpty(item.SealedRun))
            {
                item.LocalRejected = item.Rejected = true;
                item.LastStatus = "原记录没有签封，仅保留本地；升级或激活不能补签历史成绩";
                storage.SavePending(item); return;
            }
            string validation = CompetitionProtocol.Validate(item.Run);
            if (validation.Length != 0) { item.Rejected = true; item.LastStatus = validation; storage.SavePending(item); return; }
            if (!item.ValidUploadVariants())
            { item.LocalRejected = item.Rejected = true; item.LastStatus = "兼容签封与原始事实不一致，仅保留本地"; storage.SavePending(item); return; }
            if (item.Run.observations?.final_statistics != null && !serverSupportsRunStatistics)
            {
                item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5);
                item.LastStatus = "服务器尚未支持通关统计；原始签封已保留，等待服务器升级";
                storage.SavePending(item); storage.LogNetwork("awaiting-final-statistics-server", 0); return;
            }
            if (item.Run.ranking?.SpeedIndependent == true && !serverSupportsContentEffects)
            {
                item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5);
                item.LastStatus = "服务器尚未支持改版同配置规则；原始签封已保留，等待服务器升级";
                storage.SavePending(item); storage.LogNetwork("awaiting-content-effects-server", 0); return;
            }
            if (item.Run.ranking?.Value("challenge.id") != null && !serverSupportsOriginalChallenges)
            {
                item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5);
                item.LastStatus = "服务器尚未支持原版挑战榜单；原始签封已保留，等待服务器升级";
                storage.SavePending(item); storage.LogNetwork("awaiting-original-challenge-server", 0); return;
            }
            string format = item.UploadFormat == CompetitionPending.Unselected
                ? serverSupportsRestartTime && (item.Run.release_revision == null || serverSupportsMaintenance) ? CompetitionPending.Original : CompetitionPending.Legacy
                : item.UploadFormat;
            string uploadPayload = format == CompetitionPending.Legacy ? item.LegacyPayload : item.Payload;
            string uploadSeal = format == CompetitionPending.Legacy ? item.LegacySealedRun : item.SealedRun;
            if ((!serverSupportsRestartTime && CompetitionProtocol.Json().Deserialize<Dictionary<string, object>>(uploadPayload).ContainsKey("restart_ms")) ||
                (!serverSupportsMaintenance && CompetitionProtocol.Json().Deserialize<Dictionary<string, object>>(uploadPayload).ContainsKey("release_revision")))
            {
                item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5);
                item.LastStatus = "服务器暂不支持这份原始记录的展示扩展；签封保留，等待服务器升级";
                storage.SavePending(item); storage.LogNetwork("awaiting-restart-time-server", 0); return;
            }
            CompetitionAuthSeal producer;
            try { producer = CompetitionAuthProtocol.ReadSeal(uploadSeal, item.Settings, item.Run, uploadPayload); }
            catch { item.LocalRejected = item.Rejected = true; item.LastStatus = "原始签封损坏，仅保留本地"; storage.SavePending(item); return; }
            var uploader = authentication.Identity();
            if (uploader == null) return;
            if (!await Approved(cfg, uploader.key_id, uploader.timer_exe_sha256, true).ConfigureAwait(false) ||
                !await Approved(cfg, producer.key_id, producer.timer_exe_sha256, false).ConfigureAwait(false))
            {
                // An unapproved older producer must not starve later records from
                // an approved build. No score body is sent while awaiting approval.
                item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5); storage.SavePending(item); return;
            }
            if (item.UploadFormat == CompetitionPending.Unselected)
            {
                item.UploadFormat = format;
                // Wait for approval, then persist BEFORE requesting a challenge.
                // A lost response or restart must never change this run's body.
                try { storage.SavePending(item); }
                catch { item.UploadFormat = CompetitionPending.Unselected; throw; }
            }
            long epoch = Interlocked.Read(ref generation), serial = Interlocked.Read(ref querySerial);
            string sealedJson = CompetitionAuthProtocol.Decode(uploadSeal);
            var challenge = await transport.Send("POST", item.Settings.Endpoint + "/auth/challenges", credential.Hwid, credential.Secret,
                CompetitionProtocol.Json().Serialize(new { protocol = CompetitionAuthProtocol.Name, hwid = credential.Hwid, key_id = uploader.key_id,
                    timer_exe_sha256 = uploader.timer_exe_sha256, request_sha256 = CompetitionProtocol.Hash(sealedJson) }), 5000, stop.Token).ConfigureAwait(false);
            if (epoch != Interlocked.Read(ref generation)) return;
            CompetitionHttpResult response = challenge;
            if (challenge.Success)
            {
                string proof = authentication.Prove(sealedJson, challenge.Body);
                if (proof == null)
                {
                    item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5); storage.SavePending(item); storage.LogNetwork("upload-proof-unavailable", 0); return;
                }
                string envelope = CompetitionProtocol.Json().Serialize(new { protocol = CompetitionAuthProtocol.Name, sealed_run = uploadSeal, proof = CompetitionAuthProtocol.Encode(proof) });
                if (System.Text.Encoding.UTF8.GetByteCount(envelope) > 131072)
                { item.LocalRejected = item.Rejected = true; item.LastStatus = "签封成绩超过服务器容量，仅保留本地"; storage.SavePending(item); return; }
                response = await transport.Send("POST", item.Settings.Endpoint + "/runs", credential.Hwid, credential.Secret, envelope, 5000, stop.Token).ConfigureAwait(false);
            }
            var reply = Parse(response, item.Settings);
            if (reply != null && reply.receipt != null && reply.receipt.run_id == item.Run.run_id && reply.configuration_id == item.Run.ranking?.configuration_id && reply.route_sha256 == item.Run.route_sha256)
            {
                storage.Receipt(item, reply); pending.Remove(item);
                nextQuery = DateTime.MinValue; // QueryLatest owns node/view publication; receipt alone cannot change its scope.
                return;
            }
            item.Attempts++;
            if (AwaitingApproval(response))
            {
                approvals.Clear(); item.NextAttemptUtc = DateTime.UtcNow.AddMinutes(5);
                item.LastStatus = "等待原生产构建和当前上传构建批准"; storage.SavePending(item);
                storage.LogNetwork("upload-awaiting-approval", response.Status, item.Attempts); return;
            }
            item.Rejected = !response.Success && !response.Retryable;
            int[] seconds = { 10, 30, 120, 300 };
            item.NextAttemptUtc = DateTime.UtcNow.AddSeconds(Math.Max(seconds[Math.Min(item.Attempts - 1, 3)], response.RetryAfterSeconds));
            item.LastStatus = response.Success ? "服务器响应无法核对，将使用原记录重试" : response.Description;
            storage.SavePending(item);
            storage.LogNetwork("run-upload-retry", response.Status, item.Attempts);
        }
        private async Task QueryLatest()
        {
            if (DateTime.UtcNow < nextQuery) return;
            var observation = current; var cfg = contextSettings ?? settings;
            string board = settings.ReferenceBoard;
            // Never send the active endpoint's credential to an older run's server.
            if (cfg.Server != settings.Server || cfg.CustomCompetitionId != settings.CustomCompetitionId) return;
            string token = Volatile.Read(ref activeToken);
            long epoch = Interlocked.Read(ref generation), serial = Interlocked.Read(ref querySerial);
            if (observation != null && observation.Token != token) return;
            string configurationId = observation?.Ranking?.configuration_id;
            if (observation?.Ranking == null || !observation.Ranking.Valid(observation.Gameplay)) return;
            string custom = settings.ReferenceScope == "daily" ? null : cfg.CustomCompetitionId;
            string url = cfg.Endpoint + "/standings?configuration_id=" + configurationId + "&board=" + board;
            if (custom != null) url += "&custom_competition_id=" + Uri.EscapeDataString(custom);
            CompetitionSplit split = null;
            if (observation != null && observation.Step > 0 && route != null)
            {
                url += "&route_sha256=" + route;
                split = observation.Splits[Math.Min(observation.Step, observation.Splits.Length) - 1];
                if (split.status == "completed" && split.elapsed_ms.HasValue)
                    url += "&checkpoint_id=" + Uri.EscapeDataString(CompetitionProtocol.CheckpointId(split.checkpoint_id)) + "&elapsed_ms=" + split.elapsed_ms.Value.ToString(CultureInfo.InvariantCulture);
                if (observation.Finished && completed.Contains(observation.Token) && !pending.Any(p => p.Run.run_id == contextRunId)) url += "&run_id=" + contextRunId;
            }
            var identityRequest = CaptureIdentityRequest(cfg);
            var response = await transport.Send("GET", url, credential.Hwid, credential.Secret, null, 3000, stop.Token).ConfigureAwait(false);
            nextQuery = DateTime.UtcNow.AddSeconds(Math.Max(30, response.RetryAfterSeconds));
            if (epoch != Interlocked.Read(ref generation) || serial != Interlocked.Read(ref querySerial) || token != Volatile.Read(ref activeToken)) return;
            var reply = Parse(response, cfg);
            if (reply == null || (reply.board ?? "overall") != board || reply.configuration_id != configurationId || reply.custom_competition_id != custom || split != null && reply.route_sha256 != route ||
                split != null && split.status == "completed" && (reply.node == null || reply.node.checkpoint_id != CompetitionProtocol.CheckpointId(split.checkpoint_id) || reply.node.elapsed_ms != split.elapsed_ms))
            { storage.LogNetwork("standings-query-failed", response.Status); return; }
            if (!reply.published) { reply.node = null; reply.overall = null; reply.hardcore_top = null; }
            PublishLocalIdentity(identityRequest, response.Body);
            PublishResponse(epoch, serial, token, reply.player != null && reply.player.bound ? "联机实时参考" : "尚未绑定玩家", false, reply, split == null ? "" : split.checkpoint_id);
        }
        // Close never waits on HTTP. Let the already accepted disk work finish;
        // production UI closes only after this task drains local completions.
        private bool DrainCompletions()
        {
            CompetitionObservation finish;
            while (completions.TryPeek(out finish))
            {
                try { ProcessObservation(finish); completions.TryDequeue(out finish); }
                catch { SetStatus("比赛记录未能落盘，窗口已保留；修复本机目录权限后再退出", true); return false; }
            }
            return true;
        }
        internal async Task<bool> CloseAsync()
        {
            lock (publication) { closing = true; enabled = false; Interlocked.Increment(ref generation); }
            stop.Cancel();
            await worker.ConfigureAwait(false);
            return await Task.Run((Func<bool>)DrainCompletions).ConfigureAwait(false);
        }
        public void Dispose() { stop.Cancel(); }
    }
}
