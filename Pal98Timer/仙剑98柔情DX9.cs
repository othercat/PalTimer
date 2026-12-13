using HFrame.ENT;
using HFrame.EX;
using HFrame.OS;
using PalCloudLib;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Pal98Timer
{

    [TimerCoreDisplayName(Dx9TimingCategory.ClassicDisplayName)]
    public class 仙剑98柔情DX9 : TimerCore
    {
        public override bool IsShowC()
        {
            Process[] res = Process.GetProcessesByName("Pal98Robot");
            if (res.Length > 0)
            {
                return true;
            }
            return false;
        }
        private string GMD5 = "none";
        private string DX9Version = "未知";
        public IntPtr PalHandle;
        public IntPtr GameWindowHandle = IntPtr.Zero;
        private int PID = -1;
        private Process PalProcess;
        private readonly RuntimeIntegrityMonitor runtimeIntegrity = new RuntimeIntegrityMonitor();
        private readonly GameplayModeReader onlineGameplayReader = new GameplayModeReader();
        private readonly GameplayContinuation gameplayContinuation = new GameplayContinuation();
        private PalLiveProcessIdentity attachedProcessIdentity;
        private PalLiveProcessIdentity rejectedProfileIdentity;
        // Keep the successfully attached installation across P/exit/restart.
        // Another directory's PAL.exe is a bystander, never the replacement.
        private string attachedExecutablePath;
        private readonly TimingModeReader paletteFadeMode = new TimingModeReader();
        private readonly IHardcoreModeReader hardcoreReader = new HardcoreModeReader();
        private readonly HardcoreRunEvidence hardcoreRun = new HardcoreRunEvidence();
        private readonly HardcoreControlReader hardcoreControl = new HardcoreControlReader();
        private volatile bool usesHardcorePause;
        private HardcoreSnapshot hardcorePauseOwner;
        internal bool UsesHardcorePause => usesHardcorePause;
        protected bool HardcoreRestartPending => hardcoreRun.RestartPending;
        private bool GameplayRunCompleted => CheckPoints != null && CheckPoints.Count > 0 && CurrentStep >= CheckPoints.Count;
        protected bool GameplayRestartPending => HardcoreRestartPending ||
            (!GameplayRunCompleted && gameplayContinuation.WaitingFor(PalProcess, GameplayRunStarted));
        protected string GameplayContinuationError => gameplayContinuation.Error;
        internal override bool CompetitionRestartPending => hardcoreRun.RestartPending;
        internal override bool CompetitionMetadataPending => base.CompetitionMetadataPending || GameplayRestartPending;
        internal GameplaySnapshot ResumedHardcoreGameplay => hardcoreRun.Restarts>0 && hardcoreRun.CaptureCompetition().run_verified ? onlineGameplayReader.Current : null;
        internal GameplaySnapshot ResumedGameplay => gameplayContinuation.Resumed && !GameplayRestartPending ? onlineGameplayReader.Current : ResumedHardcoreGameplay;
        protected void SetHardcoreGameplayRoute(string route) { onlineGameplayReader.Route=route; }
        private readonly object hardcoreObservationSync = new object();
        private RuntimeTimingMode lastConfirmedTimingMode;
        private RuntimeTimingMode runTimingMode;
        private bool timingRunInvalidated;
        private bool timingEvidenceMissingDuringRun;
        private bool importedUnverifiedTiming;
        // Other derived content cores retain their existing rules and identities.
        protected virtual int TimingModeMs { get { return CoreName == "PAL98DX9" ? 1200 : 0; } }
        protected virtual bool PauseOnTimingValidationError => !importedUnverifiedTiming;
        protected virtual int TimingMapSpeedTicks { get { return TimingModeMs == 0 ? 0 : 10; } }
        protected virtual string RelayFileName { get { return TimingModeMs == 800 ? "SRPG." + CoreName + ".bin" : "SRPG.bin"; } }
        internal override bool InPlayableSession => _IsFirstStarted && _HasGameStart;
        private bool _HasGameStart = false;
        private bool _IsFirstStarted = false;

        private PTimer ST = new PTimer();
        internal override long? RestartMilliseconds => ReadPalRestartMilliseconds(ST);
        private PTimer LT = new PTimer();
        private DateTime InBattleTime;
        private DateTime OutBattleTime;
        public TimeSpan BattleLong = new TimeSpan(0);
        private bool HasUnCheated = false;
        private bool IsInUnCheat = false;

        private bool IsPause = false;

        private short MaxFC = 0;
        private short MaxFM = 0;
        private short MaxHCG = 0;
        private short MaxXLL = 0;
        private short MaxLQJ = 0;
        private short MaxYXY = 0;
        private short MaxTLF = 0;
        private short MaxQTJ = 0;
        private bool IsInBattle = false;

        private bool IsDoMoreEndBattle = true;
        private string WillCopyRPG = "";
        private bool LoadedSrpgRequiresGameRestart = false;

        private string cryerror = "";
        
        protected GameObject GameObj = new GameObject();
        private readonly Pal98WaterSpiritPearlSplit WaterSpiritPearlSplit = new Pal98WaterSpiritPearlSplit();

        private List<string> NamedBattleRes = new List<string>();

        private bool IsShowSpeed = false;
        private bool HasAlertMutiPal = false;
        private bool HasAlertPalOpenProcessError = false;
        private readonly PalProcessOpenRetryPolicy PalOpenRetryPolicy = new PalProcessOpenRetryPolicy();
        private string LastPalAttachStatus = "not_checked";
        private int LastPalProcessCount = 0;
        private int LastPalProcessId = -1;
        private string LastPalWindowTitle = "";
        private bool LastPalTitleMatchedDx9 = false;
        private bool LastPalTitleMatchedBase = false;
        private bool LastPalTitleAcceptedByAutomation = false;
        private int LastOpenPalProcessErrorCode = 0;
        private int LastRejectedProfileProcessId = -1;
        private string LastRejectedProfileMessage = "";

        private float MoveSpeed = 0;
        private DateTime LastFlushTime = DateTime.Now;
        private const string AutomationRoomExitSplitName = "出小李子房间";
        private bool AutomationRoomExitSawOpeningRoom = false;
        private BattleItemWatch biw = new BattleItemWatch();
        private string CurrentNamedBattle = "";
        private string WillAppendNamedBattle = "";

        private DateTime? InitialDetectionTime = null;  // 首次检测到游戏的时间
        private bool HasConfirmedDX9 = false;  // 是否已确认DX9标题
        private bool _GameWasRunning = false;  // 游戏是否曾经运行过（用于区分首次检测和游戏关闭后重新检测）
        private DateTime _GameClosedTime = DateTime.MinValue;  // 游戏关闭的时间
        private const int DX9TitleGracePeriodSeconds = 10;  // DX9标题出现的宽限期（秒）
        private const int GameClosedSilentPeriodSeconds = 5;  // 游戏关闭后静默等待时间（秒）

        private int TotalMonsterCount = 0;  // 撞怪总数
        
        // 战斗中实时显示用的临时变量（功能2）
        private short CurrentBattleHCG = 0;  // 当前战斗中获得的火虫草
        private short CurrentBattleXLL = 0;  // 当前战斗中获得的血玲珑
        private short CurrentBattleLQJ = 0;  // 当前战斗中获得的龙泉剑
        private short CurrentBattleYXY = 0;  // 当前战斗中获得的夜行衣
        private short CurrentBattleTLF = 0;  // 当前战斗中获得的土灵符

        // 战斗暂停补偿变量（功能5）
        private TimeSpan BattlePauseOffset = TimeSpan.Zero;
        private DateTime BattlePauseStart = DateTime.MinValue;
        private bool WasBattlePaused = false;

        public 仙剑98柔情DX9(GForm form) : base(form)
        {
            CoreName = "PAL98DX9";
        }

        protected override void InitCheckPoints()
        {
            // 如果本地存在bestPAL98.txt且不存在bestPAL98DX9.txt，则复制
            string sourceBestFile = TimerUserSettings.BestPath("bestPAL98.txt");
            string targetBestFile = TimerUserSettings.BestPath("bestPAL98DX9.txt");
            if (CoreName == "PAL98DX9" && File.Exists(sourceBestFile) && !File.Exists(targetBestFile))
            {
                File.Copy(sourceBestFile, targetBestFile);
            }
            
            LoadBest();
            _CurrentStep = -1;
            Data = new HObj();
            Data["caiyi"] = false;
            CheckPoints = new List<CheckPoint>();
            AddAutomationRoomExitSplitIfRequested();
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("见石碑", new TimeSpan(0, 6, 5)))
            {
                Check = delegate ()
                {
                    if (PositionCheck(new int[3] { 19, 1696, 384 }, new int[3] { 19, 1680, 376 })
                        || PositionAroundCheck(19, 1696, 384))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("学功夫", new TimeSpan(0, 11, 13)))
            {
                Check = delegate ()
                {
                    if (GameObj.AreaBGM == 86)
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("上船", new TimeSpan(0, 18, 37)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 6, 1072, 1080 }, new int[3] { 6, 1088, 1088 }))
                    if (PositionAroundCheck(6, 1072, 1080, 2))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("出林家堡", new TimeSpan(0, 24, 53)))
            {
                Check = delegate ()
                {
                    if (PositionAroundCheck(40, 1456, 872, 5))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("出隐龙窟", new TimeSpan(0, 30, 46)))
            {
                Check = delegate ()
                {
                    if (PositionAroundCheck(49, 304, 1560, 5))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("生化危机", new TimeSpan(0, 37, 56)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 62, 1152, 1264 }))
                    if (PositionAroundCheck(62, 1152, 1264, 2))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("过鬼将军", new TimeSpan(0, 43, 25)))
            {
                Check = delegate ()
                {
                    if (GameObj.BossID == 75 && GameObj.BattleTotalBlood <= 0)
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("过赤鬼王", new TimeSpan(0, 47, 45)))
            {
                Check = delegate ()
                {
                    if (GameObj.BossID == 76 && GameObj.BattleTotalBlood <= 0)
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("进扬州", new TimeSpan(0, 54, 0)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 83, 320, 1056 }))
                    if (PositionAroundCheck(80, 256, 1344, 5))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("出扬州", new TimeSpan(1, 1, 53)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 85, 1136, 536 }))
                    if (PositionAroundCheck(106, 64, 960, 5))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("出麻烦洞", new TimeSpan(1, 7, 26)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 107, 1520, 408 }))
                    if (PositionAroundCheck(107, 1520, 408, 5))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("进京城", new TimeSpan(1, 9, 32)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 101, 256, 224 }))
                    if (PositionAroundCheck(101, 272, 216, 2))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("过彩依", new TimeSpan(1, 19, 47)))
            {
                Check = delegate ()
                {
                    /*if (!Data.GetValue<bool>("lazhu"))
                    {
                        if (GameObj.GetItemCount(0x51) > 0)
                        {
                            Data["lazhu"] = true;
                        }
                    }
                    else
                    {
                        if (GameObj.GetItemCount(0x51) <= 0)
                        {
                            Data["lazhu"] = false;
                            return true;
                        }
                    }
                    return false;*/
                    if (!Data.GetValue<bool>("caiyi"))
                    {
                        if (GameObj.BossID == 71)
                        {
                            Data["caiyi"] = true;
                        }
                    }
                    else
                    {
                        if (GameObj.BossID != 71 || (GameObj.BossID == 71 && GameObj.BattleTotalBlood <= 0))
                        {
                            Data["caiyi"] = false;
                            return true;
                        }
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("进锁妖塔", new TimeSpan(1, 25, 33)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 147, 1024, 448 }))
                    /*if (PositionAroundCheck(147, 1024, 448, 2))
                    {
                        return true;
                    }*/
                    if (PositionAroundCheck(164, 1024, 992, 4) || GameObj.Area == 165 || PositionAroundCheck(147, 1024, 448, 2))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("剑柱", new TimeSpan(1, 37, 27)))
            {
                Check = delegate ()
                {
                    //if (PositionCheck(new int[3] { 147, 1024, 448 }))
                    if (PositionAroundCheck(146, 304, 1048, 3))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("拆塔", new TimeSpan(1, 44, 22)))
            {
                Check = delegate ()
                {
                    if (GameObj.BossID == 144 && GameObj.BattleTotalBlood <= 0)
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("过凤凰", new TimeSpan(1, 54, 11)))
            {
                Check = delegate ()
                {
                    if (GameObj.BossID == 67 && GameObj.BattleTotalBlood <= 0)
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("进十年前", new TimeSpan(2, 3, 17)))
            {
                Check = delegate ()
                {
                    if (PositionAroundCheck(247, 1408, 1584, 5))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("水灵珠", new TimeSpan(2, 14, 1)))
            {
                Check = delegate ()
                {
                    if (WaterSpiritPearlSplit.CanComplete())
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("祈雨", new TimeSpan(2, 27, 8)))
            {
                Check = delegate ()
                {
                    if (PositionCheck(new int[3] { 228, 992, 928 }))
                    {
                        return true;
                    }
                    return false;
                }
            });
            CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("通关", new TimeSpan(2, 37, 32)))
            {
                Check = delegate ()
                {
                    if (GameObj.BossID == 149 && GameObj.BattleTotalBlood <= 0)
                    {
                        return true;
                    }
                    return false;
                }
            });
        }

        private bool PositionCheck(params int[][] PositionList)
        {
            foreach (int[] p in PositionList)
            {
                if (GameObj.Area == p[0] && GameObj.X == p[1] && GameObj.Y == p[2])
                {
                    return true;
                }
            }
            return false;
        }

        private bool PositionAroundCheck(int Area, int X, int Y, int r = 1)
        {
            if (GameObj.Area == Area)
            {
                if (GameObj.X >= (X - 16 * r) && GameObj.X <= (X + 16 * r)
                    && GameObj.Y >= (Y - 8 * r) && GameObj.Y <= (Y + 8 * r))
                {
                    return true;
                }
            }
            return false;
        }

        private void AddAutomationRoomExitSplitIfRequested()
        {
            if (!AutomationArgs.Current.EnableRoomExitSplit)
            {
                return;
            }

            AutomationRoomExitSawOpeningRoom = false;
            CheckPoints.Add(new CheckPoint(
                CheckPoints.Count,
                GetBest(AutomationRoomExitSplitName, new TimeSpan(0, 0, 0, 16, 800)))
            {
                Check = delegate ()
                {
                    if (PositionAroundCheck(2, 1184, 176, 1))
                    {
                        AutomationRoomExitSawOpeningRoom = true;
                    }

                    if (!AutomationRoomExitSawOpeningRoom)
                    {
                        return false;
                    }

                    return PositionAroundCheck(4, 1408, 1392, 1);
                }
            });
        }

        public override string GetGameVersion()
        {
            string title = GetTimingGameVersion();
            return FormatIntegrityGameVersion(title);
        }

        protected string FormatIntegrityGameVersion(string title)
        { return runtimeIntegrity == null ? title : runtimeIntegrity.Append(title, form != null && form.CloudID() >= 0); }

        public override string GetRuntimeIntegrityStatus()
        { return runtimeIntegrity == null ? "" : runtimeIntegrity.Summary(form != null && form.CloudID() >= 0); }

        internal override void CaptureCompetitionIdentity(out string hash, out string version, out int fade, out int speed, out string error)
        {
            runtimeIntegrity.CompetitionIdentity(out hash, out version);
            var actual = RecordedTimingMode;
            fade = actual == null ? 0 : actual.FadeMilliseconds;
            speed = actual == null ? 0 : actual.MapSpeedTicks;
            error = timingRunInvalidated || timingEvidenceMissingDuringRun || importedUnverifiedTiming ? "当前成绩身份未通过既有计时规则" : Dx9TimingCategory.RuntimeError(TimingModeMs, TimingMapSpeedTicks, actual);
        }

        internal bool GameplayRunStarted => _IsFirstStarted || MT.CurrentTSOnly.Ticks > 0;
        internal CompetitionHardcore CaptureHardcoreEvidence() => hardcoreRun.CaptureCompetition();
        internal override void CaptureCompetitionGameplay(CompetitionObservation observation)
        {
            observation.Hardcore = CaptureHardcoreEvidence();
            onlineGameplayReader.Observe(PalProcess);
            var snapshot = onlineGameplayReader.Current;
            RememberGameplayForContinuation(snapshot);
            observation.Gameplay = snapshot?.Identity; observation.Ranking = snapshot?.ranking;
            // Identity hashing stays on the reader/background upload worker.
            observation.TimelineId = snapshot?.rules_sha256 + "|" + observation.Hardcore.requested;
            if (snapshot == null || !snapshot.covered || snapshot.ranking?.covered != true)
                observation.ValidationError = "本局联机玩法未完整识别，成绩需服务端审核";
            if (GameplayContinuationError.Length != 0) observation.ValidationError = GameplayContinuationError;
            OriginalChallengeIdentity.Apply(snapshot, observation);
        }

        internal override Process CompetitionGameProcess { get { return PalProcess; } }

        public override void Unload()
        {
            runtimeIntegrity?.Dispose();
            lock(hardcoreObservationSync) hardcoreControl.Dispose();
            base.Unload();
        }

        internal HardcoreDisplaySnapshot GetHardcoreDisplay()
        {
            return TimingModeMs == 0 ? HardcoreDisplaySnapshot.Empty : hardcoreRun.CaptureDisplay();
        }

        private string GetTimingGameVersion()
        {
            if (timingRunInvalidated || timingEvidenceMissingDuringRun) return TimingValidationCaption(GetScoreValidationError());
            if (PID != -1)
            {
                string modeError = GetScoreValidationError();
                if (modeError.Length != 0) return TimingValidationCaption(modeError);
                return FormatGameTitle(Dx9TimingCategory.ClassicCaption(DX9Version));
            }
            else
            {
                if (lastConfirmedTimingMode != null)
                    return FormatGameTitle(Dx9TimingCategory.ClassicCaption(DX9Version));
                return "等待游戏运行";
            }
        }

        private string TimingValidationCaption(string error) => PauseOnTimingValidationError ? error :
            Dx9TimingCategory.Text("玩法未核验（本地计时可用）", "玩法未核驗（本地計時可用）");

        private protected virtual GameplaySnapshot DisplayGameplaySnapshot => onlineGameplayReader.Current ??
            (GameplayRestartPending ? gameplayContinuation.Snapshot : null);
        internal string AppendGameplayCodes(string title)
        {
            string codes = DisplayGameplaySnapshot?.DisplayCodes ?? "";
            return title + (codes.Length == 0 ? "" : " " + codes);
        }
        internal string GameplayWindowTitleSuffix
        {
            get {
                var snapshot = DisplayGameplaySnapshot;
                return snapshot != null && snapshot.DisplayCodes.Length != 0 ? " " + snapshot.CompactTimingLabel : "";
            }
        }
        private string GameplayTimingDisplayLabel()
        {
            var snapshot = DisplayGameplaySnapshot;
            return snapshot != null && snapshot.DisplayCodes.Length != 0 ? snapshot.CompactTimingLabel :
                Dx9TimingCategory.ModeLabel(RecordedTimingMode);
        }


        protected virtual string FormatGameTitle(string version)
        {
            var snapshot = DisplayGameplaySnapshot;
            if (snapshot?.Challenge != null) return snapshot.Challenge.Title;
            var mode = RecordedTimingMode;
            if (snapshot != null || GameplayPresentation.ContentName(mode).Length != 0)
                return version + "－" + GameplayPresentation.Label(snapshot, mode, CaptureHardcoreEvidence().requested);
            if (snapshot != null && snapshot.DisplayCodes.Length != 0) return version + "-" + snapshot.CompactTimingLabel;
            return FormatPaletteFadeVersion(version);
        }

        protected string FormatPaletteFadeVersion(string version)
        {
            var mode = RecordedTimingMode;
            // Keep the caption compact; records retain the full content identity separately.
            return version + Dx9TimingCategory.Suffix(mode);
        }

        protected virtual void ValidateTimerImport(string json)
        {
            ValidateRelayTimerState(json);
        }

        internal RuntimeTimingMode RecordedTimingMode
        {
            get
            {
                try
                {
                    if (PalProcess != null && !PalProcess.HasExited)
                    {
                        var current = paletteFadeMode.Read(PalProcess);
                        // Attaching an unconfirmed runtime must not leave an older
                        // process's valid snapshot available after this one exits.
                        if (current == null)
                        {
                            lastConfirmedTimingMode = null;
                        }
                        return current;
                    }
                }
                catch (InvalidOperationException) { }
                return lastConfirmedTimingMode;
            }
        }

        public override string GetScoreValidationError()
        {
            RuntimeTimingMode actual = RecordedTimingMode;
            string error = Dx9TimingCategory.RuntimeError(TimingModeMs, TimingMapSpeedTicks, actual);
            // Automatic local timing may continue without metadata. Recovery of
            // a later frame cannot certify the elapsed interval with no proof.
            // Normal restart gaps have their own continuity validation.
            if (!PauseOnTimingValidationError && actual == null && MT.IsRunning && !GameplayRestartPending)
                timingEvidenceMissingDuringRun = true;
            if (TimingModeMs != 0 && actual != null && actual.HasContentIdentity && error.Length == 0)
            {
                bool started = _HasGameStart || MT.CurrentTS.Ticks > 0;
                if (!started || runTimingMode == null) runTimingMode = actual;
                else if (!runTimingMode.SameRun(actual)) timingRunInvalidated = true;
            }
            if (TimingModeMs != 0 && actual != null && error.Length != 0 &&
                (_HasGameStart || MT.CurrentTS.Ticks > 0)) timingRunInvalidated = true;
            if (timingRunInvalidated)
                return Dx9TimingCategory.Text("本局曾切换内容或时序分类，成绩无效；请重置计时器后重新开始。",
                    "本局曾切換內容或時序分類，成績無效；請重置計時器後重新開始。");
            if (timingEvidenceMissingDuringRun)
                return Dx9TimingCategory.Text("本局部分计时缺少时序证据，仅供本地参考；请重置后开始新成绩。",
                    "本局部分計時缺少時序證據，僅供本地參考；請重置後開始新成績。");
            if (TimingModeMs != 0 && importedUnverifiedTiming)
                return Dx9TimingCategory.Text("接力导入记录仅供本地参考；请重置后开始新成绩。",
                    "接力匯入記錄僅供本機參考；請重置後開始新成績。");
            return error;
        }

        private bool ApplyTimingValidationPause()
        {
            string error = GetScoreValidationError();
            if (!PauseOnTimingValidationError || error.Length == 0) return false;
            MT.Stop();
            return true;
        }

        private void ValidateScoreForSave() { EnsureScoreValid(); }

        protected override void ValidateBestReference(HObj reference)
        {
            if (TimingModeMs == 0) return;
            // A best line is a local reference for the selected core. Every
            // permitted run may update it, regardless of content or settings;
            // actual score/relay imports still validate runtime identity.
            if ((reference.HasValue("TimerCore") && reference.GetValue<string>("TimerCore") != CoreName) ||
                (reference.HasValue("TimingModeMs") && reference.GetValue<int>("TimingModeMs") != TimingModeMs) ||
                (reference.HasValue("TimingMapSpeedTicks") && reference.GetValue<int>("TimingMapSpeedTicks") != TimingMapSpeedTicks))
                throw new InvalidDataException("最佳时间线与当前时序分类不一致。");
        }

        public override void Reset()
        {
            lock (hardcoreObservationSync) ResetCoreState();
        }

        private void ResetCoreState()
        {
            base.Reset();
            lastConfirmedTimingMode = null;
            runTimingMode = null;
            timingRunInvalidated = false;
            timingEvidenceMissingDuringRun = false;
            importedUnverifiedTiming = false;
            hardcoreRun.Reset();
            runtimeIntegrity.ResetRunHistory();
            gameplayContinuation.Reset();
            hardcoreControl.Dispose();
            // Reset changes the run, not the physical keyboard's F9 owner.
            MoveSpeed = 0;
            HasAlertMutiPal = false;
            HasUnCheated = false;
            IsInUnCheat = false;
            ST.Stop();
            _IsFirstStarted = false;
            MaxFC = 0;
            MaxFM = 0;
            MaxHCG = 0;
            MaxLQJ = 0;
            MaxXLL = 0;
            MaxYXY = 0;
            MaxQTJ = 0;
            MaxTLF = 0;
            BattleLong = new TimeSpan(0);
            ST.Reset();
            WillAppendNamedBattle = "";
            NamedBattleRes = new List<string>();
            InitialDetectionTime = null;
            HasConfirmedDX9 = false;
            _GameWasRunning = false;  // 重置游戏运行状态
            _GameClosedTime = DateTime.MinValue;  // 重置游戏关闭时间
            TotalMonsterCount = 0;  // 重置撞怪计数器
            WaterSpiritPearlSplit.ResetRouteState();
        }

        public override bool NeedBlockCtrlEnter()
        {
            return false;
        }

        public override string GetMoreInfo()
        {
            // 在战斗中显示实时数据（功能2）
            int displayHCG = MaxHCG + (IsInBattle ? CurrentBattleHCG : (int)0);
            int displayXLL = MaxXLL + (IsInBattle ? CurrentBattleXLL : (int)0);
            int displayLQJ = MaxLQJ + (IsInBattle ? CurrentBattleLQJ : (int)0);
            int displayYXY = MaxYXY + (IsInBattle ? CurrentBattleYXY : (int)0);
            int displayTLF = MaxTLF + (IsInBattle ? CurrentBattleTLF : (int)0);

            if (IsShowSpeed)
            {
                return MoveSpeed.ToString("F2") + "   " + "蜂" + MaxFC + " 蜜" + MaxFM + " 火" + displayHCG + " 血" + displayXLL + " 夜" + displayYXY + " 剑" + displayLQJ + ((displayTLF > 0) ? (" 土" + displayTLF) : "") + ((MaxQTJ > 0) ? (" 甲" + MaxQTJ) : "") + " 怪" + TotalMonsterCount;
            }
            else
            {
                return "蜂" + MaxFC + " 蜜" + MaxFM + " 火" + displayHCG + " 血" + displayXLL + " 夜" + displayYXY + " 剑" + displayLQJ + ((displayTLF > 0) ? (" 土" + displayTLF) : "") + ((MaxQTJ > 0) ? (" 甲" + MaxQTJ) : "") + " 怪" + TotalMonsterCount;
            }
        }

        public override string GetSmallWatch()
        {
            return BattleLong.TotalSeconds.ToString("F2") + "s";
        }

        public override string GetSecondWatch()
        {
            if (ST.CurrentTSOnly.Ticks == 0)
            {
                return "";
            }
            return ST.ToString();
        }

        public override TimeSpan GetMainWatch()
        {
            return MT.CurrentTS;
        }

        public override bool IsMainWatchStar()
        {
            return IsInUnCheat;
        }

        public override string GetPointEnd()
        {
            return "预计通关 " + GetWillClearStr();
        }

        public override string GetPointSpan()
        {
            if (PointSpanName == "") return "--";
            return PointSpanName + " " + GetPointSpanStr();
        }

        public override string GetAAction()
        {
            if (WillAppendNamedBattle == "")
            {
                return "";
            }
            else
            {
                NamedBattleRes.Add(WillAppendNamedBattle);
                string res = WillAppendNamedBattle;
                WillAppendNamedBattle = "";
                return res;
            }
        }

        public override string GetCriticalError()
        {
            if (cryerror == "")
            {
                return "";
            }
            else
            {
                string tmp = cryerror;
                cryerror = "";
                return tmp;
            }
        }

        public delegate void OnExSuccess();
        public delegate void ExEnd(bool IsOK, string ErrStr);

        private bool IsListenSave = false;
        private string[] tnbase = new string[60] {
            "0","1","2","3","4","5","6","7","8","9",
            "A","B","C","D","E","F","G","H","I","J",
            "K","L","M","N","P","Q","R","S","T",
            "U","V","W","X","Y","Z","a","b","c","d",
            "e","f","g","h","i","j","k","m","n",
            "o","p","q","r","s","t","u","v","w","x",
            "y","z"
        };

        private void SuspendSaveListen()
        {
            IsListenSave = false;
        }

        private string GetPalFolder()
        {
            string palpath = PalProcess.MainModule.FileName;
            string[] spli = palpath.Split('\\');
            spli[spli.Length - 1] = "";
            palpath = "";
            foreach (string s in spli)
            {
                palpath += s + "\\";
            }
            if (palpath != "")
            {
                palpath = palpath.Substring(0, palpath.Length - 1);
            }
            return palpath + "\\";
        }

        private void UI_SaveGameEx(FormEx f,OnExSuccess cb, string fn = null)
        {
            SetUIPause(true);
            InfoShow isw = null;
            isw = new InfoShow(f, delegate ()
            {
                SuspendSaveListen();
                isw.Dispose();
            });
            isw.lblInfo.Text = "计时器已暂停，请在游戏中存档";
            bool haserr = false;
            try
            {
                SaveGameEx(f, delegate (bool isok, string errstr)
                 {
                     if (isok)
                     {
                         if (cb != null)
                         {
                             cb();
                         }
                     }
                     else
                     {
                         if (errstr != "")
                         {
                             f.Error(errstr);
                         }
                         else
                         {
                             f.Alert("操作中断");
                         }
                     }
                     isw.Dispose();
                 }, fn);
            }
            catch (Exception ex)
            {
                haserr = true;
                f.Error(ex.Message);
            }
            if (haserr)
            {
                if (isw != null)
                {
                    isw.Dispose();
                }
            }
            else
            {
                isw.ShowDialog(f);
            }
        }

        private void SaveGameEx(FormEx f,ExEnd cb, string fn = null)
        {
            if (!GetPalHandle()) throw new Exception("游戏没有在运行，无法保存");
            fn = fn ?? RelayFileName;
            Process saveProcess = PalProcess;
            long saveRun = ScoreRunSequence;
            Action validatePendingSave = () =>
            {
                if (saveRun != ScoreRunSequence || !ReferenceEquals(saveProcess, PalProcess))
                    throw new InvalidOperationException("等待存档期间游戏或跑次已改变，请重新导出。");
            };
            IsListenSave = true;
            FormEx.Run(delegate ()
            {
                Dictionary<int, DateTime> RPGs = new Dictionary<int, DateTime>();
                string palfolder = GetPalFolder();
                for (int i = 1; i <= 5; ++i)
                {
                    string p = palfolder + i + ".RPG";
                    if (File.Exists(p))
                    {
                        FileInfo fi = new FileInfo(p);
                        RPGs.Add(i, fi.LastWriteTime);
                    }
                }
                Thread.Sleep(300);
                string ChangedFile = "";
                while (IsListenSave && ChangedFile == "")
                {
                    for (int i = 1; i <= 5; ++i)
                    {
                        string p = palfolder + i + ".RPG";
                        if (File.Exists(p))
                        {
                            if (RPGs.ContainsKey(i))
                            {
                                FileInfo fi = new FileInfo(p);
                                if (fi.LastWriteTime > RPGs[i])
                                {
                                    ChangedFile = p;
                                    break;
                                }
                            }
                            else
                            {
                                ChangedFile = p;
                                break;
                            }
                        }
                    }
                    Thread.Sleep(300);
                }

                if (!IsListenSave)
                {
                    if (cb != null)
                    {
                        f.UI(delegate ()
                        {
                            cb(false, "");
                        });
                    }
                    return;
                }

                SRPGobj so = new SRPGobj();

                string FilePath = fn;
                try
                {
                    validatePendingSave();
                    so.TimerStr = GetRStr();
                    if (SRPGSaveBundleTransport.IsRequired(palfolder))
                        SRPGSaveBundleTransport.Capture(palfolder, ChangedFile, so);
                    else
                        so.RPG = CaptureRelaySaveBuffer();
                    SRPGSidecarTransport.CaptureFlyingFlagSnapshot(palfolder, so);
                    validatePendingSave();
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath)));
                    if (File.Exists(FilePath))
                    {
                        File.Delete(FilePath);
                    }
                    using (FileStream fs = new FileStream(FilePath, FileMode.OpenOrCreate))
                    {
                        BinaryFormatter bf = new BinaryFormatter();
                        bf.Serialize(fs, so);
                    }
                }
                catch (Exception ex)
                {
                    if (cb != null)
                    {
                        f.UI(delegate ()
                        {
                            cb(false, ex.Message);
                        });
                    }
                    return;
                }
                if (cb != null)
                {
                    f.UI(delegate ()
                    {
                        try { validatePendingSave(); }
                        catch (Exception ex) { cb(false, ex.Message); return; }
                        cb(true, "");
                    });
                }
            });
        }

        protected virtual byte[] CaptureRelaySaveBuffer()
        {
            return SaveObject.GetSaveBuffer(this.PalHandle);
        }

        private void LoadGame(string fn = null, string rn = "1.RPG")
        {
            fn = fn ?? RelayFileName;
            SRPGobj so = null;
            string FilePath = fn;
            try
            {
                if (!File.Exists(FilePath)) throw new Exception("计时器目录下找不到" + fn);
                using (FileStream fs = new FileStream(FilePath, FileMode.OpenOrCreate))
                {
                    fs.Seek(0, SeekOrigin.Begin);
                    BinaryFormatter bf = new BinaryFormatter();
                    so = bf.Deserialize(fs) as SRPGobj;
                }
            }
            catch
            {
                throw;
            }

            if (so != null)
            {
                ValidateTimerImport(so.TimerStr);
                if (so.Pal98SaveBundle != null)
                {
                    if (!GetPalHandle()) throw new Exception("请先启动目标 PAL.exe，以确定接力存档的恢复目录。");
                    SRPGSaveBundleTransport.Import(GetPalFolder(), "1.RPG", so);
                    SetTimerFromString(so.TimerStr);
                    LoadedSrpgRequiresGameRestart = true;
                    WillCopyRPG = "";
                    return;
                }
                if (GetPalHandle()) SRPGSaveBundleTransport.ValidateLegacyTarget(GetPalFolder());
                SRPGFlyingFlagSidecarSnapshot flyingFlagSnapshot =
                    SRPGSidecarTransport.ReadFlyingFlagSnapshot(so);
                if (flyingFlagSnapshot != null && !GetPalHandle())
                {
                    throw new Exception("此SRPG包含飞行旗完整快照，请先启动PAL.exe再导入");
                }

                string tmppath = rn;
                try
                {
                    if (File.Exists(tmppath))
                    {
                        File.Delete(tmppath);
                    }
                    using (FileStream fileStream = new FileStream(tmppath, FileMode.OpenOrCreate))
                    {
                        using (BinaryWriter Writer = new BinaryWriter(fileStream))
                        {
                            Writer.Write(so.RPG);
                            Writer.Flush();
                        }
                    }
                }
                catch
                {
                    throw;
                }

                SetTimerFromString(so.TimerStr);

                if (flyingFlagSnapshot != null)
                {
                    SRPGSidecarTransport.ApplyFlyingFlagSnapshot(GetPalFolder(), flyingFlagSnapshot);
                }

                LoadedSrpgRequiresGameRestart = flyingFlagSnapshot != null;
                WillCopyRPG = tmppath;
            }
        }

        private string GetLoadGameSuccessMessage()
        {
            if (LoadedSrpgRequiresGameRestart)
            {
                return "存档及附属快照已导入，计时器已自动暂停。请保持计时器开启，只关闭并重新启动PAL.exe；重启后再读取游戏中的“进度一”。重启前不要保存游戏或使用飞行旗。";
            }
            return "存档导入成功，计时器已自动暂停，请读取游戏中“进度一”后关闭此窗口";
        }

        private string GetLoadGameSuccessButtonText()
        {
            return LoadedSrpgRequiresGameRestart ? "我会重启游戏" : "我已读档";
        }

        public void SetTimerFromString(string json)
        {
            lock (hardcoreObservationSync) SetTimerFromStringCore(json);
        }

        private void SetTimerFromStringCore(string json)
        {
            ValidateTimerImport(json);
            HObj ho = new HObj(json);
            // Sender flags cannot certify imported local progress.
            importedUnverifiedTiming = true;
            runTimingMode = RecordedTimingMode;
            AdvanceScoreRunSequence(imported: true);
            RestoreRunStatistics(ReadSavedRunStatistics(ho));
            hardcoreRun.ImportUnverified();
            try
            {
                MaxFC = ho.GetValue<short>("BeeHouse");
                MaxFM = ho.GetValue<short>("BeeSheet");
                MaxHCG = ho.GetValue<short>("FireWorm");
                MaxLQJ = ho.GetValue<short>("DragonSword");
                MaxXLL = ho.GetValue<short>("BloodLink");
                MaxYXY = ho.GetValue<short>("NightCloth");
                MaxTLF = ho.GetValue<short>("EarthPaper");
                MaxQTJ = ho.GetValue<short>("CuArmor");
                if (ho.ToDic().ContainsKey("TotalMonsterCount"))
                {
                    TotalMonsterCount = ho.GetValue<int>("TotalMonsterCount");
                }
                MT.SetTS(ConvertTimeSpan(ho.GetValue<string>("Current")));
                RestorePalRestartIdle(ST, ho);
                HObj cps = ho.GetValue<HObj>("CheckPoints");
                for (int i = 0; i < cps.Count; ++i)
                {
                    HObj cc = cps.GetValue<HObj>(i);
                    CheckPoints[i].SetCurrentTSForLoad(ConvertTimeSpan(cc.GetValue<string>("time")));
                }
                Jump(ho.GetValue<int>("Step"));
                string nmbs= ho.GetValue<string>("NamedBattles");
                NamedBattleRes = new List<string>();
                string[] nmbspli = nmbs.Split('|');
                foreach (string nmb in nmbspli)
                {
                    NamedBattleRes.Add(nmb);
                }
                WillAppendNamedBattle = nmbs;
            }
            catch
            {
                throw;
            }
        }

        private string GetTimeName()
        {
            if (form.CloudID() < 0) throw new Exception("云功能没有初始化");
            string res = form.CloudID().ToString().PadLeft(3, '0');
            DateTime now = DateTime.Now;
            res += tnbase[now.Month] + tnbase[now.Day] + tnbase[now.Hour] + tnbase[now.Minute] + tnbase[now.Second];
            return res;
        }

        public void LoadCloudSRPG(FormEx f,string code, Download dw)
        {
            FormEx.Run(delegate () {
                try
                {
                    string key = code + ".bin";
                    string localname = System.Environment.CurrentDirectory + "\\" + key;
                    form.ODownload(key, localname);
                    f.UI(delegate ()
                    {
                        try
                        {
                            LoadGame(key);
                            if (File.Exists(localname))
                            {
                                File.Delete(localname);
                            }
                            dw.txtCode.Enabled = true;
                            dw.btnOK.Enabled = true;
                            dw.Dispose();

                            SetUIPause(true);
                            InfoShow isw = null;
                            isw = new InfoShow(f, delegate ()
                            {
                                isw.Dispose();
                            });
                            isw.lblInfo.Text = GetLoadGameSuccessMessage();
                            isw.btnOK.Text = GetLoadGameSuccessButtonText();
                            isw.ShowDialog(f);
                        }
                        catch (Exception ee)
                        {
                            dw.txtCode.Enabled = true;
                            dw.btnOK.Enabled = true;
                            f.Error(ee.Message);
                        }
                    });
                }
                catch (Exception ex)
                {
                    f.UI(delegate ()
                    {
                        dw.txtCode.Enabled = true;
                        dw.btnOK.Enabled = true;
                        f.Error(ex.Message);
                    });
                }
            });
        }

        private ToolStripMenuItem btnCloudSave;
        private ToolStripMenuItem btnCloudLoad;
        private ToolStripMenuItem btnSwitch;
        private ToolStripMenuItem btnGameSpeedShow;
        private ToolStripMenuItem btnDx9Overlay;
        private ToolStripMenuItem btnDx9OverlayEnabled;
        private ToolStripMenuItem btnDx9OverlayHotkey;
        private ToolStripMenuItem btnDx9OverlayAdjust;
        private ToolStripMenuItem btnDx9OverlayFont;
        private ToolStripMenuItem btnDx9OverlayFontColor;
        private ToolStripMenuItem btnDx9OverlayReset;
        private TimerOverlayHost Dx9Overlay { get => TimingOverlay; set => TimingOverlay = value; }
        private ToolStripMenuItem btnDx9CaptureWindow;
        private Keys Dx9OverlayToggleHotkey = Keys.None;
        private const int Dx9OverlayTimelineEntryCount = 2;

        public override void InitUI()
        {
            var btnExportCurrent = form.NewMenuItem();
            btnExportCurrent.Text = "导出本次成绩";
            btnExportCurrent.Click += delegate(object sender, EventArgs e) {
                try { ValidateScoreForSave(); ExportCurrent(GetRStr()); }
                catch (Exception ex) { form.Error(ex.Message); }
            };

            var btnSetCurrentToBest = form.NewMenuItem();
            btnSetCurrentToBest.Text = "设置本次成绩为最佳";
            btnSetCurrentToBest.Click += delegate (object sender, EventArgs e) {
                try { SaveBest(GetRStr()); }
                catch (Exception ex) { form.Error(ex.Message); }
            };

            var btnJLSave = form.NewMenuItem();
            btnJLSave.Text = "接力-存档";
            btnJLSave.Click += delegate (object sender, EventArgs e) {
                UI_SaveGameEx(form,delegate() {
                    form.Success("存档已导出到计时器目录下" + RelayFileName);
                });
            };

            var btnJLLoad = form.NewMenuItem();
            btnJLLoad.Text = "接力-接盘";
            btnJLLoad.Click += delegate (object sender, EventArgs e) {
                try
                {
                    LoadGame();
                }
                catch (Exception ex)
                {
                    form.Error(ex.Message);
                    return;
                }
                SetUIPause(true);
                InfoShow isw = null;
                isw = new InfoShow(form, delegate ()
                {
                    isw.Dispose();
                });
                isw.lblInfo.Text = GetLoadGameSuccessMessage();
                isw.btnOK.Text = GetLoadGameSuccessButtonText();
                isw.ShowDialog(form);
            };

            btnSwitch= form.NewMenuItem();
            btnSwitch.Text = "切换至简版";
            btnSwitch.Click += delegate (object sender, EventArgs e) {
                if (form.Confirm("更换内核将会重置计时器，确认么？"))
                {
                    LoadCore(new 简版(form));
                }
            };
            
            btnGameSpeedShow = form.NewMenuItem();
            btnGameSpeedShow.Text = "显示游戏速度";
            btnGameSpeedShow.Checked = false;
            btnGameSpeedShow.Click += delegate (object sender, EventArgs e) {
                btnGameSpeedShow.Checked = !btnGameSpeedShow.Checked;
            };
            btnGameSpeedShow.CheckedChanged += delegate (object sender, EventArgs e) {
                IsShowSpeed = btnGameSpeedShow.Checked;
            };

            btnDx9Overlay = form.NewMenuItem();
            btnDx9Overlay.Text = "OBS 独立遮罩窗口设置";
            btnDx9Overlay.Checked = false;

            btnDx9OverlayEnabled = new ToolStripMenuItem();
            btnDx9OverlayEnabled.Text = "启用 OBS 独立遮罩窗口";
            btnDx9OverlayEnabled.Checked = false;
            btnDx9OverlayEnabled.Click += delegate (object sender, EventArgs e) {
                ToggleDx9OverlayEnabled();
            };

            Dx9OverlayLayoutSettings initialOverlayLayout = Dx9OverlaySettings.LoadLayout();
            if (string.IsNullOrEmpty(ValidateDx9OverlayHotkey(initialOverlayLayout.ToggleHotkey)))
            {
                Dx9OverlayToggleHotkey = initialOverlayLayout.ToggleHotkey;
            }

            btnDx9OverlayHotkey = new ToolStripMenuItem();
            UpdateDx9OverlayHotkeyMenuText();
            btnDx9OverlayHotkey.Click += delegate (object sender, EventArgs e) {
                ConfigureDx9OverlayHotkey();
            };

            btnDx9OverlayAdjust = new ToolStripMenuItem();
            btnDx9OverlayAdjust.Text = "拖动并调整遮罩比例";
            btnDx9OverlayAdjust.Enabled = false;
            btnDx9OverlayAdjust.Click += delegate (object sender, EventArgs e) {
                if (Dx9Overlay == null || Dx9Overlay.IsDisposed)
                {
                    return;
                }
                Dx9Overlay.ToggleEditMode();
            };

            btnDx9OverlayFont = new ToolStripMenuItem();
            btnDx9OverlayFont.Text = "调整遮罩字体和字号...";
            btnDx9OverlayFont.Enabled = false;
            btnDx9OverlayFont.Click += delegate (object sender, EventArgs e) {
                ConfigureDx9OverlayFont();
            };

            btnDx9OverlayFontColor = new ToolStripMenuItem();
            btnDx9OverlayFontColor.Text = "调整遮罩字体颜色...";
            btnDx9OverlayFontColor.Enabled = false;
            btnDx9OverlayFontColor.Click += delegate (object sender, EventArgs e) {
                ConfigureDx9OverlayFontColor();
            };

            btnDx9OverlayReset = new ToolStripMenuItem();
            btnDx9OverlayReset.Text = "恢复遮罩默认设置";
            btnDx9OverlayReset.Enabled = false;
            btnDx9OverlayReset.Click += delegate (object sender, EventArgs e) {
                if (Dx9Overlay == null || Dx9Overlay.IsDisposed ||
                    !form.Confirm("恢复游戏画面右下角位置、1.0比例、自动宋体/细明体和默认颜色，并清除遮罩开关快捷键？"))
                {
                    return;
                }
                try
                {
                    Dx9Overlay.ResetLayout();
                    Dx9OverlayToggleHotkey = Keys.None;
                    UpdateDx9OverlayHotkeyMenuText();
                }
                catch (Exception ex)
                {
                    form.Error("无法保存独立遮罩默认设置：" + ex.Message);
                }
            };
            btnDx9CaptureWindow = new ToolStripMenuItem("直播伴侣窗口采集（洋红色键）");
            btnDx9CaptureWindow.Click += (sender, args) => Dx9Overlay?.ToggleCaptureWindow();
            btnDx9Overlay.DropDownItems.AddRange(new ToolStripItem[] {
                btnDx9OverlayEnabled,
                btnDx9CaptureWindow,
                btnDx9OverlayHotkey,
                new ToolStripSeparator(),
                btnDx9OverlayAdjust,
                btnDx9OverlayFont,
                btnDx9OverlayFontColor,
                btnDx9OverlayReset,
            });
            try
            {
                SetDx9OverlayEnabled(Dx9OverlaySettings.LoadEnabled());
            }
            catch (Exception ex)
            {
                SetDx9OverlayEnabled(false);
                try { Dx9OverlaySettings.SaveEnabled(false); } catch { }
                form.Alert("OBS 独立遮罩窗口启动失败，已恢复为关闭状态：" + ex.Message);
            }

            btnCloudSave = form.NewCloudMenuItem();
            btnCloudSave.Text = "云存档";
            btnCloudSave.Enabled = false;
            btnCloudSave.Click += delegate (object sender, EventArgs e) {
                string tn = GetTimeName();
                string fn = tn + ".bin";
                Process uploadProcess = PalProcess;
                long uploadRun = ScoreRunSequence;
                UI_SaveGameEx(form,delegate ()
                {
                    btnCloudSave.Enabled = false;
                    Upload uw = new Upload(btnCloudSave);
                    uw.btnOK.Enabled = false;
                    uw.txtStatus.Text = "正在上传...";

                    FormEx.Run(delegate ()
                    {
                        try
                        {
                            // Personal cloud files also carry unverified relay progress.
                            // Keep export identity checks independent of ranked score eligibility.
                            if (uploadRun != ScoreRunSequence || !ReferenceEquals(uploadProcess, PalProcess))
                                throw new InvalidOperationException("导出后游戏或跑次已改变，请重新保存上传。");
                            form.OUpload(System.Environment.CurrentDirectory + "\\" + fn);
                            if (File.Exists(System.Environment.CurrentDirectory + "\\" + fn))
                            {
                                File.Delete(System.Environment.CurrentDirectory + "\\" + fn);
                            }
                            form.UI(delegate ()
                            {
                                btnCloudSave.Enabled = true;
                                uw.txtStatus.Text = tn;
                                uw.btnOK.Enabled = true;
                            });
                        }
                        catch (Exception ex)
                        {
                            form.UI(delegate ()
                            {
                                btnCloudSave.Enabled = true;
                                uw.btnOK.Enabled = true;
                                uw.Dispose();
                                form.Error(ex.Message);
                            });
                        }
                    });
                    uw.ShowDialog(form);

                }, fn);
            };

            btnCloudLoad = form.NewCloudMenuItem();
            btnCloudLoad.Text = "云读档";
            btnCloudLoad.Enabled = false;
            btnCloudLoad.Click += delegate (object sender, EventArgs e) {
                Download dw = new Download(delegate(string c,Download d) {
                    LoadCloudSRPG(form, c, d);
                });
                dw.ShowDialog(form);
            };
        }

        public override void UnloadUI()
        {
            CloseDx9Overlay();
            base.UnloadUI();
        }

        private void SetDx9OverlayEnabled(bool enabled)
        {
            if (!enabled)
            {
                CloseDx9Overlay();
                if (btnDx9Overlay != null)
                {
                    btnDx9Overlay.Checked = false;
                }
                if (btnDx9OverlayEnabled != null)
                {
                    btnDx9OverlayEnabled.Checked = false;
                }
                UpdateDx9OverlayMenuState(false);
                return;
            }

            try
            {
                if (Dx9Overlay == null || Dx9Overlay.IsDisposed)
                {
                    Dx9Overlay = new TimerOverlayHost(Dx9OverlayForm.ObsWindowTitle, CreateDx9OverlaySnapshot,
                        Dx9OverlaySettings.LoadLayout(), Dx9OverlaySettings.SaveLayout);
                    Dx9Overlay.EditModeChanged += Dx9Overlay_EditModeChanged;
                    Dx9Overlay.Failed += Dx9Overlay_LayoutSaveFailed;
                    Dx9Overlay.Closed += Dx9Overlay_FormClosed;
                    Dx9Overlay.Start();
                }
                btnDx9Overlay.Checked = true;
                btnDx9OverlayEnabled.Checked = true;
                UpdateDx9OverlayMenuState(true);
            }
            catch
            {
                CloseDx9Overlay();
                btnDx9Overlay.Checked = false;
                btnDx9OverlayEnabled.Checked = false;
                UpdateDx9OverlayMenuState(false);
                throw;
            }
        }

        private void ToggleDx9OverlayEnabled()
        {
            bool enabled = Dx9Overlay == null || Dx9Overlay.IsDisposed;
            try
            {
                Dx9OverlaySettings.SaveEnabled(enabled);
                SetDx9OverlayEnabled(enabled);
            }
            catch (Exception ex)
            {
                SetDx9OverlayEnabled(false);
                try { Dx9OverlaySettings.SaveEnabled(false); } catch { }
                form.Error("无法启用或保存 OBS 独立遮罩窗口设置：" + ex.Message);
            }
        }

        private void CloseDx9Overlay()
        {
            if (Dx9Overlay == null)
            {
                return;
            }

            Dx9Overlay.EditModeChanged -= Dx9Overlay_EditModeChanged;
            Dx9Overlay.Failed -= Dx9Overlay_LayoutSaveFailed;
            Dx9Overlay.Closed -= Dx9Overlay_FormClosed;
            Dx9Overlay.Dispose();
            Dx9Overlay = null;
        }

        private void UpdateDx9OverlayMenuState(bool enabled)
        {
            if (btnDx9Overlay != null)
            {
                btnDx9Overlay.Checked = enabled;
            }
            if (btnDx9OverlayEnabled != null)
            {
                btnDx9OverlayEnabled.Checked = enabled;
            }
            if (btnDx9CaptureWindow != null)
            {
                btnDx9CaptureWindow.Enabled = enabled;
                btnDx9CaptureWindow.Checked = enabled && Dx9Overlay != null && Dx9Overlay.CaptureWindow;
            }
            if (btnDx9OverlayAdjust != null)
            {
                btnDx9OverlayAdjust.Enabled = enabled;
                btnDx9OverlayAdjust.Checked = enabled && Dx9Overlay != null && Dx9Overlay.IsInEditMode;
            }
            if (btnDx9OverlayFont != null)
            {
                btnDx9OverlayFont.Enabled = enabled;
            }
            if (btnDx9OverlayFontColor != null)
            {
                btnDx9OverlayFontColor.Enabled = enabled;
            }
            if (btnDx9OverlayReset != null)
            {
                btnDx9OverlayReset.Enabled = enabled;
            }
        }

        private void UpdateDx9OverlayHotkeyMenuText()
        {
            if (btnDx9OverlayHotkey != null)
            {
                btnDx9OverlayHotkey.Text = "配置遮罩开关快捷键...（" +
                    Dx9OverlaySettings.FormatToggleHotkey(Dx9OverlayToggleHotkey) + "）";
            }
        }

        private void ConfigureDx9OverlayHotkey()
        {
            Func<Keys, string> validator = delegate (Keys hotkey) {
                return ValidateDx9OverlayHotkey(hotkey);
            };
            using (Dx9OverlayHotkeyForm dialog = new Dx9OverlayHotkeyForm(Dx9OverlayToggleHotkey, validator))
            {
                if (dialog.ShowDialog(form) != DialogResult.OK)
                {
                    return;
                }

                Keys previousHotkey = Dx9OverlayToggleHotkey;
                try
                {
                    if (Dx9Overlay != null && !Dx9Overlay.IsDisposed)
                    {
                        Dx9Overlay.ApplyToggleHotkey(dialog.SelectedHotkey);
                    }
                    else
                    {
                        Dx9OverlayLayoutSettings layout = Dx9OverlaySettings.LoadLayout();
                        layout.ToggleHotkey = dialog.SelectedHotkey;
                        Dx9OverlaySettings.SaveLayout(layout);
                    }
                    Dx9OverlayToggleHotkey = dialog.SelectedHotkey;
                    UpdateDx9OverlayHotkeyMenuText();
                }
                catch (Exception ex)
                {
                    Dx9OverlayToggleHotkey = previousHotkey;
                    UpdateDx9OverlayHotkeyMenuText();
                    form.Error("无法保存独立遮罩快捷键：" + ex.Message);
                }
            }
        }

        private void Dx9Overlay_EditModeChanged(object sender, EventArgs e)
        {
            UpdateDx9OverlayMenuState(Dx9Overlay != null && !Dx9Overlay.IsDisposed);
        }

        private void Dx9Overlay_FormClosed(object sender, EventArgs e)
        {
            var closed = sender as TimerOverlayHost;
            if (closed == null || !object.ReferenceEquals(Dx9Overlay, closed))
            {
                return;
            }

            closed.EditModeChanged -= Dx9Overlay_EditModeChanged;
            closed.Failed -= Dx9Overlay_LayoutSaveFailed;
            closed.Closed -= Dx9Overlay_FormClosed;
            Dx9Overlay = null;
            try { Dx9OverlaySettings.SaveEnabled(false); } catch { }
            UpdateDx9OverlayMenuState(false);
        }

        private void Dx9Overlay_LayoutSaveFailed(Exception ex)
        {
            if (Dx9Overlay != null && !Dx9Overlay.IsDisposed)
            {
                Dx9OverlayToggleHotkey = Dx9Overlay.ConfiguredToggleHotkey;
                UpdateDx9OverlayHotkeyMenuText();
            }
            form.Error("独立计时遮罩：" + ex.Message);
        }

        private void ConfigureDx9OverlayFont()
        {
            if (Dx9Overlay == null || Dx9Overlay.IsDisposed)
            {
                return;
            }

            string family = string.IsNullOrEmpty(Dx9Overlay.ConfiguredFontFamily)
                ? GetDx9OverlayFontFamily()
                : Dx9Overlay.ConfiguredFontFamily;
            Font initialFont;
            try
            {
                initialFont = new Font(family, Dx9Overlay.ConfiguredFontSize, Dx9Overlay.ConfiguredFontStyle, GraphicsUnit.Point);
            }
            catch
            {
                initialFont = new Font("SimSun", Dx9OverlayLayoutSettings.DefaultFontSize, FontStyle.Regular, GraphicsUnit.Point);
            }

            using (initialFont)
            using (FontDialog dialog = new FontDialog())
            {
                dialog.Font = initialFont;
                dialog.FontMustExist = true;
                dialog.ShowColor = false;
                dialog.ShowEffects = false;
                dialog.MinSize = (int)Dx9OverlayLayoutSettings.MinimumFontSize;
                dialog.MaxSize = (int)Dx9OverlayLayoutSettings.MaximumFontSize;
                if (dialog.ShowDialog(form) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    Dx9Overlay.ApplyFont(dialog.Font.FontFamily.Name, dialog.Font.Size, dialog.Font.Style);
                }
                catch (Exception ex)
                {
                    form.Error("无法保存独立遮罩字体设置：" + ex.Message);
                }
            }
        }

        private void ConfigureDx9OverlayFontColor()
        {
            if (Dx9Overlay == null || Dx9Overlay.IsDisposed)
            {
                return;
            }

            using (ColorDialog dialog = new ColorDialog())
            {
                dialog.AllowFullOpen = true;
                dialog.FullOpen = true;
                dialog.Color = Dx9Overlay.ConfiguredFontColorArgb == 0
                    ? Color.FromArgb(226, 226, 216)
                    : Color.FromArgb(Dx9Overlay.ConfiguredFontColorArgb);
                if (dialog.ShowDialog(form) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    Dx9Overlay.ApplyFontColor(dialog.Color);
                }
                catch (Exception ex)
                {
                    form.Error("无法保存独立遮罩字体颜色：" + ex.Message);
                }
            }
        }

        public override bool TryHandleCustomHotkey(Keys hotkey)
        {
            if (Dx9OverlayToggleHotkey == Keys.None || hotkey != Dx9OverlayToggleHotkey ||
                !string.IsNullOrEmpty(ValidateDx9OverlayHotkey(Dx9OverlayToggleHotkey)))
            {
                return false;
            }

            form.BeginInvoke(new Action(ToggleDx9OverlayEnabled));
            return true;
        }

        public override Keys GetCustomToggleHotkey()
        {
            return Dx9OverlayToggleHotkey;
        }

        private string ValidateDx9OverlayHotkey(Keys hotkey)
        {
            string error = Dx9OverlaySettings.ValidateToggleHotkey(hotkey, SoundConfig.ins.ToggleHotkey);
            if (!string.IsNullOrEmpty(error))
            {
                return error;
            }
            if (hotkey != Keys.None && hotkey == form.ObsWindowStyleToggleHotkey)
            {
                return "该组合已用于 OBS 窗口采集样式开关。";
            }
            return "";
        }

        private Dx9OverlaySnapshot CreateDx9OverlaySnapshot()
        {
            Dx9OverlayTimelineEntry timelineFirst;
            Dx9OverlayTimelineEntry timelineSecond;
            Dx9OverlayTimelineEntry timelineThird;
            CreateDx9OverlayTimeline(out timelineFirst, out timelineSecond, out timelineThird);

            bool antiCheatPaused = IsInUnCheat;
            string timingError = GetScoreValidationError();
            bool paused = antiCheatPaused || IsPause || IsUIPause || (PauseOnTimingValidationError && timingError.Length != 0);
            string state = antiCheatPaused ? "反作弊暂停" : (paused ? "已暂停" : "");
            if (timingError.Length != 0 && (!paused || PauseOnTimingValidationError)) state = TimingValidationCaption(timingError);
            HardcoreDisplaySnapshot hardcore = GetHardcoreDisplay();
            int cloudId = form == null ? -1 : form.CloudID();
            string pluginText = form?.DisplayedPluginRight ?? "";
            return new Dx9OverlaySnapshot(
                GameWindowHandle,
                GetDx9OverlayFontFamily(),
                MT.ToString(),
                GetSmallWatch(),
                GetSecondWatch(),
                GetMoreInfo(),
                form.ManualPauseCount,
                timelineFirst,
                timelineSecond,
                timelineThird,
                state,
                antiCheatPaused,
                paused,
                GameplayTimingDisplayLabel(),
                hardcore.Status,
                hardcore.Device,
                runtimeIntegrity == null ? "" : runtimeIntegrity.Summary(cloudId >= 0),
                cloudId,
                pluginText, null, ManualPauseText);
        }

        private string GetDx9OverlayFontFamily()
        {
            if (!string.IsNullOrEmpty(LastPalWindowTitle) &&
                (LastPalWindowTitle.Contains("仙劍") || LastPalWindowTitle.Contains("新補丁")))
            {
                return "MingLiU";
            }
            return "SimSun";
        }

        private void CreateDx9OverlayTimeline(
            out Dx9OverlayTimelineEntry first,
            out Dx9OverlayTimelineEntry second,
            out Dx9OverlayTimelineEntry third)
        {
            first = default(Dx9OverlayTimelineEntry);
            second = default(Dx9OverlayTimelineEntry);
            third = default(Dx9OverlayTimelineEntry);
            if (CheckPoints == null || CheckPoints.Count == 0)
            {
                return;
            }

            int count = CheckPoints.Count;
            int displayStep = Math.Max(0, Math.Min(CurrentStep, count));
            int visibleCount = Math.Min(Dx9OverlayTimelineEntryCount, Math.Min(count, displayStep + 1));
            int start = Math.Max(0, displayStep - 1);
            if (start + visibleCount > count)
            {
                start = count - visibleCount;
            }

            for (int offset = 0; offset < visibleCount; ++offset)
            {
                int index = start + offset;
                CheckPoint point = CheckPoints[index];
                bool isCurrent = index == displayStep;
                bool isCompleted = index < displayStep;
                string current = "";
                long comparisonSeconds = 0;
                if (index <= displayStep && (isCurrent || point.Current.Ticks > 0))
                {
                    current = TItem.TimeSpanToStringLite(point.Current);
                    if (point.Current.Ticks > 0)
                    {
                        comparisonSeconds = point.GetCHA();
                    }
                }
                Dx9OverlayTimelineEntry entry = new Dx9OverlayTimelineEntry(
                    point.GetNickName(),
                    TItem.TimeSpanToStringLite(point.Best),
                    current,
                    comparisonSeconds,
                    isCurrent,
                    isCompleted);
                if (offset == 0)
                {
                    first = entry;
                }
                else
                {
                    second = entry;
                }
            }
        }

        protected override void OnTick()
        {
            if (GetPalHandle())
            {
                UpdatePalRestartIdle(ST, _IsFirstStarted, _HasGameStart);
                ObserveHardcoreRuntime(PalProcess);
                RuntimeTimingMode actualMode = paletteFadeMode.Read(PalProcess);
                runtimeIntegrity.Observe(PalProcess);
                if (ApplyTimingValidationPause())
                {
                    UpdatePalRestartIdle(ST, _IsFirstStarted, _HasGameStart);
                    PreData();
                    return;
                }
                lastConfirmedTimingMode = actualMode;
                CopyRPGIfHas();

                JudgePause();
                bool gameDataReady = false;
                try
                {
                    FlushGameObject();
                    gameDataReady = true;
                    WaterSpiritPearlSplit.Observe(
                        GameObj.Area,
                        GameObj.rX,
                        GameObj.rY,
                        GameObj.PartyDirection,
                        GameObj.GetItemCount(0x109));
                }
                catch (Exception ex)
                {
                }


                try
                {
                    if (GameObj.Enemies.Count > 0)
                    {
                        if (!IsInBattle)
                        {
                            BattleBegin();
                        }
                        IsInBattle = true;
                        IsDoMoreEndBattle = true;
                        Battling();
                    }
                    else
                    {
                        if (!IsDoMoreEndBattle)
                        {
                            BattleEndMore();
                            IsDoMoreEndBattle = true;
                        }
                        if (IsInBattle)
                        {
                            BattleEnd();
                            IsDoMoreEndBattle = false;
                        }
                        IsInBattle = false;
                    }
                }
                catch { }

                if (IsInUnCheat)
                {
                    CheckCheatEnd();
                }

                if (gameDataReady && HasStartGame())
                {
                    ObserveHardcoreRuntime(PalProcess, true);
                    ST.Stop();
                    if (!_IsFirstStarted)
                    {
                        OnGameplayStarting();
                        _IsFirstStarted = true;
                    }
                    if (!HasUnCheated)
                    {
                        if (!IsInUnCheat)
                        {
                            CheckCheatBegin();
                            CheckCheatEnd();
                        }
                        else
                        {
                            CheckCheatEnd();
                        }
                    }

                    if (IsInUnCheat)
                    {
                        MT.Stop();
                    }
                    else
                    {
                        StartAndCheckMainTimer();
                    }
                }
                else
                {
                    MT.Stop();
                    UpdatePalRestartIdle(ST, _IsFirstStarted, _HasGameStart);
                }
            }
            else
            {
                ObserveHardcoreRuntime(null);
                _HasGameStart = false;
                MT.Stop();

                UpdatePalRestartIdle(ST, _IsFirstStarted, false);
            }

            PreData();
        }

        protected virtual void OnGameplayStarting() { }

        protected void RefreshHardcoreRuntime()
        {
            ObserveHardcoreRuntime(GetPalHandle()?PalProcess:null);
        }
        private void ObserveHardcoreRuntime(Process process, bool beginning = false)
        {
            if (TimingModeMs == 0) return;
            // Sampling and submission are one operation. A cloud/export read
            // must not submit an older frame after the timer thread's new one.
            lock (hardcoreObservationSync) {
                var snapshot=hardcoreReader.Read(process);
                if((beginning || _IsFirstStarted || MT.CurrentTS.Ticks>0) &&
                    (snapshot!=null && snapshot.Requested || hardcorePauseOwner!=null && hardcorePauseOwner.Requested))
                    runtimeIntegrity.BeginRunHistory();
                runtimeIntegrity.Observe(process);
                onlineGameplayReader.Observe(process);
                runtimeIntegrity.CompetitionIdentity(out string dllHash,out string dllVersion);
                var gameplay=onlineGameplayReader.Current;
                string runtimeIdentity=process!=null && CompetitionProtocol.Digest(dllHash) && gameplay!=null && gameplay.Identity.Valid
                    ? dllHash+"|"+dllVersion+"|"+gameplay.rules_sha256+"|"+gameplay.content_id+"|"+gameplay.content_sha256 : null;
                var control=hardcoreControl.ReadControl(); var restart=hardcoreControl.ReadRestart();
                uint actualPid=0; long actualCreation=0;
                try { if(process!=null && !process.HasExited) { actualPid=(uint)process.Id; actualCreation=process.StartTime.ToUniversalTime().ToFileTimeUtc(); } }
                catch(Exception e) when(e is InvalidOperationException || e is System.ComponentModel.Win32Exception) { }
                bool helperAlive=control!=null && control.State==2 && HardcoreControlReader.Alive(control.HelperPid,control.HelperCreation);
                restart=hardcoreControl.RefreshStoppedHelperResult(restart,helperAlive);
                uint beforeRestarts=hardcoreRun.Restarts;
                hardcoreRun.Observe(snapshot,beginning || _IsFirstStarted || MT.CurrentTS.Ticks>0,control,restart,runtimeIdentity,
                    actualPid,actualCreation,helperAlive,
                    restart!=null && restart.State==2 && HardcoreControlReader.Alive(restart.NewPid,restart.NewCreation),
                    hardcoreControl.ControlBusy,hardcoreControl.RestartBusy);
                ObserveGameplayContinuation(process,gameplay,dllHash,dllVersion);
                UpdateHardcorePauseOwner(snapshot,actualPid,actualCreation);
                if(!hardcoreRun.RestartPending && snapshot!=null && !hardcoreControl.Matches(snapshot)) {
                    hardcoreControl.Attach(snapshot,hardcoreRun.Restarts>beforeRestarts);
                    control=hardcoreControl.ReadControl();
                }
                if(hardcoreControl.Matches(snapshot)) {
                    uint events=hardcoreControl.TakePauseEvents(control);
                    if(events>0) form?.QueueHardcorePause(this,events);
                }
            }
        }

        private void ObserveGameplayContinuation(Process process, GameplaySnapshot gameplay, string hash, string version)
        {
            if (GameplayRunStarted && GameplayRunCompleted) return;
            gameplayContinuation.Observe(process,gameplay,hash,version,GameplayRunStarted,hardcoreRun.CaptureCompetition().requested);
        }

        private protected void RememberGameplayForContinuation(GameplaySnapshot gameplay)
        {
            // Bind the facts before their first online publication as well:
            // a player may press P immediately after that accepted frame.
            lock (hardcoreObservationSync) {
                runtimeIntegrity.CompetitionIdentity(out string hash,out string version);
                ObserveGameplayContinuation(PalProcess,gameplay,hash,version);
            }
        }

        private void UpdateHardcorePauseOwner(HardcoreSnapshot snapshot,uint pid,long creation)
        {
            if(snapshot!=null) {
                hardcorePauseOwner=snapshot;
                usesHardcorePause=snapshot.Requested && snapshot.ProducerVersion>=HardcoreControlReader.ProducerVersion;
            } else if(pid!=0 && hardcorePauseOwner!=null &&
                (pid!=hardcorePauseOwner.Pid || creation!=hardcorePauseOwner.ProcessCreation) && !hardcoreRun.RestartPending) {
                hardcorePauseOwner=null; usesHardcorePause=false;
            }
            // Unknown reads, the restart gap and Reset cannot temporarily send
            // the same physical release through the old global-hook path.
            if(hardcoreRun.RestartPending) usesHardcorePause=true;
        }

        protected override void OnCheckPointEnd()
        {
            if (TimingModeMs != 0)
            {
                lock (hardcoreObservationSync)
                {
                    ObserveHardcoreRuntime(PalProcess);
                    hardcoreRun.Complete();
                }
            }
            base.OnCheckPointEnd();
        }

        private void PreData()
        {
            SI.ins.MT = MT.ToString();
            SI.ins.ST = ST.ToString();
            SI.ins.MoreInfo = this.GetMoreInfo();
            SI.ins.GameVersion = this.GetGameVersion();
            SI.ins.Version = GForm.CurrentVersion;
            SI.ins.BattleLong= BattleLong.TotalSeconds.ToString("F2") + "s";
            SI.ins.FC = MaxFC.ToString();
            SI.ins.FM = MaxFM.ToString();
            SI.ins.HCG = MaxHCG.ToString();
            SI.ins.XLL = MaxXLL.ToString();
            SI.ins.YXY = MaxYXY.ToString();
            SI.ins.LQJ = MaxLQJ.ToString();
            SI.ins.CloudID = form.CloudID().ToString();
            SI.ins.CurrentStep = CurrentStep;
            SI.ins.cps = CheckPoints;
            SI.ins.Luck = MConfig.ins.Luck();
            SI.ins.ColorEgg = MConfig.ins.ColorEgg;
        }

        private bool GetPalHandle()
        {
            Process[] enumerated = Process.GetProcessesByName("Pal");
            try
            {
            var identities = new Dictionary<int, PalLiveProcessIdentity>();
            foreach (Process process in enumerated)
            {
                PalLiveProcessIdentity identity = PalLiveProcessIdentity.Read(process);
                if (identity != null && (attachedExecutablePath == null || identity.SamePath(attachedExecutablePath)))
                    identities[process.Id] = identity;
            }
            var aliveProcesses = enumerated.Where(process => identities.ContainsKey(process.Id)).ToArray();
            Process[] res;
            LastPalProcessCount = aliveProcesses.Length;

            // 游戏关闭后的静默等待期
            if (_GameWasRunning && aliveProcesses.Length == 0)
            {
                ClearGameState();
                RecordAttachProbe("game_closed_silent_wait");
                // 游戏曾经运行过但现在没有进程，进入静默等待
                if (_GameClosedTime == DateTime.MinValue)
                {
                    _GameClosedTime = DateTime.Now;
                }
                TimeSpan closedDuration = DateTime.Now - _GameClosedTime;
                if (closedDuration.TotalSeconds < GameClosedSilentPeriodSeconds)
                {
                    return false;  // 静默等待，不显示错误
                }
                // 静默期过后，重置状态
                _GameWasRunning = false;
                _GameClosedTime = DateTime.MinValue;
                HasConfirmedDX9 = false;
            }

            if (aliveProcesses.Length > 1)
            {
                RecordAttachProbe("multiple_pal_processes");
                if (!HasAlertMutiPal)
                {
                    //cryerror = "检测到多个Pal.exe进程，请关闭其他的，只保留一个！";
                    HasAlertMutiPal = true;
                }
                return false;
            }

            HasAlertMutiPal = false;
            res = aliveProcesses;

            if (res.Length > 0)
            {
                // 刷新进程信息以获取最新状态
                try { res[0].Refresh(); }
                catch { }
                RecordAttachProbe("process_found", res[0]);

                if (PID == -1)
                {
                    if (!CanOpenPalProcess(res[0]))
                    {
                        return false;
                    }

                    IntPtr tempHandle = res[0].MainWindowHandle;

                    // 处理窗口句柄可能为空的情况（窗口转换期间）
                    if (tempHandle == IntPtr.Zero)
                    {
                        RecordAttachProbe("window_handle_missing", res[0]);
                        // 如果游戏曾经运行过，可能是游戏正在关闭或重启
                        if (_GameWasRunning)
                        {
                            // 游戏关闭后重新检测，静默等待
                            if (_GameClosedTime == DateTime.MinValue)
                            {
                                _GameClosedTime = DateTime.Now;
                            }
                            return false;
                        }

                        // 首次检测，窗口正在转换，给予宽限期
                        if (InitialDetectionTime == null)
                        {
                            InitialDetectionTime = DateTime.Now;
                        }

                        TimeSpan elapsedTime = DateTime.Now - InitialDetectionTime.Value;
                        if (elapsedTime.TotalSeconds < DX9TitleGracePeriodSeconds)
                        {
                            return false;  // 继续等待，不显示错误
                        }
                        else
                        {
                            // 宽限期过后，只在从未确认过DX9时显示错误
                            // 曾确认过DX9说明游戏正在关闭，静默处理
                            if (!HasConfirmedDX9)
                            {
                                cryerror = "请使用仙剑98 DX9移植版！窗口句柄无效";
                            }
                            return false;
                        }
                    }

                    StringBuilder sb = new StringBuilder(256);
                    User32.GetWindowText(tempHandle, sb, sb.Capacity);
                    string windowTitle = sb.ToString();

                    // 处理窗口标题为空或仅包含空白字符的情况（窗口转换期间）
                    if (string.IsNullOrWhiteSpace(windowTitle))
                    {
                        RecordAttachProbe("window_title_missing", res[0], windowTitle);
                        // 如果游戏曾经运行过，可能是游戏正在关闭或重启
                        if (_GameWasRunning)
                        {
                            // 游戏关闭后重新检测，静默等待
                            if (_GameClosedTime == DateTime.MinValue)
                            {
                                _GameClosedTime = DateTime.Now;
                            }
                            return false;
                        }

                        // 首次检测，窗口标题为空，可能正在转换
                        if (InitialDetectionTime == null)
                        {
                            InitialDetectionTime = DateTime.Now;
                        }

                        TimeSpan elapsedTime = DateTime.Now - InitialDetectionTime.Value;
                        if (elapsedTime.TotalSeconds < DX9TitleGracePeriodSeconds)
                        {
                            return false;  // 继续等待，不显示错误
                        }
                        else
                        {
                            // 宽限期过后，只在从未确认过DX9时显示错误
                            // 曾确认过DX9说明游戏正在关闭，静默处理
                            if (!HasConfirmedDX9)
                            {
                                cryerror = "请使用仙剑98 DX9移植版！无法获取窗口标题";
                            }
                            return false;
                        }
                    }
                    
                    // 检查是否包含DX9标识
                    bool hasDX9Title = IsDx9WindowTitle(windowTitle);
                    
                    // 检查是否是基础游戏标题（PAL.DLL还未修改标题，或VB4初始窗口）
                    bool isBaseGameTitle = IsBaseGameWindowTitle(windowTitle);
                    RecordTitleProbe("title_checked", res[0], windowTitle, hasDX9Title, isBaseGameTitle, false);
                    
                    if (hasDX9Title || ShouldAcceptAutomationBaseTitle(isBaseGameTitle))
                    {
                        bool acceptedByAutomationBaseTitle = !hasDX9Title;
                        // 找到DX9标题，提取版本号并连接
                        if (acceptedByAutomationBaseTitle)
                        {
                            DX9Version = "automation-base-title";
                        }
                        else
                        {
                            int versionStartIndex = windowTitle.IndexOf("(v");
                            if (versionStartIndex != -1)
                            {
                                int versionEndIndex = windowTitle.IndexOf(")", versionStartIndex);
                                if (versionEndIndex != -1)
                                {
                                    DX9Version = windowTitle.Substring(versionStartIndex + 2, versionEndIndex - versionStartIndex - 2);
                                }
                            }
                            else
                            {
                                int versionStartIndex_old1 = windowTitle.IndexOf("(新补丁");
                                if (versionStartIndex_old1 != -1)
                                {
                                    int versionEndIndex = windowTitle.IndexOf(" 测试版)", versionStartIndex_old1);
                                    if (versionEndIndex != -1)
                                    {
                                        DX9Version = windowTitle.Substring(versionStartIndex_old1 + 4, versionEndIndex - versionStartIndex_old1 - 3);
                                    }
                                }
                                else
                                {
                                    int versionStartIndex_old2 = windowTitle.IndexOf("(");
                                    if (versionStartIndex_old2 != -1)
                                    {
                                        int versionEndIndex = windowTitle.IndexOf(")", versionStartIndex_old2);
                                        if (versionEndIndex != -1)
                                        {
                                            DX9Version = windowTitle.Substring(versionStartIndex_old2, versionEndIndex - versionStartIndex_old2 - 3);
                                        }
                                    }
                                }
                            }
                        }
                        
                        // A selected profile cannot be hot-swapped into a running PAL.exe.
                        // Cache only this kernel process instance; PID reuse must revalidate.
                        if (rejectedProfileIdentity != null && rejectedProfileIdentity.SameInstance(identities[res[0].Id]))
                        {
                            RecordAttachProbe("profile_rejected_cached", res[0]);
                            return false;
                        }

                        string profileError;
                        if (!TryValidateAttachedGameProfile(res[0], out profileError))
                        {
                            RecordAttachProbe("profile_rejected", res[0]);
                            if (rejectedProfileIdentity == null || !rejectedProfileIdentity.SameInstance(identities[res[0].Id]) ||
                                !string.Equals(LastRejectedProfileMessage, profileError, StringComparison.Ordinal))
                            {
                                cryerror = profileError;
                                LastRejectedProfileProcessId = res[0].Id;
                                LastRejectedProfileMessage = profileError;
                            }
                            rejectedProfileIdentity = identities[res[0].Id];
                            return false;
                        }

                        LastRejectedProfileProcessId = -1;
                        rejectedProfileIdentity = null;
                        LastRejectedProfileMessage = "";
                        if (!TryOpenPalProcess(res[0]))
                        {
                            return false;
                        }

                        var openedIdentity = PalLiveProcessIdentity.ReadHandle(PalHandle, res[0].Id);
                        if (!identities[res[0].Id].SameInstance(openedIdentity))
                        {
                            ClearGameState();
                            return false;
                        }

                        PalProcess = res[0];
                        runtimeIntegrity?.SelectTarget(PalProcess);
                        attachedProcessIdentity = openedIdentity;
                        attachedExecutablePath = openedIdentity.ExecutablePath;
                        GameWindowHandle = res[0].MainWindowHandle;
                        PID = PalProcess.Id;
                        CalcPalMD5();
                        HasConfirmedDX9 = true;
                        _GameWasRunning = true;  // 标记游戏曾经运行过
                        _GameClosedTime = DateTime.MinValue;  // 重置关闭时间
                        InitialDetectionTime = null;  // 重置初始检测时间
                        RecordTitleProbe(
                            acceptedByAutomationBaseTitle ? "connected_by_automation_base_title" : "connected",
                            res[0],
                            windowTitle,
                            hasDX9Title,
                            isBaseGameTitle,
                            acceptedByAutomationBaseTitle);
                        return true;
                    }
                    else if (isBaseGameTitle)
                    {
                        RecordTitleProbe("base_title_waiting_for_dx9", res[0], windowTitle, hasDX9Title, isBaseGameTitle, false);
                        // 如果游戏曾经运行过，可能是游戏正在关闭或重启
                        if (_GameWasRunning)
                        {
                            // 游戏关闭后重新检测，静默等待
                            if (_GameClosedTime == DateTime.MinValue)
                            {
                                _GameClosedTime = DateTime.Now;
                            }
                            return false;
                        }

                        // 首次检测，检测到基础游戏标题，给PAL.DLL时间加载和修改标题
                        if (InitialDetectionTime == null)
                        {
                            InitialDetectionTime = DateTime.Now;
                        }

                        TimeSpan elapsedTime = DateTime.Now - InitialDetectionTime.Value;

                        if (elapsedTime.TotalSeconds < DX9TitleGracePeriodSeconds)
                        {
                            // 在宽限期内，暂时接受，并继续检测
                            // 但不设置PID，这样下次还会重新检查标题
                            return false;  // 返回false但不设置错误，继续等待
                        }
                        else
                        {
                            // 超过宽限期仍未出现DX9标题，显示错误
                            //cryerror = "请使用仙剑98 新补丁DX9移植版！检测到基础游戏但未找到DX9标识";
                            return false;
                        }
                    }
                    else
                    {
                        RecordTitleProbe("title_not_recognized", res[0], windowTitle, hasDX9Title, isBaseGameTitle, false);
                        // 既不是DX9标题也不是基础游戏标题
                        // 如果游戏曾经运行过，可能是游戏正在关闭或重启
                        if (_GameWasRunning)
                        {
                            // 游戏关闭后重新检测，静默等待
                            if (_GameClosedTime == DateTime.MinValue)
                            {
                                _GameClosedTime = DateTime.Now;
                            }
                            return false;
                        }
                        //cryerror = "请使用仙剑98 新补丁DX9移植版！";
                        return false;
                    }
                }
                else
                {
                    if (PID == res[0].Id && attachedProcessIdentity != null &&
                        attachedProcessIdentity.SameInstance(identities[res[0].Id]) &&
                        attachedProcessIdentity.SameInstance(PalLiveProcessIdentity.ReadHandle(PalHandle, PID)))
                    {
                        // 检查进程是否真的还在运行
                        try
                        {
                            if (res[0].HasExited)
                            {
                                // 进程已退出，清理状态
                                if (_GameWasRunning)
                                {
                                    _GameClosedTime = DateTime.Now;
                                }
                                ClearGameState();
                                return false;
                            }
                        }
                        catch
                        {
                            ClearGameState();
                            return false;
                        }

                        // 已连接到游戏，但如果还没确认DX9，继续检查标题
                        if (!HasConfirmedDX9)
                        {
                            IntPtr tempHandle = res[0].MainWindowHandle;

                            // 如果窗口句柄为空，可能是游戏正在关闭
                            if (tempHandle == IntPtr.Zero)
                            {
                                if (_GameWasRunning)
                                {
                                    _GameClosedTime = DateTime.Now;
                                }
                                ClearGameState();
                                return false;
                            }

                            StringBuilder sb = new StringBuilder(256);
                            User32.GetWindowText(tempHandle, sb, sb.Capacity);
                            string windowTitle = sb.ToString();

                            bool hasDX9Title = IsDx9WindowTitle(windowTitle);

                            if (hasDX9Title)
                            {
                                // 提取版本号
                                int versionStartIndex = windowTitle.IndexOf("(v");
                                if (versionStartIndex != -1)
                                {
                                    int versionEndIndex = windowTitle.IndexOf(")", versionStartIndex);
                                    if (versionEndIndex != -1)
                                    {
                                        DX9Version = windowTitle.Substring(versionStartIndex + 2, versionEndIndex - versionStartIndex - 2);
                                    }
                                }
                                HasConfirmedDX9 = true;
                                RecordTitleProbe("connected", res[0], windowTitle, hasDX9Title, false, false);
                            }
                        }

                        if (GMD5 == "none")
                        {
                            CalcPalMD5();
                        }
                        return true;
                    }
                    else
                    {
                        // PID 不匹配，可能是新进程或旧进程残留
                        // 如果游戏曾经运行过，静默处理
                        if (_GameWasRunning)
                        {
                            _GameClosedTime = DateTime.Now;
                        }
                        ClearGameState();
                        return false;
                    }
                }
            }
            else
            {
                RecordAttachProbe("no_pal_process");
                // 没有找到进程
                if (_GameWasRunning)
                {
                    _GameClosedTime = DateTime.Now;
                }
                ClearGameState();
                return false;
            }
            }
            finally
            {
                foreach (Process process in enumerated)
                    if (!ReferenceEquals(process, PalProcess)) process.Dispose();
            }
        }

        protected virtual bool TryValidateAttachedGameProfile(Process process, out string error)
        {
            error = "";
            return true;
        }

        private bool TryOpenPalProcess(Process process)
        {
            int handle = Kernel32.OpenProcess(0x1F0FFF, false, process.Id);
            if (handle != 0)
            {
                PalHandle = new IntPtr(handle);
                HasAlertPalOpenProcessError = false;
                PalOpenRetryPolicy.ClearPublishedMessage(ref cryerror);
                PalOpenRetryPolicy.Reset();
                LastOpenPalProcessErrorCode = 0;
                return true;
            }

            PalHandle = IntPtr.Zero;
            int errorCode = Kernel32.GetLastWin32Error();
            LastOpenPalProcessErrorCode = errorCode;
            RecordAttachProbe("open_process_failed", process, null, errorCode);
            if (PalOpenRetryPolicy.ShouldPublish(process.Id, errorCode) && !HasAlertPalOpenProcessError)
            {
                cryerror = BuildOpenPalProcessError(process.Id, errorCode);
                HasAlertPalOpenProcessError = cryerror.Length != 0;
            }
            return false;
        }

        private bool CanOpenPalProcess(Process process)
        {
            int handle = Kernel32.OpenProcess(0x1F0FFF, false, process.Id);
            if (handle != 0)
            {
                Kernel32.CloseHandle(handle);
                HasAlertPalOpenProcessError = false;
                PalOpenRetryPolicy.ClearPublishedMessage(ref cryerror);
                PalOpenRetryPolicy.Reset();
                LastOpenPalProcessErrorCode = 0;
                return true;
            }

            int errorCode = Kernel32.GetLastWin32Error();
            LastOpenPalProcessErrorCode = errorCode;
            RecordAttachProbe("can_open_process_failed", process, null, errorCode);
            if (PalOpenRetryPolicy.ShouldPublish(process.Id, errorCode) && !HasAlertPalOpenProcessError)
            {
                cryerror = BuildOpenPalProcessError(process.Id, errorCode);
                HasAlertPalOpenProcessError = cryerror.Length != 0;
            }
            return false;
        }

        private string BuildOpenPalProcessError(int processId, int errorCode)
        {
            return PalOpenRetryPolicy.DescribeFailure(processId, errorCode, TimerCore.ElevatedPalProcessErrorMessage);
        }

        private static bool ContainsPalChineseTitleIdentity(string windowTitle)
        {
            return !string.IsNullOrEmpty(windowTitle) &&
                   (windowTitle.Contains("仙剑奇侠传") || windowTitle.Contains("仙劍奇俠傳"));
        }

        private static bool IsPalDx9EnglishTitle(string windowTitle)
        {
            if (string.IsNullOrWhiteSpace(windowTitle))
            {
                return false;
            }

            string normalizedTitle = windowTitle.TrimStart();
            return normalizedTitle.StartsWith("PAL98DX9", StringComparison.OrdinalIgnoreCase) &&
                   normalizedTitle.Contains("(v");
        }

        private static bool IsDx9WindowTitle(string windowTitle)
        {
            bool hasChineseIdentity = ContainsPalChineseTitleIdentity(windowTitle);
            return (hasChineseIdentity &&
                    (windowTitle.Contains("DX9移植版") ||
                     windowTitle.Contains("新补丁") ||
                     windowTitle.Contains("新補丁") ||
                     windowTitle.Contains("(v"))) ||
                   IsPalDx9EnglishTitle(windowTitle);
        }

        private static bool IsBaseGameWindowTitle(string windowTitle)
        {
            return ContainsPalChineseTitleIdentity(windowTitle) ||
                   (!string.IsNullOrEmpty(windowTitle) &&
                    (windowTitle.StartsWith("PAL98", StringComparison.OrdinalIgnoreCase) ||
                     windowTitle.Equals("sdf", StringComparison.OrdinalIgnoreCase)));  // VB4初始窗口
        }

        private bool ShouldAcceptAutomationBaseTitle(bool isBaseGameTitle)
        {
            return isBaseGameTitle && AutomationArgs.Current.EnablePal98BaseTitleFallback;
        }

        private void RecordAttachProbe(string status, Process process = null, string windowTitle = null, int errorCode = 0)
        {
            LastPalAttachStatus = status;
            if (process != null)
            {
                LastPalProcessId = process.Id;
            }
            if (windowTitle != null)
            {
                LastPalWindowTitle = windowTitle;
            }
            if (errorCode > 0)
            {
                LastOpenPalProcessErrorCode = errorCode;
            }
        }

        private void RecordTitleProbe(
            string status,
            Process process,
            string windowTitle,
            bool hasDX9Title,
            bool isBaseGameTitle,
            bool acceptedByAutomation)
        {
            RecordAttachProbe(status, process, windowTitle);
            LastPalTitleMatchedDx9 = hasDX9Title;
            LastPalTitleMatchedBase = isBaseGameTitle;
            LastPalTitleAcceptedByAutomation = acceptedByAutomation;
        }

        protected override void FillAutomationSnapshotDiagnostics(HObj snapshot)
        {
            HObj attach = new HObj();
            attach["status"] = LastPalAttachStatus;
            attach["process_count"] = LastPalProcessCount;
            attach["process_id"] = LastPalProcessId;
            attach["window_title"] = LastPalWindowTitle;
            attach["title_matched_dx9"] = LastPalTitleMatchedDx9;
            attach["title_matched_base"] = LastPalTitleMatchedBase;
            attach["title_accepted_by_automation"] = LastPalTitleAcceptedByAutomation;
            attach["automation_accept_pal98_base_title"] = AutomationArgs.Current.EnablePal98BaseTitleFallback;
            attach["open_process_error_code"] = LastOpenPalProcessErrorCode;
            snapshot["pal_process_attach"] = attach;
        }

        /// <summary>
        /// 清理游戏状态，但保留 _GameWasRunning 标志
        /// </summary>
        private void ClearGameState()
        {
            _HasGameStart = false; // Never reuse a previous process generation's game-start flag.
            WaterSpiritPearlSplit.Detach();
            PalLiveProcessIdentity.Close(PalHandle);
            PalHandle = IntPtr.Zero;
            attachedProcessIdentity = null;
            rejectedProfileIdentity = null;
            LastRejectedProfileProcessId = -1;
            LastRejectedProfileMessage = "";
            GameWindowHandle = IntPtr.Zero;
            PalProcess = null;
            runtimeIntegrity?.SelectTarget(null);
            PID = -1;
            GMD5 = "none";
            DX9Version = "未知";
            InitialDetectionTime = null;
            HasAlertPalOpenProcessError = false;
            PalOpenRetryPolicy.ClearPublishedMessage(ref cryerror);
            PalOpenRetryPolicy.Reset();
            // 注意：不重置 HasConfirmedDX9 和 _GameWasRunning
            // 这些状态用于区分首次检测和游戏关闭后重新检测
        }

        private void CalcPalMD5()
        {
            try
            {
                string dllmd5 = GetFileMD5(GetGameFilePath("Pal.dll"));
                string datamd5 = GetFileMD5(GetGameFilePath("DATA.MKF"));
                string sssmd5 = GetFileMD5(GetGameFilePath("SSS.MKF"));
                string vb40032md5 = GetFileMD5(GetGameFilePath("VB40032.dll"));
                GMD5 = dllmd5 + "_" + datamd5 + "_" + sssmd5 + "_" + vb40032md5;
            }
            catch
            {
                GMD5 = "none";
            }
        }

        private string GetGameFilePath(string fn)
        {
            string palpath = PalProcess.MainModule.FileName;
            string[] spli = palpath.Split('\\');
            spli[spli.Length - 1] = fn;
            palpath = "";
            foreach (string s in spli)
            {
                palpath += s + "\\";
            }
            if (palpath != "")
            {
                palpath = palpath.Substring(0, palpath.Length - 1);
            }
            return palpath;
        }

        private void CopyRPGIfHas()
        {
            if (WillCopyRPG == "") return;

            try
            {
                if (File.Exists(WillCopyRPG))
                {
                    SRPGSaveBundleTransport.ValidateLegacyTarget(GetPalFolder());
                    string palpath = PalProcess.MainModule.FileName;
                    string[] spli = palpath.Split('\\');
                    spli[spli.Length - 1] = "1.RPG";
                    palpath = "";
                    foreach (string s in spli)
                    {
                        palpath += s + "\\";
                    }
                    if (palpath != "")
                    {
                        palpath = palpath.Substring(0, palpath.Length - 1);
                    }
                    if (File.Exists(palpath))
                    {
                        if (File.Exists(palpath + ".bak"))
                        {
                            File.Delete(palpath + ".bak");
                        }
                        File.Move(palpath, palpath + ".bak");
                    }
                    File.Move(WillCopyRPG, palpath);
                }
            }
            catch (Exception error) { cryerror = "接力存档导入失败：" + error.Message; }

            WillCopyRPG = "";
        }

        private void JudgePause()
        {
            if (IsUIPause)
            {
                IsPause = true;
                return;
            }
            IntPtr hWnd = User32.GetForegroundWindow();    //获取活动窗口句柄  
            int calcID = 0;    //进程ID  
            int calcTD = 0;    //线程ID  
            calcTD = User32.GetWindowThreadProcessId(hWnd, out calcID);
            if (calcID == PID)
            {
                IsPause = false;
            }
            else
            {
                IsPause = true;
            }
        }

        private void FlushGameObject()
        {
            short lastx = GameObj.X;
            short lasty = GameObj.Y;
            short lastarea = GameObj.Area;

            GameObj.Flush(PalHandle, PID, 0, 0);
            FlushPlugins(PalHandle, PID, 0, 0);

            try
            {
                float speed = 0;
                if (GameObj.Area == lastarea)
                {
                    DateTime now = DateTime.Now;
                    if (now.Second % 5 == 0)
                    {
                        MoveSpeed = 0;
                    }
                    TimeSpan ts = now - LastFlushTime;
                    LastFlushTime = now;
                    short xslot = (short)(Math.Abs(GameObj.X - lastx) / 16);
                    short yslot = (short)(Math.Abs(GameObj.Y - lasty) / 8);
                    short scha = xslot;
                    if (yslot > scha)
                    {
                        scha = yslot;
                    }
                    float muti = (float)(1000 / ts.TotalMilliseconds);
                    speed = muti * scha;
                }
                else
                {
                    speed = 0;
                }
                if (speed > MoveSpeed)
                {
                    MoveSpeed = speed;
                }
            }
            catch
            { }
        }

        private void BattleBegin()
        {
            BattleLong = new TimeSpan(0);
            InBattleTime = DateTime.Now;
            biw = new BattleItemWatch();
            TotalMonsterCount++;  // 撞怪计数器增加
            
            // 重置战斗中实时显示的临时变量（功能2）
            CurrentBattleHCG = 0;
            CurrentBattleXLL = 0;
            CurrentBattleLQJ = 0;
            CurrentBattleYXY = 0;
            CurrentBattleTLF = 0;
            
            // 重置暂停补偿变量（功能5）
            BattlePauseOffset = TimeSpan.Zero;
            WasBattlePaused = false;
            
            if (CurrentStep <= 5)
            {
                //战斗前记录下个数
                biw.Insert(0x73, GameObj.GetItemCount(0x73));//蜂
                biw.Insert(0x83, GameObj.GetItemCount(0x83));//蜜
                biw.Insert(0x8F, GameObj.GetItemCount(0x8F));//火
            }
            else
            {
                // 如果不在前5关，也要记录火虫草的初始值以便实时统计
                biw.Insert(0x8F, GameObj.GetItemCount(0x8F));//火
            }
            biw.Insert(0xB8, GameObj.GetItemCount(0xB8));//龙泉剑
            biw.Insert(0xA2, GameObj.GetItemCount(0xA2));//血玲珑
            biw.Insert(0xD4, GameObj.GetItemCount(0xD4));//夜行衣

            biw.Insert(0x47, GameObj.GetItemCount(0x47));//土灵符
            biw.Insert(0xD5, GameObj.GetItemCount(0xD5));//青铜甲
            CurrentNamedBattle = GameObj.GetNamedBattle();
        }

        private void Battling()
        {
            if (form.IsBattlePauseNoTimer)
            {
                // BattleLong 暂停同步（功能5）
                if (IsPause)
                {
                    if (!WasBattlePaused)
                    {
                        BattlePauseStart = DateTime.Now;
                        WasBattlePaused = true;
                    }
                    // 暂停期间不更新 BattleLong
                }
                else
                {
                    if (WasBattlePaused)
                    {
                        BattlePauseOffset += DateTime.Now - BattlePauseStart;
                        WasBattlePaused = false;
                    }
                    BattleLong = DateTime.Now - InBattleTime - BattlePauseOffset;
                }
            }
            else
            {
                BattleLong = DateTime.Now - InBattleTime;
            }
            biw.SetCount(GameObj);
            
            // 实时更新火、血、剑、夜行衣、土灵符的数量（功能2）
            CurrentBattleHCG = biw.GettedCount(0x8F);  // 火虫草
            CurrentBattleXLL = biw.GettedCount(0xA2);  // 血玲珑
            CurrentBattleLQJ = biw.GettedCount(0xB8);  // 龙泉剑
            CurrentBattleYXY = biw.GettedCount(0xD4);  // 夜行衣
            CurrentBattleTLF = biw.GettedCount(0x47);  // 土灵符
        }

        private void BattleEnd()
        {
            OutBattleTime = DateTime.Now;
            BattleLong = OutBattleTime - InBattleTime;
            /*if (CurrentStep <= 5)
            {
                //战斗结束，强制再算差
                biw.SetCount(GameObj);
            }*/
            biw.SetCount(GameObj);

            if (CurrentNamedBattle != "")
            {
                WillAppendNamedBattle = CurrentNamedBattle + "：" + BattleLong.TotalSeconds.ToString("F2") + "s";
                CurrentNamedBattle = "";
            }
            
            // 重置战斗实时临时变量（功能2/6）
            CurrentBattleHCG = 0;
            CurrentBattleXLL = 0;
            CurrentBattleLQJ = 0;
            CurrentBattleYXY = 0;
            CurrentBattleTLF = 0;
        }

        private void BattleEndMore()
        {
            //战斗结束，强制再算差
            biw.SetCount(GameObj);
            if (CurrentStep <= 5)
            {
                //将算出来的差加入显示
                MaxFC += biw.GettedCount(0x73);
                MaxFM += biw.GettedCount(0x83);
            }
            MaxHCG += biw.GettedCount(0x8F);
            MaxLQJ += biw.GettedCount(0xB8);
            MaxXLL += biw.GettedCount(0xA2);
            MaxYXY += biw.GettedCount(0xD4);

            MaxTLF += biw.GettedCount(0x47);
            MaxQTJ += biw.GettedCount(0xD5);
        }

        // PAL.dll signals only after a successful P return. Area alone can
        // transiently be zero in an existing run. Only consult this event
        // after a fresh game read, with the identity already bound by attach.
        private static bool IsReturningToTitle(PalLiveProcessIdentity identity)
        {
            if (identity == null || identity.Pid <= 0 || identity.CreationTime <= 0) return false;
            string name = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                @"Local\PAL98.ReturnToTitle.v1.{0}.{1}", identity.Pid, identity.CreationTime);
            try
            {
                using (var signal = EventWaitHandle.OpenExisting(name,
                    System.Security.AccessControl.EventWaitHandleRights.Synchronize))
                    return signal.WaitOne(0);
            }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        private bool HasStartGame()
        {
            if (_HasGameStart && GameObj.Area == 0 && IsReturningToTitle(attachedProcessIdentity))
            {
                // Reuse the same MT/ST decision as a fresh process. Preserve
                // the run, splits, accumulated time and manual pause state.
                _HasGameStart = false;
                WaterSpiritPearlSplit.Detach();
            }
            if (!_HasGameStart)
            {
                if (GameObj.Area != 0)
                {
                    _HasGameStart = true;
                    if (IsPause)
                    {
                        return false;
                    }
                    return true;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                if (IsPause)
                {
                    return false;
                }
                return true;
            }
        }

        protected override void FillMoreTimerData(HObj exdata)
        {
            exdata["Idle"] = ST.ToFullString();
            exdata["RestartMilliseconds"] = RestartMilliseconds;
            exdata["Lite"] = LT.ToFullString();
            exdata["BeeHouse"] = MaxFC;
            exdata["BeeSheet"] = MaxFM;
            exdata["FireWorm"] = MaxHCG;
            exdata["DragonSword"] = MaxLQJ;
            exdata["BloodLink"] = MaxXLL;
            exdata["NightCloth"] = MaxYXY;
            exdata["EarthPaper"] = MaxTLF;
            exdata["CuArmor"] = MaxQTJ;
            exdata["GMD5"] = GMD5;
            runtimeIntegrity?.Fill(exdata, form != null && form.CloudID() >= 0);
            exdata["DX9Version"] = FormatPaletteFadeVersion(DX9Version);
            RuntimeTimingMode timing = RecordedTimingMode;
            exdata["GameVersion"] = GetGameVersion();
            exdata["PaletteFadeModeMs"] = timing == null ? 0 : timing.FadeMilliseconds;
            exdata["TimerCore"] = CoreName;
            exdata["TimingModeMs"] = TimingModeMs;
            exdata["TimingMapSpeedTicks"] = TimingMapSpeedTicks;
            exdata["MapSpeedTicks"] = timing == null ? 0 : timing.MapSpeedTicks;
            exdata["TimingRulesVersion"] = 2;
            exdata["TimingRulesVerified"] = TimingModeMs != 0 && !importedUnverifiedTiming && timing != null && timing.HasContentIdentity &&
                GetScoreValidationError().Length == 0;
            exdata["TimingValidationError"] = GetScoreValidationError();
            exdata["ContentId"] = timing == null ? "" : timing.ContentId ?? "";
            exdata["ContentVersion"] = timing == null ? "" : timing.ContentVersion ?? "";
            exdata["ContentHash"] = timing == null ? "" : timing.ContentHash ?? "";
            exdata["ContentDisplayName"] = timing == null ? "" : timing.DisplayName ?? "";
            exdata["OfficialSpeedrun"] = timing != null && timing.OfficialSpeedrun;
            exdata["LeaderboardCategory"] = timing != null && timing.OfficialSpeedrun
                ? Dx9TimingCategory.LeaderboardName(CoreName) : "";
            exdata["TotalMonsterCount"] = TotalMonsterCount;  // 保存撞怪总数
            if (TimingModeMs != 0)
            {
                lock (hardcoreObservationSync)
                {
                    ObserveHardcoreRuntime(PalProcess);
                    hardcoreRun.Fill(exdata);
                }
            }

            string namedbattles = "";
            foreach (string nmb in NamedBattleRes)
            {
                namedbattles += nmb + "|";
            }
            if (namedbattles != "")
            {
                namedbattles = namedbattles.Substring(0, namedbattles.Length - 1);
            }
            exdata["NamedBattles"] = namedbattles;
        }

        private void CheckCheatBegin()
        {
            if (PositionCheck(new int[3] { 177, 1088, 608 }, new int[3] { 177, 1120, 608 }, new int[3] { 177, 1120, 592 }))
            {
                IsInUnCheat = true;
            }
        }

        private void CheckCheatEnd()
        {
            if (GameObj.GetItemCount(0x123) > 0)
            {
                IsInUnCheat = false;
                HasUnCheated = true;
            }
        }

        public override void OnFunctionKey(int FunNo)
        {
            switch (FunNo)
            {
                case 8:
                    HandPause();
                    break;
                case 6:
                    if (form.Confirm("更换内核将会重置计时器，确认么？"))
                    {
                        LoadCore(new 简版(form));
                    }
                    break;
            }
        }

        public override void OnCloudOK()
        {
            btnCloudSave.Enabled = true;
            btnCloudLoad.Enabled = true;
        }

        public override void OnCloudFail()
        {
            btnCloudSave.Enabled = false;
            btnCloudLoad.Enabled = false;
        }

        public override void OnCloudPending()
        {
            btnCloudSave.Enabled = false;
            btnCloudLoad.Enabled = false;
        }

        public override string ForCloudLiteData()
        {
            ValidateScoreForSave();
            return MT.CurrentTS.Ticks.ToString() + "," + ST.CurrentTS.Ticks.ToString() + "," + BattleLong.Ticks.ToString();
        }

        // Override LoadPlugins to also load PAL98 plugins for compatibility
        public override void LoadPlugins()
        {
            // First load PAL98DX9-specific plugins
            base.LoadPlugins();
            
            // Then also load PAL98 plugins for compatibility
            // This allows PAL98 plugins (like bottom-left money/item display) to work with DX9
            string pluginPath = TimerPluginPackageInfo.GetPluginDir();
            if (!System.IO.Directory.Exists(pluginPath)) return;
            
            System.IO.DirectoryInfo root = new System.IO.DirectoryInfo(pluginPath);
            System.IO.FileInfo[] files = root.GetFiles();
            foreach (var f in files)
            {
                string sn = f.FullName.Replace(pluginPath, "");
                if (sn.StartsWith("PAL98.") && sn.EndsWith(".tpg"))
                {
                    string tpsfile = f.FullName;
                    if (System.IO.File.Exists(tpsfile))
                    {
                        try
                        {
                            // Use reflection to call private _loadOnePlugin method
                            var method = typeof(TimerCore).GetMethod("_loadOnePlugin", 
                                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (method != null)
                            {
                                method.Invoke(this, new object[] { tpsfile });
                            }
                        }
                        catch
                        { }
                    }
                }
            }
        }
    }
}
