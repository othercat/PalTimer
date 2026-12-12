using Pal98Timer;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Pal98.LocalDisplay;

[assembly: AssemblyVersion("3.37.7.11")]
internal static partial class LiveBehavior
{
    static int checks;
    static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
    static async Task Until(Func<bool> condition, string name) {
        var clock = Stopwatch.StartNew(); while (!condition() && clock.ElapsedMilliseconds < 9000) await Task.Delay(20);
        Check(condition(), name);
    }
    sealed class Auth : ICompetitionAuth, ICompetitionLiveAuth
    {
        internal int Proofs;
        internal int ProofDelayMilliseconds;
        internal bool Available = true;
        public CompetitionAuthIdentity Identity() => !Available ? null : new CompetitionAuthIdentity { protocol = CompetitionAuthProtocol.Name,
            key_id = new string('a',32), timer_exe_sha256 = new string('b',64), timer_version = "3.37.7.11", component_sha256 = new string('c',64) };
        public string ProveLive(string challenge) { Proofs++; if (ProofDelayMilliseconds > 0) Thread.Sleep(ProofDelayMilliseconds); return challenge; }
        public string Seal(string origin, string scope, string payload) => null;
        public string Prove(string seal, string challenge) => null;
    }
    sealed class Request
    {
        public long sequence { get; set; }
        public string session_id { get; set; }
        public CompetitionLiveObservation observation { get; set; }
        public CompetitionLiveCompare compare { get; set; }
    }
    sealed class Transport : ICompetitionTransport
    {
        internal bool Supported = true, Approved = true, WrongAck, WrongRank, WrongChallenge, MissingDate;
        internal bool ThrowRequests;
        internal int Devices;
        internal bool OmitRegistrationPlayer, OmitGetPlayer, OmitStandings;
        internal CompetitionPlayer Player = new CompetitionPlayer { bound = true, id = "11111111-1111-4111-8111-111111111111", display_name = "实时测试玩家" };
        internal string[] Features = new[] { CompetitionProtocol.RestartTimeFeature };
        internal bool LastHasRestart;
        internal bool LastHasRanking;
        internal int UnsupportedFields;
        internal bool RejectOriginalFacts;
        internal bool RejectSdlFacts;
        internal int SdlRejections;
        internal long LastRejectedSequence;
        internal int OriginalRejections, ChallengeReads, ChallengeReadStatus = 200;
        internal object ChallengeRequiresApproval = false;
        internal string ChallengeRevision = "1", ChallengeHash = new string('7',64);
        internal TaskCompletionSource<bool> ChallengeReadGate;
        internal int ServerClockOffset, ExpiryAdjustment;
        internal int Active, MaxActive, Updates, Gets, Sessions, Challenges, UpdateStatus = 200;
        internal volatile Request Last;
        internal TaskCompletionSource<bool> Gate, SessionGate;
        internal string Session = Guid.NewGuid().ToString("D"), Instance;
        static CompetitionHttpResult Reply(object value) => new CompetitionHttpResult { Status = 200, Body = CompetitionProtocol.Json().Serialize(value) };
        CompetitionReply Board(string config = null, string route = null, string checkpoint = null, long? elapsed = null, string custom = null, string board = "overall") => new CompetitionReply {
            protocol = CompetitionProtocol.Online, scope = CompetitionProtocol.Scope, supported_run_protocols = new[] { CompetitionProtocol.Online },
            published = true, configuration_id = config, route_sha256 = route, custom_competition_id = custom, board = board,
            player = Player, title = "测试参考榜",
            node = checkpoint == null ? null : new CompetitionNode { checkpoint_id = checkpoint, elapsed_ms = elapsed,
                best_complete_line = new CompetitionComparison { rank = 2 }, personal_checkpoint_best = new CompetitionComparison { rank = 3 } },
            overall = new CompetitionOverall { personal_best = new CompetitionBest { rank = 5 } }
        };
        public async Task<CompetitionHttpResult> Send(string method, string url, string hwid, string secret, string body, int timeout, CancellationToken stop)
        {
            int active = Interlocked.Increment(ref Active); MaxActive = Math.Max(MaxActive, active);
            try {
                if (ThrowRequests) throw new InvalidOperationException("fixture transport unavailable");
                var json = CompetitionProtocol.Json(); string origin = new Uri(url).GetLeftPart(UriPartial.Authority);
                if (method == "GET" && new Uri(url).AbsolutePath.StartsWith("/api/v1/timer/challenges/", StringComparison.Ordinal)) {
                    ChallengeReads++; var policyGate = ChallengeReadGate; if (policyGate != null) await policyGate.Task;
                    if (ChallengeReadStatus != 200) return new CompetitionHttpResult { Status = ChallengeReadStatus };
                    return Reply(new { protocol = "PAL.Challenges.v1", challenge = new {
                        id = new Uri(url).Segments.Last(), revision = int.Parse(ChallengeRevision), requires_approval = ChallengeRequiresApproval,
                        rules = new { sha256 = ChallengeHash } } });
                }
                if (url.EndsWith("/devices")) { Devices++; var device = Board(); device.supported_features = Features; if (OmitRegistrationPlayer) device.player = null; return Reply(device); }
                if (url.Contains("/auth/status?")) return Reply(new { protocol = CompetitionAuthProtocol.Name, scope = CompetitionProtocol.Scope,
                    server_origin = origin, key_id = new string('a',32), timer_exe_sha256 = new string('b',64), approved = Approved,
                    live_protocol = Supported ? CompetitionClient.LiveProtocol : null });
                if (url.EndsWith("/live/challenges")) {
                    Challenges++; var input = json.Deserialize<CompetitionLiveChallenge>(body); Instance = input.instance_id;
                    var received = DateTimeOffset.UtcNow;
                    var reply = Reply(new CompetitionLiveChallenge { protocol = CompetitionClient.LiveProtocol, scope = CompetitionProtocol.Scope,
                        server_origin = origin, key_id = input.key_id, timer_exe_sha256 = input.timer_exe_sha256, hwid = hwid,
                        instance_id = WrongChallenge ? Guid.NewGuid().ToString("D") : input.instance_id, nonce = new string('d',64),
                        challenge_id = Guid.NewGuid().ToString("D"), expires_at = received.ToUnixTimeSeconds() + ServerClockOffset + 120 + ExpiryAdjustment });
                    reply.ReceivedAt = received;
                    reply.ServerDate = MissingDate ? (DateTimeOffset?)null : received.AddSeconds(ServerClockOffset);
                    return reply;
                }
                if (url.EndsWith("/live/sessions")) {
                    Sessions++; var sessionGate = SessionGate; if (sessionGate != null) await sessionGate.Task;
                    return Reply(new CompetitionLiveSession { protocol = CompetitionClient.LiveProtocol, scope = CompetitionProtocol.Scope,
                        server_origin = origin, public_id = "1042", session_id = Session, session_token = new string('e',64), heartbeat_seconds = 5, offline_seconds = 20 });
                }
                if (url.EndsWith("/live/updates")) {
                    var fields = json.Deserialize<Dictionary<string, object>>(body);
                    LastHasRestart = ((Dictionary<string, object>)fields["observation"]).ContainsKey("restart_ms");
                    LastHasRanking = ((Dictionary<string, object>)fields["observation"]).ContainsKey("maintenance_ranking");
                    if (Features?.Contains(CompetitionProtocol.RestartTimeFeature) != true && LastHasRestart)
                    { UnsupportedFields++; return new CompetitionHttpResult { Status = 422 }; }
                    var request = json.Deserialize<Request>(body); Last = request; Interlocked.Increment(ref Updates);
                    var gate = Gate; if (gate != null) await gate.Task;
                    if (UpdateStatus != 200) return new CompetitionHttpResult { Status = UpdateStatus };
                    if (RejectSdlFacts && GameplayIdentity.IsSdlFamily(request.observation.maintenance_ranking?.Value("family"))) {
                        SdlRejections++; LastRejectedSequence = request.sequence;
                        return new CompetitionHttpResult { Status = 422, LiveInvalidRequest = true };
                    }
                    if (RejectOriginalFacts && request.observation.maintenance_ranking?.Value("challenge.id") != null) {
                        OriginalRejections++; return new CompetitionHttpResult { Status = 422 };
                    }
                    var compare = request.compare;
                    return Reply(new CompetitionLiveAck { protocol = CompetitionClient.LiveProtocol, scope = CompetitionProtocol.Scope,
                        server_origin = origin, session_id = Session, public_id = "1042", sequence = request.sequence + (WrongAck ? 1 : 0), received_at = DateTimeOffset.UtcNow.ToString("o"),
                        standings = compare == null || OmitStandings ? null : Board(compare.configuration_id, compare.route_sha256, WrongRank ? "previous-node" : compare.checkpoint_id, compare.elapsed_ms, compare.custom_competition_id, compare.board) });
                }
                if (method == "GET") {
                    Gets++; var query = HttpUtility.ParseQueryString(new Uri(url).Query);
                    long value; long? elapsed = long.TryParse(query["elapsed_ms"], out value) ? (long?)value : null;
                    var board = Board(query["configuration_id"],query["route_sha256"],query["checkpoint_id"],elapsed,query["custom_competition_id"],query["board"] ?? "overall");
                    if (OmitGetPlayer) board.player = null;
                    return Reply(board);
                }
                throw new Exception("unexpected endpoint");
            } finally { Interlocked.Decrement(ref Active); }
        }
        public void Dispose() { }
    }
    static CompetitionObservation Observe(string token, int step)
    {
        var game = new GameplayIdentity { rules_sha256 = new string('1',64), content_id = "fixture", content_sha256 = new string('2',64), family = "standard", fade_ms = 800, map_speed_ticks = 9 };
        var rules = new Dictionary<string,string> { ["content"] = game.content_sha256, ["family"] = game.family, ["fade_ms"] = "800", ["map_speed_ticks"] = "9" };
        return new CompetitionObservation { Token = token, Core = "PAL98DX9_AUTO", GameTitle = "98柔情原版 1.68－0.8秒&快走速&吴强&普通模式", Step = step,
            BeganHere = true, Finished = step == 2, TotalMilliseconds = step == 2 ? 8000 : 0, DllHash = new string('3',64), GameVersion = "1.6.8.17",
            FadeMilliseconds = 800, MapSpeedTicks = 9, ObservedAt = DateTimeOffset.UtcNow, Gameplay = game, Hardcore = new CompetitionHardcore(),
            Ranking = new RankingConfiguration { covered = true, rules = rules, configuration_id = RankingConfiguration.Digest(rules) }, ValidationError = "",
            Splits = new[] { new CompetitionSplit { checkpoint_id = "见石碑", elapsed_ms = step > 0 ? (long?)3000 : null, status = step > 0 ? "completed" : "in_progress" },
                new CompetitionSplit { checkpoint_id = "通关", elapsed_ms = step == 2 ? (long?)8000 : null, status = step == 2 ? "completed" : "in_progress" } } };
    }
    static CompetitionClient Client(string root, string name, Transport transport, Auth auth)
    {
        var client = new CompetitionClient(new CompetitionStorage(Path.Combine(root,name),() => "fixture-live-device-" + name), transport, auth);
        client.Configure(new CompetitionSettings { Enabled = true, Server = "https://fixture.invalid" });
        return client;
    }
    static async Task LiveValidityTests(string root)
    {
        foreach(string family in new[]{"sdlpal-geshi-easy","sdlpal-dream222","sdlpal-dreamspace39x"}) {
        var wire=new Transport {Features=new[]{CompetitionProtocol.RestartTimeFeature,CompetitionProtocol.MaintenanceFeature}};var client=Client(root,"sdlpal-live-validity-"+family,wire,new Auth());
        await Until(()=>client.Enabled,"SDL live validity fixture is enabled");
        var assisted=Observe("assisted",0);assisted.Gameplay.family=family;assisted.ReleaseRevision="r53";
        assisted.LiveTimingValid=true;assisted.ValidationError="游戏已读档或重启";assisted.BeganHere=false;
        client.Publish(assisted);client.PublishClock(assisted.Token,1200,true,Stopwatch.GetTimestamp());
        await Until(()=>wire.Last?.observation?.state=="running","SDL assisted run streams a valid running clock");
        Check(wire.Last.observation.release_revision=="r53","live heartbeat carries maintenance revision "+family);
        Check(assisted.Context.Issues.Contains("timing-validation: "+assisted.ValidationError)&&!assisted.Context.BeganHere,
            "live validity preserves score review issues and missing start evidence");
        await client.CloseAsync();
        // With the worker stopped, exercise the exact live-state projection
        // deterministically without network timing or a real game process.
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var clock=new CompetitionLiveClock{Token=assisted.Token,Elapsed=1200,Running=true,ObservedTick=Stopwatch.GetTimestamp()};
        typeof(CompetitionClient).GetField("current",flags).SetValue(client,assisted);
        typeof(CompetitionClient).GetField("liveClock",flags).SetValue(client,clock);
        Func<string> state=()=>((CompetitionLiveObservation)typeof(CompetitionClient).GetMethod("CaptureLiveObservation",flags).Invoke(client,null)).state;
        clock.Running=false;Check(state()=="paused","SDL manual pause remains paused despite score-review evidence");
        clock.Running=true;assisted.LiveTimingValid=false;
        Check(state()=="invalid","bad SDL snapshot cannot be advertised as running");
        assisted.Finished=true;Check(state()=="invalid","bad SDL snapshot cannot be advertised as finished");
        assisted.LiveTimingValid=true;clock.ObservedTick=Stopwatch.GetTimestamp()-5*Stopwatch.Frequency;
        Check(state()=="invalid","stale SDL clock remains invalid even after finish");
        clock.ObservedTick=Stopwatch.GetTimestamp();Check(state()=="finished","fresh assisted finish remains visible without clearing score evidence");
        assisted.Finished=false;assisted.LiveTimingValid=null;
        Check(state()=="invalid","old SDL host without extension keeps validation fallback");
        assisted.LiveTimingValid=true;assisted.Gameplay.family="standard";
        Check(state()=="invalid","SDL extension cannot override another core's validation");
        assisted.LiveTimingValid=null;assisted.ValidationError="";
        Check(state()=="running","legacy core with a fresh valid clock keeps running behavior");
        assisted.ValidationError="legacy review";assisted.Finished=true;
        Check(state()=="finished","legacy finish precedence remains compatible");
        assisted.Gameplay.family=family;assisted.LiveTimingValid=true;
        assisted.RestartMilliseconds=CompetitionProtocol.MaxMilliseconds+1;
        Check(state()=="invalid","live validity cannot bypass restart bounds");
        await client.CloseAsync();
        }
    }
    static async Task IdentityLiveTests(string root)
    {
        string game = Path.Combine(root, "identity-live-game"); Directory.CreateDirectory(game);
        string file = Path.Combine(game, LocalPlayerIdentity.RelativePath);
        LocalPlayerIdentity.Save(game, LocalPlayerIdentity.Manual("鼻祖"), null, false);
        byte[] before = File.ReadAllBytes(file);
        var wire = new Transport { OmitRegistrationPlayer = true, OmitGetPlayer = true, OmitStandings = true,
            Player = new CompetitionPlayer { bound = true, id = "11111111-1111-4111-8111-111111111111", display_name = "Captain船长2092" } };
        using (var process = Process.GetCurrentProcess()) {
            var client = new CompetitionClient(new CompetitionStorage(Path.Combine(root, "identity-live"), () => "fixture-live-identity"), wire, new Auth(), true,
                resolveGame: p => new CompetitionGameResolution { Settings = new CompetitionSettings { Enabled = true, Server = "https://fixture.invalid" },
                    IdentityRoot = game, ProcessId = process.Id, CreatedAt = process.StartTime.ToUniversalTime().ToFileTimeUtc(), Executable = process.MainModule.FileName });
            client.ObserveTarget(process.Id, 1);
            await Until(() => client.LiveCaption == " [已连接:1042]", "identity live fixture connected in menu");
            Check(before.SequenceEqual(File.ReadAllBytes(file)), "menu heartbeat never rewrites identity");
            int updates = wire.Updates;
            client.Publish(Observe("identity-live", 0)); client.Publish(Observe("identity-live", 1));
            client.PublishClock("identity-live", 1000, true, Stopwatch.GetTimestamp()); client.Retry();
            await Until(() => wire.Updates > updates && wire.Last.compare != null, "gameplay start sends live comparison");
            await Task.Delay(300);
            Check(before.SequenceEqual(File.ReadAllBytes(file)), "ordinary ACK without standings cannot complete identity sync");
            wire.OmitStandings = false; wire.WrongRank = true; updates = wire.Updates; client.Retry();
            await Until(() => wire.Updates > updates, "mismatched standings received"); await Task.Delay(300);
            Check(before.SequenceEqual(File.ReadAllBytes(file)), "wrong comparison checkpoint cannot publish identity");
            wire.WrongRank = false; wire.WrongAck = true; updates = wire.Updates; client.Retry();
            await Until(() => wire.Updates > updates, "wrong sequence ACK received"); await Task.Delay(300);
            Check(before.SequenceEqual(File.ReadAllBytes(file)), "invalid ACK cannot publish identity");
            wire.WrongAck = false; client.Retry();
            await Until(() => LocalPlayerIdentity.Load(game).Value?.display_name == "Captain船长2092", "validated standings ACK completes pending gameplay-start sync");
            LocalPlayerIdentity.Save(game, LocalPlayerIdentity.Manual("鼻祖"), null, false); before = File.ReadAllBytes(file);
            updates = wire.Updates; client.Retry(); await Until(() => wire.Updates > updates, "later valid standings ACK received"); await Task.Delay(300);
            Check(before.SequenceEqual(File.ReadAllBytes(file)), "successful session sync is not repeated by later live ACKs");
            Check(wire.MaxActive == 1, "identity sync preserves serialized network requests");
            await client.CloseAsync();
        }
    }
    static async Task Run(string root)
    {
        var challengeWire=new Transport {Features=new[]{CompetitionProtocol.RestartTimeFeature,CompetitionProtocol.MaintenanceLiveFeature}};var challengeClient=Client(root,"original-challenge-live",challengeWire,new Auth());
        await Until(()=>challengeClient.Enabled,"original challenge client enabled");challengeClient.Invalidate("challenge");
        var challengeObservation=Observe("challenge",0);
        var challengeIdentity=new OriginalChallengeIdentity {Id=Guid.NewGuid().ToString(),Revision=1,Content="paldll-dx9-pal98fix-classic-v5",RulesHash=new string('c',64), EffectiveIni="[Challenge]\nSchemaVersion=1\nOriginalFastFade=1\n"};
        challengeObservation.Ranking=challengeIdentity.Decorate(challengeObservation.Ranking);
        challengeClient.Publish(challengeObservation);
        await Until(()=>challengeWire.Last?.observation.configuration_id==challengeObservation.Ranking.configuration_id,"original challenge legacy live observation sent");
        Check(challengeWire.LastHasRanking && challengeWire.Last.observation.maintenance_ranking.Value("config.slot.OriginalFastFade")=="1", "Complete actual configuration is retained even before capability negotiation catches up");
        challengeWire.Features=new[]{CompetitionProtocol.RestartTimeFeature,"original-challenge-ranking.v1"};challengeClient.Retry();
        await Until(()=>challengeWire.Last?.observation.maintenance_ranking!=null,"capable server receives actual challenge ranking");
        Check(challengeWire.Last.observation.maintenance_ranking.Value("challenge.id")==challengeIdentity.Id,"live observation preserves pinned challenge UUID");
        await challengeClient.CloseAsync();
        await MaintenanceIdentityTests(root);
        await ConnectivityRecoveryTests(root);
        await LoopbackHttpTests(root);
        await IdentityLiveTests(root);
        await LiveValidityTests(root);
        string gameRoot=Path.Combine(root,"geshi-root");Directory.CreateDirectory(Path.Combine(gameRoot,"palmod"));
        string settingsFile=Path.Combine(gameRoot,"palmod","common-tools.v1.json");
        File.WriteAllText(settingsFile,"{\"schema\":\"PAL98.ToolLaunchSettings.v1\",\"competition_upload\":{\"schema\":\"PAL98.TimerOnlineSettings.v1\",\"xiaorou\":{\"enabled\":true,\"server\":\"https://www.pallab.top\"}}}");
        var native=new SdlpalSnapshot {verified=true,profile="geshi-easy-v1",gamePath=Path.Combine(gameRoot,"PAL")};
        foreach(string profile in new[]{"geshi-easy-v1","dream222-normal-v1","dream222-hard-v1","dreamspace39x-hard-v1"})
        foreach(string exe in new[]{"pal.exe","sdlpal.exe","我的 仙剑.exe"}) {
            native.profile = profile;
            var selected=CompetitionGameSettings.LoadSdlpal(Path.Combine(gameRoot,exe),native);
            Check(selected.Enabled && selected.Server=="https://www.pallab.top" && selected.CustomCompetitionId==null,"dedicated upload reads EXE root for "+profile+" / "+exe);
        }
        native.diagnostic=true;bool denied=false;
        try {CompetitionGameSettings.LoadSdlpal(Path.Combine(gameRoot,"pal.exe"),native);}catch(InvalidDataException){denied=true;}
        Check(denied,"diagnostic game never enables automatic upload");
        long now = Stopwatch.GetTimestamp();
        var status = new CompetitionLiveConnection();
        Check(status.Caption(false,now) == "" && status.Caption(true,now) == " [连接中]", "disabled/first connection title");
        status = new CompetitionLiveConnection { Id = "1042", AckTick = now };
        Check(status.Caption(true,now) == " [已连接:1042]", "short ID in title only after ACK");
        Check(status.Caption(true,now+20*Stopwatch.Frequency) == " [连接失败]", "lease expires without worker/UI intervention");
        status.CompatibilityMode = true;
        Check(status.Caption(true,now) == " [不完全连接:1042]" && status.Caption(true,now+20*Stopwatch.Frequency) == " [连接失败]",
            "compatible ACK has its own caption but still expires");

        foreach (var features in new[] { null, new string[0], new[] { "future-unknown.v9" } }) {
            var compatibleWire = new Transport { Features = features };
            var compatible = Client(root, "compatible-" + Guid.NewGuid().ToString("N"), compatibleWire, new Auth());
            await Until(() => compatible.LiveCaption == " [不完全连接:1042]", "old or unknown capabilities establish partial connection");
            Check(!compatibleWire.LastHasRestart && compatibleWire.UnsupportedFields == 0, "old server never receives even null restart field");
            Check(compatible.LiveDetail.Contains(CompetitionClient.LiveProtocol) && compatible.LiveDetail.Contains("基础兼容"), "partial detail names real protocol and missing capability");
            var data = Observe("compatible", 0); data.RestartMilliseconds = 5432; compatible.Publish(data); compatible.Retry();
            await Until(() => compatibleWire.Last.observation.run_id != null, "compatible gameplay still streams");
            Check(!compatibleWire.LastHasRestart && data.RestartMilliseconds == 5432, "wire fallback does not erase local restart fact");
            compatibleWire.Features = new[] { CompetitionProtocol.RestartTimeFeature };
            compatibleWire.Gate = new TaskCompletionSource<bool>(); compatible.Retry();
            await Until(() => compatibleWire.LastHasRestart, "capability refresh prepares full heartbeat without reopening session");
            Check(compatible.LiveCaption == " [不完全连接:1042]", "capability advertisement alone cannot upgrade acknowledged status");
            compatibleWire.Gate.SetResult(true);
            await Until(() => compatible.LiveCaption == " [已连接:1042]", "full ACK upgrades connection with same ID");
            Check(compatibleWire.Last.observation.restart_ms == 5432 && compatible.LiveDetail.Contains(CompetitionProtocol.RestartTimeFeature), "upgraded peer receives retained restart and exposes extension version");
            compatibleWire.Features = null; compatible.Retry();
            await Until(() => compatible.LiveCaption == " [不完全连接:1042]", "server rollback returns to compatible protocol");
            Check(!compatibleWire.LastHasRestart && compatibleWire.Sessions == 1, "rollback preserves live session and omits new field");
            await compatible.CloseAsync();
        }

        foreach (int offset in new[] { 182, -182 }) {
            var clockWire = new Transport { ServerClockOffset = offset };
            var clockAuth = new Auth(); var clockClient = Client(root,"clock-" + offset,clockWire,clockAuth);
            await Until(() => clockClient.ClockWarning != null, "clock mismatch has explicit warning: " + offset);
            var issue = clockClient.ClockWarning;
            Check(clockClient.LiveCaption == " [系统时间不同步]" && issue.Message.Contains((offset > 0 ? "慢" : "快") + "约 3分2秒") &&
                issue.Message.Contains("立即同步") && issue.Message.Contains("本地计时继续"), "clock direction, amount and recovery guidance: " + offset);
            Check(clockAuth.Proofs == 0 && clockWire.Sessions == 0, "clock diagnosis never bypasses expiry authentication: " + offset);
            int challenges = clockWire.Challenges;
            clockClient.Retry();
            await Until(() => clockWire.Challenges > challenges && clockClient.ClockWarning != null, "clock retry completes: " + offset);
            Check(clockClient.ClockWarning.Id == issue.Id, "retry keeps one warning episode: " + offset);
            clockWire.ServerClockOffset = 0;
            await Until(() => clockClient.LiveCaption == " [已连接:1042]", "clock correction automatically reconnects: " + offset);
            Check(clockClient.ClockWarning == null && clockAuth.Proofs == 1, "clock recovery clears warning after valid challenge: " + offset);
            await clockClient.CloseAsync();
        }
        var wrongClockAuth = new Auth();
        var wrongClockClient = Client(root, "clock-wrong-identity", new Transport { ServerClockOffset = 182, WrongChallenge = true }, wrongClockAuth);
        await Until(() => wrongClockClient.LiveCaption == " [连接失败]", "untrusted challenge remains an identity failure");
        Check(wrongClockClient.ClockWarning == null && wrongClockAuth.Proofs == 0, "untrusted challenge cannot trigger time diagnosis or proof");
        await wrongClockClient.CloseAsync();
        foreach (var fault in new[] {
            new Transport { ServerClockOffset = 182, MissingDate = true },
            new Transport { ExpiryAdjustment = 182 },
            new Transport { ExpiryAdjustment = -121 },
            new Transport { ServerClockOffset = 182, ExpiryAdjustment = 600 } }) {
            var faultAuth = new Auth(); var faultClient = Client(root,"clock-invalid-" + Guid.NewGuid().ToString("N"),fault,faultAuth);
            await Until(() => faultClient.LiveCaption == " [时间校验异常]", "invalid challenge time has an explicit warning even without Date");
            Check(faultClient.ClockWarning != null && !faultClient.ClockWarning.ConfirmedClockSkew && faultAuth.Proofs == 0 &&
                faultClient.ClockWarning.Message.Contains("暂时无法确认") && faultClient.ClockWarning.Message.Contains("本地计时继续"),
                "generic time warning does not invent a local clock diagnosis or bypass expiry");
            await faultClient.CloseAsync();
        }

        var boundaryWire = new Transport { ExpiryAdjustment = -119 };
        var boundaryAuth = new Auth { ProofDelayMilliseconds = 1300 };
        var boundaryClient = Client(root, "clock-proof-boundary", boundaryWire, boundaryAuth);
        await Until(() => boundaryClient.ClockWarning != null, "challenge expiring during native proof has a visible time warning");
        Check(boundaryAuth.Proofs == 1 && boundaryWire.Sessions == 0, "expired proof is not sent to the server");
        await boundaryClient.CloseAsync();

        var wire = new Transport(); var auth = new Auth(); var client = Client(root,"normal",wire,auth);
        await Until(() => client.LiveCaption == " [已连接:1042]", "real background session and heartbeat acknowledged");
        Check(wire.Last.observation.state == "waiting" && wire.Last.observation.run_id == null && wire.Last.observation.restart_ms == null, "connected idle is not an invented run or restart measurement");
        int gets = wire.Gets;
        client.Invalidate("first"); var first = Observe("first",0); first.RestartMilliseconds = 0; client.Publish(first);
        client.PublishClock("first",1200,true,Stopwatch.GetTimestamp());
        await Until(() => wire.Last.observation.state == "running" && wire.Last.observation.elapsed_ms == 1200, "live elapsed advances between nodes");
        string firstRun = wire.Last.observation.run_id; long firstGeneration = wire.Last.observation.run_generation;
        Check(wire.Last.observation.restart_ms == 0, "live preserves measured zero restart");
        var node = Observe("first",1); node.RestartMilliseconds = 5432; client.Publish(node); client.PublishClock("first",4500,true,Stopwatch.GetTimestamp());
        await Until(() => client.View.Reply?.node?.best_complete_line?.rank == 2, "node POST returns best-line and node ranks");
        Check(wire.Gets == gets && client.View.Reply.overall.personal_best.rank == 5, "same response refreshes overall PB without redundant GET");
        int proofs = auth.Proofs; long sequence = wire.Last.sequence;
        client.PublishClock("first",4500,false,Stopwatch.GetTimestamp()); client.Retry();
        await Until(() => wire.Last.sequence > sequence && wire.Last.observation.state == "paused", "pause reflected with frozen local time");
        Check(auth.Proofs == proofs && wire.Last.observation.run_id == firstRun, "heartbeat does not hash/sign host or create a new run");
        Check(wire.Last.observation.restart_ms == 5432, "paused heartbeat carries observed restart without adding main elapsed");
        var atLimit = Observe("first",1); atLimit.RestartMilliseconds = CompetitionProtocol.MaxMilliseconds; client.Publish(atLimit); client.Retry();
        await Until(() => wire.Last.observation.restart_ms == CompetitionProtocol.MaxMilliseconds, "live accepts exact restart capacity");
        var overLimit = Observe("first",1); overLimit.RestartMilliseconds = CompetitionProtocol.MaxMilliseconds + 1; client.Publish(overLimit); client.Retry();
        await Until(() => wire.Last.observation.state == "invalid" && wire.Last.observation.restart_ms == null, "out-of-range restart keeps live lease while marking observation invalid");
        Check(overLimit.RestartMilliseconds == CompetitionProtocol.MaxMilliseconds + 1 && client.LiveCaption == " [已连接:1042]", "invalid live restart never clamps or rewrites original evidence");
        client.Publish(node); client.Retry();
        await Until(() => wire.Last.observation.restart_ms == 5432, "valid restart resumes normal telemetry");
        sequence = wire.Last.sequence;
        client.PublishClock("first",4600,true,Stopwatch.GetTimestamp()-5*Stopwatch.Frequency); client.Retry();
        await Until(() => wire.Last.sequence > sequence && wire.Last.observation.state == "invalid", "stale local observation is not advertised as running");
        Check(wire.Last.observation.elapsed_ms == 4600, "stale sample retains observed time instead of inventing elapsed");

        client.PublishClock("first",4700,true,Stopwatch.GetTimestamp());client.Retry();
        await Until(() => wire.Last.observation.state == "running" && wire.Last.observation.elapsed_ms == 4700, "fresh timing heals transient invalid state under the same run");
        Check(wire.Last.observation.run_id == firstRun,"invalid-to-running recovery does not invent a new run");

        wire.Gate = new TaskCompletionSource<bool>(); client.Retry();
        int updates = wire.Updates;
        await Until(() => wire.Updates > updates, "slow live POST held in background");
        var watch = Stopwatch.StartNew();
        for (int i=0;i<10000;i++) client.PublishClock("first",4500+i,true,Stopwatch.GetTimestamp());
        watch.Stop(); Console.WriteLine("PERF 10000 scalar clock publications=" + watch.ElapsedMilliseconds + "ms");
        Check(watch.ElapsedMilliseconds < 1000 && wire.MaxActive == 1, "network delay does not block timing or overlap requests");
        client.Invalidate("second"); client.Publish(Observe("second",0));
        var gate = wire.Gate; wire.Gate = null; gate.SetResult(true);
        await Until(() => wire.Last.observation.run_id != null && wire.Last.observation.run_id != firstRun, "Reset publishes a new run under the same connection");
        Check(wire.Last.observation.run_generation > firstGeneration && client.LiveCaption == " [已连接:1042]", "Reset generation increases and short ID remains");
        Check(client.View.NodeName != "见石碑", "previous run response cannot resurrect previous node");

        wire.Approved = false; wire.UpdateStatus = 403; client.Retry();
        await Until(() => client.LiveCaption == " [连接失败]", "revocation invalidates connection without waiting lease");
        Check(client.Enabled && client.ActivationText.Contains("未激活"), "revocation leaves local run and queries available");
        wire.Approved = true; wire.UpdateStatus = 200; client.Retry();
        await Until(() => client.LiveCaption == " [已连接:1042]", "approval/reconnect recovers same short ID");
        Check(wire.MaxActive == 1, "all HTTP stays serialized");
        await client.CloseAsync();

        wire = new Transport { SessionGate = new TaskCompletionSource<bool>() };
        client = Client(root,"early-start",wire,new Auth());
        await Until(() => wire.Sessions > 0,"connection handshake is held in the background");
        Check(client.Enabled && client.LiveCaption != " [已连接:1042]","local publication is available before connected confirmation");
        client.Invalidate("early-start");client.Publish(Observe("early-start",0));
        client.PublishClock("early-start",1800,true,Stopwatch.GetTimestamp());
        client.Publish(Observe("early-start",1));
        client.PublishClock("early-start",4500,true,Stopwatch.GetTimestamp());
        wire.SessionGate.SetResult(true);
        await Until(() => wire.Last?.observation.state == "running" && wire.Last.observation.elapsed_ms == 4500,"delayed connection receives the latest already-running state");
        Check(wire.Last.observation.current_checkpoint == "通关" && wire.Last.observation.splits[0].status == "completed",
            "starting and crossing a checkpoint before connected retains current progress");
        await client.CloseAsync();

        wire = new Transport { Supported = false }; client = Client(root,"old-server",wire,new Auth());
        await Until(() => client.LiveCaption == " [连接失败]", "old server has explicit connection feedback");
        Check(wire.Challenges == 0 && client.Enabled, "old server receives no unsupported calls and remains usable locally");
        await client.CloseAsync();
        wire = new Transport { WrongAck = true }; client = Client(root,"bad-ack",wire,new Auth());
        await Until(() => wire.Updates > 0 && client.LiveCaption == " [连接失败]", "wrong sequence ACK never claims connection");
        await client.CloseAsync();
        wire = new Transport { Approved = false }; client = Client(root,"unapproved",wire,new Auth());
        await Until(() => client.LiveCaption == " [连接失败]", "unapproved build gets clear feedback");
        Check(wire.Sessions == 0 && wire.Updates == 0, "unapproved build cannot open judge telemetry session");
        await client.CloseAsync();

        wire = new Transport();
        client = new CompetitionClient(new CompetitionStorage(Path.Combine(root,"restart"),()=>"fixture-live-restart"),wire,new Auth(),true,
            process => new CompetitionSettings { Enabled=true,Server="https://fixture.invalid" });
        client.ObserveGame(Process.GetCurrentProcess());
        await Until(() => client.LiveCaption == " [已连接:1042]", "game-managed live session connects");
        client.Publish(Observe("restart",0));client.PublishClock("restart",2400,true,Stopwatch.GetTimestamp());
        await Until(() => wire.Last.observation.state=="running", "game-managed run visible");
        int sessionCount=wire.Sessions; string restartRun=wire.Last.observation.run_id;
        client.ObserveGame(null);client.Retry();
        await Until(() => wire.Last.observation.state=="no_game", "PAL exit stops current gameplay display");
        client.ObserveGame(Process.GetCurrentProcess());
        await Until(() => client.Enabled,"PAL restart rereads settings");
        var afterRestart = Observe("restart",0); afterRestart.RestartMilliseconds = 237; client.Publish(afterRestart);client.PublishClock("restart",2500,true,Stopwatch.GetTimestamp());
        await Until(() => wire.Last.observation.state=="running", "PAL restart resumes live state");
        Check(wire.Last.observation.run_id==restartRun,"PAL reconnect preserves this run until an explicit Reset");
        Check(wire.Last.observation.restart_ms==237,"PAL reconnect publishes recovered restart duration");
        Check(wire.Sessions==sessionCount&&client.LiveCaption==" [已连接:1042]","PAL restart keeps timer connection and short ID");
        await client.CloseAsync();

        // Reproduce the exact worker interleaving: PAL has closed, while the
        // previous finished observation has not yet been cleared by its command.
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var finished = Observe("closed-after-finish",2);
        typeof(CompetitionClient).GetField("current",flags).SetValue(client,finished);
        typeof(CompetitionClient).GetField("nextQuery",flags).SetValue(client,DateTime.MinValue);
        ((HashSet<string>)typeof(CompetitionClient).GetField("completed",flags).GetValue(client)).Add(finished.Token);
        var closingSnapshot = new CompetitionLiveObservation { state="no_game",run_id=Guid.NewGuid().ToString("D"),
            configuration_id=finished.Ranking.configuration_id,route_sha256=new string('f',64),splits=finished.Splits };
        var comparison = (CompetitionLiveCompare)typeof(CompetitionClient).GetMethod("LiveComparison",flags).Invoke(client,new object[]{closingSnapshot});
        Check(comparison != null && comparison.run_id == null,"closing PAL cannot send finished-run comparison with no_game snapshot");
        closingSnapshot.state="finished";
        comparison = (CompetitionLiveCompare)typeof(CompetitionClient).GetMethod("LiveComparison",flags).Invoke(client,new object[]{closingSnapshot});
        Check(comparison.run_id==closingSnapshot.run_id,"finished live snapshot retains uploaded-run overall comparison");
    }
    static async Task MaintenanceIdentityTests(string root)
    {
        string[] profiles={"pal-dos-v1","pal98-classic-v6-v1","geshi-easy-v1","dream22-puppet100-v1","dream222-normal-v1","dream222-hard-v1","dreamspace39x-hard-v1","dream211-v1","hunqian-branch-v1","hunqian167-easy-v1","hunqian167-hard-v1","mogai10-v1","dream211-pudu-v1","dream211-yueying-v1","tianqi20-v1","dream211-yueying-rat-v1","geshi-hard-v1","geshi-nightwolf-v1","geshi-fanmade-v1","geshi-fanmade-entertainment-v1"};
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var transport=new Transport {Features=new[]{CompetitionProtocol.MaintenanceFeature,CompetitionProtocol.MaintenanceLiveFeature,CompetitionProtocol.RestartTimeFeature}};
        var client=Client(root,"maintenance-identities",transport,new Auth()); await Until(()=>client.Enabled,"maintenance live identity enabled");
        CompetitionObservation sample=null;
        foreach(var profile in profiles) foreach(bool wuqiang in new[]{false,true}) {
            sample=Observe("content-identity",0);
            var rules=new Dictionary<string,string>{{"family",SdlpalBridge.ProfileFamily(profile)},{"profile",profile}};
            var resources=new[]{"DATA.MKF","M.MSG","SSS.MKF","WORD.DAT"};
            for(int i=0;i<resources.Length;i++)rules["resource."+resources[i]]=new string((char)('a'+i),64);
            rules["content"]=CompetitionProtocol.Hash(string.Join("\n",resources.Select(r=>r+"="+rules["resource."+r])));
            if(wuqiang)rules["wuqiang"]="1";
            sample.Gameplay=new GameplayIdentity {family=rules["family"],content_id=profile,content_sha256=rules["content"],rules_sha256=RankingConfiguration.Digest(rules),fade_ms=800,map_speed_ticks=0,walk_frame_ms=90,speed=0,battle_speed=0};
            sample.Ranking=new RankingConfiguration {covered=true,rules=rules,configuration_id=sample.Gameplay.rules_sha256}; sample.ReleaseRevision="r72";
            Check(sample.Ranking.Valid(sample.Gameplay),"valid live facts "+profile+" Wuqiang="+wuqiang);
            typeof(CompetitionClient).GetField("current",flags).SetValue(client,sample);
            typeof(CompetitionClient).GetField("activeToken",flags).SetValue(client,sample.Token);
            var snapshot=(CompetitionLiveObservation)typeof(CompetitionClient).GetMethod("CaptureLiveObservation",flags).Invoke(client,null);
            Check(snapshot.maintenance_ranking?.configuration_id==sample.Ranking.configuration_id && !ReferenceEquals(snapshot.maintenance_ranking.rules,rules),"live snapshot copies exact facts "+profile+" Wuqiang="+wuqiang);
        }
        // Exercise the actual outgoing request gate with a valid SDL observation.
        client.Publish(sample); client.PublishClock(sample.Token,1000,true,Stopwatch.GetTimestamp()); client.Retry();
        await Until(()=>transport.LastHasRanking,"supported server receives maintenance facts");
        transport.Features=new[]{CompetitionProtocol.RestartTimeFeature,"original-challenge-ranking.v1"};
        typeof(CompetitionClient).GetField("serverSupportsMaintenanceLive",flags).SetValue(client,false);
        typeof(CompetitionClient).GetField("serverSupportsOriginalChallenges",flags).SetValue(client,true);
        int before=transport.Updates; client.Retry();
        await Until(()=>transport.Updates>before,"old-server heartbeat sent");
        Check(!transport.LastHasRanking && transport.UnsupportedFields==0,"original-only capability cannot enable SDL maintenance facts");
        await client.CloseAsync();
    }
    static int Main(string[] args) {
        if (args.Length == 1 && args[0] == "--launch-test-child") { Console.ReadLine(); return 0; }
        try { Directory.CreateDirectory(args[0]); SdlCompatibilityTests(args[0]).GetAwaiter().GetResult(); NoReviewChallengeTests(args[0]).GetAwaiter().GetResult(); Run(args[0]).GetAwaiter().GetResult(); Console.WriteLine("PASS live total="+checks); return 0; }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
