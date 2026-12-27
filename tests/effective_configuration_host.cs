// Built assembly checks with isolated files; no real game, memory writes or network.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

static class EffectiveConfigurationHost
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int checks;
    static void Check(bool value, string why) { if (!value) throw new Exception(why); ++checks; Console.WriteLine("PASS " + why); }
    static object Call(Type type, object obj, string name, params object[] args) => type.GetMethod(name, All).Invoke(obj, args);
    static Dictionary<string, object> Map(object value) => (Dictionary<string, object>)value;
    static int Main(string[] args)
    {
        try {
            var assembly = Assembly.LoadFrom(args[0]); var type = assembly.GetType("Pal98Timer.SdlpalChallengeConfiguration", true);
            var ranking = assembly.GetType("Pal98Timer.RankingConfiguration", true);
            var helper = assembly.GetType("Pal98.Challenges.EffectiveChallengeConfiguration", true);
            var json = new JavaScriptSerializer {MaxJsonLength=1048576};
            string root = args[2]; Directory.CreateDirectory(Path.Combine(root, "palmod"));
            if (Directory.Exists(Path.Combine(args[1], "pal98-classic-v6"))) {
                int count = 0;
                foreach (string dir in Directory.GetDirectories(args[1])) {
                    string content = Path.GetFileName(dir);
                    if (content == "ui" || !File.Exists(Path.Combine(dir, "challenge-rules.ini"))) continue;
                    string profile = content + "-v1";
                    object instance = Activator.CreateInstance(type, true);
                    Call(type, instance, "ReadFiles", dir, 7001, 0UL, profile);
                    string issue = (string)type.GetProperty("Error", All).GetValue(instance);
                    var evidence = (Dictionary<string,string>)type.GetProperty("Facts", All).GetValue(instance);
                    Check(issue == null && (bool)Call(helper, null, "ValidFacts", evidence), content + " " + issue);
                    Check(evidence["config.slot.SdlMonsterRush"] == "1" && evidence["config.slot.PrioritySdlMonsterRush"] == "913" &&
                        evidence["config.slot.HealingPoison"] == "1" && evidence["config.slot.MaduChests"] == "1" &&
                        evidence["config.source.content_id"] == content, "Online setting facts");
                    var selection = Map(json.DeserializeObject(File.ReadAllText(Path.Combine(dir,"palmod/challenge-selection.v1.json"))));
                    var item = Map(Map(selection["activation"])["challenge"]);
                    string expected = (string)item["title"];
                    if (expected.StartsWith("在线：") || expected.StartsWith("在线:")) expected = expected.Substring(3).Trim();
                    Check((string)Call(type, instance, "TitleFor", profile) == expected && !evidence.Values.Contains(expected),
                        "Approved title is separate from configuration facts " + profile);
                    File.WriteAllText(Path.Combine(args[2], content + ".json"), json.Serialize(evidence));
                    var runtime = new Dictionary<string,string>(evidence) {
                        ["profile"] = profile, ["family"] = (string)Call(assembly.GetType("Pal98Timer.SdlpalBridge"), null, "ProfileFamily", profile),
                        ["wuqiang"] = "1", ["monster_rush"] = "1", ["respawn_rule"] = "pal98-current-scene-v1",
                        ["config.slot.RuntimeWuQiangPlus"] = "1", ["config.slot.RuntimePrebattleSlotResidue"] = "1"
                    };
                    if (evidence["config.slot.SdlReturnRoutes"] == "1") runtime["return_linger"] = "1";
                    string[] resources = {"DATA.MKF","M.MSG","SSS.MKF","WORD.DAT"};
                    foreach (string name in resources) runtime["resource." + name] = new string('a',64);
                    runtime["content"] = (string)Call(assembly.GetType("Pal98Timer.CompetitionProtocol"), null, "Hash",
                        string.Join("\n", resources.Select(n => n + "=" + runtime["resource." + n])));
                    var gameType = assembly.GetType("Pal98Timer.GameplayIdentity");
                    var game = Activator.CreateInstance(gameType, true);
                    var rank = Activator.CreateInstance(ranking, true);
                    ranking.GetProperty("rules", All).SetValue(rank, runtime);
                    ranking.GetProperty("covered", All).SetValue(rank, true);
                    foreach (var pair in new Dictionary<string,object> {{"family",runtime["family"]},{"content_id",profile},
                        {"content_sha256",runtime["content"]},{"fade_ms",800},{"map_speed_ticks",0},{"walk_frame_ms",90},{"speed",0},{"battle_speed",0}})
                        gameType.GetProperty(pair.Key,All).SetValue(game, pair.Value);
                    Func<bool> valid = () => {
                        string id = (string)Call(ranking,null,"Digest",runtime);
                        ranking.GetProperty("configuration_id",All).SetValue(rank,id);
                        gameType.GetProperty("rules_sha256",All).SetValue(game,id);
                        return (bool)Call(ranking,rank,"Valid",game);
                    };
                    Check(valid(), "Projected runtime facts " + profile);
                    runtime.Remove("monster_rush");
                    Check(!valid(), "Reject runtime disagreement");
                    ++count;
                }
                Check(count == 24, "All 24 contents");
                return 0;
            }
            string selected = Path.Combine(root, "palmod/challenge-selection.v1.json"), iniPath = Path.Combine(root, "challenge-rules.ini");
            string originalSelection = File.ReadAllText(Path.Combine(args[1], "online-selection.json")), ini = File.ReadAllText(Path.Combine(args[1], "online.ini"));
            var selectionData = Map(json.DeserializeObject(originalSelection));
            Map(Map(selectionData["activation"])["challenge"])["title"] = "在线： 甄吴强公开赛";
            File.WriteAllText(selected, json.Serialize(selectionData)); File.WriteAllText(iniPath, ini);
            // Only exercise the display functions. No tick loop, game or process attachment.
            var coreType = assembly.GetType("Pal98Timer.SdlpalGeshi", true);
            object core = Activator.CreateInstance(coreType, new object[] {null});
            object subject = coreType.GetField("challengeConfiguration", All).GetValue(core);
            coreType.GetField("activeProfile", All).SetValue(core, "pal98-classic-v6-v1");
            var fresh = coreType.GetField("freshSnapshot", All);
            Func<string> caption = () => (string)Call(coreType, core, "GetGameVersion");
            Func<Dictionary<string,string>> facts = () => (Dictionary<string,string>)type.GetProperty("Facts", All).GetValue(subject);
            Func<string> error = () => (string)type.GetProperty("Error", All).GetValue(subject);
            Func<string> digest = () => (string)Call(ranking, null, "Digest", facts());
            ulong created = (ulong)DateTime.UtcNow.AddSeconds(2).ToFileTimeUtc();
            Call(type, subject, "ReadFiles", root, 7001, created, "pal98-classic-v6-v1");
            Check(error() == null && facts()["config.slot.BattleAtWill"] == "1" && facts()["config.slot.PriorityBattleAtWill"] == "37", "Online source with retained local values reads without losing configuration");
            Check(facts().Keys.Count(k => k.StartsWith("config.slot.")) >= 67 && facts().ContainsKey("config.source.rules_sha256"), "Complete flags, hero, priorities and immutable online source are present");
            Check(!caption().Contains("公开赛"), "Disconnected timer does not retain a challenge title");
            fresh.SetValue(core, true);
            Check(caption() == "甄吴强公开赛" && (string)Call(coreType, core, "GetWindowTitle", "校验", " [离线]") ==
                "自动计时器 甄吴强公开赛 校验 [离线]", "Timer header and window prefer the approved name, retaining status");
            Check(Call(type, subject, "TitleFor", "geshi-easy-v1") == null, "No title from a different profile");
            string first = digest();
            var document = Map(json.DeserializeObject(originalSelection)); Map(Map(document["activation"])["challenge"])["title"] = "封面文字刷新";
            File.WriteAllText(selected, json.Serialize(document));
            Call(type, subject, "ReadFiles", root, 7001, created, "pal98-classic-v6-v1");
            Check(error() == null && digest() == first && caption() == "甄吴强公开赛", "Display edits never change the frozen name or identity");
            string changed = ini.Replace("\nBattleAtWill=1\n", "\nBattleAtWill=0\n");
            document["effective_ini"] = changed; File.WriteAllText(selected, json.Serialize(document)); File.WriteAllText(iniPath, changed);
            Call(type, subject, "ReadFiles", root, 7001, created, "pal98-classic-v6-v1");
            Check(error() != null && digest() == first && caption() != "甄吴强公开赛" && facts()["config.slot.BattleAtWill"] == "1", "In-process edits retain complete startup evidence and request restart");
            Call(type, subject, "ReadFiles", root, 7002, created, "pal98-classic-v6-v1");
            Check(error() == null && digest() != first && caption() == "封面文字刷新" && facts()["config.slot.BattleAtWill"] == "0", "New process picks up changed local fallback with a new configuration ID");
            var wire = new Dictionary<string,string>(facts()) {{"family", "sdlpal-classic98"}};
            Check((bool)Call(helper, null, "ValidFacts", wire), "Complete SDL evidence validates in the timer contract");
            wire.Remove("config.slot.Hero"); Check(!(bool)Call(helper, null, "ValidFacts", wire), "Missing hero cannot masquerade as complete configuration");
            string tampered = changed.Replace("\nSoloArt=0\n", "\nSoloArt=1\n"); document["effective_ini"] = tampered;
            File.WriteAllText(selected, json.Serialize(document)); File.WriteAllText(iniPath, tampered);
            string before = digest(); Call(type, subject, "ReadFiles", root, 7002, created, "pal98-classic-v6-v1");
            Check(error() != null && digest() == before, "Changing an online-defined value is rejected without clearing prior evidence");
            File.WriteAllText(selected, "{\"active\":false}");
            File.WriteAllText(iniPath, "[Challenge]\nSchemaVersion=1\nHero=li-xiaoyao\n");
            File.WriteAllText(Path.Combine(root,"config.ini"), "[Gameplay]\nSteal99=1\n");
            Call(type, subject, "ReadFiles", root, 7003, created, "geshi-easy-v1");
            coreType.GetField("activeProfile", All).SetValue(core, "geshi-easy-v1");
            Check(caption() == "隔世追凶-简单", "New local process restores content name without old challenge");
            Check(error() == null && facts()["config.slot.Steal99"] == "1" && facts()["config.slot.AutoCollect"] == "1" && facts()["config.slot.SpiritShop"] == "1", "Old local files publish explicit loader fallback values");
            Check(facts().Keys.Count(k => k.StartsWith("config.slot.")) == 83, "Local play also includes all41 actual configuration slots");
            Console.WriteLine("PASS " + checks + " effective configuration checks"); return 0;
        } catch (Exception error) {Console.Error.WriteLine(error); return 1;}
    }
}
