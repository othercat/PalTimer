using HFrame.ENT;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;
using TimerPluginBase;

namespace Pal98Timer
{
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class TimerCoreDisplayNameAttribute : Attribute
    {
        public TimerCoreDisplayNameAttribute(string displayName)
        {
            DisplayName = displayName;
        }

        public string DisplayName { get; private set; }
    }

    public delegate void LoadCoreDel(TimerCore core);
    /// <summary>
    /// 计时内核
    /// </summary>
    public abstract class TimerCore
    {
        // Local display only. Never combine with MT/ST or the score payload.
        // A deliberate pause may span P; suspend this watch while at the title.
        private readonly Stopwatch manualWatch = new Stopwatch();
        private volatile bool manualPause;
        internal virtual bool InPlayableSession => MT != null && (MT.IsRunning || MT.CurrentTSOnly.Ticks > 0);
        private bool CanCountManualPause => InPlayableSession && !_hasCallPointEnd &&
            (CheckPoints == null || CheckPoints.Count == 0 || CurrentStep < CheckPoints.Count);

        internal void ChangePause(bool paused, bool byPlayer)
        {
            IsUIPause = paused;
            lock (manualWatch)
            {
                manualPause = paused && byPlayer && CanCountManualPause;
                if (manualPause) manualWatch.Start();
                else manualWatch.Stop();
            }
        }

        private void SampleManualPause()
        {
            if (!manualPause) return;
            lock (manualWatch)
            {
                if (!manualPause) return;
                if (!IsUIPause || _hasCallPointEnd) manualPause = false;
                if (manualPause && CanCountManualPause) manualWatch.Start();
                else manualWatch.Stop();
            }
        }

        internal TimeSpan ManualPauseDuration
        {
            get { lock (manualWatch) return manualWatch.Elapsed; }
        }

        internal string ManualPauseText
        {
            get
            {
                var elapsed = ManualPauseDuration;
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}",
                    (long)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds);
            }
        }

        public const string ElevatedPalProcessErrorMessage = "PAL.exe是管理员权限运行，计时器需要重启用管理员权限才能运行";

        /// <summary>
        /// 主计时器
        /// </summary>
        protected PTimer MT = new PTimer();
        /// <summary>
        /// 枚举出所有继承于TimerCore的类的短名
        /// </summary>
        /// <returns></returns>
        public static List<string> GetAllCores()
        {
            List<string> res = new List<string>();

            var tct = typeof(TimerCore);
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                foreach (var type in assembly.GetTypes())
                {
                    if (tct.IsAssignableFrom(type))
                    {
                        if (type.IsClass && !type.IsAbstract)
                        {
                            string[] t = type.ToString().Split('.');
                            res.Add(t[t.Length - 1]);
                        }
                    }
                }
            }

            return res;
        }
        /// <summary>
        /// 通过继承于TimerCore的类短名实例化TimerCore
        /// </summary>
        /// <param name="name">短类名</param>
        /// <param name="fm">主界面实例</param>
        /// <returns></returns>
        public static TimerCore GetCoreIns(string name,GForm fm)
        {
            return CreateInstance<TimerCore>("Pal98Timer." + name, "Pal98Timer", fm);
        }

        public static string GetCoreDisplayName(string name)
        {
            Type type = Type.GetType("Pal98Timer." + name + ",Pal98Timer");
            if (type == null)
            {
                return name;
            }

            object[] attributes = type.GetCustomAttributes(typeof(TimerCoreDisplayNameAttribute), false);
            if (attributes.Length != 1)
            {
                return name;
            }

            TimerCoreDisplayNameAttribute display = attributes[0] as TimerCoreDisplayNameAttribute;
            string text = display == null || string.IsNullOrWhiteSpace(display.DisplayName)
                ? name
                : display.DisplayName;
            return Dx9TimingCategory.Traditional && (text.StartsWith("仙剑98柔情DX9", StringComparison.Ordinal))
                ? text.Replace("仙剑", "仙劍") : text;
        }
        /// <summary>
        /// 创建对象实例
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="fullName">命名空间.类型名</param>
        /// <param name="assemblyName">程序集</param>
        /// <param name="fm">主界面实例</param>
        /// <returns></returns>
        public static T CreateInstance<T>(string fullName, string assemblyName, GForm fm)
        {
            string path = fullName + "," + assemblyName;//命名空间.类型名,程序集
            Type o = Type.GetType(path);//加载类型
            object obj = Activator.CreateInstance(o,  fm);//根据类型创建实例
            return (T)obj;//类型转换并返回
        }

        /// <summary>
        /// 用于给其他地方方便调用加载内核的委托
        /// </summary>
        public LoadCoreDel LoadCore = null;
        /// <summary>
        /// 是否让当前节点处于视野内（即将废弃）
        /// </summary>
        public bool IsMakeSureCurPointView = true;
        /// <summary>
        /// 本程序的MD5
        /// </summary>
        public string CMD5 = "none";
        /// <summary>
        /// 主界面
        /// </summary>
        protected GForm form = null;
        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="form"></param>
        public TimerCore(GForm form)
        {
            this.form = form;
            CMD5 = GetFileMD5(this.GetType().Assembly.Location);
        }
        /// <summary>
        /// 计算文件的MD5
        /// </summary>
        /// <param name="fileName">文件的路径</param>
        /// <returns></returns>
        public static string GetFileMD5(string fileName)
        {
            string res = "none";
            try
            {
                FileStream file = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.Read);
                System.Security.Cryptography.MD5 md5 = new System.Security.Cryptography.MD5CryptoServiceProvider();
                byte[] retVal = md5.ComputeHash(file);
                file.Close();

                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < retVal.Length; i++)
                {
                    sb.Append(retVal[i].ToString("x2"));
                }
                res = sb.ToString().ToUpper();
            }
            catch (Exception ex)
            {
                res += ":" + ex.Message;
            }
            return res;
        }
        /// <summary>
        /// TimeSpan友好化字符串
        /// </summary>
        /// <param name="ts"></param>
        /// <returns>HH:mm:ss.ff</returns>
        public static string TimeSpanToString(TimeSpan ts)
        {
            return ts.Hours.ToString().PadLeft(2, '0') + ":" + ts.Minutes.ToString().PadLeft(2, '0') + ":" + ts.Seconds.ToString().PadLeft(2, '0') + "." + (ts.Milliseconds / 10).ToString().PadLeft(2, '0');
        }
        /// <summary>
        /// TimeSpan友好化字符串（简）
        /// </summary>
        /// <param name="ts"></param>
        /// <returns>HH:mm:ss</returns>
        public static string TimeSpanToStringLite(TimeSpan ts)
        {
            return ts.Hours.ToString().PadLeft(2, '0') + ":" + ts.Minutes.ToString().PadLeft(2, '0') + ":" + ts.Seconds.ToString().PadLeft(2, '0');
        }
        /// <summary>
        /// 秒数友好化字符串
        /// </summary>
        /// <param name="cha">秒</param>
        /// <returns>+m:ss</returns>
        public static string GetChaStr(long cha)
        {
            string res = "";
            if (cha < 0)
            {
                res = "-";
            }
            else
            {
                res = "+";
            }
            cha = Math.Abs(cha);
            if (cha < 60)
            {
                res += "0:" + cha.ToString().PadLeft(2, '0');
            }
            else
            {
                long mt = cha / 60;
                int st = (int)(cha % 60);
                res += mt.ToString() + ":" + st.ToString().PadLeft(2, '0');
            }
            return res;
        }
        /// <summary>
        /// 把友好化的字符串转成TimeSpan
        /// </summary>
        /// <param name="str">HH:mm:ss[.ff]</param>
        /// <returns></returns>
        public static TimeSpan ConvertTimeSpan(string str)
        {
            try
            {
                string[] spli = str.Replace(".", ":").Split(':');
                return new TimeSpan(0, int.Parse(spli[0]), int.Parse(spli[1]), int.Parse(spli[2]), (spli.Length > 3 ? (int.Parse(spli[3])) : 0));
            }
            catch
            {
                return new TimeSpan(0, 0, 0, 0, 0);
            }
        }
        // A relay carries local progress, not proof of a leaderboard category.
        // Validate the complete timer state before publishing any save files.
        protected void ValidateRelayTimerState(string json)
        {
            var data = new HObj(json);
            Action<string> time = value => {
                var match = System.Text.RegularExpressions.Regex.Match(value ?? "",
                    @"\A([0-9]+):([0-5][0-9]):([0-5][0-9])(?:\.([0-9]{1,3}))?\z");
                int hours;
                if (!match.Success || !int.TryParse(match.Groups[1].Value, out hours))
                    throw new InvalidDataException("接力计时记录的时间格式无效。");
                try { new TimeSpan(0, hours, int.Parse(match.Groups[2].Value),
                    int.Parse(match.Groups[3].Value), match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : 0); }
                catch (ArgumentException) { throw new InvalidDataException("接力计时记录的时间越界。"); }
            };
            foreach (string field in new[] { "Current", "CheckPoints", "Step" })
                if (!data.HasValue(field)) throw new InvalidDataException("接力计时记录缺少必要字段：" + field);
            time(data.GetValue<string>("Current"));
            var points = data.GetValue<HObj>("CheckPoints");
            if (points == null || CheckPoints == null || points.Count != CheckPoints.Count)
                throw new InvalidDataException("接力计时记录的节点结构与当前游戏内核不兼容。");
            int step = data.GetValue<int>("Step");
            if (step < -1 || step > points.Count) throw new InvalidDataException("接力计时记录的当前节点越界。");
            for (int i = 0; i < points.Count; ++i) time(points.GetValue<HObj>(i).GetValue<string>("time"));
            foreach (string field in new[] { "BeeHouse", "BeeSheet", "FireWorm", "DragonSword", "BloodLink", "NightCloth", "EarthPaper", "CuArmor" })
                data.GetValue<short>(field);
            if (data.HasValue("TotalMonsterCount")) data.GetValue<int>("TotalMonsterCount");
            if (data.GetValue<string>("NamedBattles") == null) throw new InvalidDataException("接力计时记录缺少战斗记录。");
        }

        /// <summary>
        /// 跳转到第n个时间节点
        /// </summary>
        /// <param name="index"></param>
        public virtual void Jump(int index)
        {
            // A manual route rewind must not reuse an already uploaded run id.
            if (index < CurrentStep)
            {
                competitionCoreId = Guid.NewGuid().ToString("N");
                competitionSequence = -1;
                form?.InvalidateCompetition(this, competitionCoreId + ":" + ScoreRunSequence);
            }
            for (int i = 0; i < CheckPoints.Count; ++i)
            {
                if (i < index)
                {
                    CheckPoints[i].IsBegin = true;
                    CheckPoints[i].IsEnd = true;
                    // 手动跳过的节点标记为 ManualSkipped
                    if (CheckPoints[i].Status == CheckPointStatus.NotStarted ||
                        CheckPoints[i].Status == CheckPointStatus.InProgress)
                    {
                        CheckPoints[i].Status = CheckPointStatus.ManualSkipped;
                    }
                    // 更新 UI 状态
                    form?.rr?.UpdateItemStatus(i, CheckPoints[i].Status);
                }
                else if (i == index)
                {
                    CheckPoints[i].IsBegin = true;
                    CheckPoints[i].IsEnd = false;
                    CheckPoints[i].Status = CheckPointStatus.InProgress;
                    // 更新 UI 状态
                    form?.rr?.UpdateItemStatus(i, CheckPointStatus.InProgress);
                }
                else
                {
                    CheckPoints[i].IsBegin = false;
                    CheckPoints[i].IsEnd = false;
                    CheckPoints[i].Status = CheckPointStatus.NotStarted;
                    // 更新 UI 状态
                    form?.rr?.UpdateItemStatus(i, CheckPointStatus.NotStarted);
                }
            }
            CurrentStep = index;
            SendPluginsEvent("Jump", index);
        }

        /// <summary>
        /// 用于保存文件的内核名
        /// </summary>
        public string CoreName = "";
        /// <summary>
        /// 从最佳里加载的时间线
        /// </summary>
        protected Dictionary<string, CheckPointNewer> Best = null;
        /// <summary>
        /// 从文件里加载最佳时间线
        /// </summary>
        public virtual string ActiveBestPath => TimerUserSettings.BestPath("best" + CoreName + ".txt");
        protected virtual void LoadBest()
        {
            string BestFile = ActiveBestPath;
            if (File.Exists(BestFile))
            {
                string beststr = "";
                Encoding charset = GetFileEncodeType(BestFile);
                using (FileStream fileStream = new FileStream(BestFile, FileMode.Open, FileAccess.Read))
                {
                    using (StreamReader streamReader = new StreamReader(fileStream, charset))
                    {
                        beststr = streamReader.ReadToEnd();
                    }
                }
                HObj reference = new HObj(beststr);
                ValidateBestReference(reference);
                List<object> tmp = reference.GetValue<HObj>("CheckPoints").ToList();
                Best = new Dictionary<string, CheckPointNewer>();
                foreach (object o in tmp)
                {
                    HObj co = o as HObj;
                    string name = co.GetValue<string>("name");
                    string nickname = "";
                    if (co.HasValue("des"))
                    {
                        nickname = co.GetValue<string>("des");
                    }
                    if (Best.ContainsKey(name))
                    {
                        Best[name] = new CheckPointNewer()
                        {
                            Name = name,
                            NickName = nickname,
                            BestTS = ConvertTimeSpan(co.GetValue<string>("time"))
                        };
                    }
                    else
                    {
                        Best.Add(name, new CheckPointNewer()
                        {
                            Name = name,
                            NickName = nickname,
                            BestTS = ConvertTimeSpan(co.GetValue<string>("time"))
                        });
                    }
                }
                SendPluginsEvent("LoadBest", beststr);
            }
            else
            {
                Best = null;
            }
        }
        /// <summary>
        /// 通过节点名称获取对应的最佳时间
        /// </summary>
        /// <param name="Name">节点name</param>
        /// <param name="def">如无该节点则使用这个最佳时间</param>
        /// <returns></returns>
        protected CheckPointNewer GetBest(string Name,TimeSpan def=default(TimeSpan))
        {
            if (Best == null) return new CheckPointNewer()
            {
                Name = Name,
                NickName = "",
                BestTS = def
            };
            if (Best.ContainsKey(Name))
            {
                return Best[Name];
            }
            else
            {
                return new CheckPointNewer()
                {
                    Name = Name,
                    NickName = "",
                    BestTS = def
                };
            }
        }
        
        
        /// <summary>
        /// 保存最佳文件
        /// </summary>
        /// <param name="str"></param>
        protected virtual string GetScoreSavePath(DateTime now) { return ActiveBestPath; }
        protected virtual string GetExportPath(DateTime now) => Path.Combine(TimerUserSettings.Store.DirectoryPath, "timelines", CoreName + now.ToString("yyyyMMddHHmmss") + ".txt");

        protected void SaveBest(string str)
        {
            try
            {
                string filename = SaveBestValue(str);
                bool active = IsActiveBestPath(filename);
                string message = active ? "已保存并更新当前核心的最佳时间线。" :
                    "成绩已保存。";
                if (form.Confirm(message + "\r\n" + Path.GetFullPath(filename) + "\r\n确定要重置计时器么？"))
                {
                    form._ResetAll();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                form.Error("保存失败：" + ex.Message);
            }
        }

        public void SaveBest()
        {
            SaveBestValue(GetRStr());
        }

        // Local references and certified scores have different admission rules.
        // Existing cores keep the score gate; automatic configuration references
        // may override only this save operation, never export/relay/upload gates.
        protected virtual void ValidateBestSave() { EnsureScoreValid(); }
        protected virtual string PrepareBestSave(string contents) { return contents; }

        private bool IsActiveBestPath(string filename)
        {
            return string.Equals(Path.GetFullPath(filename),
                Path.GetFullPath(ActiveBestPath), StringComparison.OrdinalIgnoreCase);
        }

        private string SaveBestValue(string contents)
        {
            ValidateBestSave();
            contents = PrepareBestSave(contents);
            string filename = GetScoreSavePath(DateTime.Now);
            // Validate reference identity before replacing the active file.
            if (IsActiveBestPath(filename)) ValidateBestReference(new HObj(contents));
            BestTimelineStorage.Write(filename, contents);
            if (IsActiveBestPath(filename)) RefreshBestReference();
            SendPluginsEvent("SaveBest", filename);
            return filename;
        }

        public virtual void RefreshBestReference()
        {
            // Update only reference fields. Never recreate checkpoints, jump,
            // reset the run, or import score/runtime identity from the best line.
            LoadBest();
            if (Best == null || CheckPoints == null) return;
            foreach (CheckPoint point in CheckPoints)
            {
                CheckPointNewer reference;
                if (Best.TryGetValue(point.Name, out reference)) point.SetBestReference(reference);
            }
            RefreshClearPrediction();
        }

        // Reference editing must work offline and must never turn the current
        // unverified run into a claimed score merely to create an editor file.
        public virtual void CreateBestReferenceIfMissing()
        {
            string path = ActiveBestPath;
            if (File.Exists(path)) return;
            HObj data = new HObj();
            data["TimerCore"] = CoreName;
            data["ReferenceTimeline"] = true;
            data["TimingRulesVerified"] = false;
            HObj points = new HObj();
            foreach (CheckPoint point in CheckPoints)
            {
                HObj item = new HObj();
                item["name"] = point.Name;
                item["des"] = point.NickName;
                item["time"] = TItem.TimeSpanToFullString(point.Best);
                points.Add(item);
            }
            data["CheckPoints"] = points;
            FillReferenceIdentity(data);
            BestTimelineStorage.Write(path, data.ToJson(), false);
        }
        /// <summary>
        /// 导出当前成绩
        /// </summary>
        /// <param name="str"></param>
        protected virtual void FillReferenceIdentity(HObj data) { }
        protected void ExportCurrent(string str)
        {
            EnsureScoreValid();
            DateTime now = DateTime.Now;
            string filename = GetExportPath(now);

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filename)));
                using (FileStream fileStream = new FileStream(filename, FileMode.Create))
                {
                    using (StreamWriter streamWriter = new StreamWriter(fileStream, Encoding.UTF8))
                    {
                        streamWriter.Write(str);
                        //streamWriter.Flush();
                    }
                }
                form.Success("已将此次成绩保存至" + filename);
                SendPluginsEvent("ExportCurrent", filename);
            }
            catch (Exception ex)
            {
                form.Error("保存失败：" + ex.Message);
            }
        }
        /// <summary>
        /// 临时数据
        /// </summary>
        protected HObj Data = new HObj();
        /// <summary>
        /// 时间节点
        /// </summary>
        public List<CheckPoint> CheckPoints = null;
        /// <summary>
        /// 初始化时间节点
        /// </summary>
        protected abstract void InitCheckPoints();
        /// <summary>
        /// 即将通关时间
        /// </summary>
        protected TimeSpan WillClear = new TimeSpan(0);
        /// <summary>
        /// 最佳通关时间
        /// </summary>
        protected TimeSpan BestClear = new TimeSpan(0);

        protected void RefreshClearPrediction()
        {
            BestClear = CheckPoints != null && CheckPoints.Count > 0
                ? CheckPoints[CheckPoints.Count - 1].Best : TimeSpan.Zero;
            WillClear = BestClear;
            // Automatic timelines arrive after checkpoint initialization. Always
            // use the active reference's total; a split delta alone is not a forecast.
            if (BestClear.Ticks <= 0 || _CurrentStep <= 0 || _CurrentStep > CheckPoints.Count) return;
            long predictedTicks = BestClear.Ticks + CheckPoints[_CurrentStep - 1].GetCHA() * TimeSpan.TicksPerSecond;
            if (predictedTicks > 0) WillClear = new TimeSpan(predictedTicks);
        }
        /// <summary>
        /// 供主界面调用的节点初始化
        /// </summary>
        public void InitCheckPointsEx()
        {
            InitCheckPoints();
            RefreshClearPrediction();
            SendPluginsEvent("InitCheckPoints", null);
        }
        /// <summary>
        /// 当前节点序号（别乱改）
        /// </summary>
        protected int _CurrentStep = -1;
        public string AAction = "";
        /// <summary>
        /// 当前节点序号
        /// </summary>
        public int CurrentStep
        {
            get
            {
                return _CurrentStep;
            }
            set
            {
                //SI.ins.CurrentStep = value;
                bool IsAdd = (value > _CurrentStep);
                _CurrentStep = value;

                if (_CurrentStep > 0 && _CurrentStep <= CheckPoints.Count)
                {
                    RefreshClearPrediction();
                    if (_CurrentStep == 1)
                    {
                        PointSpanName = "[0~1]";
                        PointSpan = new TimeSpan(CheckPoints[0].Current.Ticks);
                        if (form.IsShowPSInDots && IsAdd && PointSpan.Ticks > 0)
                        {
                            AAction += "|[开始~" + CheckPoints[0].Name + "] " + GetPointSpanStr();
                        }
                    }
                    else
                    {
                        PointSpanName = "[" + (_CurrentStep - 1) + "~" + (_CurrentStep) + "]";
                        TimeSpan tts = new TimeSpan(CheckPoints[_CurrentStep - 1].Current.Ticks - CheckPoints[_CurrentStep - 2].Current.Ticks);
                        if (tts.Ticks < 0)
                        {
                            PointSpan = new TimeSpan(0);
                        }
                        else
                        {
                            PointSpan = tts;
                        }
                        if (form.IsShowPSInDots && IsAdd && PointSpan.Ticks > 0)
                        {
                            AAction += "|[" + CheckPoints[_CurrentStep - 2].Name + "~" + CheckPoints[_CurrentStep - 1].Name + "] " + GetPointSpanStr();
                        }
                    }

                    // 节点完成时播放提示音效
                    if (IsAdd && PointSpan.Ticks > 0)
                    {
                        TryPlayPointSound();
                    }
                }
                else
                {
                    PointSpanName = "";
                    PointSpan = new TimeSpan(0);
                }

                OnCurrentStepChangedInner?.Invoke(value);
                OnCurrentStepChanged?.Invoke(value);
            }
        }
        /// <summary>
        /// 区间间隔
        /// </summary>
        protected TimeSpan PointSpan = new TimeSpan(0);
        /// <summary>
        /// 区间间隔名
        /// </summary>
        protected string PointSpanName = "";
        // Restart/idle has its own monotonic PTimer. A window or process handle
        // is not gameplay readiness. This never adds idle time to the main watch.
        protected void UpdatePalRestartIdle(PTimer idle, bool everStarted, bool gameplayReady)
        {
            bool finished = CheckPoints != null && CurrentStep >= CheckPoints.Count;
            if (everStarted && !gameplayReady && !finished) idle.Start();
            else idle.Stop();
        }

        protected bool restartTimeKnown = true;
        internal virtual long? RestartMilliseconds => null;
        protected long? ReadPalRestartMilliseconds(PTimer idle) => restartTimeKnown
            ? (long?)(idle.CurrentTSOnly.Ticks / TimeSpan.TicksPerMillisecond) : null;

        // Preserve unknown imported history even when a legacy Idle display is present.
        // The integer field also avoids the old display string wrapping at 24 hours.
        protected void RestorePalRestartIdle(PTimer idle, HObj record)
        {
            object value;
            long milliseconds = 0;
            restartTimeKnown = false;
            if (record.ToDic().TryGetValue("RestartMilliseconds", out value))
            {
                if ((value is int || value is long) && Convert.ToInt64(value) >= 0 &&
                    Convert.ToInt64(value) <= TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond)
                { milliseconds = Convert.ToInt64(value); restartTimeKnown = true; }
            }
            bool hasNumericField = record.ToDic().ContainsKey("RestartMilliseconds");
            if (!restartTimeKnown && record.ToDic().TryGetValue("Idle", out value) && value is string)
            {
                var match = System.Text.RegularExpressions.Regex.Match((string)value, @"\A([0-9]+):([0-5][0-9]):([0-5][0-9])(?:\.([0-9]{1,3}))?\z");
                long hours;
                if (match.Success && long.TryParse(match.Groups[1].Value, out hours) &&
                    hours <= TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond / 3600000)
                {
                    long parsed = hours * 3600000 + int.Parse(match.Groups[2].Value) * 60000 +
                        int.Parse(match.Groups[3].Value) * 1000 + (match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : 0);
                    if (parsed <= TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond)
                    {
                        milliseconds = parsed;
                        // Unknown historical totals stay unknown, but retain any
                        // locally observed portion for subsequent save/load.
                        restartTimeKnown = !hasNumericField;
                    }
                }
            }
            idle.Stop();
            idle.SetTS(TimeSpan.FromTicks(milliseconds * TimeSpan.TicksPerMillisecond));
        }

        /// <summary>
        /// Resume timing and check the current route, without restarting a completed run.
        /// Keep the main watch independent of the final split (manual/imported values may differ).
        /// </summary>
        protected void StartAndCheckMainTimer()
        {
            if (CheckPoints != null && CurrentStep >= CheckPoints.Count)
            {
                MT.Stop();
                return;
            }

            MT.Start();
            Checking();
        }

        /// <summary>
        /// 检测节点是否触发的逻辑
        /// </summary>
        protected void Checking()
        {
            if (CurrentStep < 0 && CheckPoints.Count > 0)
            {
                CheckPoints[0].IsBegin = true;
                CheckPoints[0].Status = CheckPointStatus.InProgress;
                CurrentStep = 0;
            }

            if (CurrentStep < CheckPoints.Count)
            {
                CheckPoints[CurrentStep].Current = MT.CurrentTSOnly;

                if (form.IsNonSequentialCheck)
                {
                    // 非顺序推进模式：支持跳图路线
                    CheckNonSequentialChecking();
                }
                else
                {
                    // 传统顺序推进模式
                    if (CheckPoints[CurrentStep].Check())
                    {
                        CheckPoints[CurrentStep].Current = new TimeSpan(MT.CurrentTSOnly.Ticks);
                        CheckPoints[CurrentStep].IsEnd = true;
                        CheckPoints[CurrentStep].Status = CheckPointStatus.Completed;
                        int nextstep = CurrentStep + 1;
                        if (nextstep >= CheckPoints.Count)
                        {
                            OnCheckPointEnd();
                        }
                        else
                        {
                            CheckPoints[nextstep].IsBegin = true;
                            CheckPoints[nextstep].Status = CheckPointStatus.InProgress;
                        }
                        CurrentStep = nextstep;
                    }
                }
            }
            else
            {
                OnCheckPointEnd();
            }
        }

        /// <summary>
        /// 非顺序节点推进逻辑
        /// </summary>
        private void CheckNonSequentialChecking()
        {
            // 回检：被跳过的节点如果条件再次满足，恢复为正常完成状态
            for (int i = 0; i < CurrentStep; i++)
            {
                if (CheckPoints[i].Status == CheckPointStatus.AutoSkipped)
                {
                    if (CheckPoints[i].Check())
                    {
                        CheckPoints[i].Status = CheckPointStatus.Completed;
                        CheckPoints[i].Current = MT.CurrentTSOnly;
                        form?.rr?.UpdateItemStatus(i, CheckPointStatus.Completed);
                    }
                }
            }

            // 优先检查当前节点
            if (CheckPoints[CurrentStep].Check())
            {
                CompleteCurrentStep();
                return;
            }

            // 当前节点不满足时，向后查找第一个满足的节点
            for (int i = CurrentStep + 1; i < CheckPoints.Count; i++)
            {
                if (CheckPoints[i].Check())
                {
                    // 找到满足的后续节点，标记中间节点为跳过
                    for (int j = CurrentStep; j < i; j++)
                    {
                        if (CheckPoints[j].Status == CheckPointStatus.InProgress ||
                            CheckPoints[j].Status == CheckPointStatus.NotStarted)
                        {
                            CheckPoints[j].Status = CheckPointStatus.AutoSkipped;
                            CheckPoints[j].IsEnd = true;
                            // 跳过的节点使用当前时间作为完成时间
                            CheckPoints[j].Current = MT.CurrentTSOnly;
                            // 更新 UI 状态
                            form?.rr?.UpdateItemStatus(j, CheckPointStatus.AutoSkipped);
                        }
                    }

                    // 完成命中的后续节点
                    CheckPoints[i].Current = MT.CurrentTSOnly;
                    CheckPoints[i].IsEnd = true;
                    CheckPoints[i].Status = CheckPointStatus.Completed;
                    // 更新 UI 状态
                    form?.rr?.UpdateItemStatus(i, CheckPointStatus.Completed);

                    // 推进到下一个节点
                    int nextstep = i + 1;
                    if (nextstep >= CheckPoints.Count)
                    {
                        OnCheckPointEnd();
                    }
                    else
                    {
                        CheckPoints[nextstep].IsBegin = true;
                        CheckPoints[nextstep].Status = CheckPointStatus.InProgress;
                    }
                    CurrentStep = nextstep;
                    return;
                }
            }

            // 特殊处理：检查终点条件（如拜月血量为0）
            // 这里不做特殊处理，由各内核的 Check 方法自行处理
        }

        /// <summary>
        /// 完成当前节点
        /// </summary>
        private void CompleteCurrentStep()
        {
            CheckPoints[CurrentStep].Current = new TimeSpan(MT.CurrentTSOnly.Ticks);
            CheckPoints[CurrentStep].IsEnd = true;
            CheckPoints[CurrentStep].Status = CheckPointStatus.Completed;

            int nextstep = CurrentStep + 1;
            if (nextstep >= CheckPoints.Count)
            {
                OnCheckPointEnd();
            }
            else
            {
                CheckPoints[nextstep].IsBegin = true;
                CheckPoints[nextstep].Status = CheckPointStatus.InProgress;
            }
            CurrentStep = nextstep;
        }
        private bool _hasCallPointEnd = false;
        protected virtual void OnCheckPointEnd()
        {
            MT.Stop();
            form?.WriteAutomationSnapshot("run_end");
            if (!_hasCallPointEnd)
            {
                _hasCallPointEnd = true;
                form.CallCloudFinishOne();
                SendPluginsEvent("OnCheckPointEnd", null);
                SoundConfig.ins.PlaySound(SoundTriggerType.GameComplete);
            }
        }
        /// <summary>
        /// 是否在UI层面上暂停计时（比如手动暂停）
        /// </summary>
        public bool IsUIPause = false;
        /// <summary>
        /// 暂停，暂停次数不加
        /// </summary>
        /// <param name="isp"></param>
        protected void SetUIPause(bool isp)
        {
            form.SetUIPause(isp);
            SendPluginsEvent("SetUIPause", isp);
        }
        /// <summary>
        /// 手动暂停，暂停次数会加1
        /// </summary>
        protected void HandPause()
        {
            form.TogglePauseAlias();
            SendPluginsEvent("HandPause", null);
        }
        public delegate void CurrentStepChangeDel(int currentidx);
        /// <summary>
        /// 节点序号改变时的事件
        /// </summary>
        public CurrentStepChangeDel OnCurrentStepChanged = null;
        /// <summary>
        /// 节点序号改变事件2
        /// </summary>
        protected CurrentStepChangeDel OnCurrentStepChangedInner = null;

        /// <summary>
        /// 主时间下方信息
        /// </summary>
        /// <returns></returns>
        public abstract string GetMoreInfo();
        /// <summary>
        /// 主时间左上方小时间
        /// </summary>
        /// <returns></returns>
        public abstract string GetSmallWatch();
        /// <summary>
        /// 预计通关
        /// </summary>
        /// <returns></returns>
        public virtual string GetPointEnd()
        {
            //PointSpan
            return "预计通关 " + GetWillClearStr();
        }
        public virtual string GetPointSpan()
        {
            if (PointSpanName == "") return "--";
            return PointSpanName + " " + GetPointSpanStr();
        }
        /// <summary>
        /// 获取预计结束的时长字符串
        /// </summary>
        /// <returns></returns>
        public string GetWillClearStr()
        {
            return TimeSpanToStringLite(WillClear);
        }
        /// <summary>
        /// 获取上一区间时长字符串
        /// </summary>
        /// <returns></returns>
        public string GetPointSpanStr()
        {
            return Math.Floor(PointSpan.TotalMinutes) + ":" + PointSpan.Seconds.ToString().PadLeft(2, '0') + "." + Math.Floor(0.1D * PointSpan.Milliseconds).ToString().PadLeft(2, '0');
        }

        /// <summary>
        /// 尝试播放节点完成提示音效
        /// </summary>
        private void TryPlayPointSound()
        {
            try
            {
                if (_CurrentStep <= 0 || _CurrentStep > CheckPoints.Count) return;

                // 分段快慢：当前区间耗时 vs 最佳线相邻节点区间耗时
                bool segmentFaster;
                if (_CurrentStep == 1)
                {
                    // 第一个节点：当前时间 vs 最佳时间
                    TimeSpan bestSeg = CheckPoints[0].Best;
                    TimeSpan curSeg = CheckPoints[0].Current;
                    segmentFaster = bestSeg.Ticks > 0 && curSeg < bestSeg;
                }
                else
                {
                    // 后续节点：区间差
                    TimeSpan bestSeg = CheckPoints[_CurrentStep - 1].Best - CheckPoints[_CurrentStep - 2].Best;
                    TimeSpan curSeg = CheckPoints[_CurrentStep - 1].Current - CheckPoints[_CurrentStep - 2].Current;
                    segmentFaster = bestSeg.Ticks > 0 && curSeg < bestSeg;
                }

                // 总时间快慢：当前节点完成时间 vs 该节点最佳时间
                TimeSpan bestTotal = CheckPoints[_CurrentStep - 1].Best;
                TimeSpan curTotal = CheckPoints[_CurrentStep - 1].Current;
                bool totalFaster = bestTotal.Ticks > 0 && curTotal < bestTotal;

                SoundConfig.ins.PlayBySpeed(segmentFaster, totalFaster);
            }
            catch
            {
                // 静默忽略音效播放错误
            }
        }
        /// <summary>
        /// 主时间右上方小时间
        /// </summary>
        /// <returns></returns>
        public abstract string GetSecondWatch();
        /// <summary>
        /// 主时间
        /// </summary>
        /// <returns></returns>
        public virtual TimeSpan GetMainWatch()
        {
            return MT.CurrentTS;
        }
        /// <summary>
        /// 主时间是否标星花
        /// </summary>
        /// <returns></returns>
        public abstract bool IsMainWatchStar();
        /// <summary>
        /// 游戏版本
        /// </summary>
        /// <returns></returns>
        public abstract string GetGameVersion();
        // Display/export diagnostics only; never used by score validation.
        public virtual string GetRuntimeIntegrityStatus() { return ""; }
        /// <summary>
        /// 重置
        /// </summary>
        private readonly RunStatisticsAccumulator runStatistics = new RunStatisticsAccumulator();
        private DateTimeOffset? runStatisticsFinishedAt;
        private readonly object runStatisticsObservationGate = new object();
        private Process runStatisticsProcess;
        private bool runStatisticsResetPending;
        internal virtual RunStatisticsSample CaptureRunStatistics() => NativeRunStatisticsReader.Read(CompetitionGameProcess);
        private void ObserveRunStatistics()
        {
            try {
                lock (runStatisticsObservationGate) {
                // Capture and reset/import share one order. A partial Reset
                // cannot freeze the preceding run under the new sequence.
                if (runStatisticsResetPending && CurrentStep > 0) return;
                runStatisticsResetPending = false;
                bool finished = CheckPoints != null && CheckPoints.Count != 0 && CurrentStep >= CheckPoints.Count;
                if (finished && !runStatisticsFinishedAt.HasValue) runStatisticsFinishedAt = DateTimeOffset.UtcNow;
                if (!finished) runStatisticsFinishedAt = null;
                var currentProcess = CompetitionGameProcess;
                if (currentProcess != null) runStatisticsProcess = currentProcess;
                bool sourceEnded;
                try { sourceEnded = runStatisticsProcess == null || runStatisticsProcess.HasExited; } catch { sourceEnded = true; }
                runStatistics.Observe(CaptureRunStatistics(), MT.IsRunning || MT.CurrentTSOnly.Ticks > 0 || CurrentStep > 0, finished, sourceEnded);
                }
            } catch { } // diagnostic observations never interrupt local timing
        }
        protected void RestoreRunStatistics(string text) { lock (runStatisticsObservationGate) runStatistics.Restore(text); }
        protected static string ReadSavedRunStatistics(HObj data)
        {
            object value;
            if (!data.ToDic().TryGetValue("RunStatisticsState", out value) || value == null) return null;
            // HObj promotes JSON-looking strings to nested objects on read.
            // Accept that representation without changing the saved wire format.
            HObj nested = value as HObj;
            return nested != null ? nested.ToJson() : data.GetValue<string>("RunStatisticsState");
        }
        internal void PreserveCompletedStatisticsBeforeClose()
        {
            try {
                if (CheckPoints == null || CheckPoints.Count == 0 || CurrentStep < CheckPoints.Count) return;
                long sequence = ScoreRunSequence;
                ObserveRunStatistics();
                lock (runStatisticsObservationGate) {
                    if (sequence != ScoreRunSequence || CurrentStep < CheckPoints.Count) return;
                    // Closing cannot wait for a reward dialog. Preserve the
                    // completed score with unknown money rather than losing it.
                    if (!runStatistics.FinalReady) runStatistics.Observe(null, true, true, true);
                }
                competitionPoll = 0;
                PublishCompetitionIfChanged();
            } catch { } // the normal outbox close still owns persistence errors
        }
        private long scoreRunSequence;
        public long ScoreRunSequence { get { return System.Threading.Interlocked.Read(ref scoreRunSequence); } }
        protected bool competitionImportedRun;
        protected void AdvanceScoreRunSequence(bool imported = false)
        {
            lock (manualWatch) { manualPause = false; manualWatch.Reset(); }
            competitionImportedRun = imported;
            lock (runStatisticsObservationGate) {
            runStatisticsFinishedAt = null;
            if (imported) runStatistics.Imported(); else runStatistics.Reset();
            runStatisticsResetPending = !imported;
            if (!imported) runStatisticsProcess = null;
            System.Threading.Interlocked.Increment(ref scoreRunSequence);
            }
            form?.InvalidateCompetition(this, competitionCoreId + ":" + ScoreRunSequence);
        }
        private string competitionCoreId = Guid.NewGuid().ToString("N");
        internal string CompetitionToken { get { return competitionCoreId + ":" + ScoreRunSequence; } }
        internal virtual Process CompetitionGameProcess { get { return null; } }
        internal virtual bool CompetitionRestartPending => false;
        internal virtual bool CompetitionMetadataPending => CompetitionRestartPending;
        internal virtual bool CompetitionPublicationAllowed => true;
        private long competitionSequence = -1, competitionPoll, competitionMetadataPoll;
        private Process competitionProcess;
        private int competitionStep = -2;
        private string competitionFingerprint = "";
        private bool competitionBeganHere;
        internal bool CanBeginCompetitionHere(int step) => !competitionImportedRun && step <= 0;
        internal virtual void CaptureCompetitionIdentity(out string hash, out string version, out int fade, out int speed, out string error)
        { hash = version = ""; fade = speed = 0; error = "此内核尚未接入比赛联机"; }
        internal virtual void CaptureCompetitionGameplay(CompetitionObservation observation) { }
        private void PublishCompetitionIfChanged()
        {
            if (form == null || CheckPoints == null || CheckPoints.Count == 0 || !CompetitionPublicationAllowed) return;
            if (!form.CompetitionEnabled(this)) { competitionMetadataPoll = 0; return; }
            string coreIdentity = competitionCoreId;
            long sequence = ScoreRunSequence, now = Stopwatch.GetTimestamp(); int step = CurrentStep;
            if (sequence == competitionSequence && step == competitionStep && now < competitionPoll) return;
            competitionPoll = now + Stopwatch.Frequency;
            // Scalar-only publication, at most once per second or at a node.
            // The live worker owns serialization, signing, HTTP and persistence.
            form.PublishCompetitionClock(this, coreIdentity + ":" + sequence,
                MT.CurrentTSOnly.Ticks / TimeSpan.TicksPerMillisecond, MT.IsRunning, now);
            // Keep publishing the actual stopped/running clock while preserving
            // the existing lease metadata during an authenticated P transition.
            // Exports still report pending as unverified; failed transitions
            // leave this gate and publish the original sticky failure normally.
            if(CompetitionMetadataPending) { competitionMetadataPoll = 0; return; }
            // Preserve the stopped clock and original finish instant while the
            // game settles rewards; do not seal pre-reward money as final.
            if (step >= CheckPoints.Count && !runStatistics.FinalReady) return;
            Process process = CompetitionGameProcess;
            string hash, version, error; int fade, speed;
            CaptureCompetitionIdentity(out hash, out version, out fade, out speed, out error);
            if (sequence != competitionSequence) competitionBeganHere = CanBeginCompetitionHere(step);
            var observation = new CompetitionObservation();
            CaptureCompetitionGameplay(observation);
            observation.FinalStatistics = runStatistics.Snapshot();
            string fingerprint = (observation.TimelineId ?? "") + "|" + observation.Ranking?.configuration_id + "|" + observation.ValidationError + "|" + observation.LiveTimingValid + "|" + (observation.Hardcore?.run_verified ?? false) + "|" + coreIdentity + "|" + sequence + "|" + step + "|" + hash + "|" + version + "|" + fade + "|" + speed + "|" + error;
            // A reconnect can discard the consumer's last snapshot without
            // changing gameplay or the node. Republish on process changes and
            // periodically so an asynchronous disable/invalidate cannot lose
            // the only copy forever. The worker still owns all network work.
            if (fingerprint == competitionFingerprint && ReferenceEquals(process, competitionProcess) && now < competitionMetadataPoll) return;
            var splits = new CompetitionSplit[CheckPoints.Count];
            for (int index = 0; index < splits.Length; index++)
            {
                var point = CheckPoints[index];
                splits[index] = new CompetitionSplit { checkpoint_id = point.Name,
                    elapsed_ms = point.Status == CheckPointStatus.Completed ? (long?)(point.Current.Ticks / TimeSpan.TicksPerMillisecond) : null,
                    status = point.Status == CheckPointStatus.Completed ? "completed" : point.Status == CheckPointStatus.AutoSkipped ? "auto_skipped" : point.Status == CheckPointStatus.ManualSkipped ? "manual_skipped" : "in_progress" };
            }
            long totalMilliseconds = MT.CurrentTSOnly.Ticks / TimeSpan.TicksPerMillisecond;
            if (coreIdentity != competitionCoreId || sequence != ScoreRunSequence || step != CurrentStep) return;
            competitionSequence = sequence; competitionStep = step; competitionFingerprint = fingerprint;
            competitionProcess = process; competitionMetadataPoll = now + 5 * Stopwatch.Frequency;
            form.PublishCompetition(this, new CompetitionObservation { TimelineId = observation.TimelineId, Gameplay = observation.Gameplay, Ranking = observation.Ranking, Hardcore = observation.Hardcore, FinalStatistics = observation.FinalStatistics, Token = coreIdentity + ":" + sequence, Core = CoreName,
                Step = step, TotalMilliseconds = totalMilliseconds, RestartMilliseconds = RestartMilliseconds, LiveTimingValid = observation.LiveTimingValid, ReleaseRevision = observation.ReleaseRevision, GameTitle = GetGameVersion(),
                Finished = step >= splits.Length, FinishedAt = runStatisticsFinishedAt, BeganHere = competitionBeganHere, ObservedAt = DateTimeOffset.UtcNow,
                DllHash = hash, GameVersion = version, FadeMilliseconds = fade, MapSpeedTicks = speed, ValidationError = string.IsNullOrEmpty(observation.ValidationError) ? error : observation.ValidationError, Splits = splits });
        }
        protected virtual void ValidateBestReference(HObj reference) { }

        public virtual void Reset()
        {
            AdvanceScoreRunSequence();
            restartTimeKnown = true;
            AAction = "";
            IsUIPause = false;
            MT.Reset();
            _hasCallPointEnd = false;
            PointSpanName = "";
            PointSpan = new TimeSpan(0);
        }
        /// <summary>
        /// 初始化界面
        /// </summary>
        public abstract void InitUI();
        /// <summary>
        /// 检测间隔（毫秒）
        /// </summary>
        protected int CheckInterval = 70;
        /// <summary>
        /// 自动化快照刷新间隔（毫秒），仅在 automation snapshot export 启用时生效
        /// </summary>
        private DateTime LastAutomationTickSnapshotTime = DateTime.MinValue;

        /// <summary>
        /// 是否启用非顺序节点推进（跳图路线支持）
        /// </summary>
        protected bool EnableNonSequentialCheck = false;
        /// <summary>
        /// 是否继续检测线程？unload的时候设置为false就行
        /// </summary>
        private bool IsAllRun = true;
        internal volatile TimerOverlayHost TimingOverlay;
        /// <summary>
        /// 计时内核开始
        /// </summary>
        public void Start()
        {
            HFrame.EX.FormEx.Run(delegate () {
                while (IsAllRun)
                {
                    try
                    {
                        OnTick();
                        SampleManualPause();
                        ObserveRunStatistics();
                        // After the local result has been fixed. A failure in diagnostics
                        // cannot prevent the next local tick, pause or reset.
                        PublishCompetitionIfChanged();
                    }
                    catch { }
                    TimingOverlay?.Sample();
                    WriteAutomationTickSnapshotIfDue();
                    System.Threading.Thread.Sleep(CheckInterval);
                }
            });
            SendPluginsEvent("Start", null);
        }
        private void WriteAutomationTickSnapshotIfDue()
        {
            if (!AutomationArgs.Current.Enabled || form == null)
            {
                return;
            }

            DateTime now = DateTime.Now;
            int intervalMs = Math.Max(10, AutomationArgs.Current.SnapshotIntervalMilliseconds);
            if (LastAutomationTickSnapshotTime != DateTime.MinValue &&
                (now - LastAutomationTickSnapshotTime).TotalMilliseconds < intervalMs)
            {
                return;
            }

            LastAutomationTickSnapshotTime = now;
            form.WriteAutomationSnapshot("automation_tick");
        }
        /// <summary>
        /// 每次Tick调用的逻辑
        /// </summary>
        protected abstract void OnTick();
        /// <summary>
        /// 卸载本内核
        /// </summary>
        public virtual void Unload()
        {
            IsAllRun = false;
        }
        /// <summary>
        /// 设置主时间
        /// </summary>
        /// <param name="ts"></param>
        public virtual void SetTS(TimeSpan ts)
        {
            MT.SetTS(ts);
            try
            {
                CheckPoints[CurrentStep].Current = ts;
                SendPluginsEvent("SetTS", ts);
            }
            catch { }
        }
        /// <summary>
        /// 当按下Fx快捷键通知计时内核
        /// </summary>
        /// <param name="FunNo">对应F几</param>
        public abstract void OnFunctionKey(int FunNo);
        /// <summary>
        /// 由现有全局键盘钩子转发内核专用组合键。返回 true 表示该按键已处理并应拦截。
        /// </summary>
        public virtual bool TryHandleCustomHotkey(Keys hotkey)
        {
            return false;
        }
        /// <summary>
        /// 返回当前内核已经占用的自定义开关快捷键，供全局功能配置时检查冲突。
        /// </summary>
        public virtual Keys GetCustomToggleHotkey()
        {
            return Keys.None;
        }
        /// <summary>
        /// 顶部豆豆增加
        /// </summary>
        /// <returns>返回空字符串为不增加，否则增加</returns>
        public abstract string GetAAction();
        /// <summary>
        /// 是否显示主时间左侧的红C
        /// </summary>
        /// <returns></returns>
        public abstract bool IsShowC();
        /// <summary>
        /// 是否需要屏蔽掉Ctrl+Enter按键组合
        /// </summary>
        /// <returns></returns>
        public abstract bool NeedBlockCtrlEnter();
        public virtual bool NeedBlockFunctionKey(int fnno)
        {
            return false;
        }
        /// <summary>
        /// 本内核添加的Form控件
        /// </summary>
        protected List<Control> CustomUIC = new List<Control>();
        /// <summary>
        /// 本内核添加的MenuItem控件
        /// </summary>
        protected List<ToolStripMenuItem> CustomUIT = new List<ToolStripMenuItem>();
        /// <summary>
        /// 本内核添加的Grender按钮
        /// </summary>
        protected List<GRender.GBtn> CustomUIGB = new List<GRender.GBtn>();
        /// <summary>
        /// 卸载本内核界面
        /// </summary>
        public virtual void UnloadUI()
        {
            if (CustomUIC != null)
            {
                foreach (Control c in CustomUIC)
                {
                    if (c is Button)
                    {
                        c.Parent.Controls.Remove(c);
                    }
                }
            }
            if (CustomUIT != null)
            {
                foreach (ToolStripMenuItem t in CustomUIT)
                {
                    t.GetCurrentParent().Items.Remove(t);
                }
            }
            if (CustomUIGB != null)
            {
                foreach (GRender.GBtn b in CustomUIGB)
                {
                    b.Remove();
                }
            }
        }
        /// <summary>
        /// 添加属于本内核的Grender按钮
        /// </summary>
        /// <param name="b"></param>
        public void AddUIGB(GRender.GBtn b)
        {
            CustomUIGB.Add(b);
        }
        /// <summary>
        /// 添加属于本内核的Form控件
        /// </summary>
        /// <param name="c"></param>
        public void AddUIC(Control c)
        {
            CustomUIC.Add(c);
        }
        /// <summary>
        /// 添加属于本内核的MenuItem控件
        /// </summary>
        /// <param name="c"></param>
        public void AddUIT(ToolStripMenuItem c)
        {
            CustomUIT.Add(c);
        }
        /// <summary>
        /// 获取崩溃信息（如果有的话）
        /// </summary>
        /// <returns></returns>
        public abstract string GetCriticalError();
        /// <summary>
        /// 获取文件的字符集
        /// </summary>
        /// <param name="filename"></param>
        /// <returns></returns>
        public static Encoding GetFileEncodeType(string filename)
        {
            try
            {
                byte[] buffer = File.ReadAllBytes(filename);
                if (buffer.Length >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF)
                    return Encoding.BigEndianUnicode;
                if (buffer.Length >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE)
                    return Encoding.Unicode;
                // Modern editors also write UTF-8 without BOM. Validate strictly
                // before falling back to the current system's legacy ANSI codepage.
                new UTF8Encoding(false, true).GetCharCount(buffer);
                return Encoding.UTF8;
            }
            catch
            {
                return Encoding.Default;
            }
        }

        /// <summary>
        /// 当成功获取到云ID的时候触发
        /// </summary>
        public virtual void OnCloudOK()
        { }
        /// <summary>
        /// 当云端通讯出现错误时触发
        /// </summary>
        public virtual void OnCloudFail()
        { }
        /// <summary>
        /// 当云端正在获取ID的时候触发
        /// </summary>
        public virtual void OnCloudPending()
        { }
        /// <summary>
        /// 是否自定义传输云端小数据
        /// </summary>
        /// <returns></returns>
        public virtual bool CustomCloudLiteData()
        {
            return false;
        }
        /// <summary>
        /// 是否自定义传输云端大数据
        /// </summary>
        /// <returns></returns>
        public virtual bool CustomCloudBigData()
        {
            return false;
        }
        /// <summary>
        /// 云端自动获取的小数据
        /// </summary>
        /// <returns></returns>
        public virtual string ForCloudLiteData()
        {
            EnsureScoreValid();
            return MT.CurrentTS.Ticks.ToString();
        }
        /// <summary>
        /// 云端自动获取的大数据
        /// </summary>
        /// <returns></returns>
        public virtual string ForCloudBigData()
        {
            EnsureScoreValid();
            return GetTimerJson();
        }

        public virtual string GetScoreValidationError() { return ""; }
        public void EnsureScoreValid()
        {
            string error = GetScoreValidationError();
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        }
        /// <summary>
        /// 获取计时器当前的所有状态json
        /// </summary>
        /// <returns></returns>
        public string GetTimerJson()
        {
            ObserveRunStatistics();
            HObj exdata = new HObj();
            exdata["Current"] = MT.ToFullString();
            exdata["Step"] = CurrentStep;
            exdata["OSTime"] = DateTime.Now.Ticks.ToString();
            if (CheckPoints != null)
            {
                HObj cps = new HObj();
                foreach (CheckPoint c in CheckPoints)
                {
                    HObj cur = new HObj();
                    cur["name"] = c.Name;
                    cur["des"] = c.NickName.Replace("\"","").Replace("'","");
                    cur["time"] = TItem.TimeSpanToFullString(c.Current);
                    cps.Add(cur);
                }
                exdata["CheckPoints"] = cps;
            }
            FillMoreTimerData(exdata);
            exdata["RunStatisticsState"] = runStatistics.Save();
            exdata["FinalRunStatistics"] = new HObj(runStatistics.Snapshot());
            return exdata.ToJson();
        }
        /// <summary>
        /// 在获取计时器当前所有状态json的时候，每个内核可以再自定义的填充一些数据
        /// </summary>
        /// <param name="data"></param>
        protected virtual void FillMoreTimerData(HObj exdata)
        { }
        /// <summary>
        /// GetTimerJson的兼容性替代
        /// </summary>
        /// <returns></returns>
        public string GetRStr()
        {
            return GetTimerJson();
        }

        public string BuildAutomationSnapshotJson(string trigger, string runId)
        {
            CheckPoint split = GetAutomationCompletedSplit();
            string currentSplit = GetAutomationCurrentSplit(split);
            string splitName = split != null ? split.Name : currentSplit;
            if (string.IsNullOrEmpty(splitName))
            {
                splitName = CoreName;
            }
            if (string.IsNullOrEmpty(splitName))
            {
                splitName = GetType().Name;
            }

            HObj snapshot = new HObj();
            snapshot["schema_version"] = 1;
            snapshot["kind"] = "pal98.paltimer.snapshot";
            snapshot["timer_core"] = GetType().Name;
            snapshot["split_name"] = splitName;
            snapshot["timer_status"] = GetAutomationTimerStatus(split);
            snapshot["current_split"] = currentSplit;
            snapshot["split_reached"] = split != null;
            snapshot["timer_time"] = TItem.TimeSpanToFullString(GetMainWatch());
            snapshot["non_sequential_check_enabled"] = form != null && form.IsNonSequentialCheck;
            snapshot["automation_non_sequential_splits"] = AutomationArgs.Current.EnableNonSequentialSplits;
            snapshot["automation_pal98_base_title_fallback"] = AutomationArgs.Current.EnablePal98BaseTitleFallback;
            snapshot["automation_room_exit_split"] = AutomationArgs.Current.EnableRoomExitSplit;
            snapshot["automation_tick_snapshot_interval_ms"] = Math.Max(10, AutomationArgs.Current.SnapshotIntervalMilliseconds);
            snapshot["source"] = "paltimer_automation_export";
            snapshot["snapshot_time"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffK");
            snapshot["export_trigger"] = trigger;
            if (!string.IsNullOrEmpty(runId))
            {
                snapshot["autotest_run_id"] = runId;
            }
            FillAutomationSnapshotDiagnostics(snapshot);
            try
            {
                snapshot["paltimer_internal"] = new HObj(GetTimerJson());
            }
            catch
            {
                snapshot["paltimer_internal_json"] = GetTimerJson();
            }
            return snapshot.ToJson();
        }

        protected virtual void FillAutomationSnapshotDiagnostics(HObj snapshot)
        {
        }

        private CheckPoint GetAutomationCompletedSplit()
        {
            if (CheckPoints == null || CheckPoints.Count == 0)
            {
                return null;
            }
            int completedIndex = CurrentStep - 1;
            if (completedIndex < 0)
            {
                return null;
            }
            if (completedIndex >= CheckPoints.Count)
            {
                completedIndex = CheckPoints.Count - 1;
            }
            CheckPoint split = CheckPoints[completedIndex];
            if (split.IsEnd ||
                split.Status == CheckPointStatus.Completed ||
                split.Status == CheckPointStatus.AutoSkipped ||
                split.Status == CheckPointStatus.ManualSkipped)
            {
                return split;
            }
            return null;
        }

        private string GetAutomationCurrentSplit(CheckPoint completedSplit)
        {
            if (completedSplit != null)
            {
                return completedSplit.Name;
            }
            if (CheckPoints != null && CurrentStep >= 0 && CurrentStep < CheckPoints.Count)
            {
                return CheckPoints[CurrentStep].Name;
            }
            return null;
        }

        private string GetAutomationTimerStatus(CheckPoint completedSplit)
        {
            if (MT.IsRunning)
            {
                return "running";
            }
            if (completedSplit != null || GetMainWatch().Ticks > 0)
            {
                return "stopped";
            }
            return "not_started";
        }

        protected Dictionary<TimerPlugin.EPluginPosition, TimerPlugin> Plugins = new Dictionary<TimerPlugin.EPluginPosition, TimerPlugin>();
        /// <summary>
        /// 加载此内核能用的所有插件
        /// </summary>
        public virtual void LoadPlugins()
        {
            string pluginPath = TimerPluginPackageInfo.GetPluginDir();
            if (!Directory.Exists(pluginPath)) return;
            DirectoryInfo root = new DirectoryInfo(pluginPath);
            FileInfo[] files = root.GetFiles();
            foreach (var f in files)
            {
                string sn = f.FullName.Replace(pluginPath, "");
                if (sn.StartsWith(CoreName + ".") && sn.EndsWith(".tpg"))
                {
                    string tpsfile = f.FullName;
                    if (File.Exists(tpsfile))
                    {
                        try
                        {
                            _loadOnePlugin(tpsfile);
                        }
                        catch
                        { }
                    }
                }
            }
        }
        private void _loadOnePlugin(string tpgPath)
        {
            TimerPluginPackageInfo ti = new TimerPluginPackageInfo(tpgPath);
            if (!ti.Enable || (!ti.IsOK && !TimerPluginPackageInfo.IsPluginAuthorizationDisabled()) || ti.Version!=TimerPlugin.Version.ToString()) return;
            //string dllpath = tpgPath + ".dll";
            //ti.SaveDll(dllpath);
            //System.Reflection.Assembly asm = System.Reflection.Assembly.LoadFrom(dllpath);
            System.Reflection.Assembly asm = System.Reflection.Assembly.Load(ti.Data);
            TimerPlugin p = (TimerPlugin)System.Activator.CreateInstance(asm.GetType(ti.ClassName + ".Main"));
            TimerPlugin.EPluginPosition pos = p.GetPosition();
            if (!Plugins.ContainsKey(pos))
            {
                p.OnLoad();
                Plugins.Add(pos, p);
            }
        }
        /// <summary>
        /// 卸载此内核能用的所有插件
        /// </summary>
        public void UnloadPlugins()
        {
            foreach (var kv in Plugins)
            {
                try
                {
                    kv.Value.OnUnload();
                }
                catch { }
            }
            Plugins?.Clear();
            GC.Collect();
        }
        /// <summary>
        /// 刷新所有插件的数据
        /// </summary>
        /// <param name="handle"></param>
        /// <param name="PID"></param>
        /// <param name="BaseAddr32"></param>
        /// <param name="BaseAddr64"></param>
        protected void FlushPlugins(IntPtr handle, int PID, int BaseAddr32, long BaseAddr64)
        {
            foreach (var kv in Plugins)
            {
                try
                {
                    kv.Value.Flush(handle, PID, BaseAddr32, BaseAddr64);
                }
                catch
                { }
            }
        }
        /// <summary>
        /// 向所有插件发送数据
        /// </summary>
        /// <param name="name"></param>
        /// <param name="data"></param>
        public void SendPluginsEvent(string name,object data)
        {
            foreach (var kv in Plugins)
            {
                try
                {
                    kv.Value.OnEvent(name, data);
                }
                catch
                { }
            }
        }
        /// <summary>
        /// 判断是否有此位置的插件
        /// </summary>
        /// <param name="pos"></param>
        /// <returns></returns>
        public bool HasPlugin(TimerPlugin.EPluginPosition pos)
        {
            if (Plugins.ContainsKey(pos) && Plugins[pos] != null)
            {
                return true;
            }
            return false;
        }
        /// <summary>
        /// 获取此位置插件的值
        /// </summary>
        /// <param name="pos"></param>
        /// <returns></returns>
        public string GetPluginResult(TimerPlugin.EPluginPosition pos)
        {
            if (HasPlugin(pos))
            {
                TimerPlugin plugin = Plugins[pos];
                return FormatPluginDisplayResult(plugin.GetType().FullName, plugin.GetResult());
            }
            return null;
        }

        internal static string FormatPluginDisplayResult(string pluginTypeName, string result)
        {
            // Keep signed packages and their cached data unchanged. Both the main
            // window and OBS consume this display-only projection.
            if (!string.Equals(pluginTypeName, "PAL98.FujiaCaishen.Main", StringComparison.Ordinal) ||
                string.IsNullOrEmpty(result)) return result;

            string text = result.TrimStart();
            int labelLength = text.StartsWith("四大神器", StringComparison.Ordinal) ? 4 :
                text.StartsWith("神器", StringComparison.Ordinal) ? 2 : 0;
            if (labelLength == 0 || text.Length <= labelLength ||
                (text[labelLength] != ':' && text[labelLength] != '：')) return result;

            string values = text.Substring(labelLength + 1).TrimStart();
            if (!values.StartsWith("已收集", StringComparison.Ordinal) &&
                !values.StartsWith("未收集", StringComparison.Ordinal)) return result;

            values = values.Substring(3).TrimStart();
            // Only remove the known status prefix; don't reinterpret another
            // plugin's text or an unrecognised output format as money/items.
            if (values.Length == 0 || (values[0] != '钱' && values[0] != '錢')) return result;
            return values;
        }

        public int GetX86ModuleBaseAddr(int pid, string moduleName = "")
        {
            int ret = 0;
            string delpath = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName) + "\\ModuleAddrX86Delegate.exe";

            using (Process dp = new Process())
            {
                dp.StartInfo.FileName = delpath;
                if (moduleName == "")
                {
                    dp.StartInfo.Arguments = pid.ToString();
                }
                else
                {
                    dp.StartInfo.Arguments = pid.ToString() + " " + moduleName;
                }
                dp.StartInfo.UseShellExecute = false;
                dp.StartInfo.RedirectStandardOutput = true;
                dp.StartInfo.CreateNoWindow = true;
                dp.Start();
                dp.WaitForExit();
                if (dp.ExitCode == 0)
                {
                    ret = int.Parse(dp.StandardOutput.ReadLine());
                }
                dp.Close();
            }
            return ret;
        }
        public long GetX64ModuleBaseAddr(int pid, string moduleName = "")
        {
            long ret = 0;
            string delpath = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName) + "\\ModuleAddrX64Delegate.exe";

            using (Process dp = new Process())
            {
                dp.StartInfo.FileName = delpath;
                if (moduleName == "")
                {
                    dp.StartInfo.Arguments = pid.ToString();
                }
                else
                {
                    dp.StartInfo.Arguments = pid.ToString() + " " + moduleName;
                }
                dp.StartInfo.UseShellExecute = false;
                dp.StartInfo.RedirectStandardOutput = true;
                dp.StartInfo.CreateNoWindow = true;
                dp.Start();
                dp.WaitForExit();
                if (dp.ExitCode == 0)
                {
                    ret = long.Parse(dp.StandardOutput.ReadLine());
                }
                dp.Close();
            }
            return ret;
        }
    }

    /// <summary>
    /// 秒表
    /// </summary>
    public class PTimer
    {
        protected TimeSpan __CurrentTS = new TimeSpan(0);
        protected int _Status = 0;//0:stoped 1:started
        protected DateTime _LastTime;
        protected TimeSpan _BackupCurrent;
        protected bool HasMSet = false;
        //private System.Windows.Forms.Timer tm;
        private PTimer _Combine = null;
        private Stopwatch sw;
        public PTimer()
        {
            /*tm = new System.Windows.Forms.Timer();
            tm.Interval = 10;
            tm.Tick += tm_Tick;
            tm.Enabled = true;*/
            sw = new Stopwatch();
        }
        public void SetCombine(PTimer ct)
        {
            this._Combine = ct;
        }
        public void UnCombine()
        {
            this._Combine = null;
        }
        protected TimeSpan _CurrentTS
        {
            set
            {
                __CurrentTS = value;
                if (sw != null)
                {
                    sw.Reset();
                }
            }
            get
            {
                if (sw != null)
                {
                    return __CurrentTS.Add(sw.Elapsed);
                }
                return __CurrentTS;
            }
        }
        /*void tm_Tick(object sender, EventArgs e)
        {
            DateTime now = DateTime.Now;
            if (_Status == 1)
            {
                _CurrentTS = _CurrentTS.Add(now.Subtract(_LastTime));
            }
            _LastTime = now;
        }*/
        public TimeSpan CurrentTS
        {
            get
            {
                if (_Combine == null)
                {
                    return _CurrentTS;
                }
                else
                {
                    return _CurrentTS.Add(_Combine.CurrentTS);
                }
            }
        }
        public TimeSpan CurrentTSOnly
        {
            get
            {
                return _CurrentTS;
            }
        }
        public bool IsRunning
        {
            get
            {
                return sw != null && sw.IsRunning;
            }
        }
        public void SetTS(TimeSpan ts)
        {
            HasMSet = true;
            _BackupCurrent = new TimeSpan(_CurrentTS.Days, _CurrentTS.Hours, _CurrentTS.Minutes, _CurrentTS.Seconds, _CurrentTS.Milliseconds);
            this._CurrentTS = ts;
            if (_Combine != null)
            {
                _Combine.SetTS(new TimeSpan(0, 0, 0, 0, 0));
            }
        }
        public void UnSetTs()
        {
            if (HasMSet)
            {
                HasMSet = false;
                _CurrentTS = new TimeSpan(_BackupCurrent.Days, _BackupCurrent.Hours, _BackupCurrent.Minutes, _BackupCurrent.Seconds, _BackupCurrent.Milliseconds);
                if (_Combine != null)
                {
                    _Combine.UnSetTs();
                }
            }
        }
        public override string ToString()
        {
            return CurrentTS.Hours.ToString().PadLeft(2, '0') + ":" + CurrentTS.Minutes.ToString().PadLeft(2, '0') + ":" + CurrentTS.Seconds.ToString().PadLeft(2, '0') + "." + (CurrentTS.Milliseconds / 10).ToString().PadLeft(2, '0');
        }
        public string ToFullString()
        {
            return CurrentTS.Hours.ToString().PadLeft(2, '0') + ":" + CurrentTS.Minutes.ToString().PadLeft(2, '0') + ":" + CurrentTS.Seconds.ToString().PadLeft(2, '0') + "." + CurrentTS.Milliseconds.ToString().PadLeft(3, '0');
        }
        public void Start()
        {
            if (_Status != 1)
            {
                _Status = 1;
                //_LastTime = DateTime.Now;
                sw.Start();
            }
        }
        public void Stop()
        {
            _Status = 0;
            sw.Stop();
        }
        public void Reset()
        {
            _Status = 0;
            _CurrentTS = new TimeSpan(0);
            sw.Reset();
        }
    }


    public delegate bool Checker();

    /// <summary>
    /// 节点完成状态
    /// </summary>
    public enum CheckPointStatus
    {
        /// <summary>
        /// 未开始
        /// </summary>
        NotStarted,
        /// <summary>
        /// 进行中
        /// </summary>
        InProgress,
        /// <summary>
        /// 正常完成
        /// </summary>
        Completed,
        /// <summary>
        /// 自动跳过（非顺序推进时跳过）
        /// </summary>
        AutoSkipped,
        /// <summary>
        /// 手动跳过
        /// </summary>
        ManualSkipped
    }

    /// <summary>
    /// 时间节点
    /// </summary>
    [Serializable]
    public class CheckPoint
    {
        public string Name;
        public string NickName = "";
        public TimeSpan Best;
        private TimeSpan _current;
        public TimeSpan Current
        {
            get
            {
                return _current;
            }
            set
            {
                _current = value;
                if (_uiItem != null)
                {
                    _uiItem.Cur = value;
                }
            }
        }
        public Checker Check;
        public bool IsBegin = false;
        public bool IsEnd = false;
        public int Index = -1;

        /// <summary>
        /// 节点完成状态
        /// </summary>
        public CheckPointStatus Status = CheckPointStatus.NotStarted;

        public CheckPoint(int index, CheckPointNewer n)
        {
            this.Index = index;
            Current = new TimeSpan(0, 0, 0, 0, 0);
            Name = n.Name;
            NickName = n.NickName;
            Best = n.BestTS;
            Status = CheckPointStatus.NotStarted;
        }
        public string GetNickName()
        {
            if (NickName != "")
            {
                return NickName;
            }
            return Name;
        }
        public long GetCHA()
        {
            long chas = 0;
            if (Current.Ticks == 0)
            {
                return 0;
            }
            if (Current < Best)
            {
                chas = ((long)((Best - Current).TotalSeconds)) * -1;
            }
            else
            {
                chas = ((long)((Current - Best).TotalSeconds));
            }
            return chas;
        }

        private GRender.GItem _uiItem = null;
        public void SetUIItem(GRender.GItem i)
        {
            _uiItem = i;
        }
        internal void SetBestReference(CheckPointNewer reference)
        {
            NickName = reference.NickName;
            Best = reference.BestTS;
            if (_uiItem != null) _uiItem.SetReference(GetNickName(), Best);
        }
        public void SetCurrentTSForLoad(TimeSpan ts)
        {
            Current = ts;
            if (_uiItem != null) _uiItem.Cur = ts;
        }
    }
    /// <summary>
    /// 时间节点（仅数据）
    /// </summary>
    [Serializable]
    public class CheckPointNewer
    {
        public string Name;
        public string NickName = "";
        public TimeSpan BestTS;
    }

    public class TItem
    {
        public static string TimeSpanToString(TimeSpan ts)
        {
            return ts.Hours.ToString().PadLeft(2, '0') + ":" + ts.Minutes.ToString().PadLeft(2, '0') + ":" + ts.Seconds.ToString().PadLeft(2, '0') + "." + (ts.Milliseconds / 10).ToString().PadLeft(2, '0');
        }
        public static string TimeSpanToFullString(TimeSpan ts)
        {
            return ts.Hours.ToString().PadLeft(2, '0') + ":" + ts.Minutes.ToString().PadLeft(2, '0') + ":" + ts.Seconds.ToString().PadLeft(2, '0') + "." + ts.Milliseconds.ToString().PadLeft(3, '0');
        }

        public static string TimeSpanToStringLite(TimeSpan ts)
        {
            return ts.Hours.ToString().PadLeft(2, '0') + ":" + ts.Minutes.ToString().PadLeft(2, '0') + ":" + ts.Seconds.ToString().PadLeft(2, '0');
        }
    }

    public class TimerPluginPackageInfo
    {
        public static string GetPluginDir()
        {
            return Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName) + "\\plugins\\";
        }
        public static string GetPluginAuthConfigPath()
        {
            return Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName) + "\\plugin_auth";
        }
        public static bool IsPluginAuthorizationDisabled()
        {
            try
            {
                string path = GetPluginAuthConfigPath();
                if (!File.Exists(path)) return false;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string line in lines)
                {
                    string value = line.Trim();
                    if (value == "allow_unsigned_plugins=1")
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }
        public string FileName;
        public bool Enable
        {
            get { return _enable; }
            set
            {
                TimerUserSettings.WriteText("plugins/" + Path.GetFileName(FileName) + ".enabled", value ? "1" : "0", Encoding.UTF8);
                _enable = value;
            }
        }
        private bool _enable;
        public string ClassName;
        public string Version;
        public string Des;
        public string Core;
        private string Sign;
        private string DllMD5;
        public byte[] Data;
        public bool IsOK
        {
            get { return _isok; }
        }
        private bool _isok = false;
        public void SaveDll(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite))
            {
                fs.Write(Data, 0, Data.Length);
                fs.Flush();
            }
        }
        public TimerPluginPackageInfo(string tpgPath)
        {
            if (!File.Exists(tpgPath)) return;
            FileName = tpgPath;
            List<long> zeroPos = new List<long>();
            using (FileStream fs = new FileStream(tpgPath, FileMode.Open, FileAccess.Read))
            {
                long len = fs.Length;
                for (long i = 0L; i < len; ++i)
                {
                    if (fs.ReadByte() == 0)
                    {
                        zeroPos.Add(i);
                        if (zeroPos.Count == 4) break;
                    }
                }

                byte[] bEnable = new byte[1];
                byte[] bClass = new byte[zeroPos[0] - 1];
                byte[] bVersion = new byte[zeroPos[1] - zeroPos[0] - 1];
                byte[] bDes = new byte[zeroPos[2] - zeroPos[1] - 1];
                byte[] bSign = new byte[zeroPos[3] - zeroPos[2] - 1];
                Data = new byte[len - bVersion.LongLength - bDes.LongLength - bSign.LongLength - bClass.LongLength - 4L - 1L];

                fs.Seek(0, SeekOrigin.Begin);
                fs.Read(bEnable, 0, bEnable.Length);
                fs.Seek(1, SeekOrigin.Begin);
                fs.Read(bClass, 0, bClass.Length);
                fs.Seek((int)zeroPos[0] + 1, SeekOrigin.Begin);
                fs.Read(bVersion, 0, bVersion.Length);
                fs.Seek((int)zeroPos[1] + 1, SeekOrigin.Begin);
                fs.Read(bDes, 0, bDes.Length);
                fs.Seek((int)zeroPos[2] + 1, SeekOrigin.Begin);
                fs.Read(bSign, 0, bSign.Length);
                fs.Seek((int)zeroPos[3] + 1, SeekOrigin.Begin);
                fs.Read(Data, 0, Data.Length);

                System.Security.Cryptography.MD5 md5 = new System.Security.Cryptography.MD5CryptoServiceProvider();
                byte[] retVal = md5.ComputeHash(Data);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < retVal.Length; i++)
                {
                    sb.Append(retVal[i].ToString("x2"));
                }
                DllMD5 = sb.ToString().ToUpper();

                byte enable = bEnable[0];
                _enable = (enable != 200);
                string preference = TimerUserSettings.GetPath("plugins/" + Path.GetFileName(FileName) + ".enabled");
                if (File.Exists(preference)) _enable = File.ReadAllText(preference).Trim() == "1";

                Version = Encoding.UTF8.GetString(bVersion);
                Des = Encoding.UTF8.GetString(bDes);
                Sign = Encoding.UTF8.GetString(bSign);
                ClassName = Encoding.UTF8.GetString(bClass);
                Core = ClassName.Substring(0, ClassName.IndexOf('.'));
                
            }
            CheckSign();
        }
        public void CheckSign()
        {
            if (RSAVerify(PublicKey(), Version + " " + DllMD5, Sign))
            {
                _isok = true;
            }
            else
            {
                _isok = false;
            }
        }
        public static string PublicKey()
        {
            return @"<RSAKeyValue><Modulus>1svEvynNYZr/YlUZB9a7txNfEFNPN9jDj7nPlIEqpP3SoHaLI8cCYbyjTMuqvthcOWURqgxlKbIqk9YpX0mzQv308JconeRjGJHB06WoYZ2BCJieQ2AUn5hzWHtBcbRdnLMRyZpRZMIrds9gRU40BQvOXq8roVl4lJCjGE1OXYE=</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        }
        public static bool RSAVerify(string key, string content, string sign)
        {
            try
            {
                System.Security.Cryptography.RSACryptoServiceProvider rsa = new System.Security.Cryptography.RSACryptoServiceProvider(1024);
                rsa.FromXmlString(key);
                return rsa.VerifyData(Encoding.UTF8.GetBytes(content), new System.Security.Cryptography.SHA1CryptoServiceProvider(), Convert.FromBase64String(sign));
            }
            catch { }
            return false;
        }
    }
}
