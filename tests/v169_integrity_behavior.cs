using HFrame.ENT;
using Pal98Timer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2")]

internal static class V169IntegrityBehavior
{
    const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Assembly Product = typeof(TimerCore).Assembly;
    static int Assertions, Passed, Failed;
    static string Root, Repo;
    static Process Host;
    static long Birth;
    static readonly List<string> Failures = new List<string>();
    static double MaxHashSliceMs, HashCpuMs, ObserveBatchMs;
    static Type Type(string name) { return Product.GetType("Pal98Timer." + name, true); }
    static object New(string name, params object[] args) { return Activator.CreateInstance(Type(name), Inst, null, args, null); }
    static object Call(object obj, string method, params object[] args) { return obj.GetType().GetMethod(method, Inst).Invoke(obj, args); }
    static object Static(string name, string method, params object[] args) { return Type(name).GetMethod(method, Stat).Invoke(null, args); }
    static object Field(object obj, string name)
    {
        for (var type = obj.GetType(); type != null; type = type.BaseType) { var field = type.GetField(name, Inst); if (field != null) return field.GetValue(obj); }
        throw new MissingFieldException(name);
    }
    static void Set(object obj, string name, object value)
    {
        for (var type = obj.GetType(); type != null; type = type.BaseType) { var field = type.GetField(name, Inst); if (field != null) { field.SetValue(obj, value); return; } }
        throw new MissingFieldException(name);
    }
    static object Property(object obj, string name) { return obj.GetType().GetProperty(name, Inst).GetValue(obj); }
    static void Check(bool value, string why) { ++Assertions; if (!value) throw new Exception(why); }
    static void Reject(Action action, string why)
    {
        try { action(); } catch (TargetInvocationException ex) { Check(ex.InnerException is InvalidDataException, why + " failure category"); return; }
        Check(false, why + " accepted");
    }
    static void Scenario(string name, Action action)
    {
        Directory.CreateDirectory(Path.Combine(Root, name)); Directory.SetCurrentDirectory(Path.Combine(Root, name));
        try { action(); ++Passed; Console.WriteLine("PASS " + name); }
        catch (Exception ex) { while (ex is TargetInvocationException) ex = ex.InnerException; ++Failed; Failures.Add(name + ": " + ex); Console.WriteLine("FAIL " + name + ": " + ex.Message); }
    }
    static void Put(byte[] b, int offset, byte[] data) { Buffer.BlockCopy(data, 0, b, offset, data.Length); }
    static byte[] Snapshot(uint flags = 0, int protection = 3)
    {
        var b = new byte[320]; Put(b,0,BitConverter.GetBytes(0x31495250u)); Put(b,4,BitConverter.GetBytes((ushort)1)); Put(b,6,BitConverter.GetBytes((ushort)320));
        Put(b,8,BitConverter.GetBytes((uint)Host.Id)); Put(b,12,BitConverter.GetBytes(2u)); Put(b,16,BitConverter.GetBytes(Birth));
        Put(b,24,BitConverter.GetBytes(0x0106080Au)); Put(b,28,BitConverter.GetBytes(protection));
        Put(b,32,BitConverter.GetBytes(Stopwatch.GetTimestamp())); Put(b,40,BitConverter.GetBytes(Stopwatch.Frequency));
        Put(b,48,BitConverter.GetBytes(10UL)); Put(b,56,BitConverter.GetBytes(10UL)); Put(b,72,BitConverter.GetBytes(flags));
        Put(b,76,BitConverter.GetBytes(3u)); Put(b,96,Encoding.UTF8.GetBytes("fixture-build")); return b;
    }
    static object Decode(byte[] b, int? pid=null, long? birth=null)
    { return Static("RuntimeIntegrityReader", "Decode", b, pid??Host.Id, birth??Birth, Stopwatch.GetTimestamp(), Stopwatch.Frequency); }
    static object Mode()
    { return New("RuntimeTimingMode",1200,10,true,"fixture-classic","1",new string('a',64),"fixture"); }
    static string Hash(byte[] b) { using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant(); }
    static string FileJson(string path, byte[] bytes)
    { return "{\"path\":\""+path+"\",\"size\":"+bytes.Length+",\"sha256\":\""+Hash(bytes)+"\"}"; }
    static string Fixture(bool frozen=true)
    {
        if (File.Exists("ReShade.dll")) File.Delete("ReShade.dll"); // This scenario's synthetic file only.
        var core = new byte[4*1024*1024+17]; for(int i=0;i<core.Length;i+=251)core[i]=(byte)i;
        byte[] gameplay={1,2,3}, graphics={4,5};
        File.WriteAllBytes("PAL.EXE",core); File.WriteAllBytes("DATA.MKF",gameplay); File.WriteAllBytes("ddraw.dll",graphics);
        File.WriteAllText("config.ini","[ExTrA]\nMapSpeedTicks=+0010\nLanguage=1\n");
        return "{\"schema\":\"PAL98.ReleaseIntegrity.v1\",\"release_id\":\"fixture\",\"build\":\"fixture-build\",\"frozen\":"+(frozen?"true":"false")+",\"files\":["+FileJson("PAL.EXE",core)+"],"+
            "\"profiles\":[{\"content_id\":\"fixture-classic\",\"content_version\":\"1\",\"content_sha256\":\""+new string('a',64)+"\",\"files\":["+FileJson("DATA.MKF",gameplay)+"]}],"+
            "\"graphics_chains\":[{\"id\":\"compat\",\"files\":["+FileJson("ddraw.dll",graphics)+"],\"absent_files\":[\"ReShade.dll\"]},{\"id\":\"filter\",\"files\":["+FileJson("ddraw.dll",new byte[]{8,9})+","+FileJson("ReShade.dll",new byte[]{7})+"]}],"+
            "\"settings\":[{\"file\":\"config.ini\",\"section\":\"extra\",\"key\":\"MapSpeedTicks\",\"value\":\"10\"}],"+
            "\"memory_regions\":[{\"id\":\"rng\",\"module\":\"PAL.EXE\",\"rva\":16,\"expected\":\"e80000000090909090\",\"fixups\":[{\"offset\":1,\"module\":\"PAL.dll\",\"rva\":32,\"kind\":\"rel32\"}]}]}";
    }
    static object Manifest(string json) { return Static("ReleaseIntegrityManifest","Parse",json); }
    static object RunVerifier(object manifest, object mode=null, string localAppData=null)
    {
        var verifier=New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,mode??Mode(),localAppData);
        int turns=0; TimeSpan cpu=Process.GetCurrentProcess().TotalProcessorTime;
        while(!(bool)Property(verifier,"Complete")) { var watch=Stopwatch.StartNew(); int bytes=(int)Call(verifier,"Advance"); MaxHashSliceMs=Math.Max(MaxHashSliceMs,watch.Elapsed.TotalMilliseconds); Check(bytes<=512*1024,"per-slice byte budget"); if(++turns>500)throw new Exception("hash never completes"); }
        HashCpuMs += (Process.GetCurrentProcess().TotalProcessorTime-cpu).TotalMilliseconds;
        Call(verifier,"Advance"); Check(turns>=4,"large file must yield"); return verifier;
    }
    static void MigratedVerifierReadsEffectiveSettings()
    {
        string json=Fixture(), root=Directory.GetCurrentDirectory(), local=Path.Combine(root,"isolated-user");
        byte[] descriptor={11,12}, script={21,22};
        const string stage="palmod/Profiles/p/fixture/manifest/game-profile.json", rule="copymen_scripts/test.rule";
        json=json.Replace(FileJson("DATA.MKF",new byte[]{1,2,3}),FileJson("DATA.MKF",new byte[]{1,2,3})+","+FileJson(stage,descriptor)+","+FileJson(rule,script));
        json=json.Replace("\"memory_regions\":","\"exact_directories\":[{\"path\":\"copymen_scripts\",\"extensions\":[\".json\",\".txt\",\".rule\"],\"entries\":[\"test.rule\"]}],\"memory_regions\":");
        var manifest=Manifest(json);
        var storage=new Pal98.Storage.UserDataStore(root,local);string game=storage.ComponentDirectory("game");
        foreach(var pair in new[]{Tuple.Create(stage,descriptor),Tuple.Create(rule,script)}) {
            string target=Path.Combine(game,pair.Item1);Directory.CreateDirectory(Path.GetDirectoryName(target));File.WriteAllBytes(target,pair.Item2);
        }
        File.WriteAllText(Path.Combine(game,"config.ini"),"[extra]\nMapSpeedTicks=10\n");
        File.WriteAllText("config.ini","[extra]\nMapSpeedTicks=999\n");
        File.WriteAllBytes(Path.Combine(game,"DATA.MKF"),new byte[]{99});
        Directory.CreateDirectory("copymen_scripts");File.WriteAllText(rule,"stale package rule");
        using(var verifier=(IDisposable)RunVerifier(manifest,null,local))
            Check(Property(verifier,"State").ToString()=="Match","integrity uses migrated settings, scripts and derived cache while ignoring resource shadows");
        Check(File.ReadAllText("config.ini").Contains("999") && File.ReadAllText(rule)=="stale package rule","verification never migrates or edits package settings");
        File.WriteAllBytes(Path.Combine(game,"DATA.MKF"),new byte[]{1,2,3});File.WriteAllBytes("DATA.MKF",new byte[]{99});
        using(var verifier=(IDisposable)RunVerifier(manifest,null,local))
            Check(Property(verifier,"State").ToString()=="Mismatch","user copy cannot conceal modified original resources");
        File.WriteAllBytes("DATA.MKF",new byte[]{1,2,3});
        File.WriteAllText(Path.Combine(game,"copymen_scripts/extra.rule"),"unexpected");
        using(var verifier=(IDisposable)RunVerifier(manifest,null,local))
            Check(Property(verifier,"State").ToString()=="Mismatch","exact-directory audit checks the effective user script directory");
    }
    static void Contract()
    {
        Check(Product.GetName().Version.ToString()=="3.38.6.35","assembly version");
        Check(FileVersionInfo.GetVersionInfo(Product.Location).FileVersion=="3.38.6.35","file version");
        Check(GForm.CurrentVersion=="3.38.6","player-facing timer version");
        Check(Decode(Snapshot())!=null,"valid r10 native layout");
        Check((uint)Field(Decode(Snapshot()),"ProducerVersion")==0x0106080Au,"r10 producer identity preserved");
        var legacy=Snapshot();Put(legacy,24,BitConverter.GetBytes(0x01060900u));
        Check(Decode(legacy)!=null,"known v1.69 diagnostic layout remains readable without bypassing independent build checks");
        var unknown=Snapshot();Put(unknown,24,BitConverter.GetBytes(0x01060901u));
        Check(Decode(unknown)==null,"unknown producer is not silently accepted");
        Check(Decode(Snapshot(),Host.Id+1)==null,"PID identity"); Check(Decode(Snapshot(),null,Birth+1)==null,"creation identity");
        var r11=Snapshot();Put(r11,24,BitConverter.GetBytes(0x0106080Bu));Check(Decode(r11)!=null,"r11 keeps same diagnostic layout");
        var r12=Snapshot();Put(r12,24,BitConverter.GetBytes(0x0106080Cu));Check(Decode(r12)!=null,"r12 keeps same diagnostic layout");
        foreach(var producer in new[]{0x0106080Du,0x0106080Eu,0x0106080Fu}) {var r=Snapshot();Put(r,24,BitConverter.GetBytes(producer));Check(Decode(r)!=null,"experimental producer keeps bounded diagnostic layout");}
        foreach(int offset in new[]{0,4,6,84}) { var b=Snapshot(); b[offset]^=1; Check(Decode(b)==null,"bad field offset "+offset); }
        var odd=Snapshot();Put(odd,12,BitConverter.GetBytes(3u));Check(Decode(odd)==null,"odd seqlock");
        var stale=Snapshot();Put(stale,32,BitConverter.GetBytes(Stopwatch.GetTimestamp()-4*Stopwatch.Frequency));Check(Decode(stale)==null,"stale heartbeat");
        Check(Decode(Snapshot(128))==null,"unknown alert bit");
        Check(Decode(Snapshot(127,2))!=null,"Preparing is valid independent heartbeat");
        var noCalls=Snapshot();Put(noCalls,48,BitConverter.GetBytes(0UL));Put(noCalls,56,BitConverter.GetBytes(0UL));
        Check(Decode(noCalls)!=null && (uint)Field(Decode(noCalls),"Alerts")==0,"no random calls is not cheating");
        var embedded=Static("ReleaseIntegrityManifest","LoadEmbedded");
        File.WriteAllText("release_integrity.v1.json",Fixture());
        var unchanged=Static("ReleaseIntegrityManifest","LoadEmbedded");
        Check((string)Property(embedded,"release_id")== (string)Property(unchanged,"release_id"),"external JSON ignored");
        if(!(bool)Property(embedded,"frozen")) Check((string)Property(embedded,"release_id")=="v1.69-candidate-not-frozen","unfrozen explicit");
    }
    static void ManifestsAndFiles()
    {
        string json=Fixture(); var manifest=Manifest(json);
        Reject(()=>Manifest(json.Replace("PAL.EXE","../PAL.EXE")),"path traversal");
        Reject(()=>Manifest(json.Replace("\"offset\":1","\"offset\":7")),"out of range fixup");
        Reject(()=>Manifest(json.Replace("rel32","mask")),"blind mask rejected");
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Match","semantic normalized settings and complete graphics chain match");
        File.AppendAllText("config.ini","Music=custom\n");
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Match","music exception not hashed");
        File.WriteAllBytes("DATA.MKF",new byte[]{9,2,3});
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Mismatch","content changed");
        json=Fixture(); manifest=Manifest(json); File.WriteAllBytes("ReShade.dll",new byte[]{7});
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Mismatch","mixed rendering chain fails");
        json=Fixture();manifest=Manifest(json.Replace("\"content_id\":\"fixture-classic\"","\"content_id\":\"other\""));
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Incomplete","unsupported content not matched");
        json=Fixture(false);manifest=Manifest(json);
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Incomplete","unfrozen never matches");
        json=Fixture();manifest=Manifest(json);
        using(var locked=new FileStream("PAL.EXE",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,Mode()))
        {for(int i=0;i<20 && !(bool)Property(verifier,"Complete");++i)Call(verifier,"Advance");Check(Property(verifier,"State").ToString()=="Incomplete","access failure not cheat");}
    }
    static void ReadOnlyAndFixups()
    {
        using(var process=(IDisposable)New("IntegrityProcessReader",Host.Id))
        {
            Check((uint)Type("IntegrityProcessReader").GetField("ReadAccess",Stat).GetRawConstantValue()==0x00101010u,"minimum read rights");
            Check((bool)Call(process,"IsCurrent"),"live fixed process identity");
            Check(((IDictionary)Call(process,"Modules")).Count>0,"actual loaded module enumeration");
            var liveModules=Call(process,"Modules");
            var liveRegion=New("ReleaseIntegrityRegion");
            Type("ReleaseIntegrityRegion").GetProperty("module").SetValue(liveRegion,Path.GetFileName(Host.MainModule.FileName));
            Type("ReleaseIntegrityRegion").GetProperty("rva").SetValue(liveRegion,0u);
            Type("ReleaseIntegrityRegion").GetProperty("expected").SetValue(liveRegion,"4d5a");
            Check((bool)Call(process,"VerifyRegion",liveRegion,liveModules),"independent actual mapped code bytes match");
            Type("ReleaseIntegrityRegion").GetProperty("expected").SetValue(liveRegion,"9090");
            Check(!(bool)Call(process,"VerifyRegion",liveRegion,liveModules),"independent mismatched bytes fail without trusting IPC");
            IntPtr bytes=Marshal.AllocHGlobal(16);try { Marshal.Copy(new byte[]{2,3,4,5},0,bytes,4);Check(((byte[])Call(process,"Read",bytes.ToInt64(),4)).SequenceEqual(new byte[]{2,3,4,5}),"read own fixture memory"); }finally{Marshal.FreeHGlobal(bytes);}
        }
        var manifest=Manifest(Fixture()); var region=((Array)Property(manifest,"memory_regions")).GetValue(0);
        var modules=(IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),Type("IntegrityModule")));
        var main=New("IntegrityModule");Set(main,"Address",0x400000L);Set(main,"Size",(uint)0x1000);modules.Add("PAL.EXE",main);
        var dll=New("IntegrityModule");Set(dll,"Address",0x70000000L);Set(dll,"Size",(uint)0x1000);modules.Add("PAL.dll",dll);
        var arguments=new object[]{region,modules,0L};var expected=(byte[])Type("IntegrityProcessReader").GetMethod("ExpectedBytes",Stat).Invoke(null,arguments);
        Check((long)arguments[2]==0x400010L,"module-relative source");Check(BitConverter.ToInt32(expected,1)==0x70000020L-(0x400010L+5),"exact ASLR relative jump target");
    }
    [DllImport("kernel32.dll", SetLastError=true)] static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protection);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool VirtualFree(IntPtr address, UIntPtr size, uint freeType);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern uint GetPrivateProfileInt(string section,string key,int fallback,string file);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool FreeLibrary(IntPtr module);
    static void ReadFailure(Action action,string why)
    {
        try { action(); } catch(TargetInvocationException ex) { Check((bool)Static("ReleaseIntegrityVerifier","ReadFailure",ex.InnerException),why+" is incomplete/read failure");return; }
        Check(false,why+" unexpectedly read");
    }
    static void IndirectTrampoline()
    {
        string json=Fixture();
        Reject(()=>Manifest(json.Replace("\"rva\":16","\"pointer_rva\":16,\"rva\":16")),"two region sources");
        Reject(()=>Manifest(json.Replace("\"rva\":16,","")),"missing region source");
        Reject(()=>Manifest(json.Replace("\"rva\":16","\"pointer_rva\":4294967294")),"pointer slot overflows uint32");
        Reject(()=>Manifest(json.Replace("\"offset\":1","\"offset\":2147483647")),"fixup offset integer overflow");
        var manifest=Manifest(json.Replace("\"rva\":16","\"pointer_rva\":0"));
        var region=((Array)Property(manifest,"memory_regions")).GetValue(0);
        IntPtr block=IntPtr.Zero;
        for(int i=0;i<64 && block==IntPtr.Zero;i++)block=VirtualAlloc(new IntPtr(0x50000000L+i*0x100000L),(UIntPtr)4096,0x3000,4);
        Check(block!=IntPtr.Zero,"allocated isolated low-address uint32 fixture");
        try
        {
            var modules=(IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),Type("IntegrityModule")));
            var source=New("IntegrityModule");Set(source,"Address",block.ToInt64());Set(source,"Size",4096u);modules.Add("PAL.EXE",source);
            var destination=New("IntegrityModule");Set(destination,"Address",block.ToInt64()+0x800);Set(destination,"Size",4096u);modules.Add("PAL.dll",destination);
            long trampoline=block.ToInt64()+0x100;
            byte[] expected=(byte[])Static("IntegrityProcessReader","ExpectedBytesAtAddress",region,modules,trampoline);
            Check(BitConverter.ToInt32(expected,1)==block.ToInt64()+0x820-(trampoline+5),"indirect rel32 uses actual heap region address");
            Marshal.WriteInt32(block,unchecked((int)(uint)trampoline));Marshal.Copy(expected,0,new IntPtr(trampoline),expected.Length);
            using(var reader=(IDisposable)New("IntegrityProcessReader",Host.Id))
            {
                Check((bool)Call(reader,"VerifyRegion",region,modules),"independent pointer-slot and trampoline bytes match");
                Marshal.WriteByte(new IntPtr(trampoline),0x90);
                Check(!(bool)Call(reader,"VerifyRegion",region,modules),"trampoline modification is a byte mismatch");
                Marshal.Copy(expected,0,new IntPtr(trampoline),expected.Length);
                Marshal.WriteInt32(block,0);ReadFailure(()=>Call(reader,"VerifyRegion",region,modules),"null trampoline");
                Marshal.WriteInt32(block,unchecked((int)0xfffffffe));ReadFailure(()=>Call(reader,"VerifyRegion",region,modules),"trampoline end overflows uint32");
                Marshal.WriteInt32(block,unchecked((int)(uint)trampoline));Set(source,"Size",3u);
                ReadFailure(()=>Call(reader,"VerifyRegion",region,modules),"pointer slot outside declared module");Set(source,"Size",4096u);
                ReadFailure(()=>Call(reader,"Read",long.MaxValue,2),"invalid read address range");
            }
        }
        finally { VirtualFree(block,UIntPtr.Zero,0x8000); }
    }
    static void SettingsValuesAndComments()
    {
        string json=Fixture();
        Reject(()=>Manifest(json.Replace("\"value\":\"10\"","\"value\":\"10\",\"allowed_values\":[\"9\",\"10\"]")),"mutually exclusive setting forms");
        Reject(()=>Manifest(json.Replace("\"value\":\"10\"","\"allowed_values\":[]")),"empty allowed set");
        Reject(()=>Manifest(json.Replace("\"value\":\"10\"","\"allowed_values\":[\"1\",\"+001\"]")),"duplicate semantic values");
        Reject(()=>Manifest(json.Replace("\"value\":\"10\"","\"allowed_values\":[\"TrUe\",\"1\"]")),"boolean and numeric aliases are duplicates");
        Check((string)Static("ReleaseIntegrityVerifier","Normalize"," FaLsE ")=="0" && (string)Static("ReleaseIntegrityVerifier","Normalize","TrUe")=="1","boolean normalization ignores case");
        var manifest=Manifest(json.Replace("\"value\":\"10\"","\"allowed_values\":[\"9\",\"10\"],\"default_value\":\"10\""));
        var setting=((Array)Property(manifest,"settings")).GetValue(0);
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,Mode()))
        {
            foreach(string raw in new[]{" 10 ; 中文说明","+0010;相邻注释","9#相邻注释"," 9\t# 空白注释","'10' ; 说明"})
            {
                File.WriteAllText("config.ini","[extra]\nMapSpeedTicks="+raw+"\n");
                Check((bool)Call(verifier,"VerifySetting",setting),"allowed numeric value/comment "+raw);
            }
            File.WriteAllText("config.ini","[extra]\nMapSpeedTicks=10;native-comment\n");
            Check(GetPrivateProfileInt("extra","MapSpeedTicks",-1,Path.GetFullPath("config.ini"))==10,"real Win32 numeric reader accepts adjacent semicolon");
            foreach(string raw in new[]{"8 ; not allowed","10x;garbage","10.0;not integer"," ; empty is not default"})
            {File.WriteAllText("config.ini","[extra]\nMapSpeedTicks="+raw+"\n");Check(!(bool)Call(verifier,"VerifySetting",setting),"reject malformed/disallowed numeric "+raw);}
            File.WriteAllText("config.ini","[extra]\nUnrelated=1\n");Check((bool)Call(verifier,"VerifySetting",setting),"explicit absent default is checked against allowed values");
            Type("ReleaseIntegritySetting").GetProperty("default_value").SetValue(setting,null);Check(!(bool)Call(verifier,"VerifySetting",setting),"absent key without default never matches");
            File.WriteAllText("config.ini","[extra]\nMapSpeedTicks=10\nMapSpeedTicks=9\n");Check(!(bool)Call(verifier,"VerifySetting",setting),"duplicate value remains rejected");
        }
        foreach(var pair in new[]{Tuple.Create("D:/PAL;Test/file","D:/PAL;Test/file"),Tuple.Create("10;assets","10;assets"),Tuple.Create("\"D:/PAL ;Test/file\" ; comment","D:/PAL ;Test/file"),Tuple.Create("D:/PAL/file ; comment","D:/PAL/file"),Tuple.Create("D:/PAL#1/file","D:/PAL#1/file")})
            Check((string)Static("ReleaseIntegrityVerifier","ParseIniValue",pair.Item1,false)==pair.Item2,"string comment boundary "+pair.Item1);
        var booleanManifest=Manifest(json.Replace("\"value\":\"10\"","\"value\":\"0\""));
        var booleanSetting=((Array)Property(booleanManifest,"settings")).GetValue(0);
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),booleanManifest,Mode()))
        {
            foreach(string raw in new[]{"false","FaLsE ; 中文","FALSE;紧连"})
            {File.WriteAllText("config.ini","[extra]\nMapSpeedTicks="+raw+"\n");Check((bool)Call(verifier,"VerifySetting",booleanSetting),"boolean false maps to expected zero "+raw);}
            File.WriteAllText("config.ini","[extra]\nMapSpeedTicks=TrUe\n");Check(!(bool)Call(verifier,"VerifySetting",booleanSetting),"true never matches expected zero");
        }
        string hidden=Fixture().Replace("\"section\":\"extra\"","\"section\":\"Special\"").Replace("\"key\":\"MapSpeedTicks\"","\"key\":\"RandomControl\"").Replace("\"value\":\"10\"","\"value\":\"0\"");
        File.WriteAllText("config.ini","[Special]\nRandomControl=1\n");
        using(var verifier=(IDisposable)RunVerifier(Manifest(hidden)))
        {Check(Property(verifier,"State").ToString()=="Mismatch","hidden gameplay key mismatch still checked");Check((string)Property(verifier,"Detail")=="玩法设置与登记配置不符","ordinary diagnostic does not expose internal setting names");}
    }
    static byte[] NormalizedModule(byte[] bytes)
    {
        object[] args={bytes,false};
        return (byte[])Type("ReleaseIntegrityVerifier").GetMethod("NormalizeModuleBytes",Stat).Invoke(null,args);
    }
    static void R10ModuleSwitches()
    {
        string json=Fixture();
        Directory.CreateDirectory("copymen_scripts"); Directory.CreateDirectory("palmod");
        byte[] payload=Encoding.UTF8.GetBytes("trusted script payload");
        string source="{\"schema\":\"PAL98.CopymenScriptModule.v1\",\"id\":\"fixture\",\"enabled\":true,\"payload\":\"palmod/payload.json\",\"sha256\":\""+Hash(payload)+"\"}";
        byte[] on=Encoding.UTF8.GetBytes(source),off=Encoding.UTF8.GetBytes(source.Replace("true","false"));
        Check(NormalizedModule(on).SequenceEqual(NormalizedModule(off)),"only top-level switch normalizes");
        Check(NormalizedModule(new byte[]{239,187,191}.Concat(off).ToArray()).SequenceEqual(NormalizedModule(off)),"UTF8 BOM is transport only");
        Reject(()=>NormalizedModule(Encoding.UTF8.GetBytes(source.Replace("\"enabled\":true","\"enabled\":true,\"enabled\":false"))),"duplicate module switch rejected");
        Reject(()=>NormalizedModule(Encoding.UTF8.GetBytes(source.Replace("\"enabled\":true","\"enabled\":1"))),"nonboolean module switch rejected");
        string entry=FileJson("copymen_scripts/one.module.json",NormalizedModule(on));
        entry=entry.Substring(0,entry.Length-1)+",\"normalization\":\"copymen-enabled-v1\"}";
        string conditional=FileJson("palmod/payload.json",payload);
        conditional=conditional.Substring(0,conditional.Length-1)+",\"enabled_by\":[\"copymen_scripts/one.module.json\"]}";
        int end=json.IndexOf("],\"profiles\"",StringComparison.Ordinal);
        json=json.Insert(end,","+entry+","+conditional);
        var manifest=Manifest(json);
        File.WriteAllBytes("copymen_scripts/one.module.json",on); File.WriteAllBytes("palmod/payload.json",payload);
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Match","enabled trusted module matches");
        File.WriteAllBytes("copymen_scripts/one.module.json",off);
        File.WriteAllBytes("palmod/payload.json",new byte[]{9});
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Match","disabled payload not active or hashed");
        File.WriteAllBytes("copymen_scripts/one.module.json",on);
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Mismatch","enabled payload modification detected");
        File.WriteAllBytes("palmod/payload.json",payload);
        File.WriteAllBytes("copymen_scripts/one.module.json",Encoding.UTF8.GetBytes(source.Replace("fixture","modified").Replace("true","false")));
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Mismatch","disabled module definition remains pinned");
        Reject(()=>Manifest(json.Replace("copymen-enabled-v1","ignore-entire-json")),"unknown normalization rejected");
        Reject(()=>Manifest(json.Replace("\"enabled_by\":[\"copymen_scripts/one.module.json\"]","\"enabled_by\":[\"copymen_scripts/missing.module.json\"]")),"missing module owner rejected");
    }
    static void R10UncoveredStillChecksCore()
    {
        string json=Fixture(); var unknown=New("RuntimeTimingMode",1200,10,true,"third-party","1",new string('b',64),"custom");
        using(var verifier=(IDisposable)RunVerifier(Manifest(json),unknown)) {
            Check(Property(verifier,"State").ToString()=="Incomplete","unregistered content never claims match");
            Check((string)Property(verifier,"GraphicsChain")=="compat","graphics checked for unregistered content");
        }
        File.WriteAllBytes("ddraw.dll",new byte[]{1});
        using(var verifier=(IDisposable)RunVerifier(Manifest(json),unknown))Check(Property(verifier,"State").ToString()=="Mismatch","unregistered profile cannot bypass graphics mismatch");
        json=Fixture();File.WriteAllText("config.ini","[extra]\nMapSpeedTicks=99\n");
        using(var verifier=(IDisposable)RunVerifier(Manifest(json),unknown))Check(Property(verifier,"State").ToString()=="Mismatch","unregistered profile cannot bypass fixed safety settings");
        json=Fixture();File.WriteAllBytes("PAL.EXE",new byte[]{8});
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),Manifest(json),unknown)) {
            for(int i=0;i<50 && !(bool)Property(verifier,"Complete");i++)Call(verifier,"Advance");
            Check(Property(verifier,"State").ToString()=="Mismatch","unregistered profile cannot bypass core mismatch");
        }
    }
    static void R10SettingRanges()
    {
        string json=Fixture().Replace("\"value\":\"10\"","\"min_value\":0,\"max_value\":4294967295,\"default_value\":\"0\"");
        var manifest=Manifest(json); var setting=((Array)Property(manifest,"settings")).GetValue(0);
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,Mode())) {
            foreach(string value in new[]{"0","1","4294967295","+000123 ; seed"}) {
                File.WriteAllText("config.ini","[extra]\nMapSpeedTicks="+value+"\n");
                Check((bool)Call(verifier,"VerifySetting",setting),"valid uint32 range "+value);
            }
            foreach(string value in new[]{"-1","4294967296","1.0","invalid"}) {
                File.WriteAllText("config.ini","[extra]\nMapSpeedTicks="+value+"\n");
                Check(!(bool)Call(verifier,"VerifySetting",setting),"invalid range "+value);
            }
        }
        Reject(()=>Manifest(json.Replace("\"min_value\":0,","")),"incomplete range rejected");
        Reject(()=>Manifest(json.Replace("\"min_value\":0","\"min_value\":4294967296")),"inverted range rejected");
        string choices=Fixture().Replace("\"value\":\"10\"","\"allowed_values\":[\"Classic\",\"EffectiveProfile\"],\"ignore_case\":true");
        var modes=Manifest(choices); var modeSetting=((Array)Property(modes,"settings")).GetValue(0);
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),modes,Mode())) {
            File.WriteAllText("config.ini","[extra]\nMapSpeedTicks=effectiveProfile ; valid runtime spelling\n");
            Check((bool)Call(verifier,"VerifySetting",modeSetting),"runtime enum case is semantic");
            File.WriteAllText("config.ini","[extra]\nMapSpeedTicks=unregistered\n");
            Check(!(bool)Call(verifier,"VerifySetting",modeSetting),"unknown enum is rejected");
        }
        Reject(()=>Manifest(choices.Replace("\"Classic\",\"EffectiveProfile\"","\"Classic\",\"classic\"")),"case-equivalent duplicate choices rejected");
    }
    static void ExactScriptDirectory()
    {
        string json=Fixture();
        string directory="\"exact_directories\":[{\"path\":\"copymen_scripts\",\"extensions\":[\".json\",\".txt\",\".rule\"],\"entries\":[\"one.module.json\",\"two.rule\"]}]";
        json=json.Substring(0,json.Length-1)+","+directory+"}";
        Reject(()=>Manifest(json.Replace("copymen_scripts","Tools")),"only script directory may be enumerated");
        Reject(()=>Manifest(json.Replace("one.module.json","../one.module.json")),"single-level exact entry path");
        Reject(()=>Manifest(json.Replace("\".json\",\".txt\",\".rule\"","\".json\",\".txt\"")),"all runtime script extensions required");
        var manifest=Manifest(json);
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Mismatch","missing script directory fails");
        Directory.CreateDirectory("copymen_scripts");File.WriteAllText("copymen_scripts/one.module.json","{}");File.WriteAllText("copymen_scripts/two.rule","fixture");File.WriteAllText("copymen_scripts/ignored.png","ignored");
        Directory.CreateDirectory("copymen_scripts/subdirectory");File.WriteAllText("copymen_scripts/subdirectory/nested.rule","not recursively inspected");
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Match","exact script set ignores nonexecutables and subdirectories");
        File.WriteAllText("copymen_scripts/extra.txt","extra executable script");
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Mismatch","new unregistered executable module detected");
        File.Delete("copymen_scripts/extra.txt");File.Delete("copymen_scripts/two.rule");
        using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Mismatch","missing registered module detected");
        File.WriteAllText("copymen_scripts/two.rule","fixture");
        string link=Path.GetFullPath("copymen_scripts/link"),target=Path.GetFullPath("link-target");
        Check(link.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&target.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"junction fixture paths stay in test workspace");
        Directory.CreateDirectory(target);
        using(var command=Process.Start(new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec"),"/c mklink /J \""+link+"\" \""+target+"\"") {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}))
        { command.StandardOutput.ReadToEnd();command.StandardError.ReadToEnd();command.WaitForExit();Check(command.ExitCode==0,"created local junction fixture"); }
        try { using(var verifier=(IDisposable)RunVerifier(manifest))Check(Property(verifier,"State").ToString()=="Incomplete","reparse point is unverified rather than cheating"); }
        finally { Directory.Delete(link); }
    }
    static void SettingsBudgetAndCache()
    {
        string json=Fixture();
        var manifest=Manifest(json);var setting=((Array)Property(manifest,"settings")).GetValue(0);
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,Mode()))
        {
            Call(verifier,"AdvanceSettings",Stopwatch.GetTimestamp()-1);
            Check((int)Property(Field(verifier,"pendingSettings"),"Count")==1 && !(bool)Field(verifier,"settingsComplete"),"expired settings slice does no work");
            Check((bool)Call(verifier,"VerifySettingCore",setting,true),"initial saved INI parses");
            Check((int)Property(Field(verifier,"iniReads"),"Count")==1,"one INI cached for the scan");
            using(var locked=new FileStream("config.ini",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                Check((bool)Call(verifier,"VerifySettingCore",setting,true),"additional settings reuse cached lines without reopening INI");
            Call(verifier,"AdvanceSettings",Stopwatch.GetTimestamp()+Stopwatch.Frequency);
            Check((bool)Field(verifier,"settingsComplete") && Field(verifier,"settingsState").ToString()=="Match","remaining settings and cache identity recheck complete");
        }
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,Mode()))
        {
            Check((bool)Call(verifier,"VerifySettingCore",setting,true),"prime stable INI snapshot");
            File.AppendAllText("config.ini","; changed during scan\n");
            Call(verifier,"AdvanceSettings",Stopwatch.GetTimestamp()+Stopwatch.Frequency);
            Check((bool)Field(verifier,"settingsComplete") && Field(verifier,"settingsState").ToString()=="Incomplete","changed cached INI becomes incomplete instead of accepting stale values");
            Check((string)Field(verifier,"settingsDetail")=="玩法设置尚未完成核验","read failure detail reveals no internal key");
        }
    }
    static void DuplicateModuleIdentity()
    {
        var modules=(IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),Type("IntegrityModule")));
        Func<string,long,string,object> module=(name,address,path)=>{var value=New("IntegrityModule");Set(value,"Name",name);Set(value,"Address",address);Set(value,"Size",4096u);Set(value,"Path",path);return value;};
        Static("IntegrityProcessReader","RecordModule",modules,module("PAL.EXE",0x400000,"D:/fixture/PAL.EXE"));
        Static("IntegrityProcessReader","RecordModule",modules,module("PAL.EXE",0x400000,"d:/fixture/pal.exe"));
        Check(modules.Count==1 && !(bool)Field(modules["PAL.EXE"],"Ambiguous"),"identical WOW64 main module duplicates coalesce");
        Static("IntegrityProcessReader","RecordModule",modules,module("ntdll.dll",0x70000000,"C:/Windows/SysWOW64/ntdll.dll"));
        Static("IntegrityProcessReader","RecordModule",modules,module("ntdll.dll",0x7ff000000000,"C:/Windows/System32/ntdll.dll"));
        Check((bool)Field(modules["ntdll.dll"],"Ambiguous"),"different native/WOW64 system modules retain ambiguity");
        var region=((Array)Property(Manifest(Fixture()),"memory_regions")).GetValue(0);
        Static("IntegrityProcessReader","RecordModule",modules,module("PAL.dll",0x60000000,"D:/fixture/PAL.dll"));
        object[] arguments={region,modules,0L};
        var bytes=(byte[])Type("IntegrityProcessReader").GetMethod("ExpectedBytes",Stat).Invoke(null,arguments);
        Check(bytes.Length==9,"unrelated ambiguous system module does not suppress exact PAL check");
        Static("IntegrityProcessReader","RecordModule",modules,module("PAL.EXE",0x500000,"D:/fixture/PAL.EXE"));
        ReadFailure(()=>Type("IntegrityProcessReader").GetMethod("ExpectedBytes",Stat).Invoke(null,arguments),"ambiguous code source module");
        ReadFailure(()=>Static("IntegrityProcessReader","ModuleAtPath",modules,"PAL.EXE","D:/fixture/PAL.EXE"),"same path with different module bases remains ambiguous");
        Set(modules["PAL.EXE"],"Ambiguous",false);
        Static("IntegrityProcessReader","RecordModule",modules,module("PAL.dll",0x60000000,"D:/different/PAL.dll"));
        ReadFailure(()=>Type("IntegrityProcessReader").GetMethod("ExpectedBytes",Stat).Invoke(null,arguments),"ambiguous fixup destination module");
        Check((long)Field(Static("IntegrityProcessReader","ModuleAtPath",modules,"PAL.dll","D:/different/PAL.dll"),"Address")==0x60000000L,"exact registered path resolves independently of basename ambiguity");
        Check(Static("IntegrityProcessReader","ModuleAtPath",modules,"PAL.dll","D:/missing/PAL.dll")==null,"missing exact path cannot use another same-name module");
    }
    static void RealProxyModulePaths()
    {
        const string name="pal169-path-fixture.dll";
        string first=Path.GetFullPath(Path.Combine("proxy 空格",name)),second=Path.GetFullPath(Path.Combine("system copy",name));
        Directory.CreateDirectory(Path.GetDirectoryName(first));Directory.CreateDirectory(Path.GetDirectoryName(second));
        string source=Path.Combine(Environment.SystemDirectory,"version.dll");
        File.Copy(source,first);File.Copy(source,second);
        // DONT_RESOLVE_DLL_REFERENCES maps these isolated host fixtures without
        // running DLL initialization or loading dependencies. Nothing is called.
        IntPtr one=LoadLibraryEx(first,IntPtr.Zero,1),two=IntPtr.Zero;
        try
        {
            Check(one!=IntPtr.Zero,"first independent DLL fixture mapped");
            two=LoadLibraryEx(second,IntPtr.Zero,1);Check(two!=IntPtr.Zero && two!=one,"same-name DLL fixtures coexist at different full paths");
            using(var reader=(IDisposable)New("IntegrityProcessReader",Host.Id))
            {
                var modules=(IDictionary)Call(reader,"Modules");
                Check((bool)Field(modules[name],"Ambiguous"),"real enumeration preserves same-name ambiguity");
                var left=Static("IntegrityProcessReader","ModuleAtPath",modules,name,first);
                var right=Static("IntegrityProcessReader","ModuleAtPath",modules,name,second);
                Check((long)Field(left,"Address")==one.ToInt64() && (long)Field(right,"Address")==two.ToInt64(),"exact paths select each real loaded identity");
                Check(Static("IntegrityProcessReader","ModuleAtPath",modules,name,Path.Combine(Directory.GetCurrentDirectory(),name))==null,"unregistered expected path does not fall back to basename");
                var region=New("ReleaseIntegrityRegion");Type("ReleaseIntegrityRegion").GetProperty("module").SetValue(region,name);
                Type("ReleaseIntegrityRegion").GetProperty("rva").SetValue(region,(uint?)0);Type("ReleaseIntegrityRegion").GetProperty("expected").SetValue(region,"4d5a");
                ReadFailure(()=>Call(reader,"VerifyRegion",region,modules),"real same-name code reference still requires unique identity");
            }
        }
        finally {if(two!=IntPtr.Zero)FreeLibrary(two);if(one!=IntPtr.Zero)FreeLibrary(one);}
    }
    static void LiveDiagnosticsAndNoTimingGate()
    {
        using(var mapping=MemoryMappedFile.CreateNew("Local\\PAL98.RuntimeIntegrity.v1."+Host.Id,320))
        using(var view=mapping.CreateViewAccessor())
        {
            var monitor=New("RuntimeIntegrityMonitor");
            try
            {
                var bytes=Snapshot(1|2|8);view.WriteArray(0,bytes,0,bytes.Length);
                var scheduling=Stopwatch.StartNew();for(int repeat=0;repeat<1000;++repeat)Call(monitor,"Observe",Host);ObserveBatchMs=scheduling.Elapsed.TotalMilliseconds;
                Check(ObserveBatchMs<1000,"observation only schedules, never hashes synchronously");
                WaitUntil(()=> (Evidence(monitor).GetValue<uint>("Alerts") & 11u)==11u,"runtime alerts published to metadata");
                string summary=(string)Call(monitor,"Summary",false);
                Check(summary=="" || summary=="[测试版]","runtime alerts never add title labels");
                Check(!summary.Contains("核验未完成"),"ordinary scan progress never occupies the title");
                var data=new HObj();Call(monitor,"Fill",data,false);Check(data.GetValue<HObj>("RuntimeIntegrity").GetValue<bool>("DiagnosticOnly"),"export is diagnostic only");
                bytes=Snapshot(0);view.WriteArray(0,bytes,0,bytes.Length);Thread.Sleep(260);Call(monitor,"Observe",Host);Thread.Sleep(100);
                Check((Evidence(monitor).GetValue<uint>("Alerts") & 2u)!=0,"runtime reset cannot erase diagnostic anomaly");
                foreach(var core in new TimerCore[]{new 仙剑98柔情(null),new 仙剑98柔情不欢乐模式(null),new 仙剑98柔情DX9(null)})
                {
                    Call(core,"InitCheckPoints");Set(core,"runtimeIntegrity",monitor);
                    string before=core.GetScoreValidationError();var watch=(PTimer)Field(core,"MT");watch.Start();
                    Check(!core.GetGameVersion().Contains("随机数待核验")&&!core.GetGameVersion().Contains("数值改写"),"all original core titles exclude diagnostics");
                    var roundtrip = new HObj(core.GetRStr());
                    Check((roundtrip.GetValue<HObj>("RuntimeIntegrity").GetValue<uint>("Alerts") & 2u)!=0,"record diagnostic round trip");
                    Check(watch.IsRunning,"recording warning does not stop timing");
                    Check(core.GetScoreValidationError()==before,"new diagnostics do not change existing timing gate");
                    core.Reset();Check((Evidence(monitor).GetValue<uint>("Alerts") & 1u)!=0,"score reset preserves process evidence");
                }
                var second=New("RuntimeIntegrityMonitor");try {
                    // Wait for asynchronous publication, not an assumed 100 ms
                    // machine-dependent catalog load/scheduler latency.
                    WaitUntil(()=> { Call(second,"Observe",Host); return (Evidence(second).GetValue<uint>("Alerts") & 1u)!=0; },"new core keeps same-process ledger");
                }finally{((IDisposable)second).Dispose();}
            }
            finally { ((IDisposable)monitor).Dispose(); }
        }
    }
                static void WaitUntil(Func<bool> predicate, string message)
    {
        var watch=Stopwatch.StartNew();while(!predicate() && watch.ElapsedMilliseconds<3000)Thread.Sleep(5);
        Check(predicate(),message);
    }
    static void ObserveNow(object monitor, Process process)
    { Set(monitor,"nextObservation",0L);Call(monitor,"Observe",process); }
    static HObj Evidence(object monitor)
    { var result=new HObj();Call(monitor,"Fill",result,false);return result.GetValue<HObj>("RuntimeIntegrity"); }
    static string MemoryFixture(bool mismatch)
    {
        string json=Fixture();int start=json.IndexOf("\"memory_regions\":",StringComparison.Ordinal);
        string module=Path.GetFileName(Host.MainModule.FileName);
        return json.Substring(0,start)+"\"memory_regions\":[{\"id\":\"always\",\"module\":\""+module+"\",\"rva\":0,\"expected\":\""+(mismatch?"9090":"4d5a")+"\"},"+
            "{\"id\":\"conditional\",\"module\":\""+module+"\",\"rva\":0,\"expected\":\"9090\",\"protection_states\":[3]}]}";
    }
    static void HeartbeatLossCannotSuppressCode()
    {
        using(var mapping=MemoryMappedFile.CreateNew("Local\\PAL98.RuntimeIntegrity.v1."+Host.Id,320))
        using(var view=mapping.CreateViewAccessor())
        {
            var monitor=New("RuntimeIntegrityMonitor");try
            {
                var initial=Snapshot();view.WriteArray(0,initial,0,initial.Length);ObserveNow(monitor,Host);
                WaitUntil(()=> (int)Field(monitor,"working")==0,"initial diagnostic worker completes");
                var session=Field(monitor,"session");Check((bool)Field(session,"NativeReady"),"native ready is latched by stable heartbeat");
                // Inject a synthetic *compiled contract object* into this isolated
                // host session; production still only loads its embedded resource.
                Set(Field(session,"Verifier"),"manifest",Manifest(MemoryFixture(false)));
                var state=Field(session,"Evidence");Set(state,"CodeMismatchSeen",false);Set(state,"StickyAlerts",0u);
                view.WriteArray(0,new byte[320],0,320);ObserveNow(monitor,Host);
                WaitUntil(()=> (int)Field(monitor,"working")==0,"worker completes after mapping loss");
                Check(!(bool)Evidence(monitor).GetValue<bool>("CodeMismatchSeen"),"unknown protection skips conditional dispatch");
                Check(!Evidence(monitor).GetValue<bool>("HeartbeatValid"),"lost heartbeat remains incomplete");
                Check((int)Property(Field(session,"CheckedRegions"),"Count")==1,"unconditional region still checked without heartbeat");
                Set(Field(session,"Verifier"),"manifest",Manifest(MemoryFixture(true)));ObserveNow(monitor,Host);
                WaitUntil(()=> (int)Field(monitor,"working")==0,"independent mismatch worker completes");
                Check(Evidence(monitor).GetValue<bool>("CodeMismatchSeen"),"unconditional code mismatch found despite missing IPC");
                string summary=(string)Call(monitor,"Summary",false);
                Check(summary=="" || summary=="[测试版]","code and heartbeat diagnostics remain metadata only");
            }
            finally { ((IDisposable)monitor).Dispose(); }
        }
    }
    static void TargetSwitchPublication()
    {
        using(var child=Process.Start(new ProcessStartInfo(Host.MainModule.FileName,"--integrity-child") {UseShellExecute=false,CreateNoWindow=true}))
        using(var mapping=MemoryMappedFile.CreateNew("Local\\PAL98.RuntimeIntegrity.v1."+Host.Id,320))
        using(var view=mapping.CreateViewAccessor())
        {
            var monitor=New("RuntimeIntegrityMonitor");try
            {
                var initial=Snapshot(1);view.WriteArray(0,initial,0,initial.Length);ObserveNow(monitor,Host);
                WaitUntil(()=> (int)Field(monitor,"working")==0,"first target ready");
                Check(Evidence(monitor).GetValue<int>("ProcessId")==Host.Id,"first target identity");
                Call(monitor,"SelectTarget",new object[]{null});
                Check(Evidence(monitor).GetValue<int>("ProcessId")==Host.Id && (Evidence(monitor).GetValue<uint>("Alerts") & 1u)!=0,"normal detach retains score evidence");
                ObserveNow(monitor,Host);WaitUntil(()=> (int)Field(monitor,"working")==0,"same target reattach ready");
                var session=Field(monitor,"session");
                object barrier=Type("RuntimeIntegrityMonitor").GetField("ledgerSync",Stat).GetValue(null);
                Monitor.Enter(barrier);
                try
                {
                    var next=Snapshot(1|2);Put(next,12,BitConverter.GetBytes(4u));view.WriteArray(0,next,0,next.Length);ObserveNow(monitor,Host);
                    WaitUntil(()=> {var runtime=Field(Field(session,"Evidence"),"Runtime");return runtime!=null&&(uint)Field(runtime,"Sequence")==4;},"old worker reached publication barrier");
                    Call(monitor,"Observe",child);
                    var pending=Evidence(monitor);
                    Check(pending.GetValue<int>("ProcessId")==child.Id,"target B selected immediately while worker A busy");
                    Check(pending.GetValue<string>("ProcessCreationTime")==""&&pending.GetValue<string>("FileState")=="Incomplete","B has unverified identity placeholder");
                    Check(pending.GetValue<int>("Alerts")==0&&!pending.GetValue<bool>("CodeMismatchSeen"),"A warnings cleared before async B work");
                }
                finally { Monitor.Exit(barrier); }
                WaitUntil(()=> (int)Field(monitor,"working")==0,"old worker completion returns");
                Check(Evidence(monitor).GetValue<int>("ProcessId")==child.Id&&Evidence(monitor).GetValue<int>("Alerts")==0,"late A worker cannot overwrite B placeholder");
                ObserveNow(monitor,child);WaitUntil(()=> (int)Field(monitor,"working")==0,"B confirmed independently");
                Check(Evidence(monitor).GetValue<string>("ProcessCreationTime")==child.StartTime.ToUniversalTime().ToFileTimeUtc().ToString(),"B kernel creation time");
                Check(Evidence(monitor).GetValue<int>("Alerts")==0,"A runtime warnings do not leak to B");
            }
            finally { ((IDisposable)monitor).Dispose();if(!child.HasExited){child.Kill();child.WaitForExit(2000);} }
        }
    }
    static void DetachedTargetClearsAvailabilityOnly()
    {
        foreach(bool confirmed in new[]{false,true})
        {
            var monitor=New("RuntimeIntegrityMonitor");try
            {
                long generation=(long)Call(monitor,"SelectTarget",Host);
                var state=New("RuntimeIntegrityEvidence");Set(state,"RequestedProcessId",Host.Id);
                Set(state,"ReadFailed",true);Set(state,"DiagnosticUnavailable",true);Set(state,"FileRecheckInProgress",true);
                Set(state,"Files",Enum.Parse(Type("IntegrityCheckState"),confirmed?"Mismatch":"Match"));
                Set(state,"FileMismatchSeen",confirmed);Set(state,"PalDllMismatchSeen",confirmed);Set(state,"CodeMismatchSeen",confirmed);Set(state,"StickyAlerts",confirmed?3u:0u);
                Set(monitor,"evidence",state);
                Check(Evidence(monitor).GetValue<bool>("DiagnosticUnavailable")&&!((string)Call(monitor,"Summary",false)).Contains("运行诊断不可用"),"selected-game availability loss remains recorded without a title label");
                Call(monitor,"SelectTarget",new object[]{null});
                string summary=(string)Call(monitor,"Summary",false);var record=Evidence(monitor);
                Check(!summary.Contains("运行诊断不可用")&&!summary.Contains("核验读取失败"),"normal close clears transient availability labels");
                Check(!record.GetValue<bool>("DiagnosticUnavailable")&&!record.GetValue<bool>("ReadFailed")&&!record.GetValue<bool>("FileRecheckInProgress"),"detached metadata no longer claims a live failed check");
                Check(record.GetValue<int>("ProcessId")==Host.Id&&record.GetValue<bool>("FileMismatchSeen")==confirmed&&record.GetValue<bool>("CodeMismatchSeen")==confirmed,"detaching keeps target identity and confirmed file/code evidence");
                Check(summary==(confirmed?"[测试版]":""),"only confirmed DLL mismatch remains in title after exit");
                Call(monitor,"Publish",Host,generation,state);
                Check((string)Call(monitor,"Summary",false)==summary,"late pre-exit worker cannot restore stale availability warning");
                Call(monitor,"SelectTarget",Host);
                Check((string)Call(monitor,"Summary",false)=="","reattaching starts a fresh availability check");
            }finally{((IDisposable)monitor).Dispose();}
        }
    }
    static void QuietSuccessfulSummary()
    {
        var pending=New("RuntimeIntegrityEvidence");
        Check((string)Call(pending,"Summary",false)=="","initial incomplete state is not a player-facing warning");
        foreach(int protection in new[]{0,1,2,3,4})
        {
            var runtime=New("RuntimeIntegritySnapshot");Set(runtime,"Protection",protection);Set(pending,"Runtime",runtime);
            Check((string)Call(pending,"Summary",false)=="","normal coverage and preparation states stay in metadata");
        }
        Set(pending,"ReadFailed",true);Check((string)Call(pending,"Summary",false)=="","read failure is not DLL mismatch evidence");
        Set(pending,"ReadFailed",false);Set(pending,"DiagnosticUnavailable",true);
        Check((string)Call(pending,"Summary",false)=="","diagnostic availability never adds a title label");
        var state=New("RuntimeIntegrityEvidence");
        Set(state,"Frozen",true);Set(state,"HeartbeatValid",true);Set(state,"Runtime",Decode(Snapshot()));
        Set(state,"Files",Enum.Parse(Type("IntegrityCheckState"),"Match"));Set(state,"Code",Enum.Parse(Type("IntegrityCheckState"),"Match"));
        Check((string)Call(state,"Summary",false)=="" && (string)Call(state,"Summary",true)=="","successful title is quiet with or without cloud activation");
        var monitor=New("RuntimeIntegrityMonitor");try
        {
            Set(monitor,"evidence",state);Set(monitor,"observed",true);
            Check((string)Call(monitor,"Append","原有标题",false)=="原有标题","no added whitespace on quiet title");
            foreach(bool activated in new[]{false,true})
            {
                var data=new HObj();Call(monitor,"Fill",data,activated);var details=data.GetValue<HObj>("RuntimeIntegrity");
                Check(details.GetValue<bool>("CloudIdActivated")==activated && details.GetValue<string>("FileState")=="Match","record retains explicit cloud and file metadata");
            }
            Set(state,"FileMismatchSeen",true);
            Check((string)Call(state,"Summary",true)=="","non-DLL file differences are recorded without a test-version title");
            Set(state,"StickyAlerts",3u);Set(state,"PalDllMismatchSeen",true);
            string warning=(string)Call(state,"Summary",true);
            Check(warning=="[测试版]","DLL mismatch is the only player-facing label");
            Check(!warning.Contains("文件匹配")&&!warning.Contains("云ID")&&!warning.Contains("云认证"),"redundant success/cloud labels absent from warnings too");
        }finally{((IDisposable)monitor).Dispose();}
    }
    static void RestartRunAlertHistory()
    {
        var monitor=New("RuntimeIntegrityMonitor");
        try {
            long generation=(long)Call(monitor,"SelectTarget",Host);
            var old=New("RuntimeIntegrityEvidence");
            Set(old,"Identity",New("PalLiveProcessIdentity",Host.Id,Birth,"fixture-old.exe"));
            Set(old,"StickyAlerts",3u);Set(old,"FileMismatchSeen",true);Set(old,"CodeMismatchSeen",true);Set(old,"PalDllMismatchSeen",true);
            Set(old,"PalDllSha256",new string('a',64));Set(old,"PalDllVersion","1.7.1.2");
            Set(old,"FilesVerifiedAt",123L);Set(old,"ReadFailed",true);Set(old,"HeartbeatValid",true);Set(old,"LastAlert",Decode(Snapshot(3)));
            Call(monitor,"Publish",Host,generation,old);Call(monitor,"BeginRunHistory");
            Call(monitor,"SelectTarget",new object[]{null});generation=(long)Call(monitor,"SelectTarget",Host);
            Check(Evidence(monitor).GetValue<string>("PalDllSha256")==""&&!Evidence(monitor).GetValue<bool>("HeartbeatValid"),"restart history cannot lend an old DLL hash or heartbeat to new target");
            var next=New("RuntimeIntegrityEvidence");
            Set(next,"Identity",New("PalLiveProcessIdentity",Host.Id+1,Birth+1,"fixture-new.exe"));
            Set(next,"PalDllSha256",new string('b',64));Set(next,"PalDllVersion","1.7.2.0");
            Set(next,"PalDll",Enum.Parse(Type("IntegrityCheckState"),"Match"));Set(next,"Files",Enum.Parse(Type("IntegrityCheckState"),"Match"));
            Set(next,"Code",Enum.Parse(Type("IntegrityCheckState"),"Match"));Call(monitor,"Publish",Host,generation,next);
            var record=Evidence(monitor);string title=(string)Call(monitor,"Summary",false);
            Check(record.GetValue<uint>("Alerts")==3&&record.GetValue<bool>("FileMismatchSeen")&&record.GetValue<bool>("CodeMismatchSeen"),"P restart retains confirmed anomalies from old process segment");
            Check(title=="","historical diagnostics do not relabel the current approved DLL");
            Check(record.GetValue<bool>("RunPalDllMismatchSeen")&&!record.GetValue<bool>("PalDllMismatchSeen")&&record.GetValue<bool>("PalDllApproved"),"historical DLL mismatch remains separate from current classification");
            Check(record.GetValue<string>("FilesVerifiedAtQpc")=="0"&&!record.GetValue<bool>("ReadFailed")&&record.GetValue<string>("CodeState")=="Match","new target availability and verification states remain independent");
            Check(record.GetValue<int>("LastAlertProcessId")==Host.Id&&record.GetValue<string>("LastAlertProcessCreationTime")==Birth.ToString(),"last alert retains its original process provenance");
            var identityArgs=new object[]{null,null};Type("RuntimeIntegrityMonitor").GetMethod("CompetitionIdentity",Inst).Invoke(monitor,identityArgs);
            Check((string)identityArgs[0]==new string('b',64)&&(string)identityArgs[1]=="1.7.2.0","online identity always comes from the current target");
            Call(monitor,"ResetRunHistory");
            Check(Evidence(monitor).GetValue<uint>("Alerts")==0&&!(bool)Evidence(monitor).GetValue<bool>("RunPalDllMismatchSeen"),"new run clears cross-process history");
            Set(next,"StickyAlerts",2u);Call(monitor,"Publish",Host,generation,next);Call(monitor,"BeginRunHistory");Call(monitor,"ResetRunHistory");
            Check(Evidence(monitor).GetValue<uint>("Alerts")==2,"Reset still cannot erase same-process confirmed evidence");
        } finally { ((IDisposable)monitor).Dispose(); }
    }
    static void DiagnosticStartupGrace()
    {
        using(var mapping=MemoryMappedFile.CreateNew("Local\\PAL98.RuntimeIntegrity.v1."+Host.Id,320))
        using(var view=mapping.CreateViewAccessor())
        {
            var monitor=New("RuntimeIntegrityMonitor");try
            {
                ObserveNow(monitor,Host);WaitUntil(()=> (int)Field(monitor,"working")==0,"initial pending diagnostic finishes in background");
                var session=Field(monitor,"session");
                Check(!Evidence(monitor).GetValue<bool>("DiagnosticUnavailable"),"startup grace is quiet");
                Check(!((string)Call(monitor,"Summary",false)).Contains("核验未完成"),"startup progress stays out of title");
                Set(session,"StartedAt",Stopwatch.GetTimestamp()-31*Stopwatch.Frequency);
                ObserveNow(monitor,Host);WaitUntil(()=> (int)Field(monitor,"working")==0,"expired startup grace observed");
                Check(Evidence(monitor).GetValue<bool>("DiagnosticUnavailable"),"persistent missing diagnostic is reported after grace");
                Check(!((string)Call(monitor,"Summary",false)).Contains("运行诊断不可用"),"expired diagnostic availability stays in metadata, not in the title");
                var bytes=Snapshot();view.WriteArray(0,bytes,0,bytes.Length);
                ObserveNow(monitor,Host);WaitUntil(()=> (int)Field(monitor,"working")==0,"valid diagnostic recovers");
                Check(!Evidence(monitor).GetValue<bool>("DiagnosticUnavailable"),"actual recovery clears availability warning");
            }finally{((IDisposable)monitor).Dispose();}
        }
    }
    static void SeqlockReadAndExpiry()
    {
        using(var reader=(IDisposable)New("IntegrityProcessReader",Host.Id))
        {
            object identity=Field(reader,"Identity"), previous;
            using(var mapping=MemoryMappedFile.CreateNew("Local\\PAL98.RuntimeIntegrity.v1."+Host.Id,320))
            using(var view=mapping.CreateViewAccessor())
            {
                var bytes=Snapshot();view.WriteArray(0,bytes,0,bytes.Length);
                previous=Static("RuntimeIntegrityReader","Read",identity,Stopwatch.Frequency,null);
                Check(previous!=null,"fresh snapshot read with time captured after copying");
                Put(bytes,12,BitConverter.GetBytes(3u));view.WriteArray(0,bytes,0,bytes.Length);
                Check(ReferenceEquals(previous,Static("RuntimeIntegrityReader","Read",identity,Stopwatch.Frequency,previous)),"busy writer retains recent same-session snapshot");
                long originalHeartbeat=(long)Field(previous,"Heartbeat");
                Check((long)Field(previous,"Heartbeat")==originalHeartbeat,"fallback never extends heartbeat");
                Set(previous,"Heartbeat",Stopwatch.GetTimestamp()-4*Stopwatch.Frequency);
                Check(Static("RuntimeIntegrityReader","Read",identity,Stopwatch.Frequency,previous)==null,"busy writer cannot keep expired heartbeat alive");
                previous=Decode(Snapshot());bytes=Snapshot();bytes[0]^=1;view.WriteArray(0,bytes,0,bytes.Length);
                Check(Static("RuntimeIntegrityReader","Read",identity,Stopwatch.Frequency,previous)==null,"stable malformed snapshot never uses old success");
                bytes=Snapshot();Put(bytes,32,BitConverter.GetBytes(Stopwatch.GetTimestamp()+Stopwatch.Frequency));view.WriteArray(0,bytes,0,bytes.Length);
                Check(Static("RuntimeIntegrityReader","Read",identity,Stopwatch.Frequency,previous)==null,"genuinely future heartbeat still invalid");
            }
            Check(Static("RuntimeIntegrityReader","Read",identity,Stopwatch.Frequency,previous)==null,"missing mapping never uses cached success");
        }
    }
    static void AdvanceMonitor(object monitor,object session,MemoryMappedViewAccessor view)
    {
        var bytes=Snapshot();view.WriteArray(0,bytes,0,bytes.Length);Set(session,"NextFileSlice",0L);ObserveNow(monitor,Host);
        WaitUntil(()=> (int)Field(monitor,"working")==0,"scan slice finishes");
    }
    static void StartupIdentityRetry()
    {
        string dll=Path.Combine(Path.GetDirectoryName(Host.MainModule.FileName),"PAL.dll");
        byte[] bytes=Encoding.ASCII.GetBytes("restart identity read retry fixture");
        File.WriteAllBytes(dll,bytes);
        var monitor=New("RuntimeIntegrityMonitor");
        try {
            using(var held=new FileStream(dll,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
                ObserveNow(monitor,Host);
                WaitUntil(()=> (int)Field(monitor,"working")==0,"initial locked DLL read completes");
                Check(Evidence(monitor).GetValue<bool>("ReadFailed") && Evidence(monitor).GetValue<string>("PalDllSha256")=="",
                    "temporary sharing failure cannot certify a new process using the old DLL identity");
            }
            WaitUntil(()=> { Call(monitor,"Observe",Host); return Evidence(monitor).GetValue<string>("PalDllSha256")==Hash(bytes); },
                "released startup DLL recovers automatically without focus changes or manual retry");
        } finally { ((IDisposable)monitor).Dispose(); }
    }
    static void PeriodicVerificationStability()
    {
        string json=MemoryFixture(false).Replace("\"expected\":\"9090\"","\"expected\":\"4d5a\"");
        string prefix=Directory.GetCurrentDirectory().Substring(Path.GetDirectoryName(Host.MainModule.FileName).Length+1).Replace('\\','/');
        json=json.Replace("\"path\":\"","\"path\":\""+prefix+"/")
            .Replace("\"file\":\"config.ini\"","\"file\":\""+prefix+"/config.ini\"")
            .Replace("\"absent_files\":[\"ReShade.dll\"]","\"absent_files\":[\""+prefix+"/ReShade.dll\"]");
        byte[] fixtureDll=new byte[1024*1024+13];fixtureDll[0]=0x4d;fixtureDll[1]=0x5a;
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Host.MainModule.FileName),"PAL.dll"),fixtureDll);
        int files=json.IndexOf("\"files\":[",StringComparison.Ordinal)+9;
        json=json.Insert(files,FileJson("PAL.dll",fixtureDll)+",");
        using(var mapping=MemoryMappedFile.CreateNew("Local\\PAL98.RuntimeIntegrity.v1."+Host.Id,320))
        using(var view=mapping.CreateViewAccessor())
        {
            var monitor=New("RuntimeIntegrityMonitor");try
            {
                var bytes=Snapshot();view.WriteArray(0,bytes,0,bytes.Length);ObserveNow(monitor,Host);
                WaitUntil(()=> (int)Field(monitor,"working")==0,"bootstrap fixture session");
                var session=Field(monitor,"session");var old=Field(session,"Verifier") as IDisposable;if(old!=null)old.Dispose();
                var fixtureManifest=Manifest(json);var catalog=Array.CreateInstance(Type("ReleaseIntegrityManifest"),1);catalog.SetValue(fixtureManifest,0);
                Set(session,"Catalog",catalog);Set(session,"Manifest",null);Set(session,"Verifier",null);Set(session,"Evidence",New("RuntimeIntegrityEvidence"));
                Set(session,"NextFileScan",0L);Set(session,"NativeReady",true);
                var mode=Mode();var timing=Field(monitor,"timingReader");Set(timing,"cached",mode);Set(timing,"observedProcess",Host);Set(timing,"nextRetry",long.MaxValue);
                for(int i=0;i<100;++i){AdvanceMonitor(monitor,session,view);if(Evidence(monitor).GetValue<string>("FileState")=="Match"&&Evidence(monitor).GetValue<string>("CodeState")=="Match")break;}
                Check((string)Call(monitor,"Summary",false)=="[测试版]","supported synthetic candidate remains unapproved without progress labels");
                Check((long)Field(session,"NextFileScan")-Stopwatch.GetTimestamp()>299*Stopwatch.Frequency,"full rescan waits five minutes after completion");
                long verified=long.Parse(Evidence(monitor).GetValue<string>("FilesVerifiedAtQpc"));Check(verified>0,"completed file check has timestamp");
                Set(session,"NextFileScan",0L);AdvanceMonitor(monitor,session,view);
                Check(Evidence(monitor).GetValue<bool>("FileRecheckInProgress")&&Evidence(monitor).GetValue<string>("FileState")=="Match","routine unfinished rescan retains last complete match");
                Check((string)Call(monitor,"Summary",false)=="[测试版]","routine rescan does not flash incomplete");
                var verifier=Field(session,"Verifier");long position=((FileStream)Field(verifier,"stream")).Position;
                bytes=Snapshot();view.WriteArray(0,bytes,0,bytes.Length);ObserveNow(monitor,Host);WaitUntil(()=> (int)Field(monitor,"working")==0,"heartbeat without due file slice");
                Check(((FileStream)Field(verifier,"stream")).Position==position,"lightweight heartbeat does not consume another file slice before one second");
                object barrier=Type("RuntimeIntegrityMonitor").GetField("ledgerSync",Stat).GetValue(null);Monitor.Enter(barrier);
                try
                {
                    bytes=Snapshot();Put(bytes,12,BitConverter.GetBytes(4u));view.WriteArray(0,bytes,0,bytes.Length);Set(session,"NextFileSlice",0L);ObserveNow(monitor,Host);
                    WaitUntil(()=> {var s=Field(Field(session,"Evidence"),"Runtime");return s!=null&&(uint)Field(s,"Sequence")==4;},"worker stages new evidence");
                    Check((string)Call(monitor,"Summary",false)=="[测试版]","intermediate code state is not published while worker runs");
                }finally{Monitor.Exit(barrier);}
                WaitUntil(()=> (int)Field(monitor,"working")==0,"publication completes");
                for(int i=0;i<100 && Evidence(monitor).GetValue<bool>("FileRecheckInProgress");++i)
                {AdvanceMonitor(monitor,session,view);Check((string)Call(monitor,"Summary",false)=="[测试版]","all background slices retain classification without progress labels");}
                Check(!Evidence(monitor).GetValue<bool>("FileRecheckInProgress"),"background round completes");
                using(var locked=new FileStream("PAL.EXE",FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                {
                    Set(session,"NextFileScan",0L);AdvanceMonitor(monitor,session,view);
                    for(int i=0;i<30&&!Evidence(monitor).GetValue<bool>("ReadFailed");++i)AdvanceMonitor(monitor,session,view);
                    Check(Evidence(monitor).GetValue<string>("FileState")=="Incomplete"&&Evidence(monitor).GetValue<bool>("ReadFailed")&&(string)Call(monitor,"Summary",false)=="[测试版]","read failure changes metadata without adding a title label");
                }
                Set(session,"NextFileScan",0L);
                for(int i=0;i<100;++i){AdvanceMonitor(monitor,session,view);if(!Evidence(monitor).GetValue<bool>("FileRecheckInProgress"))break;}
                Check((string)Call(monitor,"Summary",false)=="[测试版]","successful retry recovers unavailable file state");
                File.WriteAllBytes("DATA.MKF",new byte[]{9,2,3});Set(session,"NextFileScan",0L);
                for(int i=0;i<100&&!Evidence(monitor).GetValue<bool>("FileMismatchSeen");++i)AdvanceMonitor(monitor,session,view);
                Check(Evidence(monitor).GetValue<bool>("FileMismatchSeen")&&(string)Call(monitor,"Summary",false)=="[测试版]","changed non-DLL core does not change the candidate classification");
            }finally{((IDisposable)monitor).Dispose();}
        }
        var standalone=Manifest(Fixture());using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),standalone,Mode()))
        {
            int hashes=0;
            while(!(bool)Property(verifier,"Complete"))
            {
                int read=(int)Call(verifier,"AdvanceBackground");Check(read<=256*1024,"background byte cap");
                int complete=0;foreach(DictionaryEntry item in (IDictionary)Field(verifier,"results"))if(Field(item.Value,"Hash")!=null)complete++;
                Check(complete-hashes<=1,"one file completion per slice");hashes=complete;
            }
        }
    }
    static void OfficialPalDllClassification()
    {
        var manifest=Static("ReleaseIntegrityManifest","LoadEmbedded");
        object current=((IEnumerable)Property(manifest,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Action<long,string,string,bool> verify=(size,hash,version,missing)=>{
            using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,Mode()))
            {
                var result=New("IntegrityFileResult");Set(result,"Size",size);Set(result,"Hash",hash);Set(result,"Missing",missing);
                ((IDictionary)Field(verifier,"results"))["PAL.dll"]=result;Call(verifier,"EvaluatePalDll");
                Check(Property(verifier,"PalDllState").ToString()==(version==null?"Mismatch":"Match"),"DLL identity classification "+(version??"test"));
                Check((string)Property(verifier,"PalDllVersion")== (version??""),"DLL recognized release metadata");
            }
        };
        long currentSize=(long)Property(current,"size");string currentHash=(string)Property(current,"sha256");
        verify(currentSize,currentHash,"1.6.8.10",false);
        verify(2064384,"064A85DEF9EBE62652CC89B228413A9F1055335961016F1F927F2748CD9A440E","1.6.8.12",false);
        verify(2064385,"064A85DEF9EBE62652CC89B228413A9F1055335961016F1F927F2748CD9A440E",null,false);
        verify(2105856,"DAFCD51E09866016E565F9CFE6C10497E3F8C9680D489D692E1C0C0C35DD8304","1.6.8.16",false);
        verify(2105857,"DAFCD51E09866016E565F9CFE6C10497E3F8C9680D489D692E1C0C0C35DD8304",null,false);
        verify(2105856,"DAFCD51E09866016E565F9CFE6C10497E3F8C9680D489D692E1C0C0C35DD8305",null,false);
        verify(2144256,"06E10F2BE0D610F7DCADAC8BD0EB146A155409D9BB53D6EF290D8460B58152D1","1.6.8.17",false);
        verify(2144257,"06E10F2BE0D610F7DCADAC8BD0EB146A155409D9BB53D6EF290D8460B58152D1",null,false);
        verify(2144256,"06E10F2BE0D610F7DCADAC8BD0EB146A155409D9BB53D6EF290D8460B58152D0",null,false);
        verify(2144256,"159FE8A10CBCBF7F544E8DAEB2CA544ADABE03F52F46028D3BA5B1EFA86BB703","1.7.0.0",false);
        verify(2144257,"159FE8A10CBCBF7F544E8DAEB2CA544ADABE03F52F46028D3BA5B1EFA86BB703",null,false);
        verify(2144256,"159FE8A10CBCBF7F544E8DAEB2CA544ADABE03F52F46028D3BA5B1EFA86BB700",null,false);
        verify(526336,"B3BC8A7B53CB92A8E7910C3B6E3176CDFEB888CA50CBA79C8E26C4F8E9B634E6","1.14",false);
        verify(477184,"CB47B9E66119DE098C3D4D9BC6A1FE2D9C0672D1AFC2A13D8110F3A98A8AC8B0","1.02",false);
        verify(1986560,"252e2938d30775f0d9d1ed6f82ada672f2d7e1abab4ed37e6d0760a2d8098c51",null,false);
        verify(currentSize,new string('0',64),null,false);verify(currentSize+1,currentHash,null,false);verify(currentSize,currentHash,null,true);
        using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),manifest,Mode()))
        {
            Call(verifier,"EvaluatePalDll");Check(Property(verifier,"PalDllState").ToString()=="Incomplete","DLL not yet scanned is unclassified");
            var unreadable=New("IntegrityFileResult");Set(unreadable,"Error","access denied");((IDictionary)Field(verifier,"results"))["PAL.dll"]=unreadable;
            Call(verifier,"EvaluatePalDll");Check(Property(verifier,"PalDllState").ToString()=="Incomplete","read error is not invented test-version evidence");
        }
        var evidence=New("RuntimeIntegrityEvidence");Set(evidence,"Files",Enum.Parse(Type("IntegrityCheckState"),"Mismatch"));Set(evidence,"FileMismatchSeen",true);
        Set(evidence,"PalDll",Enum.Parse(Type("IntegrityCheckState"),"Match"));Set(evidence,"PalDllVersion","1.14");Set(evidence,"DiagnosticUnavailable",true);
        Set(evidence,"ReadFailed",true);Set(evidence,"StickyAlerts",127u);Set(evidence,"CodeMismatchSeen",true);
        var unavailable=New("RuntimeIntegritySnapshot");Set(unavailable,"Protection",4);Set(evidence,"Runtime",unavailable);
        Check((string)Call(evidence,"Summary",false)==""&&(string)Call(evidence,"Summary",true)=="","approved DLL stays quiet with every diagnostic flag and unavailable protection");
        var export=new HObj();Call(evidence,"Fill",export,false);var details=export.GetValue<HObj>("RuntimeIntegrity");
        Check(details.GetValue<string>("FileState")=="Mismatch"&&details.GetValue<bool>("FileMismatchSeen")&&details.GetValue<bool>("DiagnosticUnavailable"),"other check results remain in score metadata");
        Check(details.GetValue<string>("PalDllState")=="Match"&&details.GetValue<string>("PalDllVersion")=="1.14","DLL classification has independent metadata");
        Set(evidence,"PalDll",Enum.Parse(Type("IntegrityCheckState"),"Mismatch"));Check((string)Call(evidence,"Summary",false)=="[测试版]","unknown DLL alone selects test-version label");
        Set(evidence,"PalDll",Enum.Parse(Type("IntegrityCheckState"),"Match"));Set(evidence,"PalDllMismatchSeen",true);
        Check((string)Call(evidence,"Summary",false)=="[测试版]","confirmed DLL mismatch remains in the same-process record");
    }
    static void BuildCatalogSelectsHashNotVersion()
    {
        string json=Fixture();byte[] a={1,6,8,10}, b={1,6,8,11};
        Func<byte[],string,string> definition=(bytes,version)=>json.Replace("\"files\":["+FileJson("PAL.EXE",File.ReadAllBytes("PAL.EXE")),
            "\"files\":["+FileJson("PAL.dll",bytes)+","+FileJson("PAL.EXE",File.ReadAllBytes("PAL.EXE"))).Replace("fixture-build",version);
        var first=Manifest(definition(a,"1.6.8.10"));var second=Manifest(definition(b,"1.6.8.11"));
        Array catalog=Array.CreateInstance(Type("ReleaseIntegrityManifest"),2);catalog.SetValue(first,0);catalog.SetValue(second,1);
        foreach(var bytes in new[]{a,b,new byte[]{1,6,8,99}}) {
            File.WriteAllBytes("PAL.dll",bytes);
            using(var verifier=(IDisposable)New("ReleaseIntegrityVerifier",Directory.GetCurrentDirectory(),catalog,Mode())) {
                int turns=0;while(!(bool)Property(verifier,"Complete")) {Check((int)Call(verifier,"Advance")<=512*1024,"catalog discovery keeps slice budget");if(++turns>500)throw new Exception("catalog scan never completes");}
                string build=bytes==a?"1.6.8.10":bytes==b?"1.6.8.11":null;
                object selected=Property(verifier,"SelectedManifest");
                Check(build==null?selected==null:(string)Property(selected,"build")==build,"baseline follows full DLL hash");
                Check(Property(verifier,"State").ToString()==(build==null?"Incomplete":"Match"),"unknown build never reuses another code baseline");
                Check(Property(verifier,"PalDllState").ToString()=="Mismatch","supported synthetic candidate is not an approved DLL");
                Check((string)Property(verifier,"PalDllVersion")== (build??""),"record explicit revision instead of current");
                Check((string)Property(verifier,"PalDllSha256")==Hash(bytes),"record actual DLL SHA256");
                Check(selected==null || ((string)Property(selected,"ManifestSha256")).Length==64,"record exact manifest identity");
            }
        }
        var embedded=(Array)Static("ReleaseIntegrityManifest","LoadCatalog");Check(embedded.Length>=4,"prior and candidate manifests retained");
        var revisions=embedded.Cast<object>().Select(m=>(string)Property(m,"build")).ToArray();
        Check(revisions.Contains("1.6.8.10") && revisions.Contains("1.6.8.11") && revisions.Contains("1.6.8.12"),"same display version has independent baselines");
        var candidate=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.6.8.14");
        var candidateDll=((IEnumerable)Property(candidate,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(candidateDll,"size"),(string)Property(candidateDll,"sha256"))==null,"r14 remains experimental despite an exact code baseline");
        Check((string)Property(candidate,"source_state")=="dirty" && ((string)Property(candidate,"source_commit")).Length==40,"r14 records the explicit source revision and uncommitted state");
        var online=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.6.8.15");
        var onlineDll=((IEnumerable)Property(online,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(onlineDll,"size"),(string)Property(onlineDll,"sha256"))==null,"r15 remains experimental with its own matched baseline");
        Check(((string)Property(online,"source_state")).Contains("source_inventory_sha256="),"r15 records the dirty source inventory identity");
        var restart=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.6.8.16");
        var integrated=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.6.8.17");
        var v171Anu=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.1.2");
        var v172r1=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.1" &&
            ((IEnumerable)Property(m,"files")).Cast<object>().Any(f=>(string)Property(f,"path")=="PAL.dll" &&
                (string)Property(f,"sha256")=="e882561826fe5e44db113739a91cef67654f9f27e0fda5cc2e2919158a1b8f0d"));
        var v172r1Dll=((IEnumerable)Property(v172r1,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(v172r1Dll,"size")==2233344 && (string)Property(v172r1Dll,"sha256")=="e882561826fe5e44db113739a91cef67654f9f27e0fda5cc2e2919158a1b8f0d","v1.72 revision 1 catalog pins the actual competition release");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v172r1Dll,"size"),(string)Property(v172r1Dll,"sha256")) as string == "1.7.2.1","v1.72 revision 1 exact bytes select their own embedded catalog");
        var displayCandidate=embedded.Cast<object>().Single(m=>((string)Property(m,"release_id")).EndsWith("01d8b88fef06232b857be88aba9de6d8d00577d3496fb3032381de4a55a20afa"));
        var displayDll=((IEnumerable)Property(displayCandidate,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((string)Property(displayCandidate,"build")=="1.7.2.1" && (string)Property(displayDll,"sha256")=="01d8b88fef06232b857be88aba9de6d8d00577d3496fb3032381de4a55a20afa",
            "same-version display candidate has its own exact DLL/MAP baseline");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(displayDll,"size"),(string)Property(displayDll,"sha256")) as string == "1.7.2.1",
            "general v1.72 package display revision is locally approved by exact bytes");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(displayDll,"size"),new string('f',64))==null &&
            Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(displayDll,"size")+1,(string)Property(displayDll,"sha256"))==null,
            "general package approval cannot promote other hashes or sizes");
        var v172r2=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.2" && ((string)Property(m,"release_id")).EndsWith("ac725edce8c2a0c8"));
        var v172r2Dll=((IEnumerable)Property(v172r2,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(v172r2Dll,"size")==2233856 && (string)Property(v172r2Dll,"sha256")=="ac725edce8c2a0c817ffb4029c8eb9ecb4b0ff41220818aa2a1d4cae06b7cf75",
            "v1.72 revision 2 pins the actual Wine God release and matched MAP");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v172r2Dll,"size"),(string)Property(v172r2Dll,"sha256")) as string == "1.7.2.2",
            "v1.72 revision 2 is an official DLL by exact identity");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v172r2Dll,"size"),new string('e',64))==null &&
            Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v172r2Dll,"size")+1,(string)Property(v172r2Dll,"sha256"))==null,
            "v1.72 revision 2 rejects unknown hashes and wrong sizes");
        var relay=embedded.Cast<object>().Single(m=>((string)Property(m,"release_id")).EndsWith("2ce7c6817456bf1b"));
        var relayDll=((IEnumerable)Property(relay,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(relayDll,"size")==2236416 && (string)Property(relayDll,"sha256")=="2ce7c6817456bf1b5ad6dc5114bcbffb38cc1f9bc16ecd8e70140be65f371c1a","relay build pins exact native bytes while retaining old release");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2236416L,(string)Property(relayDll,"sha256")) as string=="1.7.2.2","relay exact build recognized locally");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2236416L,new string('e',64))==null,"relay same-size unknown bytes remain unrecognized");
        var maintenance=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.3");
        var maintenanceDll=((IEnumerable)Property(maintenance,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(maintenanceDll,"size")==2206208 && (string)Property(maintenanceDll,"sha256")=="54b4fbf397c22a4eb7910f6719fbae1c8331bd586aa819b20183ca991e8c30f8","v1.72 maintenance pins exact native bytes");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2206208L,(string)Property(maintenanceDll,"sha256")) as string=="1.7.2.3","maintenance build selects its matching embedded catalog");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2206208L,new string('e',64))==null,"same-size unknown maintenance bytes remain rejected");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2206209L,(string)Property(maintenanceDll,"sha256"))==null,"wrong-size maintenance build remains rejected");
        var namedContent=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.4");
        foreach(var profile in ((IEnumerable)Property(namedContent,"profiles")).Cast<object>())
            Check(!((IEnumerable)Property(profile,"files")).Cast<object>().Any(f=>((string)Property(f,"path")).StartsWith("patches/",StringComparison.OrdinalIgnoreCase)),"original catalog does not bind ZIP or sidecar bytes");
        var namedContentDll=((IEnumerable)Property(namedContent,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(namedContentDll,"size")==2206208 && (string)Property(namedContentDll,"sha256")=="4ad3fe1853546f72c4eb46512b0e9f1aae6b275b8d0ddf9b0dfdf606b9270748","v1.72 maintenance pins exact native bytes");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2206208L,(string)Property(namedContentDll,"sha256")) as string=="1.7.2.4","maintenance build selects its matching embedded catalog");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2206208L,new string('e',64))==null,"same-size unknown maintenance bytes remain rejected");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2206209L,(string)Property(namedContentDll,"sha256"))==null,"wrong-size maintenance build remains rejected");
        var currentOriginal=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.5");
        var currentOriginalDll=((IEnumerable)Property(currentOriginal,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(currentOriginalDll,"size")==2204672 && (string)Property(currentOriginalDll,"sha256")=="42e5ac90f1b39a5f55d33647e1ad1f03091454f02ad1304f4dfbf2d201ac2e50","v1.72 maintenance pins exact native bytes");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2204672L,(string)Property(currentOriginalDll,"sha256")) as string=="1.7.2.5","maintenance build selects its matching embedded catalog");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2204672L,new string('e',64))==null,"same-size unknown maintenance bytes remain rejected");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2204673L,(string)Property(currentOriginalDll,"sha256"))==null,"wrong-size maintenance build remains rejected");
        var r6=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.6");
        var r6Dll=((IEnumerable)Property(r6,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r6Dll,"size")==2204672 && (string)Property(r6Dll,"sha256")=="3de90ab2565ea49dc0c15a03c1cacd0904b8c4b26f36a6da101b110a7f0993c0","r6 catalog pins the delivered MP3 maintenance DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2204672L,(string)Property(r6Dll,"sha256")) as string=="1.7.2.6","r6 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2204672L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2204673L,(string)Property(r6Dll,"sha256"))==null,"r6 approval rejects other bytes and sizes");
        foreach(var profile in ((IEnumerable)Property(r6,"profiles")).Cast<object>())
            Check(!((IEnumerable)Property(profile,"files")).Cast<object>().Any(f=>((string)Property(f,"path")).StartsWith("patches/",StringComparison.OrdinalIgnoreCase)),"r6 runtime identity excludes archive packaging bytes");
        var r7=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.9");
        var r7Dll=((IEnumerable)Property(r7,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r7Dll,"size")==2216960 && (string)Property(r7Dll,"sha256")=="d4dc0ac3d6995574b973a80bc72d90b83edd01ee61159e1c4621f64e0d063b2b","r7 catalog pins the final coordinate and rule overlay DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2216960L,(string)Property(r7Dll,"sha256")) as string=="1.7.2.9","r7 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2216960L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2216961L,(string)Property(r7Dll,"sha256"))==null,"r7 approval rejects altered bytes and sizes");
        var r10=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.5.0");
        var r10Dll=((IEnumerable)Property(r10,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r10Dll,"size")==2228224 && (string)Property(r10Dll,"sha256")=="3b0f009c01c5764d76602de4ace8aa91369ee2b757d42e5379aa246faf4cf332","r10 binds the exact 1.7.5 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2228224L,(string)Property(r10Dll,"sha256")) as string=="1.7.5.0","r10 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2228224L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2228225L,(string)Property(r10Dll,"sha256"))==null,"r10 rejects altered bytes and wrong sizes");
        var r11=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.6.0");
        var r11Dll=((IEnumerable)Property(r11,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r11Dll,"size")==2231808 && (string)Property(r11Dll,"sha256")=="46779957a3b2056632d9b80b8322f7ecda70476ec0f6f71e96c41e2fedcba6a0","r11 binds the exact 1.7.6 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2231808L,(string)Property(r11Dll,"sha256")) as string=="1.7.6.0","r11 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2231808L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2231809L,(string)Property(r11Dll,"sha256"))==null,"r11 rejects altered bytes and wrong sizes");
        var r12=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.6.1");
        var r12Dll=((IEnumerable)Property(r12,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r12Dll,"size")==2233344 && (string)Property(r12Dll,"sha256")=="b679991d9289eb36d913ff5439f5617ff49ad9d1d7cc621faa72d54eaf9692fd","r12 binds the exact 1.7.6.1 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2233344L,(string)Property(r12Dll,"sha256")) as string=="1.7.6.1","r12 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2233344L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2233345L,(string)Property(r12Dll,"sha256"))==null,"r12 rejects altered bytes and wrong sizes");
        var r13=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.6.2");
        var r13Dll=((IEnumerable)Property(r13,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r13Dll,"size")==2235392 && (string)Property(r13Dll,"sha256")=="009ba46ee603dd33600c505482c33bd48e25f514d1ab129e8fbe5f2c8876e253","r13 binds the exact 1.7.6.2 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2235392L,(string)Property(r13Dll,"sha256")) as string=="1.7.6.2","r13 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2235392L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2235393L,(string)Property(r13Dll,"sha256"))==null,"r13 rejects altered bytes and wrong sizes");
        var r14=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.6.3");
        var r14Dll=((IEnumerable)Property(r14,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r14Dll,"size")==2235904 && (string)Property(r14Dll,"sha256")=="09624f936f3ba51fb7540ddf75f132727248b8500a8e37569c04a2b302423c9c","r14 binds the exact 1.7.6.3 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2235904L,(string)Property(r14Dll,"sha256")) as string=="1.7.6.3","r14 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2235904L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2235905L,(string)Property(r14Dll,"sha256"))==null,"r14 rejects altered bytes and wrong sizes");
        var r15=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.7.0");
        var r15Dll=((IEnumerable)Property(r15,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r15Dll,"size")==2236416 && (string)Property(r15Dll,"sha256")=="c6a094b92d3fcb7e395396c5335be2fe2c64a7a08870cabc549e4198f97642fb","r15 binds the exact 1.7.7.0 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2236416L,(string)Property(r15Dll,"sha256")) as string=="1.7.7.0","r15 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2236416L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2236417L,(string)Property(r15Dll,"sha256"))==null,"r15 rejects altered bytes and wrong sizes");
        var r16=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.7.1");
        var r16Dll=((IEnumerable)Property(r16,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r16Dll,"size")==2237440 && (string)Property(r16Dll,"sha256")=="e620228a002ec38ede02d0d757d37571851e3ce09d42ce70abe07bac5f6741f2","r16 binds the exact 1.7.7.1 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2237440L,(string)Property(r16Dll,"sha256")) as string=="1.7.7.1","r16 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2237440L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2237441L,(string)Property(r16Dll,"sha256"))==null,"r16 rejects altered bytes and wrong sizes");
        var r17=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.7.2");
        var r17Dll=((IEnumerable)Property(r17,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r17Dll,"size")==2245120 && (string)Property(r17Dll,"sha256")=="67a22122bbf8304bfc48098f22b457b1597aebd251d48afeb67a667b90e7c561","r17 binds the exact 1.7.7.2 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2245120L,(string)Property(r17Dll,"sha256")) as string=="1.7.7.2","r17 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2245120L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2245121L,(string)Property(r17Dll,"sha256"))==null,"r17 rejects altered bytes and wrong sizes");
        var r18=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.7.3");
        var r18Dll=((IEnumerable)Property(r18,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(r18Dll,"size")==2250752 && (string)Property(r18Dll,"sha256")=="e959f017f27454f11f9767d7966c5f699751ed03f1d37a1e7ff4fbd49266d6ac","r18 binds the exact 1.7.7.3 release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2250752L,(string)Property(r18Dll,"sha256")) as string=="1.7.7.3","r18 exact bytes are official");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2250752L,new string('e',64))==null && Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2250753L,(string)Property(r18Dll,"sha256"))==null,"r18 rejects altered bytes and wrong sizes");
        var v173=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.3.0");
        var v173Dll=((IEnumerable)Property(v173,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(v173Dll,"size")==2206208 && (string)Property(v173Dll,"sha256")=="b67309544504a1a7223eff1324d8ac42b2ed8bc4e9b3663d645b05eb20d3a95f","v1.7.3 catalog pins the final original challenge release DLL");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v173Dll,"size"),(string)Property(v173Dll,"sha256")) as string == "1.7.3.0","final v1.7.3 bytes select the matching embedded catalog");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2186240L,"fbfff524849dbaab4cfdf73593fbc90ad24b0b339a3fde77302de153dec399bd")==null,"superseded v1.7.3 candidate is not silently treated as this release");
        var v172=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.2.0");
        var v172Dll=((IEnumerable)Property(v172,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        var v172Helper=((IEnumerable)Property(v172,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="Pal98ProcessHelper.exe");
        var v172Winmm=((IEnumerable)Property(v172,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="winmm.dll");
        Check((long)Property(v172Winmm,"size")==399360 && (string)Property(v172Winmm,"sha256")=="8f942204e0c0ed772bbcb118328b5ebb5eb0e1f1f9d1cbed73f0ecd3d2db2e7c","v1.7.2 required DxWrapper winmm stub identity");
        Check((long)Property(v172Dll,"size")==2183168 && (string)Property(v172Dll,"sha256")=="58cb4b5b25ebcc230488dfa9e0aec37121bcdfed69e147039128f8a1b2ed5f39","v1.7.2 initialized gameplay publication frozen DLL identity");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2187776L,"96261d617492aabae629981745dbcdf5df5dd29397bc6349dfec65f6b8d3127c")==null,"superseded session-check candidate is not the current formal build");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2186752L,"b26679728e14156c2e529c483e75459e54b605600186b7e970032b07e086a884")==null,"superseded startup-race candidate is not the current formal build");
        Check((long)Property(v172Helper,"size")==1251328 && (string)Property(v172Helper,"sha256")=="bf05bbf7e08192a6b1887f1f481c89a630aaf31f4f56e5bba440e46d666c4039","v1.7.2 matching restart helper identity");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2182144L,"158b79397a7f777c41f4102f58985e03af66cb5f5a1c42e70534c483f8499cdb")==null,"superseded alternating-steal candidate is not approved");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",2181632L,"a95c8c3a2fa89beabab6fa22b88915437b5524379b782c913e10a17cbefb402c")==null,"superseded Q-PRD candidate is not approved");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v172Dll,"size"),(string)Property(v172Dll,"sha256")) as string == "1.7.2.0","v1.7.2 exact bytes approved");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v172Dll,"size"),new string('b',64)) == null,"same v1.7.2 DLL size cannot promote different bytes");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v172Dll,"size")+1,(string)Property(v172Dll,"sha256")) == null,"v1.7.2 approval also requires exact size");
        var v171AnuDll=((IEnumerable)Property(v171Anu,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(v171AnuDll,"size")==2156032 && (string)Property(v171AnuDll,"sha256")=="a15d3a922103ea8a4154106d93f1f73414ab8a869277943b0925968025899b48","v1.71 Anu dialogue repair frozen DLL identity");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v171AnuDll,"size"),(string)Property(v171AnuDll,"sha256")) as string == "1.7.1.2","v1.71 Anu dialogue repair exact hash approved");
        var v171Display=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.1.1");
        var v171DisplayDll=((IEnumerable)Property(v171Display,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(v171DisplayDll,"size")==2153472 && (string)Property(v171DisplayDll,"sha256")=="5dd696bc4fe887cbbfac037a63b91d0e2d0767a81ede590e3b792b9947912f8f","v1.71 display revision frozen DLL identity");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v171DisplayDll,"size"),(string)Property(v171DisplayDll,"sha256")) as string == "1.7.1.1","v1.71 display revision exact hash approved");
        var v171=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.1.0");
        var v171Dll=((IEnumerable)Property(v171,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check((long)Property(v171Dll,"size")==2149376 && (string)Property(v171Dll,"sha256")=="468eb5f8a2686cdcc6fce519819536806937faa69718603ce99834d183d4d6fb","v1.71 embeds frozen DLL identity");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v171Dll,"size"),(string)Property(v171Dll,"sha256")) as string == "1.7.1.0","v1.71 is approved by exact hash");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v171Dll,"size"),new string('b',64)) == null,"same DLL size and declared release cannot promote other bytes");
        var v170=embedded.Cast<object>().Single(m=>(string)Property(m,"build")=="1.7.0.0");
        var v170Files=((IEnumerable)Property(v170,"files")).Cast<object>().ToArray();
        const string daliManifest="copymen_scripts/20251216-rule_dali.module.json";
        var dali=v170Files.Single(f=>(string)Property(f,"path")==daliManifest);
        Check((string)Property(dali,"normalization")=="copymen-enabled-v1","restored Dali module keeps the legitimate enabled switch normalization");
        var daliPayload=v170Files.Single(f=>(string)Property(f,"path")=="palmod/copymen/20251216-rule_dali.palmod.json");
        Check((string)Property(daliPayload,"sha256")=="0b4b309e58cc940d83ebe0b25519013f336332ac73b20af02bf1bd1d2f8bb223","restored Dali payload has its original identity");
        Check(((string[])Property(daliPayload,"enabled_by")).SequenceEqual(new[]{daliManifest}),"Dali payload is verified when its module is enabled");
        var v170Directory=((IEnumerable)Property(v170,"exact_directories")).Cast<object>().Single();
        Check(((string[])Property(v170Directory,"entries")).Contains("20251216-rule_dali.module.json"),"restored Dali module is registered in the release directory");
        var v170Dll=((IEnumerable)Property(v170,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(v170Dll,"size"),(string)Property(v170Dll,"sha256")) as string == "1.7.0.0","v1.70 uses its own approved hash and verification baseline");
        var integratedDll=((IEnumerable)Property(integrated,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(integratedDll,"size"),(string)Property(integratedDll,"sha256")) as string == "1.6.8.17","integrated dev DLL selects its own exact code baseline");
        var restartDll=((IEnumerable)Property(restart,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
        Check(Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(restartDll,"size"),(string)Property(restartDll,"sha256")) as string == "1.6.8.16","owner-approved restart build has its own exact verification baseline");
        Check(((string)Property(restart,"source_state")).Contains("recording_wip_excluded=true"),"r16 records frozen dev inputs without concurrent recorder work");
        foreach(var manifest in embedded.Cast<object>()) if((string)Property(manifest,"build")=="1.6.8.11" || (string)Property(manifest,"build")=="1.6.8.12") {
            var dll=((IEnumerable)Property(manifest,"files")).Cast<object>().Single(f=>(string)Property(f,"path")=="PAL.dll");
            string approved = (string)Static("ReleaseIntegrityManifest","ApprovedPalDllVersion",(long)Property(dll,"size"),(string)Property(dll,"sha256"));
            Check((string)Property(manifest,"build")=="1.6.8.12" ? approved=="1.6.8.12" : approved==null,"only explicitly designated current build gains official approval");
            Check(!string.IsNullOrEmpty((string)Property(manifest,"source_commit")) && ((string)Property(manifest,"source_state")).Contains("working-tree"),"dirty source identity is explicit");
        }
    }
    [STAThread] static int Main(string[] args)
    {
        if(args.Length==1 && args[0]=="--integrity-child") {Thread.Sleep(30000);return 0;}
        Root=Path.GetFullPath(args[0]);Repo=Path.GetFullPath(args[1]);using(Host=Process.GetCurrentProcess())
        {
            Birth=Host.StartTime.ToUniversalTime().ToFileTimeUtc();
            Scenario("contract",Contract);Scenario("manifest_files",ManifestsAndFiles);Scenario("readonly_fixups",ReadOnlyAndFixups);
            Scenario("migrated_verification",MigratedVerifierReadsEffectiveSettings);
            Scenario("live_diagnostics",LiveDiagnosticsAndNoTimingGate);
            Scenario("heartbeat_loss",HeartbeatLossCannotSuppressCode);Scenario("target_switch",TargetSwitchPublication);
            Scenario("indirect_trampoline",IndirectTrampoline);Scenario("settings_comments",SettingsValuesAndComments);Scenario("exact_scripts",ExactScriptDirectory);Scenario("settings_budget",SettingsBudgetAndCache);Scenario("module_duplicates",DuplicateModuleIdentity);Scenario("real_proxy_paths",RealProxyModulePaths);
            Scenario("r10_module_switches",R10ModuleSwitches);Scenario("r10_unknown_content",R10UncoveredStillChecksCore);Scenario("r10_setting_ranges",R10SettingRanges);
            Scenario("quiet_summary",QuietSuccessfulSummary);Scenario("seqlock_read",SeqlockReadAndExpiry);Scenario("periodic_scan",PeriodicVerificationStability);Scenario("diagnostic_grace",DiagnosticStartupGrace);Scenario("normal_detach",DetachedTargetClearsAvailabilityOnly);Scenario("official_dlls",OfficialPalDllClassification);
            Scenario("build_catalog",BuildCatalogSelectsHashNotVersion);
            Scenario("restart_alert_history",RestartRunAlertHistory);
            Scenario("startup_identity_retry",StartupIdentityRetry);
        }
        var result=new HObj();result["passed"]=Passed;result["failed"]=Failed;result["assertions"]=Assertions;result["failures"]=string.Join("\n",Failures);
        result["realGameUsed"]=false;result["realCloudUsed"]=false;
        result["maxSyntheticHashSliceMs"]=MaxHashSliceMs;result["syntheticHashProcessCpuMs"]=HashCpuMs;result["thousandObserveCallsMs"]=ObserveBatchMs;
        File.WriteAllText(Path.Combine(Root,"results.json"),result.ToJson(),new UTF8Encoding(false));
        Console.WriteLine("RESULT "+Passed+" passed, "+Failed+" failed; "+Assertions+" assertions");return Failed==0?0:1;
    }
}
