using Pal98Timer;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

[assembly: AssemblyVersion("3.37.7.6")]
internal static partial class CompetitionBehavior
{
    static int count;
    static string root;
    [ThreadStatic] static bool insideObserveGame;
    static void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS " + name); count++; }
    static async Task Until(Func<bool> condition, string name, int ms = 7000)
    {
        var watch = Stopwatch.StartNew();
        bool ready;
        while (!(ready = condition()) && watch.ElapsedMilliseconds < ms) await Task.Delay(20);
        Check(ready, name);
    }
    static CompetitionObservation Observation(string token, int step, int fade = 1200, int speed = 10)
    {
        var game=new GameplayIdentity { rules_sha256=new string('a',64),content_id="fixture",content_sha256=new string('b',64),family="standard",fade_ms=fade,map_speed_ticks=speed };
        var facts=new System.Collections.Generic.Dictionary<string,string> { ["content"]=game.content_sha256,["family"]=game.family,["fade_ms"]=fade.ToString(),["map_speed_ticks"]=speed.ToString() };
        return new CompetitionObservation { Gameplay=game,Hardcore=new CompetitionHardcore(),Ranking=new RankingConfiguration { covered=true,rules=facts,configuration_id=RankingConfiguration.Digest(facts) },Token = token, Core = "PAL98DX9", Step = step, BeganHere = true, Finished = step == 2,
            TotalMilliseconds = 1100, DllHash = new string('1', 64), GameVersion = "1.6.8.12", FadeMilliseconds = fade, MapSpeedTicks = speed,
            ObservedAt = DateTimeOffset.UtcNow, ValidationError = "", Splits = new[] {
                new CompetitionSplit { checkpoint_id = "鬼将军", elapsed_ms = step > 0 ? (long?)500 : null, status = step > 0 ? "completed" : "in_progress" },
                new CompetitionSplit { checkpoint_id = "拜月", elapsed_ms = step == 2 ? (long?)1200 : null, status = step == 2 ? "completed" : "in_progress" } } };
    }
    static CompetitionStorage Store(string name) { return new CompetitionStorage(Path.Combine(root, name), () => "fixture-device-" + name + "-" + Guid.NewGuid().ToString("N")); }
    static CompetitionSettings Config() { return new CompetitionSettings { Enabled = true, Server = "https://fixture.invalid" }; }
    sealed class FakeAuth : ICompetitionAuth, ICompetitionBuildRegistration
    {
        internal bool Available = true;
        internal int Seals;
        internal int RegistrationReads;
        public CompetitionBuildRegistration Registration() {
            RegistrationReads++;
            return RegistrationFor(Identity());
        }
        public CompetitionAuthIdentity Identity() { return !Available ? null : new CompetitionAuthIdentity { protocol = CompetitionAuthProtocol.Name,
            key_id = new string('a', 32), timer_exe_sha256 = new string('b', 64), timer_version = "3.37.7.1", component_sha256 = new string('c', 64) }; }
        public string Seal(string origin, string eventId, string payload)
        {
            Seals++; if (!Available) return null;
            var run = CompetitionProtocol.Json().Deserialize<CompetitionRun>(payload);
            return CompetitionProtocol.Json().Serialize(new { protocol = CompetitionAuthProtocol.Name, kind = "run", key_id = Identity().key_id,
                timer_exe_sha256 = Identity().timer_exe_sha256, timer_version = run.timer_version, component_sha256 = Identity().component_sha256,
                server_origin = origin, scope = eventId, hwid = run.hwid, run_id = run.run_id,
                payload_base64 = CompetitionAuthProtocol.Encode(payload), signature_base64 = "unit-test-not-a-valid-cryptographic-signature" });
        }
        public string Prove(string sealedJson, string challenge) { return Available ? "{}" : null; }
    }
    sealed class Fake : ICompetitionTransport
    {
        internal int Active, MaxActive, Gets, Posts, Registers;
        internal bool HoldGet, BadJson; internal bool V2=true; internal bool Published=true;
        internal string[] Features = new[] { CompetitionProtocol.RestartTimeFeature, CompetitionProtocol.RunStatisticsFeature };
        internal Action BeforeChallenge;
        internal bool Approved = true, RejectChallenge;
        internal string DeniedBuild;
        internal int AuthChecks;
        internal bool SupportCandidates, HoldCandidate, BadCandidateReply, ReceiptApproved;
        internal int Candidates, CandidateStatus = 202;
        internal TaskCompletionSource<bool> CandidateGate;
        internal TaskCompletionSource<bool> GetGate;
        internal int UploadStatus = 201;
        internal string ExpectedRegistrationSecret;
        internal int RejectedRegistrations;
        internal CompetitionPlayer Player = new CompetitionPlayer { bound = true, id = "11111111-1111-4111-8111-111111111111", display_name = "联调玩家" };
        internal int RegisterStatus = 200;
        internal string RegistrationBody;
        internal TaskCompletionSource<bool> RegisterGate;
        internal readonly ConcurrentQueue<string> Payloads = new ConcurrentQueue<string>();
        internal readonly ConcurrentQueue<string> Urls = new ConcurrentQueue<string>();
        public async Task<CompetitionHttpResult> Send(string method, string url, string hwid, string secret, string body, int timeout, CancellationToken stop)
        {
            int active = Interlocked.Increment(ref Active); MaxActive = Math.Max(MaxActive, active);
            try
            {
                Urls.Enqueue(url);
                if (url.EndsWith("/devices")) {
                    var response = Response(null, null);
                    response.Status = RegisterStatus;
                    if (RegistrationBody != null) response.Body = RegistrationBody;
                    var registerGate = RegisterGate;
                    Registers++;
                    if (ExpectedRegistrationSecret != null && secret != ExpectedRegistrationSecret) {
                        RejectedRegistrations++; return new CompetitionHttpResult { Status = 401 };
                    }
                    if (registerGate != null) await registerGate.Task;
                    return response;
                }
                if (url.Contains("/auth/status?"))
                {
                    AuthChecks++; var authQuery = HttpUtility.ParseQueryString(new Uri(url).Query);
                    return new CompetitionHttpResult { Status = 200, Body = CompetitionProtocol.Json().Serialize(new { protocol = CompetitionAuthProtocol.Name,
                        scope = CompetitionProtocol.Scope, server_origin = new Uri(url).GetLeftPart(UriPartial.Authority), key_id = authQuery["key_id"],
                        timer_exe_sha256 = authQuery["timer_exe_sha256"], approved = Approved && authQuery["timer_exe_sha256"] != DeniedBuild,
                        candidate_registration_protocol = SupportCandidates ? CompetitionBuildRegistration.LegacyProtocol : null,
                        supported_candidate_protocols = SupportCandidates ? new[] { CompetitionBuildRegistration.LegacyProtocol, CompetitionBuildRegistration.Protocol } : null }) };
                }
                if (url.EndsWith("/auth/candidates")) {
                    Candidates++;
                    if (HoldCandidate) await CandidateGate.Task;
                    var release = CompetitionProtocol.Json().Deserialize<System.Collections.Generic.Dictionary<string, object>>(body);
                    Check((string)release["hwid"] == hwid, "candidate carries the authenticated local device");
                    return new CompetitionHttpResult { Status = CandidateStatus, RetryAfterSeconds = 600,
                        Body = CompetitionProtocol.Json().Serialize(new { protocol = CompetitionBuildRegistration.Protocol,
                            server_origin = new Uri(url).GetLeftPart(UriPartial.Authority), key_id = new string('a',32),
                            timer_exe_sha256 = new string(BadCandidateReply ? 'f' : 'b',64), status = ReceiptApproved ? "approved" : "pending" }) };
                }
                if (url.EndsWith("/auth/challenges")) { BeforeChallenge?.Invoke(); return new CompetitionHttpResult { Status = RejectChallenge ? 403 : 200,
                    Body = RejectChallenge ? "{\"code\":\"build_not_approved\"}" : "{}" }; }
                if (method == "POST")
                {
                    var envelope = CompetitionProtocol.Json().Deserialize<System.Collections.Generic.Dictionary<string, object>>(body);
                    var seal = CompetitionProtocol.Json().Deserialize<CompetitionAuthSeal>(CompetitionAuthProtocol.Decode((string)envelope["sealed_run"]));
                    body = CompetitionAuthProtocol.Decode(seal.payload_base64);
                    Posts++; Payloads.Enqueue(body);
                    if (UploadStatus != 201) return new CompetitionHttpResult { Status = UploadStatus, RetryAfterSeconds = UploadStatus == 429 ? 60 : 0 };
                    var run = CompetitionProtocol.Json().Deserialize<CompetitionRun>(body);
                    var reply = Envelope(); reply.configuration_id = run.ranking.configuration_id; reply.custom_competition_id=run.custom_competition_id; reply.route_sha256 = run.route_sha256;
                    reply.receipt = new CompetitionReceipt { run_id = run.run_id, phase = "warmup",daily_status="pending_publication",custom_status="not_requested",custom_reason="",received_at=DateTimeOffset.UtcNow.ToString("o") };
                    return new CompetitionHttpResult { Status = 201, Body = CompetitionProtocol.Json().Serialize(reply) };
                }
                Gets++;
                if (HoldGet) await Task.Delay(30000, stop);
                if (GetGate != null) await GetGate.Task;
                var query = HttpUtility.ParseQueryString(new Uri(url).Query);
                return BadJson ? new CompetitionHttpResult { Status = 200, Body = "bad json" } : Response(query["route_sha256"], query["checkpoint_id"], query["configuration_id"], query["elapsed_ms"], query["board"],query["custom_competition_id"]);
            }
            finally { Interlocked.Decrement(ref Active); }
        }
        CompetitionReply Envelope() { return new CompetitionReply { supported_features = Features, supported_run_protocols = V2 ? new[] { CompetitionProtocol.Online, CompetitionProtocol.OnlineV2 } : new[] { CompetitionProtocol.Online }, protocol = CompetitionProtocol.Online, scope=CompetitionProtocol.Scope,published=Published,title="测试日常榜", reference_only = true, includes_warmup = true, player = Player }; }
        CompetitionHttpResult Response(string route, string node, string configuration = null, string elapsed = null, string board = null, string custom = null)
        {
            var reply = Envelope(); reply.board = board; reply.configuration_id = configuration; reply.custom_competition_id=custom; reply.route_sha256 = route;
            if (node != null) reply.node = new CompetitionNode { checkpoint_id = node, elapsed_ms = long.Parse(elapsed),
                best_complete_line = new CompetitionComparison { rank = 2, comparison_players = 2 }, personal_checkpoint_best = new CompetitionComparison { rank = 3, comparison_players = 3 } };
            return new CompetitionHttpResult { Status = 200, Body = CompetitionProtocol.Json().Serialize(reply) };
        }
        public void Dispose() { }
    }
    static async Task CompatibilityCases()
    {
        var store = Store("restart-compatibility");
        var wire = new Fake { Features = null, UploadStatus = 500 };
        var auth = new FakeAuth(); bool selectedBeforeChallenge = false;
        wire.BeforeChallenge = () => selectedBeforeChallenge = store.LoadPending(Config()).Single().UploadFormat == CompetitionPending.Legacy;
        var client = new CompetitionClient(store, wire, auth); client.Configure(Config());
        await Until(() => wire.Registers > 0, "compatible upload server registered");
        client.Publish(Observation("compatible-score", 0));
        var finish = Observation("compatible-score", 2); finish.RestartMilliseconds = 5432; client.Publish(finish);
        CompetitionPending pending = null;
        await Until(() => wire.Posts == 1 && wire.Payloads.Count == 1 &&
            (pending = store.LoadPending(Config()).SingleOrDefault())?.Attempts == 1,
            "legacy server receives compatible sealed score and retry is persisted");
        Check(selectedBeforeChallenge && pending.UploadFormat == CompetitionPending.Legacy, "upload format persisted before requesting challenge");
        var sent = CompetitionProtocol.Json().Deserialize<System.Collections.Generic.Dictionary<string, object>>(wire.Payloads.Single());
        Check(!sent.ContainsKey("restart_ms") && pending.Run.restart_ms == 5432 && pending.Payload.Contains("\"restart_ms\":5432"),
            "fallback removes only wire field and retains original facts and seal");
        Check(pending.LegacyPayload == CompetitionProtocol.SerializeRun(pending.Run, false) && pending.LegacySealedRun != pending.SealedRun && auth.Seals == 2,
            "both formats are sealed only at original completion");
        string legacyBody = wire.Payloads.Single(); await client.CloseAsync();
        var diskStore = Store("compatibility-disk-failure");
        var diskPending = CompetitionProtocol.Json().Deserialize<CompetitionPending>(CompetitionProtocol.Json().Serialize(pending));
        diskPending.Path = null; diskPending.UploadFormat = CompetitionPending.Unselected; diskPending.NextAttemptUtc = DateTime.MinValue;
        diskStore.SavePending(diskPending);
        var diskWire = new Fake { Features = null }; var diskAuth = new FakeAuth();
        CompetitionClient diskClient;
        using (var lockedFile = new FileStream(diskPending.Path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            diskClient = new CompetitionClient(diskStore, diskWire, diskAuth); diskClient.Configure(Config());
            string log = Path.Combine(diskStore.Root, "network.log");
            await Until(() => File.Exists(log) && File.ReadAllText(log).Contains("background-retry"), "selection save failure exercised");
            Check(!diskWire.Urls.Any(u => u.EndsWith("/auth/challenges")) && diskWire.Posts == 0, "failed selection persistence cannot send a challenge or score");
            diskWire.Features = new[] { CompetitionProtocol.RestartTimeFeature }; diskClient.Retry();
            await Until(() => diskWire.Registers > 1, "capability can change while selection remains uncommitted");
        }
        await Until(() => diskWire.Posts == 1, "upload resumes after storage recovers");
        Check(diskWire.Payloads.Single() == pending.Payload && diskAuth.Seals == 0, "failed selection rolls back in memory and commits matching recovered format");
        await diskClient.CloseAsync();
        wire = new Fake(); auth = new FakeAuth(); client = new CompetitionClient(store, wire, auth); client.Configure(Config()); client.Retry();
        await Until(() => wire.Posts == 1, "restart and server upgrade retry compatible score");
        Check(wire.Payloads.Single() == legacyBody && auth.Seals == 0, "lost-response retry keeps exact selected seal after restart and upgrade");
        await client.CloseAsync();

        var approvalStore = Store("compatibility-before-approval");
        var approvalWire = new Fake { Features = null, Approved = false }; var approvalAuth = new FakeAuth();
        var approvalClient = new CompetitionClient(approvalStore, approvalWire, approvalAuth); approvalClient.Configure(Config());
        await Until(() => approvalWire.Registers > 0, "waiting approval fixture registered");
        approvalClient.Publish(Observation("before-approval",0));
        var waitingFinish = Observation("before-approval",2); waitingFinish.RestartMilliseconds = 1234; approvalClient.Publish(waitingFinish);
        CompetitionPending waitingRecord = null;
        await Until(() => (waitingRecord = approvalStore.LoadPending(Config()).SingleOrDefault()) != null, "unapproved record retained");
        Check(waitingRecord.UploadFormat == CompetitionPending.Unselected && approvalWire.Posts == 0,
            "unapproved run does not prematurely freeze compatibility format");
        approvalWire.Features = new[] { CompetitionProtocol.RestartTimeFeature }; approvalWire.Approved = true; approvalClient.Retry();
        await Until(() => approvalWire.Posts == 1, "approval after server upgrade uses full original");
        Check(approvalWire.Payloads.Single().Contains("\"restart_ms\":1234") && approvalAuth.Seals == 2,
            "server upgrade before first request preserves restart evidence without resealing");
        await approvalClient.CloseAsync();

        // Historical full signatures have no prepared variant and may already
        // have reached a server even with Attempts == 0. Never alter them.
        store = Store("historical-restart"); pending.UploadFormat = null;
        pending.LegacyPayload = pending.LegacySealedRun = null; pending.Attempts = 0; pending.NextAttemptUtc = DateTime.MinValue;
        pending.Path = null; store.SavePending(pending);
        wire = new Fake { Features = null }; auth = new FakeAuth(); client = new CompetitionClient(store, wire, auth); client.Configure(Config());
        await Until(() => store.LoadPending(Config()).Any(p => p.LastStatus?.Contains("等待服务器升级") == true), "historical full seal waits for extension support");
        Check(wire.Posts == 0 && auth.Seals == 0, "history cannot be stripped or resealed even before first counted attempt");
        wire.Features = new[] { CompetitionProtocol.RestartTimeFeature }; client.Retry();
        await Until(() => wire.Posts == 1, "historical original released by compatible server upgrade");
        Check(wire.Payloads.Single() == pending.Payload && auth.Seals == 0, "historical original bytes remain exact"); await client.CloseAsync();

        // Legacy records that never had the optional field remain uploadable.
        store = Store("historical-no-restart"); pending.Run.restart_ms = null;
        pending.Payload = CompetitionProtocol.SerializeRun(pending.Run, false);
        pending.SealedRun = CompetitionAuthProtocol.Encode(new FakeAuth().Seal(pending.Settings.Server, CompetitionProtocol.Scope, pending.Payload));
        pending.Path = null; pending.NextAttemptUtc = DateTime.MinValue; store.SavePending(pending);
        wire = new Fake { Features = null }; auth = new FakeAuth(); client = new CompetitionClient(store, wire, auth); client.Configure(Config());
        await Until(() => wire.Posts == 1, "old pending without extension uploads to old server");
        Check(wire.Payloads.Single() == pending.Payload && auth.Seals == 0, "old pending is sent without retrospective signing"); await client.CloseAsync();

        store = Store("compatible-large-record"); wire = new Fake { Approved = false };
        client = new CompetitionClient(store, wire, new FakeAuth()); client.Configure(Config());
        await Until(() => wire.Registers > 0, "large record fixture registered");
        var start = Observation("large", 0); finish = Observation("large", 200); finish.Finished = true; finish.RestartMilliseconds = 0;
        start.Splits = Enumerable.Range(0, 200).Select(i => new CompetitionSplit { checkpoint_id = new string('测',60) + i, status = "in_progress" }).ToArray();
        finish.Splits = start.Splits.Select((s,i) => new CompetitionSplit { checkpoint_id = s.checkpoint_id, status = "completed", elapsed_ms = (i+1)*25 }).ToArray();
        finish.TotalMilliseconds = 5000; client.Publish(start); client.Publish(finish);
        await Until(() => Directory.Exists(Path.Combine(store.Root,"outbox")) && Directory.GetFiles(Path.Combine(store.Root,"outbox"),"*.json",SearchOption.AllDirectories).Length == 1,
            "near-capacity dual seal written");
        await client.CloseAsync();
        var largePath = Directory.GetFiles(Path.Combine(store.Root,"outbox"),"*.json",SearchOption.AllDirectories).Single();
        var large = store.LoadPending(Config()).Single();
        Check(new FileInfo(largePath).Length > 262144 && !large.LocalRejected && large.Run.restart_ms == 0 && large.LegacySealedRun != null,
            "valid dual seal larger than old queue limit reloads intact");
        large.LegacyPayload = large.LegacyPayload.Replace("\"total_ms\":5000", "\"total_ms\":4999"); store.SavePending(large);
        Check(!store.LoadPending(Config()).Any(), "altered legacy facts fail closed on reload");
    }

    static async Task ClientCases()
    {
        var store = Store("three"); var fake = new Fake(); var client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "registered asynchronously");
        foreach (var tuple in new[] { new[] { 1200, 10 }, new[] { 800, 10 }, new[] { 800, 9 }, new[] { 1200, 9 } })
        {
            var token = Guid.NewGuid().ToString();
            client.Invalidate(token);
            client.Publish(Observation(token, 0, tuple[0], tuple[1]));
            await Task.Delay(350);
            client.Publish(Observation(token, 1, tuple[0], tuple[1]));
            await Until(() => client.View.Reply != null && client.View.Reply.node != null && client.View.Reply.configuration_id == Observation(token,1,tuple[0],tuple[1]).Ranking.configuration_id, "node track " + tuple[0] + "/" + tuple[1]);
            Check(client.View.Reply.node.best_complete_line.rank == 2 && client.View.Reply.node.personal_checkpoint_best.rank == 3, "both rankings displayed");
            int posts = fake.Posts; var completed = Observation(token, 2, tuple[0], tuple[1]); completed.RestartMilliseconds = 321; client.Publish(completed);
            await Until(() => fake.Posts > posts && Directory.Exists(Path.Combine(store.Root, "receipts")) && Directory.GetFiles(Path.Combine(store.Root, "receipts"), "*.json", SearchOption.AllDirectories).Length > posts, "completion receipt persisted");
            var repeated = Observation(token, 2, tuple[0], tuple[1]); repeated.RestartMilliseconds = 999; client.Publish(repeated); await Task.Delay(350);
            Check(fake.Posts == posts + 1, "repeated completion not duplicated");
        }
        var uploads = fake.Payloads.Select(s => CompetitionProtocol.Json().Deserialize<CompetitionRun>(s)).ToArray();
        Check(uploads.All(u=>u.protocol==CompetitionProtocol.OnlineV2 && u.track_id==null) && uploads.Select(u=>u.ranking.configuration_id).Distinct().Count()==4, "four daily configurations do not use event tracks");
        Check(uploads.All(u => u.total_ms == 1100 && u.splits.Last().elapsed_ms == 1200), "main and final split preserved independently");
        Check(uploads.All(u => u.restart_ms == 321), "completion freezes restart separately from main and repeated observations");
        var restartRun = uploads[0];
        foreach (long? value in new long?[] { null, 0, 321, CompetitionProtocol.MaxMilliseconds }) {
            restartRun.restart_ms = value;
            Check(CompetitionProtocol.Validate(restartRun) == "", "nullable bounded restart accepted: " + value);
        }
        foreach (long value in new long[] { -1, CompetitionProtocol.MaxMilliseconds + 1 }) {
            restartRun.restart_ms = value;
            Check(CompetitionProtocol.Validate(restartRun) != "", "invalid restart rejected: " + value);
        }
        restartRun.restart_ms = null;
        var legacyFields = CompetitionProtocol.Json().Deserialize<System.Collections.Generic.Dictionary<string, object>>(CompetitionProtocol.SerializeRun(restartRun));
        legacyFields.Remove("restart_ms");
        string legacyPayload = CompetitionProtocol.Json().Serialize(legacyFields);
        var legacyStore = Store("old-restart-outbox");
        legacyStore.SavePending(new CompetitionPending { Run = restartRun, Payload = legacyPayload, Settings = Config(), SealAttempted = true });
        var legacyPending = legacyStore.LoadPending(Config()).Single();
        Check(legacyPending.Run.restart_ms == null && legacyPending.Payload == legacyPayload,
            "pre-field outbox remains unknown and retains original payload bytes");
        Check(fake.MaxActive == 1, "one network request at a time");
        await client.CloseAsync();

        store = Store("offline"); fake = new Fake { UploadStatus = 503 }; client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "offline registration fixture ready");
        client.Publish(Observation("offline", 0)); await Task.Delay(350); var offlineFinish = Observation("offline", 2); offlineFinish.RestartMilliseconds = 1250; client.Publish(offlineFinish);
        await Until(() => store.LoadPending(Config()).Any(p => p.Attempts == 1), "503 persists outbox before retry");
        var saved = store.LoadPending(Config()).Single(); string original = saved.Payload;
        Check(saved.Run.restart_ms == 1250 && CompetitionProtocol.Json().Deserialize<CompetitionRun>(saved.Payload).restart_ms == 1250,
            "restart survives sealed offline queue independently of total");
        Check(saved.NextAttemptUtc > DateTime.UtcNow && !saved.Rejected, "503 exponential backoff scheduled");
        Check(File.Exists(Path.Combine(store.Root, "network.log")) && !client.View.Stale && !client.View.Status.Contains("503") && !client.View.Status.Contains("重试"), "network failure logged without visible retry hint");
        await client.CloseAsync();
        fake = new Fake(); client = new CompetitionClient(store, fake, new FakeAuth()); client.Retry();
        await Until(() => fake.Posts == 1, "restart retries persisted result");
        Check(fake.Payloads.Single() == original, "retry payload and run id immutable"); await client.CloseAsync();

        store = Store("reject"); fake = new Fake { UploadStatus = 409 }; client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "409 fixture ready"); client.Publish(Observation("reject", 0)); await Task.Delay(350); client.Publish(Observation("reject", 2));
        await Until(() => store.LoadPending(Config()).Any(p => p.Rejected), "409 stops automatic retries");
        await Task.Delay(600); Check(fake.Posts == 1, "no loop on permanent conflict"); await client.CloseAsync();

        store = Store("cancel"); fake = new Fake(); client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "cancel fixture ready");
        client.Publish(Observation("old", 0)); await Task.Delay(350); fake.HoldGet = true; int gets = fake.Gets;
        client.Publish(Observation("old", 1)); await Until(() => fake.Gets > gets, "slow query in flight");
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 10000; i++) client.Publish(Observation("old", 1));
        watch.Stop(); Check(watch.ElapsedMilliseconds < 500, "10000 snapshots do not wait on slow HTTP: " + watch.ElapsedMilliseconds + " ms");
        client.Publish(Observation("old", 2));
        client.Invalidate("new");
        Check(client.View.Reply == null, "reset immediately clears old ranking");
        watch.Restart(); await client.CloseAsync();
        Check(watch.ElapsedMilliseconds < 1500, "close cancels HTTP without its timeout");
        Check(store.LoadPending(Config()).Count() == 1, "close drains completed result to disk");

        store = Store("midrun"); fake = new Fake(); client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "midrun fixture ready");
        var middle = Observation("middle", 1); middle.BeganHere = false; client.Publish(middle); await Task.Delay(350);
        var end = Observation("middle", 2); end.BeganHere = false; client.Publish(end);
        await Until(() => fake.Posts == 1, "midrun completion is uploaded for server review");
        var late = CompetitionProtocol.Json().Deserialize<CompetitionRun>(fake.Payloads.Single());
        Check(!late.observations.began_here && late.observations.issues.Contains("start-evidence-missing"), "late start is explicit, not silently certified");
        client.Retry(); await Task.Delay(350); Check(fake.Posts == 1, "retry does not duplicate accepted review record"); await client.CloseAsync();

        store = Store("lateidentity"); fake = new Fake(); client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "late identity fixture ready"); client.Publish(Observation("lateidentity", 0));
        var missing = Observation("lateidentity", 2); missing.DllHash = ""; missing.GameVersion = ""; client.Publish(missing);
        await Until(() => fake.Posts == 1, "unknown DLL identity uploaded as unknown for review");
        string waitingPayload = fake.Payloads.Single();
        var unknown = CompetitionProtocol.Json().Deserialize<CompetitionRun>(waitingPayload);
        Check(unknown.pal_dll_sha256 == null && unknown.game_version == null, "unknown identity never fabricated");
        client.Publish(Observation("lateidentity", 2)); await Task.Delay(550);
        Check(fake.Posts == 1 && fake.Payloads.Single() == waitingPayload, "late facts never rewrite original signed completion"); await client.CloseAsync();

        store = Store("stale"); fake = new Fake(); client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "stale fixture ready"); client.Publish(Observation("before", 0)); await Task.Delay(350);
        fake.GetGate = new TaskCompletionSource<bool>(); gets = fake.Gets;
        client.Publish(Observation("before", 1));
        Check(client.View.Reply == null || client.View.Reply.node == null, "new checkpoint rank starts unknown until its own response");
        await Until(() => fake.Gets > gets, "old response held");
        client.Invalidate("after"); client.Publish(Observation("before", 2)); fake.GetGate.SetResult(true); await Task.Delay(550);
        Check(client.View.Reply == null && fake.Posts == 0, "reset rejects stale reply and late old completion"); await client.CloseAsync();

        store = Store("destination"); fake = new Fake { UploadStatus = 503 }; client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "destination fixture ready"); client.Publish(Observation("bound", 0)); await Task.Delay(350);
        fake.GetGate = new TaskCompletionSource<bool>(); gets = fake.Gets; client.Publish(Observation("bound", 1));
        await Until(() => fake.Gets > gets, "destination query held"); client.Publish(Observation("bound", 2));
        var other = Config(); other.Server = "https://second.invalid"; client.Configure(other); fake.GetGate.SetResult(true);
        await Until(() => fake.Registers > 1 && client.Settings.Server == other.Server, "destination change applied asynchronously");
        Check(store.LoadPending(Config()).Single().Settings.Server == Config().Server && !store.LoadPending(other).Any(), "queued completion retains original destination");
        Check(!fake.Urls.Any(u => u.StartsWith(Config().Server) && u.Contains("/runs")), "old endpoint result not posted under new credentials");
        await client.CloseAsync();

        store = Store("diskfailure"); fake = new Fake { UploadStatus = 429 }; client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "disk fixture ready"); client.Publish(Observation("disk", 0));
        string blocker = Path.Combine(store.Root, "outbox"); File.WriteAllText(blocker, "fixture path blocker");
        client.Publish(Observation("disk", 2)); await Task.Delay(550);
        Check(!await client.CloseAsync(), "disk failure refuses silent loss at close");
        File.Delete(blocker); Check(await client.CloseAsync(), "close retry drains completion after directory repair");
        Check(store.LoadPending(Config()).Count() == 1, "disk repair preserves completion");

        store = Store("ratelimit"); fake = new Fake { UploadStatus = 429 }; client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "429 fixture ready"); client.Publish(Observation("limit", 0)); client.Publish(Observation("limit", 2));
        await Until(() => store.LoadPending(Config()).Any(p => p.Attempts == 1), "429 saved for retry");
        Check(store.LoadPending(Config()).Single().NextAttemptUtc > DateTime.UtcNow.AddSeconds(50), "honor server Retry-After"); await client.CloseAsync();

        store = Store("badresponse"); fake = new Fake(); client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Registers > 0, "bad response fixture ready"); client.Publish(Observation("json", 0)); await Task.Delay(350);
        client.Publish(Observation("json", 1)); await Until(() => client.View.Reply != null && client.View.Reply.node != null, "valid ranking before bad response");
        var previous = client.View.Reply; string visible = client.View.Status; fake.BadJson = true;
        client.Publish(Observation("json", 1)); await Until(() => File.Exists(Path.Combine(store.Root, "network.log")), "invalid response recorded locally");
        Check(ReferenceEquals(previous, client.View.Reply) && client.View.Status == visible && !client.View.Stale, "bad response preserves display without any failure cue");
        string log = File.ReadAllText(Path.Combine(store.Root, "network.log"));
        Check(!log.Contains(store.Credential(Config().Server).Secret) && !log.Contains("fixture-device") && !log.Contains("https://"), "network log excludes credentials HWID and endpoint"); await client.CloseAsync();
    }

    static CompetitionObservation AutoObservation(string token, int step, bool hardcore = false) {
        var value=Observation(token,step); value.Core="PAL98DX9_AUTO";
        value.Gameplay=new GameplayIdentity { rules_sha256=new string('a',64),content_id="wuqiang-fixture",content_sha256=new string('b',64),family="standard",fade_ms=1200,map_speed_ticks=10 };
        value.Hardcore=new CompetitionHardcore {requested=hardcore,run_verified=hardcore,rules_version=hardcore?4:0,evidence_status=hardcore?"runtime_observed":"ordinary"};
        value.TimelineId=TimelineIdentity.Create(value.Gameplay.rules_sha256,CompetitionProtocol.RouteHash(value.Splits.Select(p=>p.checkpoint_id)),hardcore);
        return value;
    }
    static CompetitionObservation SdlpalObservation(string token, int step)
    {
        var value=Observation(token,step,800,0);value.Core="SDLPAL_GESHI_EASY";value.GameVersion="1.0.0.0";
        value.Gameplay.family="sdlpal-geshi-easy";value.Gameplay.content_id="geshi-easy-v1";value.Gameplay.walk_frame_ms=90;
        var facts=value.Ranking.rules;facts["family"]=value.Gameplay.family;facts["walk_frame_ms"]="90";
        facts["engine_sha256"]=value.DllHash;facts["route_rules_sha256"]=new string('e',64);
        facts["engine_build"]="offline-test";facts["profile"]=value.Gameplay.content_id;facts["speed"]="0";facts["battle_speed"]="0";
        var resources=new[]{"DATA.MKF","M.MSG","SSS.MKF","WORD.DAT"};
        foreach(string resource in resources)facts["resource."+resource]=new string('b',64);
        facts["content"]=CompetitionProtocol.Hash(string.Join("\n",resources.Select(resource=>resource+"="+facts["resource."+resource])));
        value.Gameplay.content_sha256=facts["content"];
        value.Ranking.configuration_id=RankingConfiguration.Digest(facts);value.Gameplay.rules_sha256=value.Ranking.configuration_id;
        value.Splits[0].checkpoint_id="geshi-eight-headed-serpent";value.Splits[1].checkpoint_id="geshi-ending";
        value.TimelineId=TimelineIdentity.Create(value.Gameplay.rules_sha256,CompetitionProtocol.RouteHash(value.Splits.Select(p=>p.checkpoint_id)),false);
        return value;
    }
    static async Task SdlpalCases()
    {
        var value=SdlpalObservation("sdlpal",0);
        Check(value.Gameplay.Valid&&value.Ranking.Valid(value.Gameplay),"SDLPAL family has independent walk milliseconds identity");
        value.Gameplay.walk_frame_ms=null;Check(!value.Gameplay.Valid,"SDLPAL missing walk interval rejected");
        value.Gameplay.walk_frame_ms=90;value.Gameplay.fade_ms=0;Check(!value.Gameplay.Valid,"SDLPAL unimplemented fade mode rejected");
        value.Gameplay.fade_ms=800;value.Gameplay.map_speed_ticks=9;Check(!value.Gameplay.Valid,"SDLPAL cannot borrow PALDLL tick class");
        var legacy=Observation("legacy",0);Check(legacy.Gameplay.Valid&&legacy.Ranking.Valid(legacy.Gameplay),"PAL98 identity validation unchanged");
        var store=Store("sdlpal-online");var wire=new Fake{Approved=false};var auth=new FakeAuth();var client=new CompetitionClient(store,wire,auth);
        client.Configure(Config());await Until(()=>wire.Registers>0,"SDLPAL online session registered through existing client");
        client.Publish(SdlpalObservation("sdlpal",0));client.Publish(SdlpalObservation("sdlpal",1));
        await Until(()=>wire.Urls.Any(u=>u.Contains("/standings?configuration_id="+SdlpalObservation("sdlpal",1).Ranking.configuration_id)),"SDLPAL standings query uses dedicated configuration ID");
        client.Publish(SdlpalObservation("sdlpal",2));await Until(()=>store.LoadPending(Config()).Any(),"SDLPAL finish persists signed pending run");
        Check(wire.Posts==0,"unapproved SDL build cannot upload a score");
        wire.Approved=true;client.Retry();await Until(()=>wire.Posts==1,"approved SDL run uses normal challenge and upload flow");
        var run=CompetitionProtocol.Json().Deserialize<CompetitionRun>(wire.Payloads.Single());
        Check(run.protocol==CompetitionProtocol.OnlineV2&&run.gameplay.family=="sdlpal-geshi-easy"&&run.gameplay.walk_frame_ms==90&&run.gameplay.map_speed_ticks==0,
            "uploaded SDL payload retains actual milliseconds and independent family");
        Check(run.ranking.rules["engine_sha256"]==run.pal_dll_sha256&&run.ranking.configuration_id==SdlpalObservation("sdlpal",2).Ranking.configuration_id,
            "engine digest and ranking rule digest survive seal and upload");
        Check(CompetitionProtocol.Validate(run)=="","SDL v2 record passes producer format validation");
        var assisted=SdlpalObservation("sdlpal-assisted",0);assisted.BeganHere=false;
        assisted.LiveTimingValid=true;assisted.ValidationError="游戏已读档或重启";
        client.Invalidate(assisted.Token);client.Publish(assisted);
        var finished=SdlpalObservation(assisted.Token,2);finished.BeganHere=false;
        finished.LiveTimingValid=true;finished.ValidationError=assisted.ValidationError;client.Publish(finished);
        await Until(()=>wire.Posts==2,"SDL assisted run with valid live timing still uploads for server review");
        var review=CompetitionProtocol.Json().Deserialize<CompetitionRun>(wire.Payloads.Last());
        Check(!review.observations.began_here&&review.observations.issues.Contains("start-evidence-missing")&&
            review.observations.issues.Contains("timing-validation: "+assisted.ValidationError),
            "SDL live validity cannot erase start evidence or score-review issues from the sealed result");
        await client.CloseAsync();
    }
    static async Task GameplayCases() {
        var store=Store("v2");var fake=new Fake{V2=true};var auth=new FakeAuth();var client=new CompetitionClient(store,fake,auth);client.Configure(Config());
        await Until(()=>fake.Registers>0,"v2 server capability registered");
        var before=Observation("v2",-1);before.Core="PAL98DX9_AUTO";client.Publish(before);
        client.Publish(AutoObservation("v2",0,true));client.Publish(AutoObservation("v2",1,true));
        await Until(()=>client.View.Reply?.node!=null,"automatic node uses ordinary reference by default");
        var style=Config();style.ReferenceBoard="hardcore";client.Configure(style);
        await Until(()=>client.Settings.ReferenceBoard=="hardcore","hardcore reference selected without switching gameplay");
        await Until(()=>client.View.Reply?.board=="hardcore"&&client.View.Reply.node!=null,"hardcore response bound to selected board");
        client.Publish(AutoObservation("v2",2,true));await Until(()=>fake.Posts==1,"v2 completion uploaded without pre-start identity race");
        var run=CompetitionProtocol.Json().Deserialize<CompetitionRun>(fake.Payloads.Single());
        Check(run.protocol==CompetitionProtocol.OnlineV2&&run.hardcore.run_verified&&run.hardcore.rules_version==4,"v2 signed body carries continuous hardcore evidence");
        Check(run.timeline_id==AutoObservation("v2",2,true).TimelineId&&CompetitionProtocol.Validate(run)=="","v2 identity formula matches signed route");
        run.hardcore.requested=false;Check(CompetitionProtocol.Validate(run)=="","hardcore eligibility is server-side while changed body still needs a new valid seal");
        await client.CloseAsync();

        store=Store("legacy-token");fake=new Fake{V2=true};client=new CompetitionClient(store,fake,new FakeAuth());client.Configure(Config());
        await Until(()=>fake.Registers>0,"legacy speed core ready");
        var legacyStart=AutoObservation("legacy-token",0);legacyStart.TimelineId=legacyStart.Gameplay.rules_sha256+"|False";
        var legacyFinish=AutoObservation("legacy-token",2);legacyFinish.TimelineId=legacyStart.TimelineId;
        client.Publish(legacyStart);client.Publish(legacyFinish);
        await Until(()=>fake.Posts==1,"legacy speed core uses background timeline derivation");
        var legacyRun=CompetitionProtocol.Json().Deserialize<CompetitionRun>(fake.Payloads.Single());
        Check(legacyRun.timeline_id==AutoObservation("legacy-token",2).TimelineId && !legacyRun.observations.issues.Any(),"legacy internal change token never becomes a missing timeline");
        await client.CloseAsync();

        store=Store("transient-rule-change");fake=new Fake{V2=true};client=new CompetitionClient(store,fake,new FakeAuth());client.Configure(Config());
        await Until(()=>fake.Registers>0,"transient change fixture ready");
        client.Publish(AutoObservation("transient",0));
        var transient=AutoObservation("transient",1);transient.FadeMilliseconds=800;transient.TimelineId=new string('b',64);client.Publish(transient);
        client.Publish(AutoObservation("transient",2));
        await Until(()=>fake.Posts==1,"rules restored before finish still upload for review");
        var transientRun=CompetitionProtocol.Json().Deserialize<CompetitionRun>(fake.Payloads.Single());
        Check(transientRun.observations.issues.Contains("rules-changed") && transientRun.observations.issues.Contains("speed-changed"),"intermediate changes remain latched after settings return");
        await client.CloseAsync();

        store=Store("old-v2-server");fake=new Fake{V2=false};auth=new FakeAuth();client=new CompetitionClient(store,fake,auth);client.Configure(Config());
        await Until(()=>fake.Registers>0,"old server registered");client.Publish(AutoObservation("old",0));client.Publish(AutoObservation("old",2));
        await Until(()=>store.LoadPending(Config()).Any(p=>!string.IsNullOrEmpty(p.SealedRun)),"v2 run sealed locally even on old server");
        string original=store.LoadPending(Config()).Single().Payload;await Task.Delay(550);
        Check(fake.Posts==0&&auth.Seals==2,"Online.v1 server never receives a downgraded v2 run");
        fake.V2=true;client.Retry();await Until(()=>fake.Posts==1,"v2 server upgrade releases original signed bytes");
        Check(fake.Payloads.Single()==original&&auth.Seals==2,"pending v2 is not resealed after server upgrade");await client.CloseAsync();

        store=Store("v2-rule-change");fake=new Fake{V2=true};client=new CompetitionClient(store,fake,new FakeAuth());client.Configure(Config());
        await Until(()=>fake.Registers>0,"rule change fixture ready");client.Publish(AutoObservation("rules",0));
        var changed=AutoObservation("rules",2,true);client.Publish(changed);
        await Until(()=>fake.Posts==1,"changed identity is uploaded for review");
        var changedRun=CompetitionProtocol.Json().Deserialize<CompetitionRun>(fake.Payloads.Single());
        Check(changedRun.observations.issues.Contains("rules-changed") && !changedRun.observations.initial_hardcore.requested && changedRun.hardcore.requested,
            "mid-run mode change retains initial and final evidence for the server");await client.CloseAsync();

        store=Store("board-stale");fake=new Fake{V2=true};client=new CompetitionClient(store,fake,new FakeAuth());client.Configure(Config());
        await Until(()=>fake.Registers>0,"board fixture ready");client.Publish(AutoObservation("board",0));await Task.Delay(350);
        fake.GetGate=new TaskCompletionSource<bool>();int gets=fake.Gets;client.Publish(AutoObservation("board",1));
        await Until(()=>fake.Gets>gets,"overall reply held while changing board");style=Config();style.ReferenceBoard="hardcore";client.Configure(style);
        fake.GetGate.SetResult(true);await Until(()=>client.Settings.ReferenceBoard=="hardcore"&&client.View.Reply?.board=="hardcore","old overall reply cannot replace hardcore view");
        client.Invalidate("next");Check(client.View.Reply==null,"reset clears previous board rank to unknown");await client.CloseAsync();
    }

    static async Task MaintenanceCases()
    {
        foreach(string profile in new[]{"geshi-easy-v1","dream222-normal-v1","dream222-hard-v1","dreamspace39x-hard-v1"}) {
            string family=SdlpalBridge.ProfileFamily(profile);
            Func<int,CompetitionObservation> observe=step=>{
                var value=SdlpalObservation(profile,step);value.ReleaseRevision="r53";
                value.Gameplay.family=family;value.Gameplay.content_id=profile;
                value.Ranking.rules["family"]=family;value.Ranking.rules["profile"]=profile;
                value.Ranking.configuration_id=RankingConfiguration.Digest(value.Ranking.rules);value.Gameplay.rules_sha256=value.Ranking.configuration_id;
                value.TimelineId=TimelineIdentity.Create(value.Gameplay.rules_sha256,CompetitionProtocol.RouteHash(value.Splits.Select(s=>s.checkpoint_id)),false);return value;
            };
            var wire=new Fake{Features=new[]{CompetitionProtocol.RestartTimeFeature,CompetitionProtocol.MaintenanceFeature}};
            var auth=new FakeAuth();var store=Store("maintenance-"+profile);var client=new CompetitionClient(store,wire,auth);client.Configure(Config());
            await Until(()=>wire.Registers>0,"maintenance fixture registration "+profile);
            client.Publish(observe(0));client.Publish(observe(2));await Until(()=>wire.Posts==1,"maintenance signed final uploads "+profile);
            var run=CompetitionProtocol.Json().Deserialize<CompetitionRun>(wire.Payloads.Single());
            Check(run.release_revision=="r53"&&run.gameplay.walk_frame_ms==90&&run.observations.initial_gameplay.walk_frame_ms==90,"sealed initial/final walk and revision retained "+profile);
            Check(CompetitionProtocol.Validate(run)==""&&run.ranking.Valid(run.gameplay),"four-profile score contract remains valid "+profile);
            string ranking=run.ranking.configuration_id;run.release_revision="r54";
            Check(CompetitionProtocol.Validate(run)==""&&run.ranking.configuration_id==ranking,"maintenance r does not split ranking "+profile);
            var legacy=CompetitionProtocol.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>(CompetitionProtocol.SerializeRun(run,false));
            Check(!legacy.ContainsKey("release_revision")&&!legacy.ContainsKey("restart_ms"),"presealed legacy form omits additive metadata "+profile);
            foreach(string invalid in new[]{"r0","r1234567","r53\n","<r53>"}) {run.release_revision=invalid;Check(CompetitionProtocol.Validate(run)!="","invalid release metadata rejected "+invalid);}
            await client.CloseAsync();
        }
    }
    static void ModelCases()
    {
        var vectorPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ranking-configuration-vectors.json");
        var vectors=CompetitionProtocol.Json().Deserialize<RankingConfiguration[]>(File.ReadAllText(vectorPath));
        foreach(var vector in vectors) Check(RankingConfiguration.Digest(vector.rules)==vector.configuration_id,"shared ranking canonical vector");
        Check(CompetitionProtocol.RouteHash(new[] { "鬼将军", "拜月" }) == "fe3a4dc38528a7d49eafcd6e8b75e79f6946d45b28b3b09012a3ae6e8a41dc92", "Python/C# route digest exact UTF8 LF");
        Check(CompetitionProtocol.CheckpointId("鬼将军") == "鬼将军" && CompetitionProtocol.CheckpointId("a b").StartsWith("id-sha256-"), "stable names and explicit whitespace mapping");
        Check(new CompetitionSettings { Server = "http://example.com" }.Validate().Length > 0, "reject insecure remote endpoint");
        Check(new CompetitionSettings { Server = "http://127.0.0.1:8776" }.Validate().Length == 0, "allow loopback test endpoint");
        Check(new CompetitionSettings { Server = "https://user:pw@example.com" }.Validate().Length > 0, "reject credentials in URL");
        string retired=Path.Combine(root,"retired-lock-game");
        Directory.CreateDirectory(Path.Combine(retired,"palmod","TournamentLock","v1"));
        File.WriteAllText(Path.Combine(retired,"palmod","TournamentLock","v1","manifest.json"),"invalid retired lock");
        File.WriteAllText(Path.Combine(retired,"palmod","common-tools.v1.json"),"{\"schema\":\"PAL98.ToolLaunchSettings.v1\",\"competition_upload\":{\"schema\":\"PAL98.TimerOnlineSettings.v1\",\"xiaorou\":{\"enabled\":true,\"server\":\"https://fixture.invalid\"}}}");
        Check(CompetitionGameSettings.LoadDirectory(retired).Enabled,"retired invalid lock cannot disable live server settings");
        Check(CompetitionProtocol.TrackFor(1200, 9) == null, "unsupported fourth mode not mixed into three tracks");
        Check(CompetitionGameSettings.Parse("{\"schema\":\"PAL98.ToolLaunchSettings.v1\",\"competition_upload\":{\"schema\":\"PAL98.TimerOnlineSettings.v1\",\"xiaorou\":{\"enabled\":true,\"server\":\"https://fixture.invalid\",\"use_custom_competition\":true,\"custom_competition_id\":\"cup\"}}}").CustomCompetitionId==null,"unlocked custom id cannot confer competition membership");
        var store = Store("identity"); var credential = store.Credential(Config().Server);
        Check(credential.Hwid == store.Credential(Config().Server).Hwid && credential.Secret == store.Credential(Config().Server).Secret, "device identity persists across directory versions");
        Check(!File.ReadAllText(Directory.GetFiles(store.Root, "*.device").Single()).Contains(credential.Secret), "credential encrypted with DPAPI");
    }
    static async Task ActivationCases()
    {
        var store = Store("approval"); var fake = new Fake { Approved = false }; var auth = new FakeAuth();
        var client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => client.ActivationText == "未激活，仅本地保存", "unapproved build has independent settings-only activation");
        client.Publish(Observation("approval", 0)); client.Publish(Observation("approval", 1));
        await Until(() => client.View.Reply != null && client.View.Reply.node != null, "unapproved build can compare nodes");
        client.Publish(Observation("approval", 2));
        await Until(() => store.LoadPending(Config()).Any(p => !string.IsNullOrEmpty(p.SealedRun)), "unapproved result sealed and saved locally");
        string originalSeal = store.LoadPending(Config()).Single().SealedRun;
        await Task.Delay(800); Check(fake.Posts == 0 && fake.AuthChecks == 1 && auth.Seals == 2, "unapproved build neither posts nor busy-polls nor reseals");
        Check(!client.View.Status.Contains("激活"), "activation state never enters rank view status");
        fake.Approved = true; client.Retry();
        await Until(() => fake.Posts == 1, "approval releases original sealed result");
        Check(client.ActivationText == "联机上传：已激活" && auth.Seals == 2, "approval does not re-sign past data"); await client.CloseAsync();

        store = Store("mixed-producers"); fake = new Fake { Approved = false }; auth = new FakeAuth();
        client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => fake.Registers > 0, "mixed producer fixture ready");
        client.Publish(Observation("older", 0)); client.Publish(Observation("older", 2));
        await Until(() => store.LoadPending(Config()).Any(p => !string.IsNullOrEmpty(p.SealedRun)), "older producer record saved");
        await client.CloseAsync();
        var older = store.LoadPending(Config()).Single();
        var oldSeal = CompetitionProtocol.Json().Deserialize<System.Collections.Generic.Dictionary<string, object>>(CompetitionAuthProtocol.Decode(older.SealedRun));
        oldSeal["timer_exe_sha256"] = new string('d', 64);
        older.SealedRun = CompetitionAuthProtocol.Encode(CompetitionProtocol.Json().Serialize(oldSeal));
        older.NextAttemptUtc = DateTime.MinValue; store.SavePending(older);
        fake = new Fake { DeniedBuild = new string('d', 64) }; auth = new FakeAuth(); client = new CompetitionClient(store, fake, auth);
        await Until(() => store.LoadPending(Config()).Any(p => p.NextAttemptUtc > DateTime.UtcNow.AddMinutes(4)), "unapproved original build receives a bounded wait");
        client.Publish(Observation("newer", 0)); client.Publish(Observation("newer", 2));
        await Until(() => fake.Posts == 1, "unapproved old producer does not starve approved current record");
        await client.CloseAsync();
        Check(store.LoadPending(Config()).Single().Run.run_id == older.Run.run_id && auth.Seals == 2, "only original old sealed record remains without resealing");

        store = Store("legacy"); fake = new Fake { Approved = false }; auth = new FakeAuth(); client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => fake.Registers > 0, "legacy fixture ready"); client.Publish(Observation("legacy", 0)); client.Publish(Observation("legacy", 2));
        await Until(() => store.LoadPending(Config()).Any(), "legacy seed persisted"); await client.CloseAsync();
        var legacy = store.LoadPending(Config()).Single(); legacy.SealedRun = null; legacy.SealAttempted = false; store.SavePending(legacy);
        fake = new Fake(); auth = new FakeAuth(); client = new CompetitionClient(store, fake, auth); client.Retry();
        await Until(() => store.LoadPending(Config()).Any(p => p.LocalRejected), "legacy unsigned record stays permanently local");
        client.Retry(); await Task.Delay(400); Check(fake.Posts == 0 && auth.Seals == 0, "new approved executable cannot retroactively sign legacy record"); await client.CloseAsync();

        store = Store("missing-component"); fake = new Fake(); auth = new FakeAuth { Available = false }; client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => fake.Registers > 0, "missing component can register for read-only queries"); client.Publish(Observation("missing-component", 0)); client.Publish(Observation("missing-component", 2));
        await Until(() => store.LoadPending(Config()).Any(p => p.LocalRejected), "missing component result persists locally");
        Check(fake.Posts == 0 && client.ActivationText == "仅本地保存", "missing component has no cloud dependency or upload fallback"); await client.CloseAsync();

        store = Store("revocation"); fake = new Fake { RejectChallenge = true }; auth = new FakeAuth(); client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => client.ActivationText == "联机上传：已激活", "initially approved fixture ready"); client.Publish(Observation("revocation", 0)); client.Publish(Observation("revocation", 2));
        await Until(() => store.LoadPending(Config()).Any(p => p.Attempts == 1), "server revocation pauses queue even after cached approval");
        var revoked = store.LoadPending(Config()).Single(); Check(!revoked.Rejected && revoked.NextAttemptUtc > DateTime.UtcNow.AddMinutes(4) && fake.Posts == 0, "revocation retains original evidence with low-frequency retry");
        await client.CloseAsync();
    }
    static async Task ManagedConfigurationCases()
    {
        Check(!CompetitionGameSettings.Parse(null).Enabled, "missing game configuration disables upload");
        Check(!CompetitionGameSettings.Parse("{\"schema\":\"PAL98.ToolLaunchSettings.v1\",\"tools\":[]}").Enabled, "legacy game configuration never inherits local endpoint");
        string json = "{\"schema\":\"PAL98.ToolLaunchSettings.v1\",\"competition_upload\":{\"schema\":\"PAL98.CompetitionUploadSettings.v1\",\"xiaorou\":{\"enabled\":true,\"server\":\"https://www.pallab.top/\",\"event_id\":\"wuqiang\",\"ruleset_id\":\"wuqiang-2026-v1\"}}}";
        var parsed = CompetitionGameSettings.Parse(json);
        Check(parsed.Enabled && parsed.Server == "https://www.pallab.top" && parsed.Event == "wuqiang", "producer contract selects endpoint and IDs");
        bool bad = false; try { CompetitionGameSettings.Parse(json.Replace("https://www.pallab.top/", "http://unsafe.example/")); } catch (InvalidDataException) { bad = true; }
        Check(bad, "unsafe endpoint refused");
        string originalRoot = Path.Combine(root,"original-online-defaults");Directory.CreateDirectory(originalRoot);
        var original = CompetitionGameSettings.LoadDirectory(originalRoot);
        Check(original.Enabled && original.Server == "https://www.pallab.top" && original.CustomCompetitionId == null,"original edition missing file enables default server without custom event");
        string originalFile = Path.Combine(originalRoot,CompetitionGameSettings.PathInGame);Directory.CreateDirectory(Path.GetDirectoryName(originalFile));
        File.WriteAllText(originalFile,json.Replace("\"enabled\":true","\"enabled\":false"));
        original = CompetitionGameSettings.LoadDirectory(originalRoot);
        Check(original.Enabled && original.CustomCompetitionId == null,"original edition cannot be disabled by legacy configuration");
        File.WriteAllText(originalFile,"{\"schema\":\"PAL98.ToolLaunchSettings.v1\",\"competition_upload\":{\"schema\":\"PAL98.TimerOnlineSettings.v1\",\"xiaorou\":{\"enabled\":false,\"server\":\"https://valid.example\",\"use_custom_competition\":true,\"custom_competition_id\":\"old-event\"}}}");
        original = CompetitionGameSettings.LoadDirectory(originalRoot);
        Check(original.Enabled && original.Server == "https://valid.example" && original.CustomCompetitionId == null,"original defaults preserve valid origin and ignore custom event");
        Check(!CompetitionGameSettings.Parse(File.ReadAllText(originalFile)).Enabled,"generic and SDL parsing still honor disabled configuration");
        File.WriteAllText(originalFile,json.Replace("https://www.pallab.top/","http://unsafe.example/"));
        bool originalBad=false;try{CompetitionGameSettings.LoadDirectory(originalRoot);}catch(InvalidDataException){originalBad=true;}
        Check(originalBad,"original fixed-enable still rejects invalid origins");
        string fallbackRoot = Path.Combine(root,"original-fallback");
        var fallback = new Pal98.Storage.UserDataStore(originalRoot,fallbackRoot);
        fallback.WriteText("game",CompetitionGameSettings.PathInGame,json.Replace("\"enabled\":true","\"enabled\":false").Replace("https://www.pallab.top/","https://fallback.example/"));
        original = CompetitionGameSettings.LoadDirectory(originalRoot,fallbackRoot);
        Check(original.Enabled && original.Server == "https://fallback.example" && original.CustomCompetitionId == null,"original forced online keeps effective user configuration origin");
        var store = Store("managed"); var previous = Config(); previous.OverlayFont = "宋体"; previous.OverlayFontSize = 18; previous.OverlayAlignment = "right";
        store.SaveSettings(previous);
        var fake = new Fake(); int reads = 0; bool readOnCallerStack = false, readOnWorker = false, previousEndpointDisabled = false;
        var gameA = Process.GetCurrentProcess(); var gameB = Process.GetCurrentProcess();
        CompetitionClient client = null;
        client = new CompetitionClient(store, fake, new FakeAuth(), true, process => {
            Interlocked.Increment(ref reads); readOnCallerStack |= insideObserveGame; readOnWorker = Thread.CurrentThread.IsThreadPoolThread;
            if (ReferenceEquals(process, gameB)) previousEndpointDisabled = !client.Enabled;
            return ReferenceEquals(process, gameA) ? parsed.Copy() : new CompetitionSettings();
        });
        await Task.Delay(400);
        Check(!client.Enabled && fake.Registers == 0, "legacy local enabled setting never activates network");
        Check(client.Settings.OverlayFont == "宋体" && client.Settings.OverlayFontSize == 18, "local appearance survives server ownership migration");
        insideObserveGame = true;
        try { client.ObserveGame(gameA); } finally { insideObserveGame = false; }
        await Until(() => client.Enabled && fake.Registers > 0, "selected game configuration enables service");
        Check(!readOnCallerStack && readOnWorker, "game file reading is asynchronous on the background worker");
        for (int i = 0; i < 100; i++) client.ObserveGame(gameA);
        await Task.Delay(350); Check(reads == 1, "same process is not repeatedly scanned by UI polling");
        var appearance = client.Settings; appearance.Enabled = false; appearance.Server = "https://unwanted.invalid";
        appearance.OverlayColor = "#00FF44"; appearance.OverlayAlignment = "center"; appearance.Overlay = true;
        client.ConfigureAppearance(appearance);
        await Until(() => client.Settings.OverlayColor == "#00FF44", "appearance update saved in background");
        Check(client.Enabled && client.Settings.Server == parsed.Server, "appearance cannot change managed server settings");
        Check(!store.LoadSettings().Enabled, "managed permission is never persisted as local upload authority");
        fake.GetGate = new TaskCompletionSource<bool>(); int gets = fake.Gets;
        client.Publish(Observation("managed-switch", 0)); client.Publish(Observation("managed-switch", 1));
        await Until(() => fake.Gets > gets, "managed query held before target switch");
        appearance.OverlayColor = "#FF8844"; client.ConfigureAppearance(appearance);
        client.ObserveGame(gameB); Check(!client.Enabled, "target change immediately stops old publication");
        fake.GetGate.SetResult(true);
        await Until(() => reads == 2 && !client.Settings.Enabled, "disabled next game cannot inherit previous competition");
        Check(previousEndpointDisabled, "queued appearance save cannot re-enable old target during switch");
        Check(client.View.Reply == null && client.Settings.OverlayColor == "#FF8844", "target switch clears rankings but retains personal layout");
        await client.CloseAsync(); gameA.Dispose(); gameB.Dispose();

        fake = new Fake(); int failedReads = 0; bool failRead = true;
        client = new CompetitionClient(Store("managed-read-error"), fake, new FakeAuth(), true, process => {
            Interlocked.Increment(ref failedReads);
            if (failRead) throw new InvalidDataException("fixture lock version mismatch");
            return parsed.Copy();
        });
        using (var failedGame = Process.GetCurrentProcess()) using (var recoveredGame = Process.GetCurrentProcess()) {
            client.ObserveGame(failedGame);
            await Until(() => client.GameSettingsError.Contains("fixture lock version mismatch"), "configuration read rejection is visible in settings");
            Check(!client.Enabled && fake.Registers == 0 && client.LiveCaption == "", "invalid lock never grants network authority or adds title feedback");
            for (int i = 0; i < 100; i++) client.ObserveGame(failedGame);
            await Task.Delay(350);
            Check(failedReads == 1, "invalid configuration is not rescanned each timing poll");
            client.ConfigureAppearance(client.Settings);
            await Task.Delay(350);
            Check(client.GameSettingsError.Length > 0 && !client.Enabled, "appearance save cannot hide configuration failure or enable upload");
            failRead = false; client.ObserveGame(recoveredGame);
            await Until(() => client.Enabled && fake.Registers > 0 && client.GameSettingsError == "", "valid new target clears previous configuration error");
            client.ObserveGame(null);
            Check(client.GameSettingsError == "", "detach does not retain stale configuration error");
        }
        await client.CloseAsync();

        fake = new Fake(); store = Store("managed-exit");
        client = new CompetitionClient(store, fake, new FakeAuth(), true, process => parsed.Copy());
        using (var game = Process.GetCurrentProcess()) {
            client.ObserveGame(game); await Until(() => client.Enabled && fake.Registers > 0, "managed completion destination loaded");
            client.Publish(Observation("managed-exit", 0)); client.Publish(Observation("managed-exit", 2)); client.ObserveGame(null);
            await Until(() => fake.Posts == 1, "PAL exit preserves accepted completion upload");
            Check(!client.Enabled, "PAL exit disables new run publication");
        }
        await client.CloseAsync();

        var invalid = new CompetitionSettings { OverlayFontSize = float.NaN };
        Check(invalid.ValidateAppearance().Length > 0, "NaN font size refused");
        Check(CompetitionOverlayForm.TransparencyColor(System.Drawing.ColorTranslator.FromHtml("#FF00FF")).ToArgb() != System.Drawing.Color.Magenta.ToArgb(), "magenta text does not become transparent");
        Check(CompetitionOverlayForm.HitTest(new System.Drawing.Point(5, 5), new System.Drawing.Size(600, 300), true) == 13 &&
            CompetitionOverlayForm.HitTest(new System.Drawing.Point(200, 150), new System.Drawing.Size(600, 300), true) == 2 &&
            CompetitionOverlayForm.HitTest(new System.Drawing.Point(595, 295), new System.Drawing.Size(600, 300), true) == 17 &&
            CompetitionOverlayForm.HitTest(new System.Drawing.Point(5, 5), new System.Drawing.Size(600, 300), false) == 1, "borderless drag and resize hit tests");
        Check(CompetitionOverlayForm.TextFor(new CompetitionView()).Contains("未知") && !CompetitionOverlayForm.TextFor(new CompetitionView()).Contains("重试"), "offline overlay has unknown ranks and no retry message");
        var restartReply = new CompetitionReply { include_restart_time = true,
            overall = new CompetitionOverall { personal_best = new CompetitionBest { total_ms = 1000, ranking_ms = 1250, restart_ms = 250, rank = 2 },
                submitted_run = new CompetitionBest { total_ms = 2000, ranking_ms = 2000, restart_ms = null, rank = 3, ranked = true } },
            hardcore_top = new[] { new CompetitionHardcoreRank { rank = 1, display_name = "fixture", total_ms = 86400000, ranking_ms = 90000000, restart_ms = 3600000 } } };
        string restartText = CompetitionOverlayForm.TextFor(new CompetitionView { Reply = restartReply });
        Check(restartText.Contains("0:00:01.250") && restartText.Contains("25:00:00.000") && restartText.Contains("未记录重启时间"),
            "overlay uses server ranking time, preserves total hours and labels unknown restart");
        restartReply.include_restart_time = false; restartReply.overall.personal_best.ranking_ms = null;
        Check(CompetitionOverlayForm.TextFor(new CompetitionView { Reply = restartReply }).Contains("0:00:01.000"), "old replies fall back to main time");

        client = new CompetitionClient(Store("overlay"), new Fake(), new FakeAuth());
        var style = new CompetitionSettings { Overlay = true, OverlayFont = "Microsoft YaHei UI", OverlayFontSize = 14, OverlayColor = "#66DDFF", OverlayAlignment = "center", OverlayWidth = 720, OverlayHeight = 330 };
        client.ConfigureAppearance(style); await Until(() => client.Settings.OverlayWidth == 720, "preview style persisted");
        Exception uiError = null;
        var ui = new Thread(() => {
            try {
                System.Windows.Forms.Application.EnableVisualStyles();
                using (var form = new CompetitionOverlayForm(client))
                using (var settingsForm = new CompetitionSettingsForm(client)) {
                    Check(form.FormBorderStyle == System.Windows.Forms.FormBorderStyle.None && form.ShowInTaskbar && form.Text == CompetitionOverlayForm.ObsWindowTitle, "capture window retains identity without a caption bar");
                    form.Opacity = 0; settingsForm.Opacity = 0; form.Show(); settingsForm.Show(); System.Windows.Forms.Application.DoEvents();
                    using (var bitmap = new System.Drawing.Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, form.ClientRectangle); bitmap.Save(Path.Combine(root, "competition-overlay-preview.png")); }
                    using (var bitmap = new System.Drawing.Bitmap(settingsForm.Width, settingsForm.Height)) { settingsForm.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height)); bitmap.Save(Path.Combine(root, "competition-settings-preview.png")); }
                    Check(form.Width == 720 && form.Height == 330, "saved overlay dimensions restored");
                }
            } catch (Exception error) { uiError = error; }
        }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA); ui.Start(); Check(ui.Join(10000), "overlay STA rendering completed"); if (uiError != null) throw uiError;
        await client.CloseAsync();
    }
    static void CheckDeviceIdentityUi(CompetitionClient client, string expected, bool copyEnabled)
    {
        Exception error = null;
        var ui = new Thread(() => {
            try {
                using (var form = new CompetitionSettingsForm(client)) {
                    var label = (System.Windows.Forms.Label)form.Controls.Find("lblOnlineDeviceId", true).Single();
                    var copy = (System.Windows.Forms.Button)form.Controls.Find("btnCopyOnlineDeviceId", true).Single();
                    Check(label.Text.Contains(expected), "settings display local device identity without showing a game");
                    Check(copy.Enabled == copyEnabled, "device copy availability matches readable identity");
                }
            } catch (Exception ex) { error = ex; }
        }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA); ui.Start();
        Check(ui.Join(10000), "device identity settings UI completes");
        if (error != null) throw error;
    }
    static async Task DeviceIdentityCases()
    {
        const string expected = "fixture-local-device-without-game";
        int reads = 0, settingsReads = 0;
        var ready = new ManualResetEventSlim(false);
        var store = new CompetitionStorage(Path.Combine(root, "device-without-game"), () => {
            Interlocked.Increment(ref reads); ready.Wait(); return expected;
        });
        var network = new Fake(); var auth = new FakeAuth { Available = false };
        var cfg = Config();
        var watch = Stopwatch.StartNew();
        var client = new CompetitionClient(store, network, auth, gameManaged: true, readGameSettings: process => {
            Interlocked.Increment(ref settingsReads); return cfg.Copy();
        });
        Check(watch.ElapsedMilliseconds < 500, "client construction does not wait on local device identity IO");
        ready.Set();
        await Until(() => client.DeviceIdentityReady && client.View.Hwid == expected, "device ID appears without game, online settings or activation");
        Check(settingsReads == 0 && network.Urls.IsEmpty && auth.Seals == 0 && !client.Enabled,
            "device display never reads game settings, sends HTTP, signs or enables online");
        Check(!Directory.Exists(store.Root), "display alone creates no credential or settings files");
        CheckDeviceIdentityUi(client, expected, true);
        using (var process = Process.GetCurrentProcess()) {
            client.ObserveGame(process);
            await Until(() => network.Registers > 0, "later enabled game may register normally");
            Check(store.Credential(cfg.Server).Hwid == expected && reads == 1,
                "credential uses the same cached ID already shown before game startup");
            client.ObserveGame(null);
            Check(client.View.Hwid == expected, "game close keeps device ID visible");
        }
        var disabled = cfg.Copy(); disabled.Enabled = false;
        client.Configure(disabled);
        await Until(() => !client.Settings.Enabled, "online disabled for device display regression");
        Check(client.View.Hwid == expected && reads == 1, "disabling online preserves ID without another machine read");
        CheckDeviceIdentityUi(client, expected, true);
        await client.CloseAsync(); ready.Dispose();

        int failures = 0;
        var failureNetwork = new Fake();
        var failed = new CompetitionClient(new CompetitionStorage(Path.Combine(root, "device-unreadable"), () => {
            Interlocked.Increment(ref failures); throw new InvalidDataException("fixture failure");
        }), failureNetwork, new FakeAuth(), gameManaged: true);
        await Until(() => failed.DeviceIdentityReady, "unreadable identity completes without game startup");
        Check(failed.View.Hwid == "", "unreadable identity never invents a device ID");
        CheckDeviceIdentityUi(failed, "本机身份暂不可读取", false);
        await Task.Delay(600);
        Check(failures == 1 && failureNetwork.Urls.IsEmpty, "failed local identity does not busy-retry or contact server");
        await failed.CloseAsync();

        string brokenRoot = Path.Combine(root, "device-broken-settings");
        Directory.CreateDirectory(brokenRoot); File.WriteAllText(Path.Combine(brokenRoot, "settings.json"), "not-json");
        var broken = new CompetitionClient(new CompetitionStorage(brokenRoot, () => expected), new Fake(), new FakeAuth(), gameManaged: true);
        await Until(() => broken.View.Status.StartsWith("本机比赛设置或凭据不可读取"), "broken online settings remain diagnosed");
        Check(broken.View.Hwid == expected, "broken online settings do not hide readable local identity");
        await broken.CloseAsync();
    }
    static CompetitionBuildRegistration RegistrationFor(CompetitionAuthIdentity identity)
    {
        return identity == null ? null : new CompetitionBuildRegistration {
            protocol = CompetitionBuildRegistration.Protocol, publisher_id = new string('d',64),
            signature_base64 = Convert.ToBase64String(new byte[256]),
            build = new CompetitionBuildDescriptor { protocol = identity.protocol, key_id = identity.key_id,
                exe_sha256 = identity.timer_exe_sha256, timer_version = identity.timer_version,
                online_component_sha256 = new string('e',64), online_component_version = "1.0.0.0", online_api_version = 1,
                component_sha256 = identity.component_sha256, public_key_pem = "-----BEGIN PUBLIC KEY-----\nfixture\n-----END PUBLIC KEY-----\n" }
        };
    }
    static async Task BuildRegistrationCases()
    {
        var directory = Path.Combine(root, "公開資料 中文 with spaces"); Directory.CreateDirectory(directory);
        var auth = new FakeAuth(); var identity = auth.Identity();
        var path = Path.Combine(directory, CompetitionBuildRegistration.FileName);
        Check(CompetitionBuildRegistration.Load(directory, identity) == null, "missing public certificate preserves local-only fallback");
        File.WriteAllText(path, CompetitionProtocol.Json().Serialize(RegistrationFor(identity)), new System.Text.UTF8Encoding(true));
        Check(CompetitionBuildRegistration.Load(directory, identity).Matches(identity), "bounded UTF8 public registration loaded in Chinese path");
        var wrong = RegistrationFor(identity); wrong.build.exe_sha256 = new string('f',64);
        File.WriteAllText(path, CompetitionProtocol.Json().Serialize(wrong));
        Check(CompetitionBuildRegistration.Load(directory, identity) == null, "certificate for another host rejected before network");
        wrong = RegistrationFor(identity); wrong.build.component_sha256 = new string('f',64);
        Check(!wrong.Matches(identity), "certificate for another component rejected");
        File.WriteAllText(path, new string('x',16385));
        Check(CompetitionBuildRegistration.Load(directory, identity) == null, "oversized public file rejected");
        File.WriteAllText(path, "{");
        Check(CompetitionBuildRegistration.Load(directory, identity) == null, "broken public file never activates a build");

        var store = Store("candidate"); var fake = new Fake { Approved = false, SupportCandidates = true, ReceiptApproved = true };
        var client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => fake.Candidates == 1, "unknown build automatically reported");
        client.Publish(Observation("candidate", 0)); client.Publish(Observation("candidate", 2));
        await Until(() => client.View.Pending == 1, "pending approval keeps sealed local result");
        await Task.Delay(850);
        Check(fake.Candidates == 1 && auth.RegistrationReads == 1 && fake.Posts == 0, "one candidate, no busy retry, receipt cannot grant upload");
        Check(client.ActivationText == "未激活，仅本地保存", "approval still comes from auth status");
        fake.Approved = true; client.Retry();
        await Until(() => fake.Posts > 0, "administrator approval enables existing pending record");
        await client.CloseAsync();

        store = Store("candidate-offline"); auth = new FakeAuth();
        fake = new Fake { Approved = false, SupportCandidates = true, CandidateStatus = 503 };
        client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => fake.Candidates == 1, "candidate network failure exercised"); await Task.Delay(900);
        Check(fake.Candidates == 1 && client.ActivationText == "未激活，仅本地保存", "failed candidate backs off with no connection warning");
        Check(!client.View.Status.Contains("候选") && !client.View.Status.Contains("重试"), "candidate failure stays out of ranking overlay");
        await client.CloseAsync();

        store = Store("candidate-old-server"); auth = new FakeAuth(); fake = new Fake { Approved = false };
        client = new CompetitionClient(store, fake, auth); client.Configure(Config());
        await Until(() => fake.AuthChecks == 1, "old server approval response"); await Task.Delay(600);
        Check(fake.Candidates == 0 && auth.RegistrationReads == 0, "old server receives no unsupported candidate requests");
        await client.CloseAsync();

        store = Store("candidate-slow"); fake = new Fake { Approved = false, SupportCandidates = true, HoldCandidate = true, CandidateGate = new TaskCompletionSource<bool>() };
        client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(Config());
        await Until(() => fake.Candidates == 1, "candidate HTTP held in background");
        var observation = Observation("candidate-slow", 1); var watch = Stopwatch.StartNew();
        for (int i=0;i<10000;i++) client.Publish(observation);
        watch.Stop(); Console.WriteLine("PERF candidate held / 10000 Publish = " + watch.ElapsedMilliseconds + "ms");
        Check(watch.ElapsedMilliseconds < 1000 && fake.MaxActive == 1, "slow candidate never blocks timing publication or overlaps scans");
        fake.CandidateGate.TrySetResult(true); await client.CloseAsync();

        store = Store("candidate-disabled"); fake = new Fake { SupportCandidates = true }; auth = new FakeAuth();
        client = new CompetitionClient(store, fake, auth); await Task.Delay(650);
        Check(fake.Candidates == 0 && auth.RegistrationReads == 0 && fake.Registers == 0, "online disabled does not load or send candidate");
        await client.CloseAsync();
    }
    static async Task CredentialRecoveryCases()
    {
        var store = Store("credential-before-game");
        var cfg = new CompetitionSettings { Enabled = true };
        var fake = new Fake { ExpectedRegistrationSecret = new string('a', 64) };
        var client = new CompetitionClient(store, fake, new FakeAuth(), true, p => cfg.Copy());
        await Until(() => client.DeviceIdentityReady, "offline credential editor is ready");
        var appearance = client.Settings; appearance.OverlayColor = "#123456";
        client.ConfigureAppearance(appearance, fake.ExpectedRegistrationSecret);
        await Until(() => client.Settings.OverlayColor == "#123456", "credential save command finished without game");
        Check(store.Credential(cfg.Server).Secret == fake.ExpectedRegistrationSecret, "replacement credential persists before game recognition");
        Check(fake.Registers == 0 && !client.Enabled, "saving credential offline grants no network permission");
        await client.CloseAsync();
        client = new CompetitionClient(store, fake, new FakeAuth(), true, p => cfg.Copy());
        using (var game = Process.GetCurrentProcess()) {
            client.ObserveGame(game);
            await Until(() => fake.AuthChecks > 0, "restart uses saved credential for authorized game registration");
            Check(fake.RejectedRegistrations == 0, "offline replacement does not revert to old credential");
        }
        await client.CloseAsync();

        store = Store("credential-401"); fake = new Fake { ExpectedRegistrationSecret = new string('b', 64) };
        client = new CompetitionClient(store, fake, new FakeAuth()); client.Configure(cfg);
        await Until(() => fake.RejectedRegistrations == 1, "server rejects obsolete device credential with 401");
        await Until(() => client.LiveDetail.Contains("HTTP 401") && client.LiveDetail.Contains("设备凭据"), "401 has an actionable device-credential diagnosis");
        client.ConfigureAppearance(client.Settings, fake.ExpectedRegistrationSecret);
        await Until(() => fake.AuthChecks > 0, "replacement clears registration rejection and reconnects");
        Check(fake.RejectedRegistrations == 1 && client.ClockWarning == null, "device 401 recovery does not infer a clock failure");
        await client.CloseAsync();
    }
    static async Task Integration(string server)
    {
        var store = Store("http"); var cfg = Config(); cfg.Server = server;
        var client = new CompetitionClient(store); client.Configure(cfg);
        await Until(() => client.View.Status.Contains("绑定"), "real PR11 device registration");
        foreach (var mode in new[] { new[] { 1200, 10 }, new[] { 800, 10 }, new[] { 800, 9 }, new[] { 1200, 9 } })
        {
            int receipts = Directory.Exists(Path.Combine(store.Root, "receipts")) ? Directory.GetFiles(Path.Combine(store.Root, "receipts"), "*.json", SearchOption.AllDirectories).Length : 0;
            string token = Guid.NewGuid().ToString(); client.Invalidate(token); client.Publish(Observation(token, 0, mode[0], mode[1])); await Task.Delay(350);
            client.Publish(Observation(token, 1, mode[0], mode[1])); await Task.Delay(600);
            client.Publish(Observation(token, 2, mode[0], mode[1]));
            await Until(() => Directory.Exists(Path.Combine(store.Root, "receipts")) && Directory.GetFiles(Path.Combine(store.Root, "receipts"), "*.json", SearchOption.AllDirectories).Length > receipts, "PR11 accepts track " + mode[0] + "/" + mode[1]);
        }
        await client.CloseAsync();
    }
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[1] == "--statistics-only") {
            try { root=args[0]; Directory.CreateDirectory(root); FinalStatisticsOnlineCases().GetAwaiter().GetResult(); Console.WriteLine("PASS statistics total="+count); return 0; }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
        if (args.Length == 2 && args[1] == "--snapshot-bridge-only") {
            try {
                root = args[0]; Directory.CreateDirectory(root);
                SpeedSnapshotBridgeCases().GetAwaiter().GetResult();
                Console.WriteLine("PASS bridge total=" + count); return 0;
            } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
        try { root = args[0]; Directory.CreateDirectory(root); if (args.Length > 1) Integration(args[1]).GetAwaiter().GetResult(); else { CompatibilityCases().GetAwaiter().GetResult(); CredentialRecoveryCases().GetAwaiter().GetResult(); ModelCases(); DeviceIdentityCases().GetAwaiter().GetResult(); ClientCases().GetAwaiter().GetResult(); ActivationCases().GetAwaiter().GetResult(); ManagedConfigurationCases().GetAwaiter().GetResult(); GameplayCases().GetAwaiter().GetResult(); SdlpalCases().GetAwaiter().GetResult(); BuildRegistrationCases().GetAwaiter().GetResult(); }
            if (args.Length == 1) { MaintenanceCases().GetAwaiter().GetResult(); MaintenanceInitializationCases().GetAwaiter().GetResult(); SpeedIndependentClientCases().GetAwaiter().GetResult(); LocalIdentityCases().GetAwaiter().GetResult(); IdentityProgramCases().GetAwaiter().GetResult(); }
            if (args.Length == 1) { SpeedSnapshotBridgeCases().GetAwaiter().GetResult(); OriginalChallengeOnlineCases().GetAwaiter().GetResult(); }
            Console.WriteLine("PASS total=" + count); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
