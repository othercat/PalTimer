using HFrame.ENT;
using Pal98Timer;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using System.Threading;
using System.Windows.Forms;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2")]

// The success-path restore body is exercised without its optional PAL attach
// probe. Policy is checked with the real category before calling this body.
// Rejection tests below use the unmodified public and relay entry points.
internal sealed class OfflineRestoreCore : 仙剑98柔情DX9
{
    internal int Expected;
    internal OfflineRestoreCore() : base(null) { }
    protected override int TimingModeMs { get { return Expected; } }
}
internal sealed class EmptySnapshotProvider<T> { public T Get() { return default(T); } }

// Delay terminal bookkeeping so an accidental Start -> completed Checking -> Stop
// cycle is observable without depending on CPU speed or wall-clock granularity.
internal sealed class CompletedPal98Core : 仙剑98柔情
{
    internal int EndCalls;
    internal CompletedPal98Core(GForm form) : base(form) { }
    protected override void OnCheckPointEnd() { ++EndCalls; Thread.Sleep(2); base.OnCheckPointEnd(); }
}
internal sealed class CompletedDx9Core : 仙剑98柔情DX9
{
    internal int EndCalls;
    internal CompletedDx9Core(GForm form) : base(form) { }
    protected override void OnCheckPointEnd() { ++EndCalls; Thread.Sleep(2); base.OnCheckPointEnd(); }
}
internal sealed class CompletedAutomaticCore : Pal98Dx9Automatic
{
    internal int EndCalls;
    internal CompletedAutomaticCore(GForm form) : base(form) { }
    protected override void OnCheckPointEnd() { ++EndCalls; Thread.Sleep(2); base.OnCheckPointEnd(); }
}
internal sealed class CompletedUnhappyCore : 仙剑98柔情不欢乐模式
{
    internal int EndCalls;
    internal CompletedUnhappyCore(GForm form) : base(form) { }
    protected override void OnCheckPointEnd() { ++EndCalls; Thread.Sleep(2); base.OnCheckPointEnd(); }
}

internal static class V165TimingBehavior
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Assembly Product = typeof(TimerCore).Assembly;
    static readonly Type Dx9 = typeof(仙剑98柔情DX9);
    static readonly Type Reader = Product.GetType("Pal98Timer.TimingModeReader", true);
    static readonly Type Category = Product.GetType("Pal98Timer.Dx9TimingCategory", true);
    static Process Host;
    static long Creation;
    static MemoryMappedViewAccessor View;
    static int Assertions, Passed, Failed;
    static string Root, Repo;
    static readonly List<string> Failures = new List<string>();

    static void Check(bool value, string message) { ++Assertions; if (!value) throw new Exception(message); }
    static object Call(object target, string name, params object[] args)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        { var method = type.GetMethod(name, Instance | BindingFlags.DeclaredOnly); if (method != null) return method.Invoke(target, args); }
        throw new MissingMethodException(name);
    }
    static object Field(object target, string name)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        { var field = type.GetField(name, Instance | BindingFlags.DeclaredOnly); if (field != null) return field.GetValue(target); }
        throw new MissingFieldException(name);
    }
    static void Set(object target, string name, object value)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        { var field = type.GetField(name, Instance | BindingFlags.DeclaredOnly); if (field != null) { field.SetValue(target, value); return; } }
        throw new MissingFieldException(name);
    }
    static Exception Unwrap(Exception ex) { while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException; return ex; }
    static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (Exception ex) { ex = Unwrap(ex); Check(ex is InvalidDataException || ex is InvalidOperationException, reason + ": unexpected " + ex.GetType()); return; }
        Check(false, reason + ": accepted");
    }
    static void Scenario(string name, Action action)
    {
        string directory = Path.Combine(Root, name); Directory.CreateDirectory(directory); Directory.SetCurrentDirectory(directory);
        // Product settings now follow the executable installation, not CWD.
        // Bind each offline scenario to its own installation so earlier saved
        // best lines cannot leak into another prediction/storage scenario.
        var settingsType = Product.GetType("Pal98Timer.TimerUserSettings", true);
        var store = Activator.CreateInstance(Product.GetType("Pal98Timer.TimerSettingsStore", true), Static | Instance,
            null, new object[] { directory, Path.Combine(directory, "isolated-user"), null }, null);
        settingsType.GetField("store", Static).SetValue(null, store);
        settingsType.GetMethod("ClearPathCache", Static).Invoke(null, null);
        int before = Assertions;
        try { action(); ++Passed; Console.WriteLine("PASS " + name + " (" + (Assertions - before) + " assertions)"); }
        catch (Exception ex) { ex = Unwrap(ex); ++Failed; Failures.Add(name + ": " + ex.Message); Console.WriteLine("FAIL " + name + ": " + ex.Message + "\n" + ex.StackTrace); }
    }
    static void Put(byte[] bytes, int offset, byte[] value) { Buffer.BlockCopy(value, 0, bytes, offset, value.Length); }
    static void Text(byte[] bytes, int offset, string value) { Put(bytes, offset, Encoding.UTF8.GetBytes(value)); }
    static byte[] Bytes(int fade, int speed, bool official, string id = "pal98fix-classic-v5", string version = "1.0.0", string hash = null, string name = "原版速通v5包")
    {
        var bytes = new byte[592];
        Put(bytes, 0, BitConverter.GetBytes(0x324D5450u)); Put(bytes, 4, BitConverter.GetBytes((ushort)2));
        Put(bytes, 6, BitConverter.GetBytes((ushort)592)); Put(bytes, 8, BitConverter.GetBytes(Host.Id));
        Put(bytes, 12, BitConverter.GetBytes(fade)); Put(bytes, 16, BitConverter.GetBytes(Creation));
        Put(bytes, 24, BitConverter.GetBytes(0x01060500u)); Put(bytes, 28, BitConverter.GetBytes(speed));
        Put(bytes, 32, BitConverter.GetBytes(official ? 1 : 2));
        Text(bytes, 40, id); Text(bytes, 200, version); Text(bytes, 264, hash ?? new string('a', 64)); Text(bytes, 329, name);
        return bytes;
    }
    static object Decode(byte[] bytes, int? pid = null, long? creation = null)
    { return Reader.GetMethod("DecodeV2", Static).Invoke(null, new object[] { bytes, pid ?? Host.Id, creation ?? Creation }); }
    static object Mode(int fade, int speed, bool official, string id = "pal98fix-classic-v5", string version = "1.0.0", string hash = null, string name = "原版速通v5包")
    { return Decode(Bytes(fade, speed, official, id, version, hash, name)); }
    static void Attach(TimerCore core, object mode)
    {
        Check(mode != null, "Harness requires valid decoded mode");
        byte[] bytes = Bytes((int)Field(mode,"FadeMilliseconds"), (int)Field(mode,"MapSpeedTicks"),
            (bool)Field(mode,"OfficialSpeedrun"), (string)Field(mode,"ContentId"), (string)Field(mode,"ContentVersion"),
            (string)Field(mode,"ContentHash"), (string)Field(mode,"DisplayName"));
        View.WriteArray(0,bytes,0,bytes.Length);
        Call(Field(core,"paletteFadeMode"),"Read",new object[]{null});
        Set(core,"PalProcess",Host); Set(core,"lastConfirmedTimingMode",mode); Set(core,"PID",Host.Id); Set(core,"DX9Version","1.65");
    }
    static TimerCore Core(int index)
    {
        TimerCore core = index == 0 ? (TimerCore)new 仙剑98柔情DX9(null) : index == 1 ? new Pal98Dx9Fast800(null) : (TimerCore)new Pal98Dx9Fast800Speed(null);
        Call(core,"InitCheckPoints"); return core;
    }
    static int Fade(int index) { return index == 0 ? 1200 : 800; }
    static int Speed(int index) { return index == 2 ? 9 : 10; }
    static string Label(int fade,int speed) { return (fade==1200?"1.2秒":"0.8秒")+(speed==9?"&快走速":""); }
    static string Error(int expected,int speed,object actual)
    { return (string)Category.GetMethod("RuntimeError",Static).Invoke(null,new[]{(object)expected,speed,actual}); }
    static void Validate(string core,int fade,HObj record,object actual)
    { Category.GetMethod("ValidateImport",Static).Invoke(null,new[]{(object)core,fade,record,actual,Type.Missing}); }
    static HObj Record(TimerCore core,object mode) { Attach(core,mode); return new HObj(core.GetRStr()); }
    static PTimer Watch(TimerCore core) { return (PTimer)Field(core,"MT"); }
    static HObj Clone(HObj record) { return new HObj(record.ToJson()); }
    static object Snapshot(TimerCore core)
    {
        object previous=Field(core,"form"); Set(core,"form",FormatterServices.GetUninitializedObject(typeof(GForm)));
        try { return Call(core,"CreateDx9OverlaySnapshot"); } finally { Set(core,"form",previous); }
    }

    static void CompletedMainWatch()
    {
        bool sounds=SoundConfig.ins.GlobalEnabled;
        SoundConfig.ins.GlobalEnabled=false;
        try
        {
            foreach(int kind in new[]{0,1,2,3}) foreach(int route in new[]{0,1,2})
            {
                var form=(GForm)FormatterServices.GetUninitializedObject(typeof(GForm));
                form.IsNonSequentialCheck=route!=0;
                TimerCore core=kind==0?(TimerCore)new CompletedPal98Core(form):
                    kind==1?(TimerCore)new CompletedDx9Core(form):kind==2?(TimerCore)new CompletedUnhappyCore(form):new CompletedAutomaticCore(form);
                Set(form,"core",core);
                if(kind==1||kind==3) Attach(core,Mode(1200,10,true));
                bool[] ready={false,false,false}; int checks=0;
                Action initialize=delegate {
                    core.CheckPoints=Enumerable.Range(0,3).Select(index=>new CheckPoint(index,
                        new CheckPointNewer{Name="fixture-"+index,BestTS=TimeSpan.FromMinutes(index+1)}) {
                            Check=delegate { ++checks; return ready[index]; }
                        }).ToList();
                    Set(core,"_CurrentStep",-1);
                };
                initialize();
                var watch=Watch(core);watch.SetTS(TimeSpan.FromMinutes(2));
                Call(core,"StartAndCheckMainTimer");
                Check(watch.IsRunning&&core.CurrentStep==0,"Unfinished route starts and checks "+kind+"/"+route);
                watch.Stop();var paused=watch.CurrentTS;Thread.Sleep(3);
                Check(watch.CurrentTS==paused,"Existing stop/pause remains stable");
                if(route==2)
                {
                    ready[2]=true;Call(core,"StartAndCheckMainTimer");
                    Check(core.CheckPoints[0].Status==CheckPointStatus.AutoSkipped,"Nonsequential final jump preserved");
                }
                else for(int index=0;index<3;++index){ready[index]=true;Call(core,"StartAndCheckMainTimer");}
                Check(core.CurrentStep==3&&!watch.IsRunning,"Final route stops "+kind+"/"+route);
                Check((int)Field(core,"EndCalls")==1,"Terminal callback called once");
                var ended=core.GetMainWatch();var split=core.CheckPoints[2].Current;int endedChecks=checks;
                Check(ended>split,"Final bookkeeping delay must not be rewritten into split time");
                string jsonTime=new HObj(core.GetRStr()).GetValue<string>("Current");
                string overlay=kind==1?(string)Field(Snapshot(core),"MainTimer"):null;
                for(int n=0;n<4096;++n)Call(core,"StartAndCheckMainTimer");
                Check(core.GetMainWatch()==ended&&core.CheckPoints[2].Current==split,"Main and final split separately frozen");
                Check(!watch.IsRunning&&checks==endedChecks&&(int)Field(core,"EndCalls")==1,"Completed polling performs no route or finish work");
                Check(new HObj(core.GetRStr()).GetValue<string>("Current")==jsonTime,"Exported main time frozen");
                if(kind==1)Check((string)Field(Snapshot(core),"MainTimer")==overlay,"OBS main time frozen");
                core.SetTS(ended+TimeSpan.FromSeconds(7));var adjusted=core.GetMainWatch();
                Call(core,"StartAndCheckMainTimer");
                Check(core.GetMainWatch()==adjusted&&core.CheckPoints[2].Current==split,"Completed manual adjustment preserves separate split");
                ready[1]=ready[2]=false;core.Jump(1);Call(core,"StartAndCheckMainTimer");
                Check(watch.IsRunning&&core.CurrentStep==1,"Jump back reopens route");watch.Stop();
                core.Reset();initialize();ready[0]=ready[1]=ready[2]=false;
                Check(core.GetMainWatch()==TimeSpan.Zero&&!(bool)Field(core,"_hasCallPointEnd"),"Reset clears time and one-run end flag");
                if(kind==1||kind==3)Attach(core,Mode(1200,10,true));
                Call(core,"StartAndCheckMainTimer");Check(watch.IsRunning&&core.CurrentStep==0,"Reset can start a new run");watch.Stop();
            }

            // Restore through the existing relay body after validating the real
            // category, without its optional live-PAL attachment probe.
            var mode=Mode(1200,10,true);var source=Core(0);Attach(source,mode);
            Watch(source).SetTS(TimeSpan.FromMilliseconds(125999));
            source.CheckPoints.Last().Current=TimeSpan.FromMilliseconds(125321);
            Set(source,"_CurrentStep",source.CheckPoints.Count);
            var imported=new HObj(source.GetRStr());
            var restored=new OfflineRestoreCore();Call(restored,"InitCheckPoints");Attach(restored,mode);
            var restoredForm=(GForm)FormatterServices.GetUninitializedObject(typeof(GForm));
            Set(restored,"form",restoredForm);Set(restoredForm,"core",restored);
            Validate(restored.CoreName,1200,imported,mode);
            restored.SetTimerFromString(imported.ToJson());restored.Expected=1200;
            for(int n=0;n<4096;++n)Call(restored,"StartAndCheckMainTimer");
            Check(restored.GetMainWatch()==TimeSpan.FromMilliseconds(125999),"Completed relay main time preserved exactly");
            Check(restored.CheckPoints.Last().Current==TimeSpan.FromMilliseconds(125321),"Completed relay retains distinct final split");
            Check(!Watch(restored).IsRunning&&restored.CurrentStep==restored.CheckPoints.Count,"Completed relay remains stopped");
            foreach(var point in restored.CheckPoints)point.Check=delegate{return false;};
            restored.Jump(0);Call(restored,"StartAndCheckMainTimer");
            Check(Watch(restored).IsRunning&&restored.CurrentStep==0,"Restored completed route can jump back and resume");
            Watch(restored).Stop();
        }
        finally { SoundConfig.ins.GlobalEnabled=sounds; }
    }

    static void SnapshotContract()
    {
        foreach(bool official in new[]{true,false}) foreach(int fade in new[]{1200,800}) foreach(int speed in new[]{10,9})
        {
            object mode=Decode(Bytes(fade,speed,official)); bool valid=!official||fade==800||speed==10;
            Check((mode!=null)==valid,"Mode contract "+official+"/"+fade+"/"+speed);
            if(mode!=null) Check((int)Field(mode,"FadeMilliseconds")==fade&&(int)Field(mode,"MapSpeedTicks")==speed,"Decoded timing changed");
        }
        var good=Bytes(1200,9,false,"pal98.package.random","1.2.3",new string('B',64),"完全隨機物品&快走速");
        Check((string)Field(Decode(good),"ContentHash")==new string('b',64),"Hash case normalization");
        Check((string)Field(Decode(good),"DisplayName")=="完全隨機物品&快走速","UTF-8 name/ampersand");
        Check(Decode(good,Host.Id+1)==null,"Foreign PID"); Check(Decode(good,creation:Creation+1)==null,"PID reuse/creation time");
        Check(Decode(null)==null&&Decode(new byte[591])==null&&Decode(new byte[593])==null,"Fixed mapping size");
        foreach(int offset in new[]{0,4,6,8,12,16,24,28,32})
        { var bad=(byte[])good.Clone(); Array.Clear(bad,offset,offset==4||offset==6?2:4); Check(Decode(bad)==null,"Invalid header field "+offset); }
        foreach(int speed in new[]{0,7,8,11,-1})
        { var bad=(byte[])good.Clone(); Put(bad,28,BitConverter.GetBytes(speed)); Check(Decode(bad)==null,"Unsupported walking speed "+speed); }
        foreach(int offset in new[]{36,199,263,328,584,585,591})
        { var bad=(byte[])good.Clone(); bad[offset]=1; Check(Decode(bad)==null,"Reserved/string padding "+offset); }
        foreach(int offset in new[]{40,264,329})
        { var bad=(byte[])good.Clone(); bad[offset]=0; Check(Decode(bad)==null,"Missing required identity text "+offset); }
        var utf8=(byte[])good.Clone();utf8[329]=0xff;Check(Decode(utf8)==null,"Invalid UTF-8");
        var hash=(byte[])good.Clone();hash[264]=(byte)'g';Check(Decode(hash)==null,"Non-hex hash");
        Check(Decode(new byte[32])==null,"V1 cannot be decoded as V2");
    }
    static void LiveReader()
    {
        object reader=Activator.CreateInstance(Reader,true);var good=Bytes(800,9,false,"pal98.package.random");
        View.WriteArray(0,good,0,good.Length);Check(Call(reader,"Read",Host)!=null,"Read host-bound mapping");
        var bad=(byte[])good.Clone();Put(bad,8,BitConverter.GetBytes(Host.Id+1));View.WriteArray(0,bad,0,bad.Length);Set(reader,"nextRetry",0L);
        Check(Call(reader,"Read",Host)==null,"Invalid update clears cached identity");
        View.WriteArray(0,good,0,good.Length);Call(reader,"Read",new object[]{null});
        Check(Call(reader,"Read",Host)!=null,"Detach/reattach refreshes mode");Check(Call(reader,"Read",new object[]{null})==null,"Detach clears mode");
        View.WriteArray(0,new byte[592],0,592);
        using(var oldTiming=MemoryMappedFile.CreateNew("Local\\PAL98.TimingMode.v1."+Host.Id,32))
        using(var oldFade=MemoryMappedFile.CreateNew("Local\\PAL98.PaletteFadeMode.v1."+Host.Id,32))
        using(var oldView=oldTiming.CreateViewAccessor())
        {
            var old=new byte[32];Put(old,0,BitConverter.GetBytes(0x314D5450u));Put(old,4,BitConverter.GetBytes((ushort)1));
            Put(old,6,BitConverter.GetBytes((ushort)32));Put(old,8,BitConverter.GetBytes(Host.Id));Put(old,12,BitConverter.GetBytes(800));
            Put(old,16,BitConverter.GetBytes(Creation));Put(old,24,BitConverter.GetBytes(0x01060300u));Put(old,28,BitConverter.GetBytes(9));oldView.WriteArray(0,old,0,32);
            Check(Call(reader,"Read",Host)==null,"Old interface fallback forbidden");
            object legacy=Reader.GetMethod("Decode",Static).Invoke(null,new object[]{old,Host.Id,Creation});
            Check(Error(800,9,legacy).Length!=0,"Legacy mode lacks content proof");
        }
    }
    static void CategoryMatrix()
    {
        for(int selected=0;selected<3;++selected)
        {
            for(int actual=0;actual<3;++actual)
                Check((Error(Fade(selected),Speed(selected),Mode(Fade(actual),Speed(actual),true)).Length==0)==(selected==actual),"Three formal categories strict");
            foreach(int fade in new[]{1200,800})foreach(int speed in new[]{10,9})
                Check(Error(Fade(selected),Speed(selected),Mode(fade,speed,false,"pal98.package.random")).Length==0,"Non-speedrun combination allowed");
            Check(Error(Fade(selected),Speed(selected),null).Length!=0,"Unknown mode pauses");
        }
        Check(Error(0,0,null)=="","Other legacy cores unchanged");
        Check(TimerCore.GetAllCores().Contains("Pal98Dx9Fast800Speed"),"Third established core exists");
        Check(!TimerCore.GetAllCores().Any(n=>n.Contains("1200Speed")||n.Contains("NonSpeedrun")),"No new core/timeline");
        Check(!TimerCore.GetAllCores().Any(n=>n.Contains("Hunqian")||n.Contains("魂牵")),"Hunqian story core retired");
        Check(!TimerCore.GetAllCores().Any(n=>n.Contains("Dream220Visible")),"DX9 Dream core retired");
        Check(TimerCore.GetAllCores().Contains("梦幻22"),"Independent SDL Dream core retained");
    }
    static void CrossConfigurationRestore(TimerCore target,int category,object actual,HObj incoming,string name)
    {
        Attach(target,actual);
        Reject(()=>Validate(target.CoreName,Fade(category),incoming,actual),name+" score category remains distinct");
        var form=(GForm)FormatterServices.GetUninitializedObject(typeof(GForm));Set(form,"core",target);Set(target,"form",form);
        long sequence=target.ScoreRunSequence;
        ((仙剑98柔情DX9)target).SetTimerFromString(incoming.ToJson());
        Check(target.ScoreRunSequence>sequence && target.GetMainWatch()==TimerCore.ConvertTimeSpan(incoming.GetValue<string>("Current")),name+" restores donor clock");
        Check(target.CurrentStep==incoming.GetValue<int>("Step") && (bool)Field(target,"competitionImportedRun"),name+" restores checkpoint without verified run");
        Check(!new HObj(target.GetRStr()).GetValue<bool>("TimingRulesVerified"),name+" export remains unverified");
        var malformed=Clone(incoming);malformed["Step"]=99;
        var times=target.CheckPoints.Select(p=>p.Current).ToArray();sequence=target.ScoreRunSequence;
        TimeSpan watch=target.GetMainWatch();int step=target.CurrentStep;
        Reject(()=>((仙剑98柔情DX9)target).SetTimerFromString(malformed.ToJson()),name+" malformed public restore");
        Check(sequence==target.ScoreRunSequence&&watch==target.GetMainWatch()&&step==target.CurrentStep&&target.CheckPoints.Select(p=>p.Current).SequenceEqual(times),name+" malformed state preserved");
        string rpg=Path.GetFullPath("1.RPG"),sidecar=Path.GetFullPath("1.RPG.metadata.json");
        File.WriteAllText(rpg,"save-sentinel");File.WriteAllText(sidecar,"sidecar-sentinel");
        Set(target,"WillCopyRPG","copy-sentinel");Set(target,"LoadedSrpgRequiresGameRestart",true);
        using(var file=File.Create("rejected.bin"))new BinaryFormatter().Serialize(file,new SRPGobj{TimerStr=malformed.ToJson(),RPG=new byte[]{9,8,7}});
        Reject(()=>Call(target,"LoadGame","rejected.bin",rpg),name+" malformed relay restore");
        Check(File.ReadAllText(rpg)=="save-sentinel"&&File.ReadAllText(sidecar)=="sidecar-sentinel",name+" save/sidecar preserved");
        Check((string)Field(target,"WillCopyRPG")=="copy-sentinel"&&(bool)Field(target,"LoadedSrpgRequiresGameRestart"),name+" pending relay state preserved");
        Check(sequence==target.ScoreRunSequence&&target.CheckPoints.Select(p=>p.Current).SequenceEqual(times),name+" malformed relay preserves timer");
    }
    static void CrossImports()
    {
        var cores=Enumerable.Range(0,3).Select(Core).ToArray();
        var modes=Enumerable.Range(0,3).Select(i=>Mode(Fade(i),Speed(i),true)).ToArray();
        var records=Enumerable.Range(0,3).Select(i=>Record(cores[i],modes[i])).ToArray();
        for(int target=0;target<3;++target)for(int from=0;from<3;++from)
            if(target==from){Validate(cores[target].CoreName,Fade(target),records[from],modes[target]);Check(true,"Same category accepted");}
            else CrossConfigurationRestore(cores[target],target,modes[target],records[from],"formal-"+from+"-to-"+target);
    }
    static void ContentImports()
    {
        TimerCore core=Core(0);
        var variants=new[]{Mode(1200,9,false,"pal98.package.random"),Mode(1200,9,false,"pal98.package.wuqiang"),
            Mode(1200,9,false,"pal98.package.random","2.0.0"),Mode(1200,9,false,"pal98.package.random",hash:new string('b',64))};
        var source=Record(core,variants[0]);
        for(int i=1;i<variants.Length;++i)CrossConfigurationRestore(core,0,variants[i],source,"content-change-"+i);
        var formal=Mode(1200,10,true);var formalRecord=Record(core,formal);
        CrossConfigurationRestore(core,0,Mode(1200,10,true,"pal98fix-classic-v4"),formalRecord,"formal-content-change");
        var modes=new[]{Mode(1200,10,false,"pal98.package.random"),Mode(1200,9,false,"pal98.package.random"),Mode(800,10,false,"pal98.package.random"),Mode(800,9,false,"pal98.package.random")};
        var records=modes.Select(m=>Record(core,m)).ToArray();
        for(int target=0;target<4;++target)for(int from=0;from<4;++from)
            if(target!=from)CrossConfigurationRestore(core,0,modes[target],records[from],"nonformal-mode-"+from+"-to-"+target);
        foreach(string key in new[]{"TimingRulesVerified","ReferenceTimeline","TimingValidationError","ContentHash","OfficialSpeedrun"})
        {
            var invalid=Clone(source);
            if(key=="TimingValidationError")invalid[key]="unconfirmed";else if(key=="ContentHash")invalid.Remove(key);else invalid[key]=key!="TimingRulesVerified";
            CrossConfigurationRestore(core,0,variants[0],invalid,"invalid-"+key);
        }
    }
    static void RunIdentity()
    {
        foreach(object next in new[]{Mode(800,10,false,"pal98.package.a"),Mode(1200,9,false,"pal98.package.b"),
            Mode(1200,9,false,"pal98.package.a","2.0.0"),Mode(1200,9,false,"pal98.package.a",hash:new string('b',64))})
        {
            var core=Core(0);var original=Mode(1200,9,false,"pal98.package.a");
            Attach(core,original);Check(core.GetScoreValidationError()=="","Initial mode accepted");
            Watch(core).SetTS(TimeSpan.FromSeconds(5));Check(core.GetScoreValidationError()=="","Started mode captured");
            Attach(core,next);Check(core.GetScoreValidationError().Contains("重置"),"Run change must latch invalidation");
            Attach(core,original);Check(core.GetScoreValidationError().Contains("重置"),"Reverting does not undo invalidation");
            Reject(()=>core.SaveBest(),"Invalidated SaveBest");Reject(()=>core.ForCloudBigData(),"Invalidated cloud export");
            core.Reset();Attach(core,next);Check(core.GetScoreValidationError()=="","Reset clears invalidation");
        }
        var unchanged=Core(0);var a=Mode(1200,9,false,"pal98.package.a");Attach(unchanged,a);unchanged.GetScoreValidationError();
        Attach(unchanged,Mode(800,10,false,"pal98.package.b"));Check(unchanged.GetScoreValidationError()=="","Pre-start change allowed");
        Watch(unchanged).SetTS(TimeSpan.FromSeconds(7));unchanged.GetScoreValidationError();
        Set(unchanged,"PalProcess",null);Set(unchanged,"lastConfirmedTimingMode",null);
        Check(unchanged.GetScoreValidationError().Contains("待确认"),"Unknown runtime pauses");
        Attach(unchanged,Mode(800,10,false,"pal98.package.b"));Check(unchanged.GetScoreValidationError()=="","Unknown is not proof of category change");
    }
    static void LegacyRecords()
    {
        var mode=Mode(1200,10,true);var core=Core(0);var legacy=Record(core,mode);
        foreach(string key in new[]{"TimingRulesVersion","MapSpeedTicks","TimingMapSpeedTicks","TimingRulesVerified","ContentId","ContentVersion","ContentHash","ContentDisplayName","OfficialSpeedrun","LeaderboardCategory","TimerCore","TimingModeMs","PaletteFadeModeMs"})legacy.Remove(key);
        Validate("PAL98DX9",1200,legacy,mode);
        Reject(()=>Validate("PAL98DX9_800",800,legacy,Mode(800,10,true)),"Untagged legacy stays classic");
        Reject(()=>Validate("PAL98DX9_800_SPEED",800,legacy,Mode(800,9,true)),"Legacy never becomes fast walking");
        Reject(()=>Validate("PAL98DX9",1200,legacy,Mode(1200,10,false,"pal98.package.random")),"Legacy not transferred to other content");
        var fast=Core(1);var fastMode=Mode(800,10,true);var oldFast=Record(fast,fastMode);
        foreach(string key in new[]{"TimingRulesVersion","MapSpeedTicks","TimingMapSpeedTicks","TimingRulesVerified"})oldFast.Remove(key);
        Validate(fast.CoreName,800,oldFast,fastMode);
        Reject(()=>Validate("PAL98DX9_800_SPEED",800,oldFast,Mode(800,9,true)),"Old 0.8 line stays separate");
        var restore=new OfflineRestoreCore();Call(restore,"InitCheckPoints");Attach(restore,mode);
        restore.SetTimerFromString(legacy.ToJson());restore.Expected=1200;
        Check(restore.GetScoreValidationError().Contains("本地参考"),"Restored history is unverified");
        Check(!new HObj(restore.GetRStr()).GetValue<bool>("TimingRulesVerified"),"Re-export cannot verify legacy proof");
        Reject(()=>restore.SaveBest(),"Restored history is not a new valid score");
        restore.Reset();Attach(restore,mode);Check(restore.GetScoreValidationError()=="","Reset allows new verified run");
        var oldEight=Record(Core(2),Mode(800,9,true));oldEight["TimingRulesVersion"]=1;oldEight["MapSpeedTicks"]=8;oldEight["TimingMapSpeedTicks"]=8;
        for(int i=0;i<3;++i)Reject(()=>Validate(Core(i).CoreName,Fade(i),oldEight,Mode(Fade(i),Speed(i),true)),"Old 8-tick records not converted");
    }
    static void AutomaticLocalTiming()
    {
        Func<Pal98Dx9Automatic> create=()=> {
            var form=(GForm)FormatterServices.GetUninitializedObject(typeof(GForm));
            var core=new Pal98Dx9Automatic(form);Call(core,"InitCheckPoints");Set(form,"core",core);
            core.CheckPoints=new List<CheckPoint> { new CheckPoint(0,new CheckPointNewer{Name="local-clock",BestTS=TimeSpan.FromSeconds(60)}) {Check=()=>false} };
            return core;
        };
        foreach(bool official in new[]{false,true}) foreach(int fade in new[]{1200,800}) foreach(int speed in new[]{10,9}) {
            // 1.2s/fast is deliberately unsupported by the official contract:
            // the resulting missing frame must still allow automatic timing.
            var core=create();var mode=Mode(fade,speed,official);
            if(mode!=null)Attach(core,mode);
            Check(!(bool)Call(core,"ApplyTimingValidationPause"),"Automatic combinations do not gate the first local tick");
            Call(core,"OnGameplayStarting");Call(core,"StartAndCheckMainTimer");
            var before=Watch(core).CurrentTSOnly;Thread.Sleep(4);
            Check(!(bool)Call(core,"ApplyTimingValidationPause")&&Watch(core).IsRunning&&Watch(core).CurrentTSOnly>before,
                "Automatic clock advances regardless of classification "+official+"/"+fade+"/"+speed);
            Call(core,"StartAndCheckMainTimer");Check(core.CurrentStep==0&&core.CheckPoints[0].Current>TimeSpan.Zero,"Unclassified local checkpoint time advances");
            Watch(core).Stop();core.Unload();
        }
        foreach(bool missingAtStart in new[]{true,false}) {
            var core=create();var mode=Mode(1200,10,true);
            if(!missingAtStart)Attach(core,mode);
            Call(core,"StartAndCheckMainTimer");
            if(!missingAtStart) { Check(core.GetScoreValidationError()=="","Known run starts verified");Set(core,"PalProcess",null);Set(core,"lastConfirmedTimingMode",null); }
            Check(!(bool)Call(core,"ApplyTimingValidationPause")&&Watch(core).IsRunning,"Missing evidence never stops the automatic clock");
            Check(core.GetScoreValidationError().Contains("缺少时序证据"),"Missing timed interval is remembered");
            Attach(core,mode);Check(!(bool)Call(core,"ApplyTimingValidationPause")&&core.GetScoreValidationError().Length>0,"Recovered frame cannot certify previous unknown time");
            Check(!new HObj(core.GetRStr()).GetValue<bool>("TimingRulesVerified"),"Recovered export remains unverified");
            var args=new object[]{null,null,0,0,null};Dx9.GetMethod("CaptureCompetitionIdentity",Instance).Invoke(core,args);
            Check(!string.IsNullOrEmpty((string)args[4]),"Recovered online identity still carries validation failure");
            Check(!core.GetGameVersion().Contains("计时暂停")&&core.GetGameVersion().Contains("本地计时可用"),"Automatic title does not claim a classification pause");
            var overlay=Snapshot(core);Check(!(bool)Field(overlay,"IsPaused")&&!((string)Field(overlay,"State")).Contains("计时暂停"),"OBS separates missing identity from actual pause");
            foreach(string field in new[]{"IsPause","IsUIPause","IsInUnCheat"}) {
                Set(core,field,true);overlay=Snapshot(core);Check((bool)Field(overlay,"IsPaused"),"OBS retains real pause: "+field);Set(core,field,false);
            }
            Watch(core).Stop();core.Reset();Attach(core,mode);Check(core.GetScoreValidationError()=="","Explicit reset starts a new verifiable run");core.Unload();
        }
        var changed=create();Attach(changed,Mode(1200,10,false,"content-a"));Call(changed,"StartAndCheckMainTimer");changed.GetScoreValidationError();
        Attach(changed,Mode(800,9,false,"content-b"));Check(!(bool)Call(changed,"ApplyTimingValidationPause")&&Watch(changed).IsRunning,"Content change invalidates classification without stopping local timing");
        Attach(changed,Mode(1200,10,false,"content-a"));Check(changed.GetScoreValidationError().Length>0,"Switching back cannot restore run qualification");Watch(changed).Stop();changed.Unload();
        for(int i=0;i<3;++i) {
            var core=Core(i);Watch(core).Start();
            Check((bool)Call(core,"ApplyTimingValidationPause")&&!Watch(core).IsRunning,"Manual core still pauses on missing identity: "+i);
            core.Reset();Attach(core,Mode(i==0?800:1200,10,true));Watch(core).Start();
            Check((bool)Call(core,"ApplyTimingValidationPause")&&!Watch(core).IsRunning,"Manual core still pauses on selected-category mismatch: "+i);core.Unload();
        }
    }
    static void StorageTransactions()
    {
        foreach (bool official in new[] { true, false }) for (int i = 0; i < 3; ++i)
        {
            var core = Core(i);
            Attach(core, Mode(Fade(i), Speed(i), official));
            var point = core.CheckPoints[0];
            var checker = point.Check;
            string name = point.Name;
            long run = core.ScoreRunSequence;
            point.NickName = "自定义节点" + i;
            point.Current = TimeSpan.FromSeconds(111 + i);
            var item = new GRender.GItem(0, name, TimeSpan.Zero);
            item.Cur = point.Current;
            point.SetUIItem(item);
            string active = "best" + core.CoreName + ".txt";
            int archives = Directory.GetFiles(".", "best" + core.CoreName + "-*.txt").Length;
            bool hadActive = File.Exists(active);
            for (int n = 0; n < 4; ++n) core.SaveBest();
            Check(Directory.GetFiles(".", "best" + core.CoreName + "-*.txt").Length == archives + (hadActive ? 4 : 3),
                "Repeated saves have unique recoverable archives " + i);
            Check(point.Best == point.Current && item.Best == point.Current && item.Name == point.NickName,
                "Successful save immediately refreshes current reference and UI " + i);
            Check(point.Name == name && ReferenceEquals(point.Check, checker) && core.ScoreRunSequence == run,
                "Reference refresh preserves route and run identity " + i);
            var reopened = Core(i);
            Check(reopened.CheckPoints[0].GetNickName() == point.NickName && reopened.CheckPoints[0].Name == name,
                "UTF8 nickname reopens without changing route key " + i);
            byte[] before = File.ReadAllBytes(active);
            TimeSpan reference = point.Best;
            point.Current = TimeSpan.FromSeconds(222 + i);
            Action mustFail = () => {
                bool rejected = false;
                try { core.SaveBest(); }
                catch (IOException) { rejected = true; }
                catch (UnauthorizedAccessException) { rejected = true; }
                Check(rejected, "Failed replacement is reported " + i);
                Check(core.ScoreRunSequence == run && point.Current == TimeSpan.FromSeconds(222 + i) && point.Best == reference,
                    "Failed save retains running time and old reference " + i);
            };
            using (var locked = new FileStream(active, FileMode.Open, FileAccess.Read, FileShare.Read)) mustFail();
            Check(File.ReadAllBytes(active).SequenceEqual(before), "Locked target preserves bytes " + i);
            File.SetAttributes(active, FileAttributes.ReadOnly);
            try { mustFail(); }
            finally { File.SetAttributes(active, FileAttributes.Normal); }
            Check(File.ReadAllBytes(active).SequenceEqual(before), "Read-only target preserves bytes " + i);
            core.SaveBest();
            Check(Core(i).CheckPoints[0].Best == point.Current, "Retry after failure saves the same run " + i);
            using (var editor = new BestEditForm(core.CoreName))
            {
                var row = (BestEditItem)((Panel)Field(editor, "pnMain")).Controls[0];
                ((TextBox)Field(row, "txtDes")).Text = "隨機參考節點";
                ((NumericUpDown)Field(row, "numSec")).Value = 17;
                TimeSpan edited = row.GetValue().BestTS;
                Call(editor, "SaveToTarFile");
                core.RefreshBestReference();
                var editedCore = Core(i);
                Check(editor.Saved && editedCore.CheckPoints[0].Best == edited &&
                    editedCore.CheckPoints[0].GetNickName() == "隨機參考節點", "Reference editor roundtrip " + official + "/" + i);
                Check(core.ScoreRunSequence == run && point.Current == TimeSpan.FromSeconds(222 + i),
                    "Reference edit preserves the running timer " + official + "/" + i);
                var editedData = new HObj(File.ReadAllText(active));
                Check(editedData.GetValue<bool>("ReferenceTimeline") && !editedData.GetValue<bool>("TimingRulesVerified"),
                    "Edited reference is never promoted to a verified run");
                Check(!editor.Visible && !editor.IsHandleCreated, "Editor check does not open a window");
            }
        }
    }

    static void ClearPrediction()
    {
        bool soundEnabled = SoundConfig.ins.GlobalEnabled;
        SoundConfig.ins.GlobalEnabled = false;
        try
        {
            var form = (GForm)FormatterServices.GetUninitializedObject(typeof(GForm));
            var core = new Pal98Dx9Automatic(form);
            core.InitCheckPointsEx();
            var facts = Activator.CreateInstance(Product.GetType("Pal98Timer.GameplaySnapshot"), true);
            facts.GetType().GetProperty("covered").SetValue(facts, true);
            string identity = new string('c', 64);
            Set(facts, "OrdinaryTimelineId", identity);
            Action select = () => {
                Set(core, "referenceReady", false);
                Call(core, "SelectIdentity", facts, false);
                Check(SpinWait.SpinUntil(() => (bool)Field(core, "referenceReady"), 2000), "Reference read completes offline");
            };
            select();
            var data = new HObj(); data["TimelineIdentity"] = identity;
            var points = new HObj();
            for (int i = 0; i < core.CheckPoints.Count; ++i)
            {
                double seconds = i == 0 ? 600 : i == 1 ? 1200 : 1200 + (i - 1) * 2400.0 / (core.CheckPoints.Count - 2);
                var point = new HObj(); point["name"] = core.CheckPoints[i].Name;
                point["des"] = ""; point["time"] = TItem.TimeSpanToFullString(TimeSpan.FromSeconds(seconds)); points.Add(point);
            }
            data["CheckPoints"] = points;
            Directory.CreateDirectory(Path.GetDirectoryName(core.ActiveBestPath));
            File.WriteAllText(core.ActiveBestPath, data.ToJson(), Encoding.UTF8);
            core.RefreshBestReference();
            Check(core.GetWillClearStr() == "01:00:00", "Late automatic reference supplies the finish total before the first node");

            Set(facts, "OrdinaryTimelineId", new string('d', 64)); select();
            core.RefreshBestReference();
            Check(core.GetWillClearStr() == "00:00:00", "A different pre-start timeline cannot retain the previous forecast");
            core.CheckPoints[0].Current = TimeSpan.FromSeconds(15); core.CurrentStep = 1;
            Check(core.GetWillClearStr() == "00:00:00", "Missing finish reference does not present a split delta as a forecast");
            Set(facts, "OrdinaryTimelineId", identity); select();
            Set(core, "_CurrentStep", -1); core.RefreshBestReference();
            Set(core, "frozen", identity);
            Watch(core).SetTS(TimeSpan.FromMinutes(30));
            core.CheckPoints[0].Current = TimeSpan.FromSeconds(615);
            core.CheckPoints[0].Status = CheckPointStatus.Completed; core.CurrentStep = 1;
            Check(core.GetWillClearStr() == "01:00:15", "Fifteen seconds behind adds to the finish total, not 00:00:15");
            core.CheckPoints[1].Current = TimeSpan.FromSeconds(1190);
            core.CheckPoints[1].Status = CheckPointStatus.Completed; core.CurrentStep = 2;
            Check(core.GetWillClearStr() == "00:59:50", "Ten seconds ahead subtracts from the finish total, not zero");

            long run = core.ScoreRunSequence;
            var originalPoints = core.CheckPoints.ToArray();
            var times = core.CheckPoints.Select(p => p.Current).ToArray();
            var statuses = core.CheckPoints.Select(p => p.Status).ToArray();
            var checks = core.CheckPoints.Select(p => p.Check).ToArray();
            TimeSpan span = (TimeSpan)Field(core, "PointSpan"); string action = core.AAction;
            int callbacks = 0; core.OnCurrentStepChanged += step => ++callbacks;
            ((HObj)points.ToList().Last())["time"] = "02:00:00.00";
            File.WriteAllText(core.ActiveBestPath, data.ToJson(), Encoding.UTF8); core.RefreshBestReference();
            Check(core.GetWillClearStr() == "01:59:50", "Reference edit immediately recalculates using the last completed node");
            Check(core.CurrentStep == 2 && Watch(core).CurrentTSOnly == TimeSpan.FromMinutes(30) &&
                core.ScoreRunSequence == run && (string)Field(core, "frozen") == identity, "Prediction refresh preserves clock, step and run identity");
            Check(core.CheckPoints.SequenceEqual(originalPoints) && core.CheckPoints.Select(p => p.Current).SequenceEqual(times) &&
                core.CheckPoints.Select(p => p.Status).SequenceEqual(statuses) && core.CheckPoints.Select(p => p.Check).SequenceEqual(checks),
                "Prediction refresh preserves checkpoint objects, recorded times, statuses and conditions");
            Check(callbacks == 0 && core.AAction == action && (TimeSpan)Field(core, "PointSpan") == span,
                "Reference refresh does not replay node callbacks or change split bookkeeping");

            foreach (TimerCore fixedCore in new TimerCore[] { new 仙剑98柔情(form), new 仙剑98柔情DX9(form), new 仙剑98柔情不欢乐模式(form) })
            {
                fixedCore.InitCheckPointsEx(); TimeSpan total = fixedCore.CheckPoints.Last().Best;
                fixedCore.CheckPoints[0].Current = fixedCore.CheckPoints[0].Best + TimeSpan.FromSeconds(15); fixedCore.CurrentStep = 1;
                Check(total > TimeSpan.Zero && fixedCore.GetWillClearStr() == TimerCore.TimeSpanToStringLite(total + TimeSpan.FromSeconds(15)),
                    "Fixed core retains total plus split delta: " + fixedCore.CoreName);
            }
        }
        finally { SoundConfig.ins.GlobalEnabled = soundEnabled; }
    }

    static void StorageIsolation()
    {
        var cores=Enumerable.Range(0,3).Select(Core).ToArray();
        Check(cores[1].CheckPoints.All(p=>p.Best==TimeSpan.Zero)&&cores[2].CheckPoints.All(p=>p.Best==TimeSpan.Zero),"Fast references start empty");
        for(int i=0;i<3;++i)
        {
            cores[i].CreateBestReferenceIfMissing();
            Check(!new HObj(File.ReadAllText("best"+cores[i].CoreName+".txt")).GetValue<bool>("TimingRulesVerified"),"Offline line is not verified");
            cores[i].CheckPoints[0].Current=TimeSpan.FromSeconds(100+i);Attach(cores[i],Mode(Fade(i),Speed(i),true));cores[i].SaveBest();
            var reopened=Core(i);Check(reopened.CheckPoints[0].Best==TimeSpan.FromSeconds(100+i),"Independent best save/reopen "+i);
        }
        Directory.CreateDirectory("Records");
        File.WriteAllText("Records/old-export.txt", "keep historical export");
        string[] contentIds = { "pal98.package.suiji-v0.1.single.global-skills",
            "pal98.package.suiji-v0.1.single-wuqiang.global-skills", "custom.content.with.optional.mods" };
        int saved = 0;
        foreach(string contentId in contentIds) for(int selected=0;selected<3;++selected)
        foreach(int fade in new[]{1200,800}) foreach(int speed in new[]{10,9})
        {
            var before=cores.ToDictionary(c=>"best"+c.CoreName+".txt",c=>File.ReadAllBytes("best"+c.CoreName+".txt"));
            var core = Core(selected);
            var mode = Mode(fade,speed,false,contentId,name:"非速通内容");
            Attach(core,mode);
            Check(core.GetScoreValidationError()=="", "Any permitted timing mode can save a best line");
            var point = core.CheckPoints[0];
            var checker = point.Check;
            point.Current = TimeSpan.FromSeconds(200 + ++saved);
            point.NickName = "随机玩法节点" + saved;
            long run = core.ScoreRunSequence;
            core.SaveBest();
            string active = "best"+core.CoreName+".txt";
            Check(point.Best==point.Current && core.ScoreRunSequence==run && ReferenceEquals(point.Check,checker),
                "Non-speedrun save refreshes reference without resetting or changing checkpoints");
            foreach(var file in before) if(file.Key!=active)
                Check(File.ReadAllBytes(file.Key).SequenceEqual(file.Value),"Other core remains unchanged "+file.Key);
            var data=new HObj(File.ReadAllText(active));
            Check(data.GetValue<bool>("TimingRulesVerified")&&!data.GetValue<bool>("OfficialSpeedrun"),"Best line retains actual nonformal identity");
            Check(data.GetValue<string>("LeaderboardCategory")=="","No traditional leaderboard");
            Check(data.GetValue<string>("ContentId")==contentId && data.GetValue<int>("PaletteFadeModeMs")==fade &&
                data.GetValue<int>("MapSpeedTicks")==speed,"Actual content and timing metadata retained");
            var reopened = Core(selected);
            Check(reopened.CheckPoints[0].Best==point.Current && reopened.CheckPoints[0].GetNickName()==point.NickName,
                "Non-speedrun best line survives reopen including UTF8 nickname");
            Check(reopened.CheckPoints[0].Current==TimeSpan.Zero && Watch(reopened).CurrentTS==TimeSpan.Zero,
                "Loading reference never imports a running score");
            Attach(reopened,Mode(Fade(selected),Speed(selected),true));
            Check(reopened.GetScoreValidationError()=="", "Reference content cannot change the next run's timing identity");
            Reject(()=>Validate(core.CoreName,Fade(selected),data,Mode(Fade(selected),Speed(selected),true)),
                "Best line does not bypass score import content validation");
        }
        Check(Directory.GetFiles("Records","*.txt").Length==1 && File.ReadAllText("Records/old-export.txt")=="keep historical export",
            "Saving best lines no longer diverts to Records and preserves historical exports");
        string[] relay={"SRPG.bin","SRPG.PAL98DX9_800.bin","SRPG.PAL98DX9_800_SPEED.bin"};
        for(int i=0;i<3;++i)Check((string)Dx9.GetProperty("RelayFileName",Instance).GetValue(cores[i])==relay[i],"Relay identity preserved");
    }
    static void Dx9ReturnToTitle()
    {
        var identity = Product.GetType("Pal98Timer.PalLiveProcessIdentity",true);
        Func<long,object> bind = born => Activator.CreateInstance(identity,Instance,null,
            new object[]{Host.Id,born,Host.MainModule.FileName},CultureInfo.InvariantCulture);
        string name = @"Local\PAL98.ReturnToTitle.v1."+Host.Id+"."+Creation;
        bool created;
        using (var signal = new EventWaitHandle(false,EventResetMode.ManualReset,name,out created))
        {
            Check(created,"isolated title event");
            foreach (var core in new 仙剑98柔情DX9[]{new 仙剑98柔情DX9(null),new Pal98Dx9Automatic(null),
                new Pal98Dx9Fast800(null),new Pal98Dx9Fast800Speed(null)})
            {
                signal.Reset();
                var game=(GameObject)Field(core,"GameObj");
                var main=(PTimer)Field(core,"MT"); var idle=(PTimer)Field(core,"ST");
                core.CheckPoints=Enumerable.Range(0,2).Select(i=>new CheckPoint(i,new CheckPointNewer{Name="title-"+i,BestTS=TimeSpan.FromSeconds(i+1)})).ToList();
                Set(core,"_CurrentStep",1);
                Set(core,"attachedProcessIdentity",bind(Creation));
                Func<bool> ready=()=>(bool)Call(core,"HasStartGame");
                Action observe=()=>Call(core,"UpdatePalRestartIdle",idle,Field(core,"_IsFirstStarted"),Field(core,"_HasGameStart"));
                Check(!ready(),"cold launch waits"); observe(); Check(!idle.IsRunning,"no restart on first launch");
                game.Area=82;Check(ready(),"first save enters gameplay");Set(core,"_IsFirstStarted",true);
                main.SetTS(TimeSpan.FromSeconds(123)); main.Stop();
                game.Area=0;Check(ready(),"zero area alone or cancelled P keeps run");
                signal.Set();Set(core,"attachedProcessIdentity",bind(Creation-1));
                Check(ready(),"stale process creation cannot restart the clock");
                Set(core,"attachedProcessIdentity",bind(Creation));game.Area=82;
                Check(ready(),"event alone cannot pause a live map");
                for(int i=0;i<3;i++) {
                    signal.Set();game.Area=0;
                    Check(!ready() && !(bool)Field(core,"_HasGameStart"),"same-PID P resets only current gameplay readiness");
                    observe();var prior=idle.CurrentTS;Thread.Sleep(16);
                    Check(idle.IsRunning && idle.CurrentTS>prior,"title wait accumulates on restart watch");
                    signal.Reset(); Check(!ready(),"load wait remains idle until an actual scene");
                    Set(core,"IsPause",true);game.Area=82;
                    Check(!ready() && (bool)Field(core,"_HasGameStart"),"F9 holds main when save becomes ready");observe();
                    Check(!idle.IsRunning,"ready map ends idle while F9 remains active");
                    Set(core,"IsPause",false);Check(ready(),"unpause continues the same run");
                    Check(main.CurrentTS==TimeSpan.FromSeconds(123) && core.CurrentStep==1 && (bool)Field(core,"_IsFirstStarted"),
                        "elapsed time, run and checkpoint preserved");
                }
                Set(core,"_CurrentStep",core.CheckPoints.Count);game.Area=0;signal.Set();
                Check(!ready(),"title after finish");observe();Check(!idle.IsRunning,"no restart time after finish");
                core.Unload();
            }
        }
    }
    static void ManualPause()
    {
        foreach (var core in new TimerCore[] { new 仙剑98柔情(null), new 仙剑98柔情DX9(null),
            new 仙剑98柔情不欢乐模式(null), new Pal98Dx9Automatic(null), new Pal98Dx9Fast800(null), new Pal98Dx9Fast800Speed(null) })
        {
            var clock = (Stopwatch)Field(core,"manualWatch");
            Action<bool,bool> pause = (state, player) => Call(core,"ChangePause",state,player);
            Action sample = () => Call(core,"SampleManualPause");
            pause(true,true); Check(!clock.IsRunning,"pre-game F9 excluded");
            Set(core,"_IsFirstStarted",true); Set(core,"_HasGameStart",true);
            sample(); Check(!clock.IsRunning,"pre-game pause must not arm a later game");
            pause(false,true); pause(true,false); sample();
            Check(!clock.IsRunning,"automatic pause excluded");
            pause(false,false); pause(true,true); Thread.Sleep(20);
            Check(clock.IsRunning && clock.ElapsedTicks>0,"manual pause starts");
            Set(core,"_HasGameStart",false); sample();
            long prior=clock.ElapsedTicks; Thread.Sleep(16);
            Check(!clock.IsRunning && clock.ElapsedTicks==prior && core.IsUIPause,"title excluded, pause still selected");
            Set(core,"_HasGameStart",true); sample(); Thread.Sleep(16); pause(false,true);
            Check(!clock.IsRunning && clock.ElapsedTicks>prior,"automatic resume on game entry, manual stop");
            prior=clock.ElapsedTicks;
            pause(true,true); Thread.Sleep(16); pause(false,true);
            Check(clock.ElapsedTicks>prior,"second pause adds time");
            pause(true,true); Set(core,"_hasCallPointEnd",true); sample();
            Check(!clock.IsRunning,"finish stops display");
            Call(core,"AdvanceScoreRunSequence",false);
            Check(!clock.IsRunning && clock.ElapsedTicks==0 && !Watch(core).IsRunning,"reset independent from game timer");
        }
    }
    static void PauseEditor()
    {
        using (var board=new GBoard())
        using (var preview=new Panel { Size=new Size(300,540) })
        using (var restored=new GBoard())
        {
            Call(board,"LoadFromString","OutTimerFill:255,255,255,0");
            Check(board.PauseTimerFill.Color.ToArgb()==Color.Turquoise.ToArgb(),"old themes have independent defaults");
            var renderer=new GRender(preview,true);
            renderer.SetGBoard(board); renderer.SetManualPause("00:01:25");
            renderer.SetSubTimer("123.45s"); renderer.SetOutTimer("00:03:52.20");
            renderer.SetMainTimer(TimeSpan.FromSeconds(173)); renderer.Draw();
            Rectangle cell=(Rectangle)Field(renderer,"rcPauseTimer");
            Check(cell.Left>=((Rectangle)Field(renderer,"rcSubTimer")).Right &&
                cell.Right<=((Rectangle)Field(renderer,"rcOutTimer")).Left,"three distinct clock cells");
            preview.BackgroundImage.Save(Path.Combine(Root,"main-pause.png"), ImageFormat.Png);
            Call(renderer,"OnEditMouseMove",preview,new MouseEventArgs(MouseButtons.None,0,cell.Left+5,cell.Top+5,0));
            var edit=renderer.CurrentEdit;
            Check(edit.Name=="累计暂停","hover selects pause only");
            edit.OnLeftClick(0, c=>Color.CornflowerBlue,null);
            edit.OnRightClick(0, c=>Color.DarkBlue,null);
            edit.OnMiddleClick(0,null,f=>new Font("Consolas",14,FontStyle.Bold));
            edit.OnWheel(1,null,null); edit.OnCtrlWheel(1,null,null);
            renderer.Draw();
            preview.BackgroundImage.Save(Path.Combine(Root,"main-pause-custom.png"), ImageFormat.Png);
            Call(restored,"LoadFromString",board.ToString());
            Check(restored.PauseTimerFill.Color.ToArgb()==Color.CornflowerBlue.ToArgb() &&
                restored.PauseTimerBorder.Color.ToArgb()==Color.DarkBlue.ToArgb() &&
                restored.PauseTimerBorder.Width==4 && restored.PauseTimerFont.Size==15 &&
                restored.PauseTimerFont.Bold && restored.PauseTimerFont.Name=="Consolas","serialized pause style");
            using (var clone=new GBoard(restored)) {
                clone.PauseTimerFill.Color=Color.Red;
                Check(restored.PauseTimerFill.Color.ToArgb()!=Color.Red.ToArgb(),"theme copy owns its resources");
            }
        }
    }
    static void DynamicOverlay()
    {
        var core=Core(0);
        foreach(int step in new[]{0,1,core.CheckPoints.Count-1,core.CheckPoints.Count})
        {
            Set(core,"_CurrentStep",step);
            object[] rows={null,null,null};
            Call(core,"CreateDx9OverlayTimeline",rows);
            Check(!(bool)Field(rows[2],"HasValue"),"no future row");
            Check((bool)Field(rows[0],"HasValue") && (bool)Field(rows[1],"HasValue")== (step>0),"only previous and current");
            if(step<core.CheckPoints.Count) Check((bool)Field(rows[step>0?1:0],"IsCurrent"),"current remains visible");
        }
        Type data=Product.GetType("Pal98Timer.Dx9OverlaySnapshot"),overlay=Product.GetType("Pal98Timer.Dx9OverlayForm");
        var layoutType=Product.GetType("Pal98Timer.Dx9OverlayLayoutSettings");
        Type provider=typeof(EmptySnapshotProvider<>).MakeGenericType(data);
        var callback=Delegate.CreateDelegate(typeof(Func<>).MakeGenericType(data),Activator.CreateInstance(provider),provider.GetMethod("Get"));
        foreach(float fontSize in new[]{9f,18f})
        {
            var layout=layoutType.GetMethod("CreateDefault",Static).Invoke(null,null);
            Set(layout,"FontSize",fontSize);
            using(var window=(Form)Activator.CreateInstance(overlay,Instance,null,new[]{callback,layout},null))
            {
                string title="仙剑奇侠传 98 柔情篇　试炼窟竞速挑战  0.8秒与普通走速  个人最好成绩对照测试";
                var shot=Activator.CreateInstance(data,new object[]{IntPtr.Zero,"Microsoft YaHei UI","00:11:28.34","123.45s","00:12:34.11","蜂0 蜜0 火0 血0 夜0 剑0",3,
                    Timeline("见石碑",false),Timeline("李大娘",true),Timeline("不应显示",false),"已暂停",false,true,title,"","","",-1,"",null,"00:03:42"});
                Set(window,"CurrentSnapshot",shot);
                float height=(float)Call(window,"GetOverlayHeightLogicalPixels"),width=(float)Field(window,"OverlayWidthLogicalPixels");
                Check(Math.Abs(width/height-1.6f)<.02f && width<fontSize*34, "bounded 16:10 capture with long title");
                Check((string)Field(shot,"ManualPauseTime")=="00:03:42","pause duration in snapshot");
                window.ClientSize=new Size((int)Math.Ceiling(width),(int)Math.Ceiling(height));
                using(var bitmap=Render(window,shot)) bitmap.Save(Path.Combine(Root,"OBS-"+fontSize+".png"),ImageFormat.Png);
            }
        }
    }

    static void RestartIdleTiming()
    {
        foreach (TimerCore core in new TimerCore[] {new 仙剑98柔情(null), new 仙剑98柔情DX9(null), new 仙剑98柔情不欢乐模式(null), new Pal98Dx9Automatic(null)})
        {
            var idle = new PTimer(); var main = (PTimer)Field(core,"MT"); main.SetTS(TimeSpan.FromSeconds(12)); main.Stop();
            core.CheckPoints=Enumerable.Range(0,2).Select(i=>new CheckPoint(i,new CheckPointNewer{Name="restart-fixture-"+i,BestTS=TimeSpan.FromSeconds(i+1)})).ToList();
            Set(core,"_CurrentStep",0);
            Action<bool,bool> observe=(started,ready)=>typeof(TimerCore).GetMethod("UpdatePalRestartIdle",Instance).Invoke(core,new object[]{idle,started,ready});
            observe(false,false);Thread.Sleep(10);Check(idle.CurrentTS==TimeSpan.Zero,"first launch is not restart idle");
            observe(true,true);Check(!idle.IsRunning,"active gameplay stops idle");
            observe(true,false);var elapsed=Stopwatch.StartNew();Thread.Sleep(30); // short missing-process interval
            observe(true,false);Thread.Sleep(350); // attached, runtime not ready
            observe(true,false);Thread.Sleep(350); // title / load menu
            observe(true,false);Thread.Sleep(350); // loading wait
            observe(true,true);elapsed.Stop();
            Check(idle.CurrentTS.TotalMilliseconds>=elapsed.Elapsed.TotalMilliseconds-25 && idle.CurrentTS.TotalMilliseconds<elapsed.Elapsed.TotalMilliseconds+50,
                "idle includes short process gap and all initialization/load wait: "+core.CoreName);
            var frozen=idle.CurrentTS;Thread.Sleep(10);observe(true,true);Check(idle.CurrentTS==frozen,"F9/focus pauses in a valid game do not add restart idle");
            Check(main.CurrentTS==TimeSpan.FromSeconds(12),"idle never mutates or combines into main");
            Set(core,"_CurrentStep",core.CheckPoints.Count);observe(true,false);Check(!idle.IsRunning,"post-completion exit cannot start idle");
            Set(core,"_CurrentStep",0);observe(true,false);Check(idle.IsRunning,"jump back to active route resumes restart handling");
            idle.Reset();observe(false,false);Check(idle.CurrentTS==TimeSpan.Zero&&!idle.IsRunning,"reset begins with no idle history");
            // Generation cleanup is real kernel code, not a duplicated policy.
            var declaring=core is Pal98Dx9Automatic ? typeof(仙剑98柔情DX9) : core.GetType();
            declaring.GetField("_HasGameStart",Instance).SetValue(core,true);
            declaring.GetMethod("ClearGameState",Instance).Invoke(core,null);
            Check(!(bool)declaring.GetField("_HasGameStart",Instance).GetValue(core),"new process cannot reuse prior game-start state");
            var kernelIdle = (PTimer)declaring.GetField("ST",Instance).GetValue(core);
            var restartProperty = declaring.GetProperty("RestartMilliseconds",Instance);
            kernelIdle.SetTS(TimeSpan.FromMilliseconds(1234)); kernelIdle.Stop();
            Check((long?)restartProperty.GetValue(core) == 1234,"kernel publishes existing restart milliseconds: " + core.CoreName);
            var record = new HObj(core.GetRStr());
            Check(record.GetValue<long>("RestartMilliseconds") == 1234,"local record carries numeric restart");
            var restore = typeof(TimerCore).GetMethod("RestorePalRestartIdle",Instance);
            foreach (string json in new[]{"{}", "{\"RestartMilliseconds\":null,\"Idle\":\"00:00:00.000\"}", "{\"RestartMilliseconds\":-1}", "{\"Idle\":\"999999999999999999999:00:00\"}"}) {
                restore.Invoke(core,new object[]{kernelIdle,new HObj(json)});
                Check(restartProperty.GetValue(core)==null,"missing/null/invalid restart is not measured zero");
            }
            restore.Invoke(core,new object[]{kernelIdle,new HObj("{\"RestartMilliseconds\":null,\"Idle\":\"00:00:05.000\"}")});
            Check(restartProperty.GetValue(core)==null && kernelIdle.CurrentTSOnly==TimeSpan.FromSeconds(5),"unknown total retains locally observed Idle on restore");
            var partialRecord = new HObj(core.GetRStr());
            Check(partialRecord.ToDic().ContainsKey("RestartMilliseconds") && partialRecord.ToDic()["RestartMilliseconds"]==null && partialRecord.GetValue<string>("Idle")=="00:00:05.000",
                "partial restart exports unknown total and observed local duration separately");
            restore.Invoke(core,new object[]{kernelIdle,new HObj("{\"Idle\":\"00:00:01.234\"}")});
            Check((long?)restartProperty.GetValue(core)==1234,"legacy recorded Idle restores measured value");
            restore.Invoke(core,new object[]{kernelIdle,new HObj("{\"RestartMilliseconds\":90000000,\"Idle\":\"01:00:00.000\"}")});
            Check((long?)restartProperty.GetValue(core)==90000000,"numeric restart does not wrap at 24 hours");
            core.Reset();
            Check((long?)restartProperty.GetValue(core)==0,"real kernel reset restores known zero");
        }
    }
    static void PresentationAndCompletion()
    {
        foreach(string culture in new[]{"zh-CN","zh-TW"})
        {
            Thread.CurrentThread.CurrentUICulture=CultureInfo.GetCultureInfo(culture);
            for(int selected=0;selected<3;++selected)
            {
                var core=Core(selected);Attach(core,Mode(Fade(selected),Speed(selected),true));
                string label=Label(Fade(selected),Speed(selected));
                Check(core.GetGameVersion().EndsWith("-"+label),"Game title includes actual mode");
                var snapshot=Snapshot(core);
                Check((string)Field(snapshot,"TimingModeLabel")==label,"Overlay has no leading hyphen and retains &");
                Check(!((string)Field(snapshot,"State")).Contains(label),"Mode not crowded into state row");
                var record=new HObj(core.GetRStr());
                Check(record.GetValue<string>("DX9Version").EndsWith("-"+label),"Export matches displayed mode");
                Check(record.GetValue<string>("GameVersion")==core.GetGameVersion()&&!record.ToDic().ContainsKey("TournamentDisplayName"),"Export preserves actual identity without retired local lock fields");
                Check(record.GetValue<string>("LeaderboardCategory")==new[]{"PC NewPatch Classic","PC NewPatch Classic-0.8s","PC NewPatch Classic-0.8s+Speed"}[selected],"English leaderboard");
                Watch(core).SetTS(TimeSpan.FromMinutes(30));Watch(core).Stop();Set(core,"PalProcess",null);Set(core,"PID",-1);
                var ended=new HObj(core.ForCloudBigData());
                Check(ended.GetValue<bool>("TimingRulesVerified")&&ended.GetValue<string>("ContentId")=="pal98fix-classic-v5","Ended export retains identity");
                Check(core.GetGameVersion().EndsWith("-"+label),"Completed game retains actual mode");
                Check(ended.GetValue<string>("GameVersion")==core.GetGameVersion()&&!ended.ToDic().ContainsKey("TournamentDisplayName"),"Completed export preserves actual identity without retired local lock fields");
            }
            var nonformal=Core(0);Attach(nonformal,Mode(1200,9,false,"pal98.package.random",name:"完全隨機物品&快走速"));
            Check(nonformal.GetGameVersion()=="98柔情原版 1.65－完全隨機物品&快走速&1.2秒&快走速&"+
                (culture=="zh-TW"?"玩法資訊讀取中":"玩法信息读取中"),"Nonformal caption identifies its runtime content while gameplay facts are pending");
            foreach (string patchVersion in new[]{"1.68", "1.68 r10", "1.68 r11", "1.68 r12", "1.69", "1.69 r12", "1.7.2", "1.7.2.1", "1.72"})
            foreach (int selected in new[]{0,1,2})
            {
                var titleCore=Core(selected); Attach(titleCore,Mode(Fade(selected),Speed(selected),true));
                Set(titleCore,"DX9Version",patchVersion);
                string expected="98柔情原版 "+(patchVersion.StartsWith("1.7.2") ? "1.72" : patchVersion.Split(' ')[0])+"-"+Label(Fade(selected),Speed(selected));
                Check(titleCore.GetGameVersion()==expected,"Caption hides package revision and preserves release and timing mode");
                var titleRecord=new HObj(titleCore.GetRStr());
                Check(titleRecord.GetValue<string>("GameVersion")==expected,"Record uses the same player-facing caption");
                Check(((string)Field(titleCore,"DX9Version"))==patchVersion,"Caption does not rewrite parsed runtime version");
                Set(titleCore,"PalProcess",null);Set(titleCore,"PID",-1);
                Check(titleCore.GetGameVersion()==expected,"Completed run keeps compact release caption");
            }
            foreach(string contentName in new[]{"完全随机物品","完全隨機物品","全随机技能","全隨機技能","完全随机物品+全随机技能"})
            {
                var random=Core(0);Attach(random,Mode(1200,9,false,"pal98.package.random",name:contentName));
                string expectedRandom="98柔情原版 1.65－"+contentName+"&1.2秒&快走速&"+
                    (culture=="zh-TW"?"玩法資訊讀取中":"玩法信息读取中");
                Check(random.GetGameVersion()==expectedRandom,"Random content names remain visible in caption");
                var randomRecord=new HObj(random.GetRStr());
                Check(randomRecord.GetValue<string>("ContentDisplayName")==contentName&&randomRecord.GetValue<string>("ContentId")=="pal98.package.random","Compact caption preserves record identity");
                Set(random,"PalProcess",null);Set(random,"PID",-1);
                Check(random.GetGameVersion()==expectedRandom,"Completed random caption retains content identity");
            }
            Check((string)Field(Snapshot(nonformal),"TimingModeLabel")=="1.2秒&快走速","Fourth combination in overlay");
            string menu=TimerCore.GetCoreDisplayName("Pal98Dx9Fast800Speed");
            Check(menu.EndsWith("0.8秒&快走速")&&(culture!="zh-TW"||menu.StartsWith("仙劍")),"Traditional/simplified menu");
        }
        string source=File.ReadAllText(Path.Combine(Repo,"Pal98Timer","GForm.cs"));
        Check(source.Contains("GetCoreDisplayName(cn).Replace(\"&\", \"&&\")"),"Menu escapes literal ampersand");
        Thread.CurrentThread.CurrentUICulture=CultureInfo.GetCultureInfo("zh-CN");
    }
    static object Timeline(string name,bool active)
    {return Activator.CreateInstance(Product.GetType("Pal98Timer.Dx9OverlayTimelineEntry"),new object[]{name,"00:06:05","00:05:59",0L,active,false});}
    static object RenderData(string font,string label)
    {
        return Activator.CreateInstance(Product.GetType("Pal98Timer.Dx9OverlaySnapshot"),new object[]{IntPtr.Zero,font,"00:11:28.34","123.45s","00:12:34","蜂0 蜜0 火0 血0 观0 剑0 钱0",3,
            Timeline("见石碑",false),Timeline("李大娘",true),Timeline("上船",false),"已暂停",false,true,label,"",""});
    }
    static Bitmap Render(Form form,object data)
    {
        Set(form,"CurrentSnapshot",data);var bitmap=new Bitmap(form.ClientSize.Width,form.ClientSize.Height);
        using(var graphics=Graphics.FromImage(bitmap)){graphics.Clear(Color.FromArgb(35,31,27));Call(form,"OnPaint",new PaintEventArgs(graphics,form.ClientRectangle));}
        return bitmap;
    }
    static void OverlayLayout()
    {
        Type snapshot=Product.GetType("Pal98Timer.Dx9OverlaySnapshot"),overlay=Product.GetType("Pal98Timer.Dx9OverlayForm"),layoutType=Product.GetType("Pal98Timer.Dx9OverlayLayoutSettings");
        Type providerType=typeof(EmptySnapshotProvider<>).MakeGenericType(snapshot);object provider=Activator.CreateInstance(providerType);
        var callback=Delegate.CreateDelegate(typeof(Func<>).MakeGenericType(snapshot),provider,providerType.GetMethod("Get"));int number=0;
        foreach(string font in new[]{"SimSun","MingLiU"})foreach(float scale in new[]{0.8f,1f,1.5f})
        foreach(string label in new[]{"1.2秒","0.8秒","0.8秒&快走速","1.2秒&快走速"})
        {
            object layout=layoutType.GetMethod("CreateDefault",Static).Invoke(null,null);
            using(var form=(Form)Activator.CreateInstance(overlay,Instance,null,new[]{callback,layout},null))
            {
                Set(form,"CurrentScale",scale);float height=(float)Call(form,"GetOverlayHeightLogicalPixels");
                float width=(float)Field(form,"OverlayWidthLogicalPixels");
                Check(width<300 && Math.Abs(width/height-1.6f)<.02f,"compact default client");
                form.ClientSize=new Size((int)Math.Ceiling(width*scale),(int)Math.Ceiling(height*scale));
                using(var blank=Render(form,RenderData(font,"")))using(var painted=Render(form,RenderData(font,label)))
                {
                    int minY=painted.Height,maxX=-1,pixels=0;
                    for(int y=0;y<painted.Height;++y)for(int x=0;x<painted.Width;++x)
                        if(painted.GetPixel(x,y)!=blank.GetPixel(x,y)){minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);++pixels;}
                    Check(pixels>0&&minY>=(height-27)*scale-1&&maxX>=painted.Width-16*scale,"Bottom/right text with long idle time "+font+"/"+scale+"/"+label);
                    Check(!form.Visible&&!form.IsHandleCreated,"Offscreen rendering must not open a window");
                    painted.Save("render-"+(++number)+".png",ImageFormat.Png);
                }
            }
        }
    }
    static void StartupDependencyWarnings()
    {
        string directory=Path.GetFullPath("dependency-fixture");Directory.CreateDirectory(directory);
        var method=typeof(GForm).Assembly.GetType("Pal98Timer.StartupDependencies").GetMethod("Check",BindingFlags.Static|BindingFlags.NonPublic);
        string[] names={"PalCloudLib.dll","System.Web.Script.Serialization.dll","TimerPluginBase.dll","PalTimerOnline.dll","PalCompetitionAuth.dll"};
        foreach(string name in names)File.WriteAllText(Path.Combine(directory,name),"file-presence fixture");
        int warnings=0;bool fatal=false;string message="";
        Action<string,bool> notify=(text,stop)=>{++warnings;message=text;fatal=stop;};
        Check((bool)method.Invoke(null,new object[]{directory,notify})&&warnings==0,"complete dependencies do not prompt");
        foreach(string missing in names) {
            string path=Path.Combine(directory,missing);File.Move(path,path+".held");warnings=0;
            bool allowed=(bool)method.Invoke(null,new object[]{directory,notify});
            bool core=Array.IndexOf(names,missing)<3;
            Check(warnings==1&&fatal==core&&allowed!=core,"missing dependency explicitly reports fatal/local-only state: "+missing);
            Check(message.Contains(missing)&&message.Contains(directory),"warning identifies the file and timer directory");
            File.Move(path+".held",path);
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        Root=Path.GetFullPath(args[0]);Repo=Path.GetFullPath(args[1]);
        using(Host=Process.GetCurrentProcess())
        using(var mapping=MemoryMappedFile.CreateNew("Local\\PAL98.TimingMode.v2."+Host.Id,592))
        using(View=mapping.CreateViewAccessor())
        {
            Creation=Host.StartTime.ToUniversalTime().ToFileTimeUtc();
            Scenario("snapshot_contract",SnapshotContract);Scenario("live_reader",LiveReader);Scenario("category_matrix",CategoryMatrix);
            Scenario("cross_imports",CrossImports);Scenario("content_imports",ContentImports);Scenario("run_identity",RunIdentity);
            Scenario("legacy_records",LegacyRecords);Scenario("storage_isolation",StorageIsolation);
            Scenario("automatic_local_timing",AutomaticLocalTiming);
            Scenario("storage_transactions",StorageTransactions);
            Scenario("clear_prediction",ClearPrediction);
            Scenario("startup_dependencies",StartupDependencyWarnings);
            Scenario("completed_main_watch",CompletedMainWatch);
            Scenario("manual_pause",ManualPause);
            Scenario("pause_editor",PauseEditor);
            Scenario("dynamic_overlay",DynamicOverlay);
            Scenario("restart_idle_timing",RestartIdleTiming);
            Scenario("dx9_return_to_title",Dx9ReturnToTitle);
            Scenario("presentation_completion",PresentationAndCompletion);Scenario("overlay_layout",OverlayLayout);
        }
        HObj result=new HObj();result["scenariosPassed"]=Passed;result["scenariosFailed"]=Failed;result["assertions"]=Assertions;
        result["failures"]=string.Join("\n",Failures);result["visibleWindows"]=false;result["realGameUsed"]=false;
        File.WriteAllText(Path.Combine(Root,"results.json"),result.ToJson(),new UTF8Encoding(false));
        Console.WriteLine("RESULT "+Passed+" passed, "+Failed+" failed; "+Assertions+" assertions");return Failed==0?0:1;
    }
}
