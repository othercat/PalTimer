using Pal98Timer;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

internal static partial class LiveBehavior
{
    static CompetitionObservation SdlSample(string profile, bool withConfig = true)
    {
        var sample = Observe(profile, 0);
        var facts = new Dictionary<string, string> { ["profile"] = profile, ["family"] = SdlpalBridge.ProfileFamily(profile) };
        var resources = new[] { "DATA.MKF", "M.MSG", "SSS.MKF", "WORD.DAT" };
        foreach (string resource in resources) facts["resource." + resource] = new string('a', 64);
        facts["content"] = CompetitionProtocol.Hash(string.Join("\n", resources.Select(r => r + "=" + facts["resource." + r])));
        var ini = "[Challenge]\nSchemaVersion=1\nHero=li-xiaoyao\n" + string.Concat(Pal98.Challenges.EffectiveChallengeConfiguration.SdlSlots
            .Select(s => s + "=0\nPriority" + s + "=0\n")) + "MaduHotpot=1\nPriorityMaduHotpot=35\n";
        if (withConfig) Pal98.Challenges.EffectiveChallengeConfiguration.AddFacts(facts, ini);
        sample.Core = "SdlpalGeshi";
        sample.Gameplay = new GameplayIdentity { family = facts["family"], content_id = profile, content_sha256 = facts["content"],
            rules_sha256 = RankingConfiguration.Digest(facts), fade_ms = 800, map_speed_ticks = 0, walk_frame_ms = 90, speed = 0, battle_speed = 0 };
        sample.Ranking = new RankingConfiguration { covered = true, rules = facts, configuration_id = sample.Gameplay.rules_sha256 };
        sample.ReleaseRevision = "r150";
        sample.RestartMilliseconds = 123;
        sample.LiveTimingValid = true;
        Check(sample.Ranking.Valid(sample.Gameplay), "valid SDL configuration " + profile);
        return sample;
    }

    static async Task SdlCompatibilityTests(string root)
    {
        Func<string,bool> invalid = s => CompetitionHttpTransport.IsLiveInvalidRequest(Encoding.UTF8.GetBytes(s));
        Check(invalid("{\"code\":\"invalid_request\",\"detail\":\"ignored\"}") &&
            !invalid("{\"detail\":\"invalid_request\"}") && !invalid("{\"code\":\"invalid_auth\"}") &&
            !invalid("not json") && !invalid("{\"code\":\"invalid_request\"}" + new string(' ',8192)), "only bounded live schema errors allow fallback");
        var features = new[] { CompetitionProtocol.RestartTimeFeature, CompetitionProtocol.MaintenanceFeature, CompetitionProtocol.MaintenanceLiveFeature };
        foreach (bool advertised in new[] { false, true }) {
            foreach (bool reject in new[] { false, true }) {
                var fullWire = new Transport { Features = advertised ? features : new string[0], RejectSdlFacts = reject };
                var fullClient = Client(root, "sdl-complete-" + advertised + "-" + reject, fullWire, new Auth());
                try {
                    await Until(() => fullClient.StatusCaption == (advertised ? " [已连接:1042]" : " [不完全连接:1042]"), "initial full SDL ACK");
                    var sample = SdlSample("dream22-suiji-v1");
                    fullClient.Publish(sample); fullClient.Retry();
                    await Until(() => fullWire.LastHasRanking && fullWire.Last.observation.configuration_id == sample.Ranking.configuration_id,
                        "full SDL configuration reaches a server with or without the feature");
                    if (reject) await Until(() => fullClient.StatusCaption == " [连接失败]", "422 must not remove SDL configuration");
                    else await Until(() => fullClient.StatusCaption == (advertised ? " [已连接:1042]" : " [不完全连接:1042]"), "full SDL ACK received");
                    var actual = fullWire.Last.observation.maintenance_ranking;
                    Check(actual != null && actual.Value("config.slot.PriorityMaduHotpot") == "35" &&
                        RankingConfiguration.Digest(actual.rules) == sample.Ranking.configuration_id &&
                        !fullClient.LiveDetail.Contains("已同步基础计时和分段"), "preserve every effective field and priority");
                } finally { await fullClient.CloseAsync(); }
            }
        }
        var wire = new Transport { Features = features, RejectSdlFacts = true };
        var client = Client(root, "sdl-compat", wire, new Auth());
        const string notice = "已同步基础计时和分段";
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Action<string> due = key => typeof(CompetitionClient).GetField(key, flags).SetValue(client, 0L);
        try {
            await Until(() => client.StatusCaption == " [已连接:1042]", "SDL menu connected");
            foreach (string profile in new[] { "dream22-suiji-v1", "pal-dos-v1", "geshi-easy-v1", "dream22-visible2017-v1" }) {
                var sample = SdlSample(profile, false);
                string original = CompetitionProtocol.Json().Serialize(sample.Ranking);
                int before = wire.SdlRejections;
                client.Invalidate(sample.Token);
                client.Publish(sample);
                client.PublishClock(sample.Token, 1850, true, Stopwatch.GetTimestamp());
                due("nextLiveDueTick");
                await Until(() => wire.SdlRejections == before + 1 && client.LiveDetail.Contains(notice) &&
                    wire.Last.sequence > wire.LastRejectedSequence, "unsupported edition keeps its session " + profile);
                var sent = wire.Last;
                Check(wire.Sessions == 1 && sent.sequence == wire.LastRejectedSequence + 1 && sent.observation.maintenance_ranking == null &&
                    sent.observation.configuration_id == null && sent.observation.custom_competition_id == null && sent.compare == null &&
                    sent.observation.wealth_balance == null, "neutral heartbeat has no version-dependent claims");
                Check(sent.observation.elapsed_ms >= 1850 && sent.observation.state == "running" && sent.observation.restart_ms == 123 &&
                    sent.observation.splits.Length == 2 && original == CompetitionProtocol.Json().Serialize(sample.Ranking),
                    "wire retry preserves live timing and complete local identity");
                due("nextLiveDueTick");
                await Until(() => wire.Last.sequence > sent.sequence, "next periodic SDL heartbeat");
                Check(!wire.LastHasRanking && wire.SdlRejections == before + 1 && client.StatusCaption == " [已连接:1042]", "one probe per minute per configuration");
            }
            wire.RejectSdlFacts = false;
            due("nextLiveChallengeProbeTick"); due("nextLiveDueTick");
            await Until(() => wire.LastHasRanking && !client.LiveDetail.Contains(notice), "automatic full SDL information recovery");
            Check(wire.Last.observation.maintenance_ranking.Value("profile") == "dream22-visible2017-v1" && wire.Sessions == 1, "legacy profile and session survive recovery");
        } finally { await client.CloseAsync(); }

        foreach (string scenario in new[] { "old", "policy", "auth", "limit", "wrong-ack", "unavailable" }) {
            wire = new Transport { Features = scenario == "old" ? new[] { CompetitionProtocol.RestartTimeFeature } : features };
            client = Client(root, "sdl-boundary-" + scenario, wire, new Auth());
            try {
                await Until(() => client.StatusCaption == " [已连接:1042]", "initial ACK " + scenario);
                wire.UpdateStatus = scenario == "policy" ? 422 : scenario == "auth" ? 403 : scenario == "limit" ? 429 : scenario == "unavailable" ? 503 : 200;
                wire.WrongAck = wire.RejectSdlFacts = scenario == "wrong-ack";
                var sample = SdlSample("dream22-suiji-v1", false);
                client.Publish(sample); client.Retry();
                if (scenario == "old") {
                    await Until(() => client.LiveDetail.Contains(notice), "server without SDL capability receives neutral heartbeat");
                    Check(!wire.LastHasRanking && wire.Last.compare == null, "old server never receives SDL metadata");
                } else {
                    await Until(() => client.StatusCaption == " [连接失败]", "no false SDL connection " + scenario);
                    Check(!client.LiveDetail.Contains(notice) && wire.LastHasRanking == (scenario != "wrong-ack"), "no fallback on unrelated failure " + scenario);
                }
            } finally { await client.CloseAsync(); }
        }
    }
}
