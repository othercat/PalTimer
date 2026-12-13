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
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Pal98Timer
{

    public class 仙剑98柔情 : TimerCore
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
        public IntPtr PalHandle;
        public IntPtr GameWindowHandle = IntPtr.Zero;
        private int PID = -1;
        private Process PalProcess;
        private readonly RuntimeIntegrityMonitor runtimeIntegrity = new RuntimeIntegrityMonitor();
        internal override bool InPlayableSession => _IsFirstStarted && _HasGameStart;
        private bool _HasGameStart = false;
        private bool _IsFirstStarted = false;
        private PalLiveProcessIdentity attachedProcessIdentity;
        private string attachedExecutablePath;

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

        private string cryerror = "";
        
        private GameObject GameObj = new GameObject();
        private readonly Pal98WaterSpiritPearlSplit WaterSpiritPearlSplit = new Pal98WaterSpiritPearlSplit();

        private List<string> NamedBattleRes = new List<string>();

        private bool IsShowSpeed = false;
        private bool HasAlertMutiPal = false;
        private bool HasAlertPalOpenProcessError = false;
        private readonly PalProcessOpenRetryPolicy PalOpenRetryPolicy = new PalProcessOpenRetryPolicy();

        private int TotalMonsterCount = 0;  // 撞怪总数

        private bool _GameWasRunning = false;  // 游戏是否曾经运行过（用于区分首次检测和游戏关闭后重新检测）
        private DateTime _GameClosedTime = DateTime.MinValue;  // 游戏关闭的时间
        private const int GameClosedSilentPeriodSeconds = 5;  // 游戏关闭后静默等待时间（秒）

        // 战斗中实时显示用的临时变量
        private short CurrentBattleHCG = 0;  // 当前战斗中获得的火虫草
        private short CurrentBattleXLL = 0;  // 当前战斗中获得的血玲珑
        private short CurrentBattleLQJ = 0;  // 当前战斗中获得的龙泉剑
        private short CurrentBattleYXY = 0;  // 当前战斗中获得的夜行衣
        private short CurrentBattleTLF = 0;  // 当前战斗中获得的土灵符

        // 战斗暂停补偿变量（功能5）
        private TimeSpan BattlePauseOffset = TimeSpan.Zero;
        private DateTime BattlePauseStart = DateTime.MinValue;
        private bool WasBattlePaused = false;
        
        public 仙剑98柔情(GForm form) : base(form)
        {
            CoreName = "PAL98";
        }

        protected override void InitCheckPoints()
        {
            LoadBest();
            _CurrentStep = -1;
            Data = new HObj();
            Data["caiyi"] = false;
            CheckPoints = new List<CheckPoint>();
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
            
            //Data["lazhu"] = false;
            /*CheckPoints.Add(new CheckPoint(CheckPoints.Count)
            {
                Name = "蝶恋",
                Best = GetBest("蝶恋"),
                Check = delegate()
                {
                    if (GameObj.AreaBGM == 13)
                    {
                        return true;
                    }
                    return false;
                }
            });*/
            /*CheckPoints.Add(new CheckPoint(CheckPoints.Count, GetBest("进火洞"))
            {
                Check = delegate()
                {
                    //if (PositionCheck(new int[3] { 213, 112, 1496 }))
                    if (PositionAroundCheck(213, 112, 1496, 2))
                    {
                        return true;
                    }
                    return false;
                }
            });*/
            /*CheckPoints.Add(new CheckPoint(CheckPoints.Count)
            {
                Name = "过火麒麟",
                Best = GetBest("过火麒麟"),
                Check = delegate()
                {
                    if (GameObj.BossID == 66 && GameObj.BattleTotalBlood <= 0)
                    {
                        return true;
                    }
                    return false;
                }
            });*/
            /*CheckPoints.Add(new CheckPoint(CheckPoints.Count)
            {
                Name = "傀儡蛊OK",
                Best = GetBest("傀儡蛊OK"),
                Check = delegate()
                {
                    if (GameObj.GetItemCount(0x98) >= 36)
                    {
                        return true;
                    }
                    return false;
                }
            });*/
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

        public override bool NeedBlockCtrlEnter()
        {
            return false;
        }
        public override string GetMoreInfo()
        {
            // 在战斗中显示实时数据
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
            //return MoveSpeed.ToString("F1");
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

        public override string GetGameVersion()
        {
            string title = GetBaseGameVersion();
            return runtimeIntegrity == null ? title : runtimeIntegrity.Append(title, form != null && form.CloudID() >= 0);
        }

        private string GetBaseGameVersion()
        {
            if (PID != -1)
            {
                return "游戏版本：" + PalPackVersion.ins.GetPalPackVersion(GMD5);
            }
            else
            {
                return "等待游戏运行";
            }
        }

        public override string GetRuntimeIntegrityStatus()
        { return runtimeIntegrity == null ? "" : runtimeIntegrity.Summary(form != null && form.CloudID() >= 0); }

        public override string GetPointEnd()
        {
            return "预计通关 " + GetWillClearStr();
        }

        public override string GetPointSpan()
        {
            if (PointSpanName == "") return "--";
            return PointSpanName + " " + GetPointSpanStr();
        }

        public override void Reset()
        {
            base.Reset();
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
            TotalMonsterCount = 0;
            WaterSpiritPearlSplit.ResetRouteState();
            BattleLong = new TimeSpan(0);
            //InitCheckPoints();
            ST.Reset();
            WillAppendNamedBattle = "";
            NamedBattleRes = new List<string>();
            _GameWasRunning = false;  // 重置游戏运行状态
            _GameClosedTime = DateTime.MinValue;  // 重置游戏关闭时间
        }
        
        private ToolStripMenuItem btnCloudSave;
        private ToolStripMenuItem btnCloudLoad;
        private ToolStripMenuItem btnLive;
        private ToolStripMenuItem btnSwitch;
        private ToolStripMenuItem btnOBSServer;
        private ToolStripMenuItem btnGameSpeedShow;
        public override void InitUI()
        {
            var btnExportCurrent = form.NewMenuItem();
            btnExportCurrent.Text = "导出本次成绩";
            btnExportCurrent.Click += delegate(object sender, EventArgs e) {
                ExportCurrent(GetRStr());
            };

            var btnSetCurrentToBest = form.NewMenuItem();
            btnSetCurrentToBest.Text = "设置本次成绩为最佳";
            btnSetCurrentToBest.Click += delegate (object sender, EventArgs e) {
                SaveBest(GetRStr());
            };

            var btnJLSave = form.NewMenuItem();
            btnJLSave.Text = "接力-存档";
            btnJLSave.Click += delegate (object sender, EventArgs e) {
                UI_SaveGameEx(form,delegate() {
                    form.Success("存档已导出到计时器目录下SRPG.bin");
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
                isw.lblInfo.Text = RelayRestoreMessage;
                isw.btnOK.Text = "我已读档";
                isw.ShowDialog(form);
            };

            btnSwitch= form.NewMenuItem();
            btnSwitch.Text = "切换至简版";
            btnSwitch.Click += BtnSwitch_Click;
            
            btnGameSpeedShow = form.NewMenuItem();
            btnGameSpeedShow.Text = "显示游戏速度";
            btnGameSpeedShow.Checked = false;
            btnGameSpeedShow.Click += delegate (object sender, EventArgs e) {
                btnGameSpeedShow.Checked = !btnGameSpeedShow.Checked;
            };
            btnGameSpeedShow.CheckedChanged += delegate (object sender, EventArgs e) {
                IsShowSpeed = btnGameSpeedShow.Checked;
            };
            
            

            btnCloudSave = form.NewCloudMenuItem();
            btnCloudSave.Text = "云存档";
            btnCloudSave.Enabled = false;
            btnCloudSave.Click += delegate (object sender, EventArgs e) {
                string tn = GetTimeName();
                string fn = tn + ".bin";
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

        private void BtnSwitch_Click(object sender, EventArgs e)
        {
            LoadCore(new 简版(form));
        }
        
        protected override void OnTick()
        {
            if (GetPalHandle())
            {
                UpdatePalRestartIdle(ST, _IsFirstStarted, _HasGameStart);
                runtimeIntegrity.Observe(PalProcess);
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
                    ST.Stop();
                    if (!_IsFirstStarted)
                    {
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
                _HasGameStart = false;
                MT.Stop();

                UpdatePalRestartIdle(ST, _IsFirstStarted, false);
            }

            PreData();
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
            Process[] res = Process.GetProcessesByName("Pal");

            // 过滤已退出的进程
            var identities = new Dictionary<int, PalLiveProcessIdentity>();
            foreach (var process in res) {
                var identity = PalLiveProcessIdentity.Read(process);
                if (identity != null && (attachedExecutablePath == null || identity.SamePath(attachedExecutablePath))) identities[process.Id] = identity;
            }
            var aliveProcesses = res.Where(p => identities.ContainsKey(p.Id)).ToArray();

            // 游戏关闭后的静默等待期
            if (_GameWasRunning && aliveProcesses.Length == 0)
            {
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
            }

            if (aliveProcesses.Length > 1)
            {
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

                if (PID == -1)
                {
                    if (!CanOpenPalProcess(res[0]))
                    {
                        return false;
                    }

                    IntPtr tempHandle = res[0].MainWindowHandle;

                    // 如果窗口句柄为空，可能是游戏正在关闭
                    if (tempHandle == IntPtr.Zero)
                    {
                        if (_GameWasRunning)
                        {
                            if (_GameClosedTime == DateTime.MinValue)
                            {
                                _GameClosedTime = DateTime.Now;
                            }
                            return false;
                        }
                        return false;
                    }

                    if (!TryOpenPalProcess(res[0]))
                    {
                        return false;
                    }

                    PalProcess = res[0];
                    attachedProcessIdentity = identities[res[0].Id];
                    attachedExecutablePath = attachedProcessIdentity.ExecutablePath;
                    _HasGameStart = false;
                    runtimeIntegrity?.SelectTarget(PalProcess);
                    GameWindowHandle = tempHandle;
                    PID = PalProcess.Id;
                    CalcPalMD5();
                    _GameWasRunning = true;
                    _GameClosedTime = DateTime.MinValue;
                    return true;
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
                                if (_GameWasRunning)
                                {
                                    _GameClosedTime = DateTime.Now;
                                }
                                ClearGameState();
                                return false;
                            }
                        }
                        catch { }

                        if (GMD5 == "none")
                        {
                            CalcPalMD5();
                        }
                        return true;
                    }
                    else
                    {
                        // PID 不匹配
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
                // 没有找到进程
                if (_GameWasRunning)
                {
                    _GameClosedTime = DateTime.Now;
                }
                ClearGameState();
                return false;
            }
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
                return true;
            }

            PalHandle = IntPtr.Zero;
            int errorCode = Kernel32.GetLastWin32Error();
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
                PalOpenRetryPolicy.ClearPublishedMessage(ref cryerror);
                PalOpenRetryPolicy.Reset();
                return true;
            }

            int errorCode = Kernel32.GetLastWin32Error();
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

        /// <summary>
        /// 清理游戏状态，但保留 _GameWasRunning 标志
        /// </summary>
        private void ClearGameState()
        {
            _HasGameStart = false; // Never reuse a previous process generation's game-start flag.
            attachedProcessIdentity = null;
            PalLiveProcessIdentity.Close(PalHandle);
            WaterSpiritPearlSplit.Detach();
            PalHandle = IntPtr.Zero;
            GameWindowHandle = IntPtr.Zero;
            PalProcess = null;
            runtimeIntegrity?.SelectTarget(null);
            PID = -1;
            GMD5 = "none";
            HasAlertPalOpenProcessError = false;
            PalOpenRetryPolicy.ClearPublishedMessage(ref cryerror);
            PalOpenRetryPolicy.Reset();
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
            catch { }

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

        private DateTime LastFlushTime = DateTime.Now;
        private float MoveSpeed = 0;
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
        private BattleItemWatch biw = new BattleItemWatch();
        private string CurrentNamedBattle = "";
        private string WillAppendNamedBattle = "";
        private void BattleBegin()
        {
            BattleLong = new TimeSpan(0);
            InBattleTime = DateTime.Now;
            biw = new BattleItemWatch();
            TotalMonsterCount++;  // 撞怪计数器增加

            // 重置战斗中实时显示的临时变量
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
            
            // 实时更新火、血、剑、夜行衣、土灵符的数量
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
        private bool HasStartGame()
        {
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
            exdata["TotalMonsterCount"] = TotalMonsterCount;  // 保存撞怪总数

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
                        BtnSwitch_Click(null, null);
                    };
                    break;
                /*case 12:
                    DebugForm df = new DebugForm();
                    df.ShowData(GameObj, BattleLong);
                    df.Show();
                    break;*/
            }
        }
        
        public delegate void OnExSuccess();

        private void UI_SaveGameEx(FormEx f,OnExSuccess cb, string fn = "SRPG.bin")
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

        public delegate void ExEnd(bool IsOK, string ErrStr);

        private bool IsListenSave = false;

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

        private void SaveGameEx(FormEx f,ExEnd cb, string fn = "SRPG.bin")
        {
            if (!GetPalHandle()) throw new Exception("游戏没有在运行，无法保存");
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
                    for (int i = 0; i <= 5; ++i)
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
                if (SRPGSaveBundleTransport.IsRequired(palfolder))
                    SRPGSaveBundleTransport.Capture(palfolder, ChangedFile, so);
                else
                    so.RPG = SaveObject.GetSaveBuffer(this.PalHandle);
                SRPGSidecarTransport.CaptureFlyingFlagSnapshot(palfolder, so);
                so.TimerStr = GetRStr();
                /*try
                {
                    using (FileStream rfs = new FileStream(ChangedFile, FileMode.Open))
                    {
                        long size = rfs.Length;
                        so.RPG = new byte[size];
                        rfs.Read(so.RPG, 0, so.RPG.Length);
                    }
                }
                catch (Exception ex)
                {
                    cb(false, ex.Message);
                }*/

                string FilePath = fn;
                try
                {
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
                }
                if (cb != null)
                {
                    f.UI(delegate ()
                    {
                        cb(true, "");
                    });
                }
            });
        }

        private bool loadedSrpgRequiresGameRestart;
        private string RelayRestoreMessage => loadedSrpgRequiresGameRestart
            ? "存档及附属状态已导入，计时器已自动暂停。请保持计时器开启，重启PAL.exe后读取游戏中的“进度一”；重启前不要保存游戏。"
            : "存档导入成功，计时器已自动暂停，请读取游戏中“进度一”后关闭此窗口";

        private void LoadGame(string fn = "SRPG.bin", string rn = "1.RPG")
        {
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
                ValidateRelayTimerState(so.TimerStr);
                if (so.Pal98SaveBundle != null)
                {
                    if (!GetPalHandle()) throw new Exception("请先启动目标 PAL.exe，以确定接力存档的恢复目录。");
                    SRPGSaveBundleTransport.Import(GetPalFolder(), "1.RPG", so);
                    SetTimerFromString(so.TimerStr);
                    loadedSrpgRequiresGameRestart = true;
                    WillCopyRPG = "";
                    return;
                }
                var flyingFlag = SRPGSidecarTransport.ReadFlyingFlagSnapshot(so);
                if (flyingFlag != null && !GetPalHandle()) throw new Exception("请先启动目标 PAL.exe，以确定附属存档的恢复目录。");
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
                if (flyingFlag != null) SRPGSidecarTransport.ApplyFlyingFlagSnapshot(GetPalFolder(), flyingFlag);
                loadedSrpgRequiresGameRestart = flyingFlag != null;
                WillCopyRPG = tmppath;
            }
        }

        public void SetTimerFromString(string json)
        {
            ValidateRelayTimerState(json);
            HObj ho = new HObj(json);
            AdvanceScoreRunSequence(imported: true);
            try
            {
                //CurrentStep = ho.GetValue<int>("Step");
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
                    //CheckPoints[i].Current = ConvertTimeSpan(cc.GetValue<string>("time"));
                    CheckPoints[i].SetCurrentTSForLoad(ConvertTimeSpan(cc.GetValue<string>("time")));
                }
                //((TItem)(pnMain.Controls[CurrentStep])).Flush();
                /*foreach (TItem ct in pnMain.Controls)
                {
                    ct.Flush();
                }*/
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
        private string[] tnbase = new string[60] {
            "0","1","2","3","4","5","6","7","8","9",
            "A","B","C","D","E","F","G","H","I","J",
            "K","L","M","N","P","Q","R","S","T",
            "U","V","W","X","Y","Z","a","b","c","d",
            "e","f","g","h","i","j","k","m","n",
            "o","p","q","r","s","t","u","v","w","x",
            "y","z"
        };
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
                            isw.lblInfo.Text = RelayRestoreMessage;
                            isw.btnOK.Text = "我已读档";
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

        public override void Unload()
        {
            runtimeIntegrity?.Dispose();
            base.Unload();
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
            return MT.CurrentTS.Ticks.ToString() + "," + ST.CurrentTS.Ticks.ToString() + "," + BattleLong.Ticks.ToString();
        }
    }


    public class NamedBattle
    {
        public string Name;
        public Checker Checker;
    }

    public class BattleItemWatch
    {
        private List<short> ids = new List<short>();
        private Dictionary<short, short> BattleGetItemWatch = new Dictionary<short, short>();
        private Dictionary<short, short> BattleUseItemWatch = new Dictionary<short, short>();
        private Dictionary<short, short> BattleLastItemCount = new Dictionary<short, short>();
        public BattleItemWatch()
        {
            ids = new List<short>();
            BattleGetItemWatch = new Dictionary<short, short>();
            BattleUseItemWatch = new Dictionary<short, short>();
            BattleLastItemCount = new Dictionary<short, short>();
        }
        public void Insert(short id, short Count)
        {
            ids.Add(id);
            BattleGetItemWatch.Add(id, 0);
            BattleUseItemWatch.Add(id, 0);
            BattleLastItemCount.Add(id, Count);
        }
        public void SetCount(short id, short Count)
        {
            short cha = (short)(Count - BattleLastItemCount[id]);
            BattleLastItemCount[id] = Count;
            if (cha > 0)
            {
                BattleGetItemWatch[id] = (short)(BattleGetItemWatch[id] + cha);
            }
            else if (cha < 0)
            {
                BattleUseItemWatch[id] = (short)(BattleUseItemWatch[id] - cha);
            }
        }
        public void SetCount(GameObject GameObj)
        {
            foreach (short id in ids)
            {
                SetCount(id, GameObj.GetItemCount(id));
            }
        }
        public short UsedCount(short id)
        {
            return BattleUseItemWatch[id];
        }
        public short GettedCount(short id)
        {
            return BattleGetItemWatch[id];
        }
    }

    public class GameObject:MemoryReadBase
    {
        public const int BaseAddrPTR = 0x00428000;
        public const int MoneyOffset = 0x2B4;
        public const int XOffset = 0x262;
        public const int YOffset = 0x264;
        public const int PartyDirectionOffset = 0x26E;
        public const int rXOffset = 0x274;
        public const int rYOffset = 0x276;
        public const int AreaOffset = 0x26A;
        public const int CurrentBGMOffset = 0x24A;
        public const int AreaBGMOffset = 0x27C;
        public const int BattleEnemySlotOffsetPTR = 0x5C0;
        public const int ItemSlotOffsetPTR = 0x768;

        public short[] BossIDs = new short[] { 88, 149, 75, 76, 38, 144, 67, 66, 103, 71 };
        //88:蛇男 149:拜月 75:骷髅将军 76:赤鬼王 38:大蜘蛛 144:火龙 67:凤凰 66:麒麟 103:蛇女灵儿 71:彩衣

        public int Money = 0;
        public short X = 0;
        public short Y = 0;
        public short PartyDirection = 0;
        public short rX = 0;
        public short rY = 0;
        public short Area = 0;
        public short CurrentBGM = 0;//0x3胜利 0x1失败 0x4葫芦界面
        public short AreaBGM = 0;

        private IntPtr handle;
        private int PID;
        public int BaseAddr = 0x0;
        public int BattleEnemySlotAddr = 0x0;
        public int ItemSlotAddr = 0x0;

        public Dictionary<short, short> Items = new Dictionary<short, short>();
        public List<EnemyObject> Enemies = new List<EnemyObject>();
        public short BossID = -1;
        public short BattleTotalBlood = 0;

        public List<NamedBattle> NamedBattles = new List<NamedBattle>();

        public override string ToString()
        {
            string tmp = "";

            tmp += "area:" + this.Area + "\r\n";
            tmp += "x:" + this.X + "\r\n";
            tmp += "y:" + this.Y + "\r\n";
            tmp += "money:" + this.Money + "\r\n";
            tmp += "BGM:" + this.CurrentBGM + "\r\n";
            tmp += "AreaBGM:" + this.AreaBGM + "\r\n";
            tmp += "\r\n";
            tmp += "是否有破天锤:" + ((this.GetItemCount(0x117) > 0) ? "是" : "否") + "\r\n";
            tmp += "是否有香蕉:" + ((this.GetItemCount(0x123) > 0) ? "是" : "否") + "\r\n";
            tmp += "\r\n";
            tmp += "Enemy:" + Convert.ToString(this.BattleEnemySlotAddr, 16).PadLeft(8, '0') + "\r\n";
            if (this.BossID > 0)
            {
                tmp += "Boss:" + this.BossID + " TotalBlood:" + this.BattleTotalBlood + "\r\n";
            }
            for (int i = 0; i < this.Enemies.Count; ++i)
            {
                tmp += "[" + (i + 1) + "] id:" + this.Enemies[i].ID + " blood:" + this.Enemies[i].Blood + "\r\n";
            }
            return tmp;
        }

        public GameObject()
        {
            this.InitNamedBattles();
        }

        public void InitNamedBattles()
        {
            NamedBattles.Add(new NamedBattle()
            {
                Name = "苗胖",
                Checker = delegate ()
                {
                    if (GetEnemyCount(87) == 1 && GetEnemyCount(97) == 2)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "皮鞭月如",
                Checker = delegate ()
                {
                    if (GetEnemyCount(82) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "擂台",
                Checker = delegate ()
                {
                    if (GetEnemyCount(85) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "蛇男",
                Checker = delegate ()
                {
                    if (GetEnemyCount(88) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "狐狸",
                Checker = delegate ()
                {
                    if (GetEnemyCount(72) == 1 && Enemies.Count == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "智障",
                Checker = delegate ()
                {
                    if (GetEnemyCount(84) == 1 && GetEnemyCount(54) == 1 && GetEnemyCount(56) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "老和尚",
                Checker = delegate ()
                {
                    if (GetEnemyCount(126) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "鬼将军",
                Checker = delegate ()
                {
                    if (GetEnemyCount(75) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "赤鬼王",
                Checker = delegate ()
                {
                    if (GetEnemyCount(76) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "石长老1",
                Checker = delegate ()
                {
                    if (GetEnemyCount(119) == 1 && GetEnemyCount(129) == 2)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "金蟾鬼母",
                Checker = delegate ()
                {
                    if (GetEnemyCount(101) == 1 && GetEnemyCount(68) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "石长老2",
                Checker = delegate ()
                {
                    if (GetEnemyCount(119) == 1 && Enemies.Count == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "林天南",
                Checker = delegate ()
                {
                    if (GetEnemyCount(127) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "嫂子",
                Checker = delegate ()
                {
                    if (GetEnemyCount(71) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "黑森林雷蜘蛛",
                Checker = delegate ()
                {
                    if (GetEnemyCount(99) == 1 && Enemies.Count == 1 && Area == 140)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "天鬼皇",
                Checker = delegate ()
                {
                    if (GetEnemyCount(131) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "镇狱冥王",
                Checker = delegate ()
                {
                    if (GetEnemyCount(121) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "风龙",
                Checker = delegate ()
                {
                    if (GetEnemyCount(146) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "土龙",
                Checker = delegate ()
                {
                    if (GetEnemyCount(143) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "雷龙",
                Checker = delegate ()
                {
                    if (GetEnemyCount(147) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "毒龙",
                Checker = delegate ()
                {
                    if (GetEnemyCount(141) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "水龙",
                Checker = delegate ()
                {
                    if (GetEnemyCount(145) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "金龙",
                Checker = delegate ()
                {
                    if (GetEnemyCount(142) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "火龙",
                Checker = delegate ()
                {
                    if (GetEnemyCount(144) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "凤凰",
                Checker = delegate ()
                {
                    if (GetEnemyCount(67) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "麒麟",
                Checker = delegate ()
                {
                    if (GetEnemyCount(66) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "水魔兽",
                Checker = delegate ()
                {
                    if (GetEnemyCount(150) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "盖罗娇",
                Checker = delegate ()
                {
                    if (GetEnemyCount(102) == 1 && GetEnemyCount(92) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "殿前",
                Checker = delegate ()
                {
                    if (GetEnemyCount(130) == 2)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "树精",
                Checker = delegate ()
                {
                    if (GetEnemyCount(65) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
            NamedBattles.Add(new NamedBattle()
            {
                Name = "拜月",
                Checker = delegate ()
                {
                    if (GetEnemyCount(149) == 1)
                    {
                        return true;
                    }
                    return false;
                }
            });
        }

        public int GetEnemyCount(short EID)
        {
            short res = 0;
            if (this.Enemies != null)
            {
                foreach (EnemyObject eo in this.Enemies)
                {
                    if (eo.ID == EID)
                    {
                        res++;
                    }
                }
            }
            return res;
        }

        public string GetNamedBattle()
        {
            foreach (NamedBattle nb in this.NamedBattles)
            {
                if (nb.Checker())
                {
                    return nb.Name;
                }
            }
            return "";
        }

        public override void Flush(IntPtr handle, int PID,int b32,long b64)
        {
            if (PID != this.PID)
            {
                this.PID = PID;
                this.handle = handle;
            }
            BaseAddr = Readm<int>(this.handle, BaseAddrPTR);
            BattleEnemySlotAddr = Readm<int>(this.handle, BaseAddr + BattleEnemySlotOffsetPTR);
            ItemSlotAddr = Readm<int>(this.handle, BaseAddr + ItemSlotOffsetPTR);
            Money = Readm<int>(this.handle, BaseAddr + MoneyOffset);
            X = Readm<short>(this.handle, BaseAddr + XOffset);
            Y = Readm<short>(this.handle, BaseAddr + YOffset);
            PartyDirection = Readm<short>(this.handle, BaseAddr + PartyDirectionOffset);
            rX = Readm<short>(this.handle, BaseAddr + rXOffset);
            rY = Readm<short>(this.handle, BaseAddr + rYOffset);
            Area = Readm<short>(this.handle, BaseAddr + AreaOffset);
            CurrentBGM = Readm<short>(this.handle, BaseAddr + CurrentBGMOffset);
            AreaBGM = Readm<short>(this.handle, BaseAddr + AreaBGMOffset);

            FlushItems();
            FlushBattleEnemies();
        }

        private void FlushItems()
        {
            Dictionary<short, short> tmp = new Dictionary<short, short>();
            int currentaddr = ItemSlotAddr;
            for (int i = 0; i < 251; ++i, currentaddr += 0x6)
            {
                short id = Readm<short>(this.handle, currentaddr);
                if (id <= 0) continue;

                short count = Readm<short>(this.handle, currentaddr + 0x2);
                if (count <= 0) continue;

                if (tmp.ContainsKey(id))
                {
                    tmp[id] = count;
                }
                else
                {
                    tmp.Add(id, count);
                }


            }
            Items = tmp;
        }

        private void FlushBattleEnemies()
        {
            BossID = -1;
            BattleTotalBlood = 0;
            List<EnemyObject> tmp = new List<EnemyObject>();
            int currentaddr = BattleEnemySlotAddr;
            for (int i = 0; i < 5; ++i, currentaddr += EnemyObject.Length)
            {
                if (Readm<short>(handle, currentaddr) <= 0)
                {
                    continue;
                }
                EnemyObject c = new EnemyObject(handle, currentaddr);
                if (c.Blood > 0)
                {
                    BattleTotalBlood += c.Blood;
                }
                //if (BossIDs.Contains<short>(c.ID))
                if (ArrayContains<short>(BossIDs, c.ID))
                {
                    BossID = c.ID;
                }
                tmp.Add(c);
            }
            Enemies = tmp;
        }
        
        public short GetItemCount(short ItemID)
        {
            if (Items.ContainsKey(ItemID))
            {
                return Items[ItemID];
            }
            else
            {
                return 0;
            }
        }
    }

    public class SaveObject
    {
        public static int[][] Items = new int[14][]
        {
            //Offset,PtrDeep,Length,DataPtr,DataPtrOff
            new int[5]{0x262,0,0x6,0,0},
            new int[5]{0x26A,0,0x6,0,0},
            new int[5]{0x27C,0,0xA,0,0},
            new int[5]{0x500,1,0x10,0,0x18},
            new int[5]{0x2B4,0,0x4,0,0},
            new int[5]{0x4B8,1,0x32,0,0},
            new int[5]{0x4D0,1,0x1E,0,0},
            new int[5]{0x7C8,1,0x180,0,0},
            new int[5]{0x7A8,1,0x384,0,0},
            new int[5]{0x710,1,0x140,0,0},
            new int[5]{0x768,1,0x600,0,0},
            new int[5]{0x398,1,0x960,0,0},
            new int[5]{0x750,1,0x20D0,0,0},
            new int[5]{0x144,1,0x27AA0,0,0}
        };
        public static void Save(IntPtr handle, string FileName)
        {
            try
            {
                if (File.Exists(FileName))
                {
                    File.Delete(FileName);
                }
                int BaseAddr = MemoryReadBase.Readm<int>(handle, GameObject.BaseAddrPTR);

                using (FileStream fileStream = new FileStream(FileName, FileMode.Append))
                {
                    using (BinaryWriter Writer = new BinaryWriter(fileStream))
                    {
                        /*byte[] no = BitConverter.GetBytes((short)1);
                        Writer.Write(no);
                        Writer.Flush();
                        for (int i = 0; i < Items.Length; ++i)
                        {
                            int[] cur = Items[i];
                            if (cur[1] == 0)
                            {
                                cur[3] = BaseAddr + cur[0];
                            }
                            else
                            {
                                cur[3] = MemoryReadBase.Readm<int>(handle, BaseAddr + cur[0]);
                            }
                            byte[] tmp = Readb(handle, cur[3] + cur[4], cur[2]);
                            Writer.Write(tmp);
                            Writer.Flush();
                        }*/
                        Writer.Write(GetSaveBuffer(handle));
                        Writer.Flush();
                    }
                }
            }
            catch (Exception e)
            {
                throw e;
            }
        }
        public static byte[] GetSaveBuffer(IntPtr handle, int eventObjectBytes = 0x27AA0)
        {
            if (eventObjectBytes <= 0 || eventObjectBytes > 0x40000)
            {
                throw new ArgumentOutOfRangeException("eventObjectBytes");
            }
            byte[] res = BitConverter.GetBytes((short)1);

            int BaseAddr = MemoryReadBase.Readm<int>(handle, GameObject.BaseAddrPTR);
            for (int i = 0; i < Items.Length; ++i)
            {
                int[] cur = Items[i];
                if (cur[1] == 0)
                {
                    cur[3] = BaseAddr + cur[0];
                }
                else
                {
                    cur[3] = MemoryReadBase.Readm<int>(handle, BaseAddr + cur[0]);
                }
                int length = i == Items.Length - 1 ? eventObjectBytes : cur[2];
                byte[] tmp = Readb(handle, cur[3] + cur[4], length);
                Array.Resize(ref res, res.Length + tmp.Length);
                tmp.CopyTo(res, res.Length - tmp.Length);
            }
            return res;
        }
        public static byte[] Readb(IntPtr handle, int addr, int size)
        {
            byte[] buffer = new byte[size];
            int sizeofRead;

            if (Kernel32.ReadProcessMemory(handle, new IntPtr(addr), buffer, size, out sizeofRead))
            {
                return buffer;
            }

            return null;
        }
    }

    public class EnemyObject
    {
        public const int Length = 30;

        private const int IDOffset = 0x0;
        private const int BloodOffset = 18;

        public short ID;
        public short Blood;

        public EnemyObject(IntPtr handle, int HeadAddr)
        {
            ID = MemoryReadBase.Readm<short>(handle, HeadAddr + IDOffset);
            Blood = MemoryReadBase.Readm<short>(handle, HeadAddr + BloodOffset);
        }
    }


    [Serializable]
    public class SRPGobj
    {
        public byte[] RPG;
        public string TimerStr;

        [OptionalField(VersionAdded = 3)]
        public byte[] Pal98SaveBundle;

        [OptionalField(VersionAdded = 2)]
        public int FlyingFlagSidecarEnvelopeVersion;

        [OptionalField(VersionAdded = 2)]
        public bool FlyingFlagSidecarCaptured;

        [OptionalField(VersionAdded = 2)]
        public bool FlyingFlagSidecarPresent;

        [OptionalField(VersionAdded = 2)]
        public byte[] FlyingFlagSidecarPayload;

        [OptionalField(VersionAdded = 2)]
        public byte[] FlyingFlagSidecarSha256;
    }

    public class SI
    {
        private static SI _ins;
        private SI()
        {
        }
        public static SI ins
        {
            get
            {
                if (_ins == null)
                {
                    _ins = new SI();
                }
                return _ins;

            }
        }

        public string MT = "";
        public string ST = "";
        public string MoreInfo = "";
        public string GameVersion = "";
        public string Version = "";
        public string BattleLong = "";
        public string FC = "";
        public string FM = "";
        public string HCG = "";
        public string XLL = "";
        public string YXY = "";
        public string LQJ = "";
        public string CloudID = "云端未认证";
        public int CurrentStep = -1;
        public List<CheckPoint> cps = null;
        public string Luck = "";
        public string ColorEgg = "";
        public int ShowPointCount = 2;
    }
}
