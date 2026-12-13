using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Pal98Timer
{
    public partial class GForm : NoneBoardFormEx
    {
        public const string CurrentVersion = "3.38.6";
        public static string bgpath { get { return TimerUserSettings.GetPath("bg.png"); } }
        private TimerCore core;
        private bool IsAutoLuck = false;
        private Dictionary<string, ToolStripMenuItem> CoreBtns;
        private int transparencyValue = 100; // 背景图透明度 0-100, 100为不透明
        private ObsWindowStyleSettings obsWindowStyleSettings;
        private bool obsPresentationFailureHandled;

        internal Keys ObsWindowStyleToggleHotkey
        {
            get
            {
                return obsWindowStyleSettings == null ? Keys.None : obsWindowStyleSettings.ToggleHotkey;
            }
        }

        public GRender rr;
        public GRender.GBtn btnPause;
        private GRender.GBtn btnReset;
        private GRender.GBtn btnData;
        private GRender.GBtn btnCloud;
        private ContextMenuStrip cmCloud;
        private ToolStripMenuItem btnCloudInit;
        private CloudSession cloud;
        private CloudSessionRunner cloudRunner;
        private TimerCore cloudBoundCore;
        private long cloudBoundRun;
        private ToolStripMenuItem cloudStatusItem;
        private KeyboardLib _keyboardHook = null;
        private Keys ActiveCustomHotkey = Keys.None;
        private int locx = 0;
        private int locy = 0;
        private bool IsCriticalExitRequested = false;
        private bool startupCompleted;
        public GForm():base(true)
        {
            _keyboardHook = new KeyboardLib();
            _keyboardHook.InstallHook(this.OnKeyPress);
            InitializeComponent();
            obsWindowStyleSettings = ObsWindowStyleStore.Load();
            UpdateObsWindowStyleMenu();
            this.FormClosing += GForm_FormClosing;
            this.FormClosed += GForm_FormClosed;
            this.Shown += GForm_Shown;

            string filepath = TimerUserSettings.GetPath("size");
            try
            {
                if (File.Exists(filepath))
                {
                    using (FileStream fs = new FileStream(filepath, FileMode.Open, FileAccess.Read))
                    {
                        using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                        {
                            string[] sizestr = sr.ReadToEnd().Split('*');
                            this.Width = int.Parse(sizestr[0]);
                            this.Height = int.Parse(sizestr[1]);
                            if (sizestr.Length > 2)
                            {
                                locx = int.Parse(sizestr[2]);
                            }
                            if (sizestr.Length > 3)
                            {
                                locy = int.Parse(sizestr[3]);
                            }
                        }
                    }
                }
            }
            catch
            { }

            GBoard bb = new GBoard();
            bb.Load();
            rr = new GRender(this);
            rr.OnDBClickItem = OnDBClickItem;
            rr.OnMainTimerDBClicked = OnMainTimerDBClicked;
            rr.SetGBoard(bb);
            rr.SetBG(bgpath);
            rr.OnConfigClicked = delegate (int x, int y) {
                mnMain.Show(this, x, y);
            };
            rr.OnCloseClicked = delegate () {
                this.Close();
            };

            cmCloud= new ContextMenuStrip(this.components);
            btnCloudInit = new ToolStripMenuItem();
            btnCloudInit.Text = "重新验证";
            btnCloudInit.Enabled = false;
            cmCloud.Items.Add(btnCloudInit);
            cloudStatusItem = new ToolStripMenuItem("等待游戏身份") { Enabled = false };
            cmCloud.Items.Add(cloudStatusItem);

            btnPause = rr.AddBtn("暂停", delegate (int x, int y, GRender.GBtn btn) { UIPause(); }, 9);
            btnReset = rr.AddBtn("重置", delegate (int x, int y, GRender.GBtn btn) { btnReset_Click(null, null); }, 10);
            btnData = rr.AddBtn("功能", delegate (int x, int y, GRender.GBtn btn) { mnData.Show(this,x,y); }, 20);
            btnCloud = rr.AddBtn("云", delegate (int x, int y, GRender.GBtn btn) { cmCloud.Show(this,x,y); }, 30);
            btnCloudInit.Click += delegate (object sender, EventArgs e) {
                InitCloud();
            };

            LoadNonSequentialCheck();
            ApplyAutomationOptions();
            InitializeCompetition();

            CoreBtns = new Dictionary<string, ToolStripMenuItem>();
            List<string> cores = TimerCore.GetAllCores();
            foreach (string cn in cores)
            {
                ToolStripMenuItem ti = new ToolStripMenuItem();
                // ToolStrip interprets '&' as a mnemonic marker; keep it visible.
                ti.Text = TimerCore.GetCoreDisplayName(cn).Replace("&", "&&");
                ti.Click += delegate (object sender, EventArgs e) {
                    if (Confirm("确定更换内核么？这将重置计时器"))
                    {
                        LoadCore(TimerCore.GetCoreIns(cn,this));
                    }
                };
                mnMain.Items.Add(ti);
                CoreBtns.Add(cn, ti);
            }
            if (!string.IsNullOrEmpty(AutomationArgs.Current.RequestedCore))
                LoadCore(TimerCore.GetCoreIns(AutomationArgs.Current.RequestedCore, this));
            else try
            {
                string lastCorePath = TimerUserSettings.GetPath("LastCore");
                if (File.Exists(lastCorePath))
                {
                    string lc = "";
                    Encoding charset = TimerCore.GetFileEncodeType(lastCorePath);
                    using (FileStream fileStream = new FileStream(lastCorePath, FileMode.Open, FileAccess.Read))
                    {
                        using (StreamReader sr = new StreamReader(fileStream, charset))
                        {
                            lc = sr.ReadToEnd();
                        }
                    }
                    LoadCore(TimerCore.GetCoreIns(lc,this));
                }
                else
                {
                    throw new Exception("LoadDefaultCore");
                }
            }
            catch (TimerSettingsException) { throw; }
            catch (Exception ex)
            {
                LoadCore(new Pal98Dx9Automatic(this));
            }
            
            rr.SetVersion(CurrentVersion);

            ShowKCEnable();
            LoadTransparency();
            startupCompleted = true;
        }

        private void GForm_Shown(object sender, EventArgs e)
        {
            if (!startupCompleted) return;
            tmMain.Start();
            this.SetDesktopBounds(locx, locy, this.Width, this.Height);
            try
            {
                UpdateTransparency();
            }
            catch (Exception ex)
            {
                DisableObsWindowStyleAfterFailure(ex);
            }
        }

        private void InitCloud(bool showValidationError = true)
        {
            if (cloudRunner == null) cloudRunner = new CloudSessionRunner(name => new LegacyCloudStepClient(name));
            if (core == null) { StopCloudWithInvalidScore(cloud); return; }
            TimerCore boundCore = core;
            long boundRun = boundCore.ScoreRunSequence;
            cloudBoundCore = boundCore;
            cloudBoundRun = boundRun;
            btnCloud.Text = "等待云验证";
            cloudStatusItem.Text = "等待云初始化";
            btnCloudInit.Enabled = true;
            cloud = cloudRunner.Start(boundCore.CoreName,
                () => ReferenceEquals(core, boundCore) && boundRun == boundCore.ScoreRunSequence,
                nextDo => CaptureCloudPayload(boundCore, boundRun, nextDo),
                (session, status) => SyncContext.Post(delegate(object ignored) {
                    if (IsDisposed || !ReferenceEquals(cloud, session) || session.Cancelled ||
                        !ReferenceEquals(core, boundCore) || boundRun != boundCore.ScoreRunSequence) return;
                    btnCloud.Text = status.State == "online" ? "云ID:" + status.Id :
                        status.State == "pending" ? "正在初始化" : status.State == "waiting" ? "等待云验证" :
                        status.State == "retry" ? "云重试中" : "云验证失败";
                    cloudStatusItem.Text = status.State == "online" ? "云连接正常" : status.Message;
                    cloudStatusItem.ToolTipText = status.Message;
                    btnCloudInit.Enabled = status.State == "failed" || status.State == "waiting";
                    try {
                        if (status.State == "online") boundCore.OnCloudOK();
                        else if (status.State == "pending" || status.State == "waiting") boundCore.OnCloudPending();
                        else boundCore.OnCloudFail();
                    } catch { }
                }, null));
        }

        private CloudPayload CaptureCloudPayload(TimerCore boundCore, long boundRun, int nextDo)
        {
            CloudPayload payload = null;
            Exception error = null;
            // Capture on the UI thread, so reset/core selection cannot split one
            // payload. No UI thread is held while performing a network request.
            SyncContext.Send(delegate(object ignored) {
                if (IsDisposed || !ReferenceEquals(core, boundCore) || boundRun != boundCore.ScoreRunSequence) return;
                try {
                    payload = BuildCloudPayload(boundCore, rr.IsC, nextDo);
                } catch (Exception ex) { error = ex; }
            }, null);
            if (error != null) throw error;
            return payload;
        }

        internal static CloudPayload BuildCloudPayload(TimerCore boundCore, bool isC, int nextDo)
        {
            var payload = new CloudPayload { IsC = isC };
            // Cache SDL display state, including explicit empty/unavailable output.
            // PalCloudLib transmits this cache only with a nonempty BigData POST;
            // suppressed scores cannot independently update or clear cloud display.
            bool sdlpal = boundCore is SdlpalGeshi;
            bool hideDiagnostic = sdlpal && !boundCore.CompetitionPublicationAllowed;
            bool allowed = string.IsNullOrEmpty(boundCore.GetScoreValidationError());
            if (allowed || sdlpal)
                foreach (var position in new[] { TimerPluginBase.TimerPlugin.EPluginPosition.BL,
                    TimerPluginBase.TimerPlugin.EPluginPosition.BR, TimerPluginBase.TimerPlugin.EPluginPosition.Title })
                    if (boundCore.HasPlugin(position)) payload.Plugins[position.ToString()] = hideDiagnostic ? "" : boundCore.GetPluginResult(position);
            // The personal file session remains usable for any local
            // configuration; the old score stream retains its gate.
            if (!allowed) { payload.SuppressScores = true; payload.Lite = payload.Big = ""; return payload; }
            if ((nextDo == 0 || nextDo == 2) && !boundCore.CustomCloudLiteData()) payload.Lite = boundCore.ForCloudLiteData();
            if ((nextDo == 1 || nextDo == 2) && !boundCore.CustomCloudBigData()) payload.Big = boundCore.ForCloudBigData();
            return payload;
        }

        private void StopCloudWithInvalidScore(CloudSession instance)
        {
            cloudRunner?.Stop(instance);
            if (!ReferenceEquals(cloud, instance)) return;
            cloud = null;
            SyncContext.Post(delegate(object ignored) {
                if (IsDisposed || cloud != null) return;
                btnCloud.Text = "等待云验证";
                btnCloudInit.Enabled = true;
                cloudStatusItem.Text = "等待有效游戏身份";
            }, null);
        }
        public int CloudID()
        {
            if (cloud == null) return int.MinValue;
            return cloud.CloudID;
        }
        public void PutLiteData(string data)
        {
            if (cloud == null) return;
            if (!string.IsNullOrEmpty(core.GetScoreValidationError())) { cloud.PutLiteData(null); return; }
            cloud.PutLiteData(data);
        }
        public void PutBigData(string data)
        {
            if (cloud == null) return;
            if (!string.IsNullOrEmpty(core.GetScoreValidationError())) { cloud.PutBigData(null); return; }
            cloud.PutBigData(data);
        }

        private void UISetBtnCloudInitEnable(bool isEnable)
        {
            UI(delegate () {
                if (btnCloudInit == null) return;
                btnCloudInit.Enabled = isEnable;
            });
        }
        public void OUpload(string LocalFileName, string RemoteFileName = "")
        {
            if (cloud == null || cloud.CloudID < 0) throw new Exception("版本不匹配");
            cloudRunner.TransferFile(cloud, true, LocalFileName, RemoteFileName);
        }

        public void ODownload(string RemoteFileName, string LocalFileName)
        {
            if (cloud == null || cloud.CloudID < 0) throw new Exception("版本不匹配");
            cloudRunner.TransferFile(cloud, false, LocalFileName, RemoteFileName);
        }

        private int HandPauseCount = 0;
        public int ManualPauseCount
        {
            get { return HandPauseCount; }
        }

        public void UIPause() { TogglePause(true); }
        internal void TogglePauseAlias() { TogglePause(false); }

        private void TogglePause(bool measure)
        {
            if (core != null)
            {
                if (!core.IsUIPause)
                {
                    HandPauseCount++;
                }
                ApplyPause(!core.IsUIPause, measure);
                if (HandPauseCount > 0)
                {
                    btnPause.Text = "暂停 " + HandPauseCount;
                }
                else
                {
                    btnPause.Text = "暂停 ";
                }
            }
        }
        internal void QueueHardcorePause(仙剑98柔情DX9 owner,uint count)
        {
            if(IsDisposed || !IsHandleCreated) return;
            long runSequence=owner.ScoreRunSequence;
            try {
                BeginInvoke(new Action(() => ApplyHardcorePause(owner,count,runSequence)));
            } catch(InvalidOperationException) { }
        }
        internal void ApplyHardcorePause(仙剑98柔情DX9 owner,uint count,long runSequence)
        {
            if(!ReferenceEquals(core,owner) || owner.ScoreRunSequence!=runSequence) return;
            for(uint i=0;i<count;++i) { UIPause(); core.OnFunctionKey(9); }
        }
        public void SetUIPause(bool isp) { ApplyPause(isp, false); }

        private void ApplyPause(bool isp, bool measure)
        {
            if (core != null)
            {
                core.ChangePause(isp, measure);
                if (core.IsUIPause)
                {
                    btnPause.Red();
                }
                else
                {
                    btnPause.White();
                }
            }
        }

        public void LoadCore(TimerCore core)
        {
            if (core is SdlpalGeshi) { KeyChangerDel.Disable(); KeyChangerDel.Close(); }
            //Success(core.GetType().Name);
            if (this.core != null)
            {
                try
                {
                    CoreBtns[this.core.GetType().Name].Checked = false;
                }
                catch { }
                this.core.Unload();
                this.core.UnloadUI();
            }
            try
            {
                CoreBtns[core.GetType().Name].Checked = true;
            }
            catch { }
            try
            {
                TimerUserSettings.WriteText("LastCore", core.GetType().Name, Encoding.UTF8);
            }
            catch (TimerSettingsException) { if (!startupCompleted) throw; }
            catch { }
            this.core = core;
            InvalidateCompetition(core, core.CompetitionToken);
            this.core.LoadCore = LoadCore;
            this.core.InitUI();
            this.core.OnCurrentStepChanged = delegate (int curidx)
            {
                if (rr != null)
                {
                    rr.ItemIdx = curidx;
                }
                if (IsAutoLuck)
                {
                    rr?.SetBL(MConfig.ins.Luck(true));
                }
                if (curidx > 0)
                {
                    WriteAutomationSnapshot("checkpoint");
                }
            };
            _ResetAll();
            if (rr != null)
            {
                rr.IsForceRefreshAll = true;
            }
            core.Start();
            if (pmf != null && !pmf.IsDisposed) pmf.RefreshPlugins();
            WriteAutomationSnapshot("core_loaded");
        }

        public void WriteAutomationSnapshot(string trigger)
        {
            if (!AutomationArgs.Current.Enabled || core == null)
            {
                return;
            }

            try
            {
                string exportPath = AutomationArgs.Current.SnapshotExportPath;
                string dir = Path.GetDirectoryName(exportPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                using (FileStream fileStream = new FileStream(exportPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                {
                    using (StreamWriter streamWriter = new StreamWriter(fileStream, new UTF8Encoding(false)))
                    {
                        streamWriter.Write(core.BuildAutomationSnapshotJson(trigger, AutomationArgs.Current.SnapshotRunId));
                        streamWriter.Flush();
                    }
                }
            }
            catch
            {
                // Automation export must not affect normal timer behavior.
            }
        }

        public void _ResetAll()
        {
            core.UnloadPlugins();
            core.LoadPlugins();
            HandPauseCount = 0;
            btnPause.Text = "暂停";
            btnPause.White();
            core.Reset();
            rr?.ClearAllDots();
            rr?.SetGameVersion("");
            rr?.SetSubTimer("");
            rr?.SetOutTimer("");
            rr?.SetManualPause("00:00:00");
            rr?.SetMoreInfo("");
            rr?.SetMainTimer(new TimeSpan(0));
            rr.SetWillClear("");
            MConfig.ins.LoadConfig();
            ShowConfigs();
            InitCheckPoints();
            InitCloud(false);
        }
        public void ShowConfigs()
        {
            rr?.SetTitle(MConfig.ins.Title);
            
            // Only set BL to Luck if there's no active BL plugin
            if (!core.HasPlugin(TimerPluginBase.TimerPlugin.EPluginPosition.BL))
            {
                rr?.SetBL(MConfig.ins.Luck(true));
            }
            
            // Only set BR to ColorEgg if there's no active BR plugin
            if (!core.HasPlugin(TimerPluginBase.TimerPlugin.EPluginPosition.BR))
            {
                rr?.SetBR(MConfig.ins.ColorEgg);
            }
            
            /*lblMTFront.ForeColor = MConfig.ins.MainColor;
            lblMTBack.ForeColor = MConfig.ins.MainColor;
            lblST.ForeColor = MConfig.ins.MainColor;*/
        }
        public void InitCheckPoints()
        {
            core.InitCheckPointsEx();
            rr?.ClearAllItem();
            if (core.CheckPoints != null)
            {
                foreach (CheckPoint cp in core.CheckPoints)
                {
                    var item = rr?.AddItem(cp.GetNickName(), cp.Best);
                    cp.SetUIItem(item);
                    item.Cur = cp.Current;
                }
                rr.ItemIdx = -1;
                //core.CurrentStep = 0;
                core.Jump(0);
            }
        }
        public bool OnCtrlDown2 = false;
        public bool OnCtrlDown = false;
        public void OnKeyPress(KeyboardLib.HookStruct hookStruct, out bool handle)
        {
            handle = false; //预设不拦截任何键
            if (!startupCompleted) return;
            if (((Keys)(hookStruct.vkCode)) == Keys.Enter && (OnCtrlDown || OnCtrlDown2) && this.core != null && this.core.NeedBlockCtrlEnter())
            {
                handle = true;
            }
            switch ((Keys)(hookStruct.vkCode))
            {
                case Keys.RControlKey:
                    if (hookStruct.flags >= 128)
                    {
                        OnCtrlDown2 = false;
                    }
                    else
                    {
                        OnCtrlDown2 = true;
                    }
                    break;
                case Keys.LControlKey:
                    if (hookStruct.flags >= 128)
                    {
                        OnCtrlDown = false;
                    }
                    else
                    {
                        OnCtrlDown = true;
                    }
                    break;
            }
            // 全局自定义快捷键共用一个锁存状态，基准键抬起前不允许系统连发重复切换。
            Keys keyCode = (Keys)(hookStruct.vkCode);
            if (ActiveCustomHotkey != Keys.None && (ActiveCustomHotkey & Keys.KeyCode) == keyCode)
            {
                handle = true;
                if (hookStruct.flags >= 128)
                {
                    ActiveCustomHotkey = Keys.None;
                }
                return;
            }

            // OBS 主窗口样式快捷键优先用于恢复普通界面。配置入口会阻止它与其它开关冲突；
            // 即使用户后来手工制造冲突，也让恢复可见界面的快捷键保持优先。
            if (hookStruct.flags < 128 && ObsWindowStyleToggleHotkey != Keys.None &&
                string.IsNullOrEmpty(Dx9OverlaySettings.ValidateToggleHotkey(
                    ObsWindowStyleToggleHotkey,
                    Keys.None)))
            {
                Keys pressed = keyCode;
                if (OnCtrlDown || OnCtrlDown2) pressed |= Keys.Control;
                if (Control.ModifierKeys.HasFlag(Keys.Shift)) pressed |= Keys.Shift;
                if (Control.ModifierKeys.HasFlag(Keys.Alt)) pressed |= Keys.Alt;

                if (pressed == ObsWindowStyleToggleHotkey)
                {
                    ActiveCustomHotkey = pressed;
                    handle = true;
                    UI(delegate () { ToggleObsWindowStyleEnabled(); });
                    return;
                }
            }
            // 音效开关快捷键（在修饰键状态更新后、功能键处理前检查）
            if (hookStruct.flags < 128 && SoundConfig.ins.ToggleHotkey != Keys.None)
            {
                Keys pressed = (Keys)(hookStruct.vkCode);
                if (OnCtrlDown || OnCtrlDown2) pressed |= Keys.Control;
                if (Control.ModifierKeys.HasFlag(Keys.Shift)) pressed |= Keys.Shift;
                if (Control.ModifierKeys.HasFlag(Keys.Alt)) pressed |= Keys.Alt;

                if (pressed == SoundConfig.ins.ToggleHotkey)
                {
                    handle = true;
                    bool newState = !SoundConfig.ins.GlobalEnabled;
                    SoundConfig.ins.GlobalEnabled = newState;
                    SoundConfig.ins.SaveConfig();
                    SoundConfig.ins.PlayToggleSound(newState);
                    UI(delegate () { btnSoundConfig.Checked = newState; });
                    return;
                }
            }

            // 内核专用组合键复用现有全局钩子，不新增线程或键盘钩子。
            if (hookStruct.flags < 128 && core != null)
            {
                Keys pressed = keyCode;
                if (OnCtrlDown || OnCtrlDown2) pressed |= Keys.Control;
                if (Control.ModifierKeys.HasFlag(Keys.Shift)) pressed |= Keys.Shift;
                if (Control.ModifierKeys.HasFlag(Keys.Alt)) pressed |= Keys.Alt;
                if (core.TryHandleCustomHotkey(pressed))
                {
                    ActiveCustomHotkey = pressed;
                    handle = true;
                    return;
                }
            }
            switch ((Keys)(hookStruct.vkCode))
            {
                case Keys.F1:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(1);
                    }
                    handle = core.NeedBlockFunctionKey(1);
                    break;
                case Keys.F2:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(2);
                    }
                    handle = core.NeedBlockFunctionKey(2);
                    break;
                case Keys.F3:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(3);
                    }
                    handle = core.NeedBlockFunctionKey(3);
                    break;
                case Keys.F4:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(4);
                    }
                    handle = core.NeedBlockFunctionKey(4);
                    break;
                case Keys.F5:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(5);
                    }
                    handle = core.NeedBlockFunctionKey(5);
                    break;
                case Keys.F6:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(6);
                    }
                    handle = core.NeedBlockFunctionKey(6);
                    break;
                case Keys.F7:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(7);
                    }
                    handle = core.NeedBlockFunctionKey(7);
                    break;
                case Keys.F8:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(8);
                    }
                    handle = core.NeedBlockFunctionKey(8);
                    break;
                case Keys.F9:
                    // The bound keyboard's raw press/release is the single owner
                    // in new hardcore sessions. Do not swallow it or toggle here.
                    if(core is 仙剑98柔情DX9 dx9 && dx9.UsesHardcorePause) break;
                    if (hookStruct.flags >= 128)
                    {
                        UIPause();
                        core.OnFunctionKey(9);
                    }
                    handle = core.NeedBlockFunctionKey(9);
                    break;
                case Keys.F10:
                    if (hookStruct.flags >= 128)
                    {
                        btnReset_Click(null, null);
                        core.OnFunctionKey(10);
                    }
                    handle = core.NeedBlockFunctionKey(10);
                    break;
                case Keys.F11:
                    if (core is SdlpalGeshi)
                    {
                        if (hookStruct.flags >= 128) core.OnFunctionKey(11);
                        handle = true;
                        break;
                    }
                    if (KeyChangerDel.IsHardcoreBlocked)
                    {
                        KeyChangerDel.RefreshHardcoreProtection();
                        ShowKCEnable();
                        handle = true;
                        break;
                    }
                    if (hookStruct.flags >= 128)
                    {
                        if (KeyChangerDel.IsEnable())
                        {
                            KeyChangerDel.Disable();
                            ShowKCEnable();
                            KeyChangerDel.Close();
                        }
                        else
                        {
                            long keyChangerRequest = KeyChangerDel.BeginEnableRequest();
                            Run(delegate() {
                                KeyChangerDel.Open(keyChangerRequest);
                                // Wait for the KeyChanger window to be ready (up to 3 seconds)
                                for (int i = 0; i < 30 && KeyChangerDel.IsEnableRequestCurrent(keyChangerRequest) && !KeyChangerDel.IsWindowOpen(); i++)
                                {
                                    System.Threading.Thread.Sleep(100);
                                }
                                KeyChangerDel.Enable(keyChangerRequest);
                                UI(delegate() { ShowKCEnable(); });
                            });
                        }
                        core.OnFunctionKey(11);
                    }
                    handle = core.NeedBlockFunctionKey(11);
                    break;
                case Keys.F12:
                    if (hookStruct.flags >= 128)
                    {
                        core.OnFunctionKey(12);
                    }
                    handle = core.NeedBlockFunctionKey(12);
                    break;
            }
        }
        private void btnReset_Click(object sender, EventArgs e)
        {
            if (Confirm("确定要重置计时器么？"))
            {
                _ResetAll();
            }
        }
        private void ShowKCEnable()
        {
            bool blocked = KeyChangerDel.IsHardcoreBlocked;
            btnKeyChange.Enabled = !blocked;
            btnKeyChange.ToolTipText = blocked ? "已请求硬核模式，改键器不可开启或编辑" : "";
            /*if (kc != null && kc.IsEnable)
            {
                btnData.Orange();
            }
            else
            {
                btnData.White();
            }*/
            if (!blocked && KeyChangerDel.IsEnable())
            {
                btnData.Orange();
            }
            else
            {
                btnData.White();
            }
        }

        private void GForm_FormClosed(object sender, FormClosedEventArgs e)
        {
            competitionUiTimer?.Dispose();
            try { onlineLease?.Dispose(); } catch { /* Optional online component cannot prevent local shutdown. */ }
            cloudRunner?.Dispose();
            _keyboardHook.UninstallHook();
            KeyChangerDel.Close();
            Environment.Exit(0);
        }

        private void GForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (competitionCloseReady) return;
            if (competitionClosing) { e.Cancel = true; return; }
            if (core != null && core.CoreName != "S")
            {
                string sizestr = this.Width + "*" + this.Height + "*" + this.DesktopBounds.X + "*" + this.DesktopBounds.Y;
                TimerUserSettings.WriteText("size", sizestr, Encoding.UTF8);
            }
            if (!IsCriticalExitRequested && !Confirm("确定退出计时器么？"))
            {
                e.Cancel = true;
                return;
            }
            e.Cancel = true;
            CloseCompetitionThenExit();
        }

        public void OnMainTimerDBClicked()
        {
            SetTime();
        }
        private void SetTime()
        {
            TSSet tss = new TSSet(delegate (TimeSpan ts) {
                try
                {
                    core.SetTS(ts);
                }
                catch { }
            });
            tss.ShowDialog(this);
            tss.Dispose();
        }

        public void OnDBClickItem(GRender.GItem item)
        {
            if (core != null)
            {
                if (Confirm("确定转到【"+item.Name+"】节点么？"))
                {
                    //core.CurrentStep = item.Index;
                    core.Jump(item.Index);
                }
            }
        }

        public void CallCloudFinishOne()
        {
            if (core == null) { StopCloudWithInvalidScore(cloud); return; }
            if (!string.IsNullOrEmpty(core.GetScoreValidationError())) return;
            try
            {
                cloudRunner?.FinishOne(cloud);
            }
            catch { }
        }

        // Reuse the text already rendered by the main window. Optional timer
        // displays must not invoke plug-ins an additional time on any thread.
        internal volatile string DisplayedPluginLeft = "";
        internal volatile string DisplayedPluginRight = "";

        private void tmMain_Tick(object sender, EventArgs e)
        {
            if (!startupCompleted) return;
            if (!(core is SdlpalGeshi)) { KeyChangerDel.RefreshHardcoreProtection(); KeyChangerDel.TryAutoOpen(); }
            ShowKCEnable();
            if (core != null)
            {
                if (cloud == null || !ReferenceEquals(cloudBoundCore, core) || cloudBoundRun != core.ScoreRunSequence)
                    InitCloud(false);
                /*if (core.CurrentStep >= 0 && core.CurrentStep < core.CheckPoints.Count)
                {
                    core.CheckPoints[core.CurrentStep].Current = core.GetMainWatch();
                }*/
                rr.IsC= core.IsShowC();

                string cryerr = core.GetCriticalError();
                if (cryerr != "")
                {
                    Error(cryerr);
                    if (cryerr == TimerCore.ElevatedPalProcessErrorMessage)
                    {
                        IsCriticalExitRequested = true;
                        Close();
                        return;
                    }
                }
                string onlineSuffix = CompetitionOverlayCaption;
                rr.SetGameVersion(core.GetGameVersion() + onlineSuffix);
                string integrityTitle = core.GetRuntimeIntegrityStatus();
                var dx9Core = core as 仙剑98柔情DX9;
                var sdlCore = core as SdlpalGeshi;
                string windowTitle = sdlCore != null ? sdlCore.GetWindowTitle(integrityTitle, onlineSuffix) :
                    "自动计时器" + (dx9Core == null ? "" : dx9Core.GameplayWindowTitleSuffix) +
                    (integrityTitle.Length == 0 ? "" : " " + integrityTitle) + onlineSuffix;
                if (Text != windowTitle) Text = windowTitle;
                rr.SetHardcoreDisplay(dx9Core == null ? HardcoreDisplaySnapshot.Empty : dx9Core.GetHardcoreDisplay());
                rr.SetWillClear(core.GetPointEnd());
                rr.SetPointSpan(core.GetPointSpan());
                rr.SetSubTimer(core.GetSmallWatch());
                rr.SetOutTimer(core.GetSecondWatch());
                rr.SetManualPause(core.ManualPauseText);
                rr.SetMainTimer(core.GetMainWatch());
                rr.IsInCheck = core.IsMainWatchStar();
                rr.SetMoreInfo(core.GetMoreInfo());
                string aaction = core.GetAAction() + core.AAction;
                core.AAction = "";
                if (aaction != "")
                {
                    string[] aaspli = aaction.Split('|');
                    foreach (string aas in aaspli)
                    {
                        if (aas.Trim() != "")
                        {
                            rr.AddDot(aas);
                        }
                    }
                }
                if (core.HasPlugin(TimerPluginBase.TimerPlugin.EPluginPosition.BL))
                {
                    DisplayedPluginLeft = core.GetPluginResult(TimerPluginBase.TimerPlugin.EPluginPosition.BL);
                    rr.SetBL(DisplayedPluginLeft);
                }
                else DisplayedPluginLeft = "";
                if (core.HasPlugin(TimerPluginBase.TimerPlugin.EPluginPosition.BR))
                {
                    DisplayedPluginRight = core.GetPluginResult(TimerPluginBase.TimerPlugin.EPluginPosition.BR);
                    rr.SetBR(DisplayedPluginRight);
                }
                else DisplayedPluginRight = "";
                string displayTitle = core.HasPlugin(TimerPluginBase.TimerPlugin.EPluginPosition.Title)
                    ? core.GetPluginResult(TimerPluginBase.TimerPlugin.EPluginPosition.Title) : MConfig.ins.Title;
                // The compact header remains visible when the small window clips the longer version row.
                rr.SetTitle(sdlCore != null ? (displayTitle + " " + sdlCore.GetGameVersion()).Trim() : dx9Core == null ? displayTitle : dx9Core.AppendGameplayCodes(displayTitle));
            }
            else
            {
                rr.IsC = false;
                rr.IsInCheck = false;
                try
                {
                    StopCloudWithInvalidScore(cloud);
                }
                catch { }
            }
            if (rr != null && rr.Draw(delegate (Rectangle? rect) {
                if (obsWindowStyleSettings != null && obsWindowStyleSettings.Enabled)
                {
                    return;
                }
                if (rect == null)
                {
                    Invalidate();
                }
                else
                {
                    Invalidate(rect.Value);
                }
            }))
            {
                //Invalidate();
            }
            if (obsWindowStyleSettings != null && obsWindowStyleSettings.Enabled)
            {
                try
                {
                    PresentObsWindowFrame();
                }
                catch (Exception ex)
                {
                    DisableObsWindowStyleAfterFailure(ex);
                }
            }
        }
        
        private void btnKeyChange_Click(object sender, EventArgs e)
        {
            if (core is SdlpalGeshi sdlpal) { sdlpal.OpenKeyConfig(); return; }
            if (KeyChangerDel.IsHardcoreBlocked) { ShowKCEnable(); return; }
            long keyChangerRequest = KeyChangerDel.BeginEnableRequest();
            /*IsKeyInEdit = true;
            KeysForm kf = new KeysForm(this);
            kf.ShowDialog(this);
            ApplyKeyChange();
            ShowKCEnable();
            IsKeyInEdit = false;*/
            Run(delegate () {
                if (!KeyChangerDel.IsEnableRequestCurrent(keyChangerRequest)) return;
                string ps = this.DesktopBounds.X + "," + this.DesktopBounds.Y + "," + this.DesktopBounds.Width + "," + this.DesktopBounds.Height;
                TimerUserSettings.WriteText("trect", ps, Encoding.UTF8);
                KeyChangerDel.Edit(keyChangerRequest);
                UI(delegate () {
                    ShowKCEnable();
                });
            });
        }

        private void btnAutoLuck_Click(object sender, EventArgs e)
        {
            btnAutoLuck.Checked = !btnAutoLuck.Checked;
            IsAutoLuck = btnAutoLuck.Checked;
        }

        private void btnChangeStyle_Click(object sender, EventArgs e)
        {
            GEditForm ef = new GEditForm(this);
            ef.Show(this);
        }

        public GRender.GBtn NewMenuButton(int index)
        {
            /*Button tbt = new Button();
            tbt.AutoSize = true;
            tbt.FlatStyle = FlatStyle.Popup;
            tbt.Size = new Size(39, 22);
            pnMenu.Controls.Add(tbt);
            pnMenu.Controls.SetChildIndex(tbt, index);
            core.AddUIC(tbt);
            return tbt;*/
            GRender.GBtn b= rr.AddBtn(null, null, index);
            core.AddUIGB(b);
            return b;
        }

        public ContextMenuStrip NewMenu(GRender.GBtn btn)
        {
            /*ContextMenuStrip cm = new ContextMenuStrip(this.components);
            btn.ContextMenuStrip = cm;
            btn.Click += delegate (object sender, EventArgs e) {
                cm.Show(btn, 0, btn.Height);
            };
            core.AddUIC(cm);
            return cm;*/
            ContextMenuStrip cm = new ContextMenuStrip(this.components);
            btn.OnClicked = delegate (int x, int y, GRender.GBtn ctl) {
                cm.Show(x,y);
            };
            core.AddUIC(cm);
            return cm;
        }

        public ToolStripMenuItem NewMenuItem(ContextMenuStrip cm)
        {
            ToolStripMenuItem btn = new ToolStripMenuItem();
            cm.Items.Add(btn);
            core.AddUIT(btn);
            return btn;
        }
        public ToolStripMenuItem NewMenuItem()
        {
            ToolStripMenuItem btn = new ToolStripMenuItem();
            mnData.Items.Add(btn);
            core.AddUIT(btn);
            return btn;
        }
        public ToolStripMenuItem NewCloudMenuItem()
        {
            return NewMenuItem(cmCloud);
        }

        PluginMgrForm pmf = null;
        private void btnPluginManage_Click(object sender, EventArgs e)
        {
            if (pmf == null || pmf.IsDisposed)
            {
                pmf = new PluginMgrForm(() => core);
                this.CenterChild(pmf);
                pmf.Show(this);
                pmf.FormClosed += delegate(object sender1, FormClosedEventArgs e1) {
                    pmf.Dispose();
                    pmf = null;
                };
            }
            else
            {
                pmf.RefreshPlugins();
                pmf.Activate();
            }
        }

        private void btnAbout_Click(object sender, EventArgs e)
        {
            AboutForm af = new AboutForm();
            this.CenterChild(af);
            af.ShowDialog(this);
            af.Dispose();
        }

        public void SetSCoreBtnVisible(bool isVisible)
        {
            btnEditBest.Visible = isVisible;
            btnShowPSInDots.Visible = isVisible;
        }

        private void btnEditBest_Click(object sender, EventArgs e)
        {
            if (core != null)
            {
                if (!File.Exists(core.ActiveBestPath))
                {
                    try
                    {
                        core.CreateBestReferenceIfMissing();
                    }
                    catch (Exception ex)
                    {
                        Error("无法生成最佳线文件");
                        return;
                    }
                }
                BestEditForm bef = new BestEditForm(Path.GetFullPath(core.ActiveBestPath));
                bef.ShowDialog(this);
                if (bef.Saved) core.RefreshBestReference();
            }
            else
            {
                Error("还没有准备好，请稍候再试");
            }
        }

        public bool IsShowPSInDots = true;
        private void btnShowPSInDots_Click(object sender, EventArgs e)
        {
            btnShowPSInDots.Checked = !btnShowPSInDots.Checked;
            IsShowPSInDots = btnShowPSInDots.Checked;
        }

        public bool IsBattlePauseNoTimer = false;
        private void btnBattlePauseNoTimer_Click(object sender, EventArgs e)
        {
            btnBattlePauseNoTimer.Checked = !btnBattlePauseNoTimer.Checked;
            IsBattlePauseNoTimer = btnBattlePauseNoTimer.Checked;
        }

        private void btnSoundConfig_Click(object sender, EventArgs e)
        {
            using (SoundConfigForm form = new SoundConfigForm())
            {
                form.ShowDialog(this);
            }
            btnSoundConfig.Checked = SoundConfig.ins.GlobalEnabled;
        }

        public bool IsNonSequentialCheck = true;
        private void btnNonSequentialCheck_Click(object sender, EventArgs e)
        {
            btnNonSequentialCheck.Checked = !btnNonSequentialCheck.Checked;
            IsNonSequentialCheck = btnNonSequentialCheck.Checked;
            SaveNonSequentialCheck();
        }

        private void LoadTransparency()
        {
            string transparencyFile = TimerUserSettings.GetPath("transparency");
            try
            {
                if (File.Exists(transparencyFile))
                {
                    string content = File.ReadAllText(transparencyFile);
                    if (int.TryParse(content, out int value))
                    {
                        transparencyValue = Math.Max(0, Math.Min(100, value));
                    }
                }
            }
            catch { }
            UpdateTransparencyText();
        }

        private void SaveTransparency()
        {
            try
            {
                TimerUserSettings.WriteText("transparency", transparencyValue.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void LoadNonSequentialCheck()
        {
            try
            {
                string path = TimerUserSettings.GetPath("skip_node");
                if (File.Exists(path))
                {
                    string content = File.ReadAllText(path).Trim();
                    IsNonSequentialCheck = content == "1";
                }
            }
            catch (TimerSettingsException) { throw; }
            catch { }
            btnNonSequentialCheck.Checked = IsNonSequentialCheck;
        }

        private void ApplyAutomationOptions()
        {
            if (AutomationArgs.Current.EnableNonSequentialSplits)
            {
                IsNonSequentialCheck = true;
                btnNonSequentialCheck.Checked = true;
            }
        }

        private void SaveNonSequentialCheck()
        {
            try
            {
                TimerUserSettings.WriteText("skip_node", IsNonSequentialCheck ? "1" : "0", new UTF8Encoding(false));
            }
            catch { }
        }

        private void UpdateTransparency()
        {
            // 普通模式只调整背景图；OBS 模式再独立调整非文字框架层。
            // 两种模式都让文字、文字描边和计时数字保持不透明。
            this.Opacity = 1.0;
            rr?.SetBGOpacity(transparencyValue);
            int chromeOpacity = obsWindowStyleSettings != null && obsWindowStyleSettings.Enabled
                ? obsWindowStyleSettings.ChromeOpacity
                : 100;
            rr?.SetChromeOpacity(chromeOpacity);
            LayeredWindowPresenter.SetEnabled(this, obsWindowStyleSettings != null && obsWindowStyleSettings.Enabled);
            if (obsWindowStyleSettings != null && obsWindowStyleSettings.Enabled && Visible)
            {
                PresentObsWindowFrame();
            }
        }

        private void UpdateTransparencyText()
        {
            btnTransparency.Text = "背景透明度 (" + transparencyValue + "%)";
        }

        private void btnTransparency_Click(object sender, EventArgs e)
        {
            // 创建一个简单的输入对话框
            string input = Microsoft.VisualBasic.Interaction.InputBox(
                "请输入背景图透明度 (0-100):\n0 = 背景图完全透明\n100 = 背景图完全不透明\n文字、按钮和计时数字不会变透明",
                "设置背景图透明度",
                transparencyValue.ToString());
            
            if (!string.IsNullOrEmpty(input))
            {
                if (int.TryParse(input, out int value))
                {
                    transparencyValue = Math.Max(0, Math.Min(100, value));
                    UpdateTransparency();
                    UpdateTransparencyText();
                    SaveTransparency();
                }
                else
                {
                    MessageBox.Show("请输入有效的数字 (0-100)", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void btnObsWindowStyleEnabled_Click(object sender, EventArgs e)
        {
            ToggleObsWindowStyleEnabled();
        }

        private void ToggleObsWindowStyleEnabled()
        {
            ObsWindowStyleSettings previous = obsWindowStyleSettings.Clone();
            obsWindowStyleSettings.Enabled = !obsWindowStyleSettings.Enabled;
            obsWindowStyleSettings.Normalize();
            try
            {
                ObsWindowStyleStore.Save(obsWindowStyleSettings);
                obsPresentationFailureHandled = false;
                UpdateTransparency();
                UpdateObsWindowStyleMenu();
            }
            catch (Exception ex)
            {
                obsWindowStyleSettings = previous;
                try { ObsWindowStyleStore.Save(obsWindowStyleSettings); } catch { }
                try { UpdateTransparency(); } catch { }
                UpdateObsWindowStyleMenu();
                Error("无法应用 OBS 窗口采集样式：" + ex.Message);
            }
        }

        private void btnObsWindowStyleHotkey_Click(object sender, EventArgs e)
        {
            Func<Keys, string> validator = ValidateObsWindowStyleHotkey;
            using (Dx9OverlayHotkeyForm dialog = new Dx9OverlayHotkeyForm(
                ObsWindowStyleToggleHotkey,
                validator,
                "配置 OBS 窗口采集样式快捷键"))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                ObsWindowStyleSettings previous = obsWindowStyleSettings.Clone();
                obsWindowStyleSettings.ToggleHotkey = dialog.SelectedHotkey;
                try
                {
                    ObsWindowStyleStore.Save(obsWindowStyleSettings);
                    UpdateObsWindowStyleMenu();
                }
                catch (Exception ex)
                {
                    obsWindowStyleSettings = previous;
                    UpdateObsWindowStyleMenu();
                    Error("无法保存 OBS 窗口采集样式快捷键：" + ex.Message);
                }
            }
        }

        private string ValidateObsWindowStyleHotkey(Keys hotkey)
        {
            string error = Dx9OverlaySettings.ValidateToggleHotkey(hotkey, SoundConfig.ins.ToggleHotkey);
            if (!string.IsNullOrEmpty(error))
            {
                return error;
            }
            Keys coreHotkey = core == null ? Keys.None : core.GetCustomToggleHotkey();
            if (hotkey != Keys.None && hotkey == coreHotkey)
            {
                return "该组合已用于当前内核的独立遮罩开关。";
            }
            return "";
        }

        private void btnObsWindowChromeOpacity_Click(object sender, EventArgs e)
        {
            string input = Microsoft.VisualBasic.Interaction.InputBox(
                "请输入 OBS 窗口框架透明度 (0-100):\n0 = 只保留文字，背景和框架完全透明\n100 = 显示完整背景和框架\n文字、计时数字及文字描边始终保持不透明",
                "设置 OBS 窗口框架透明度",
                obsWindowStyleSettings.ChromeOpacity.ToString());
            if (string.IsNullOrEmpty(input))
            {
                return;
            }

            int value;
            if (!int.TryParse(input, out value))
            {
                MessageBox.Show("请输入有效的数字 (0-100)", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            ObsWindowStyleSettings previous = obsWindowStyleSettings.Clone();
            obsWindowStyleSettings.ChromeOpacity = Math.Max(0, Math.Min(100, value));
            try
            {
                ObsWindowStyleStore.Save(obsWindowStyleSettings);
                UpdateTransparency();
                UpdateObsWindowStyleMenu();
            }
            catch (Exception ex)
            {
                obsWindowStyleSettings = previous;
                try { ObsWindowStyleStore.Save(obsWindowStyleSettings); } catch { }
                try { UpdateTransparency(); } catch { }
                UpdateObsWindowStyleMenu();
                Error("无法保存 OBS 窗口框架透明度：" + ex.Message);
            }
        }

        private void btnObsWindowHelp_Click(object sender, EventArgs e)
        {
            Info(
                "在 OBS 中添加“窗口采集”，选择标题为“自动计时器”的窗口。\n\n" +
                "启用本模式后，框架透明度为 0 时只保留文字；1-99 时保留半透明背景和框架；100 时显示完整界面。完整界面和简版使用同一设置。\n\n" +
                "建议先配置样式开关快捷键。即使按钮和框架已经完全透明，也能用该快捷键恢复普通界面。\n\n" +
                "如需采集右侧独立信息遮罩，请在 PAL98DX9 内核的菜单中启用“OBS 独立遮罩窗口”，然后在 OBS 中单独选择该窗口。",
                "OBS 窗口采集说明");
        }

        private void UpdateObsWindowStyleMenu()
        {
            if (obsWindowStyleSettings == null)
            {
                return;
            }
            if (btnObsWindowStyle != null)
            {
                btnObsWindowStyle.Checked = obsWindowStyleSettings.Enabled;
            }
            if (btnObsWindowStyleEnabled != null)
            {
                btnObsWindowStyleEnabled.Checked = obsWindowStyleSettings.Enabled;
                btnObsWindowStyleEnabled.Text = "启用 OBS 纯文字/透明框架模式";
            }
            if (btnObsWindowStyleHotkey != null)
            {
                btnObsWindowStyleHotkey.Text = "配置样式开关快捷键...（" +
                    Dx9OverlaySettings.FormatToggleHotkey(obsWindowStyleSettings.ToggleHotkey) + "）";
            }
            if (btnObsWindowChromeOpacity != null)
            {
                btnObsWindowChromeOpacity.Text = "框架透明度 (" + obsWindowStyleSettings.ChromeOpacity + "%)...";
            }
        }

        private void PresentObsWindowFrame()
        {
            Bitmap frame = rr == null ? null : rr.GetFrameBitmap();
            if (frame != null)
            {
                LayeredWindowPresenter.Present(this, frame);
            }
        }

        private void DisableObsWindowStyleAfterFailure(Exception ex)
        {
            if (obsPresentationFailureHandled)
            {
                return;
            }
            obsPresentationFailureHandled = true;
            if (obsWindowStyleSettings == null)
            {
                obsWindowStyleSettings = ObsWindowStyleSettings.CreateDefault();
            }
            obsWindowStyleSettings.Enabled = false;
            try { ObsWindowStyleStore.Save(obsWindowStyleSettings); } catch { }
            try
            {
                rr?.SetChromeOpacity(100);
                LayeredWindowPresenter.SetEnabled(this, false);
                Invalidate(true);
            }
            catch { }
            UpdateObsWindowStyleMenu();
            Alert("本机无法启用 OBS 逐像素透明窗口，已安全恢复普通界面：" + ex.Message);
        }
    }

    public class MConfig
    {
        private static MConfig _ins = null;
        private MConfig()
        {
            LoadConfig();
        }
        public static MConfig ins
        {
            get
            {
                if (_ins == null)
                {
                    _ins = new MConfig();
                }
                return _ins;
            }
        }
        public string Title = "";
        public Color MainColor = Color.Lime;
        public Color FasterColor = Color.Lime;
        public Color SlowerColor = Color.Red;
        public string ColorEgg = "";
        public string[] Lucks = new string[] { "" };
        public void LoadConfig(string cfgpath = "config.txt")
        {
            bool userSettings = cfgpath == "config.txt";
            if (userSettings) cfgpath = TimerUserSettings.GetPath(cfgpath);
            string cfgstr = "";
            if (File.Exists(cfgpath))
            {
                Encoding charset = TimerCore.GetFileEncodeType(cfgpath);
                using (FileStream fileStream = new FileStream(cfgpath, FileMode.Open, FileAccess.Read))
                {
                    using (StreamReader streamReader = new StreamReader(fileStream, charset))
                    {
                        cfgstr = streamReader.ReadToEnd().Replace("\r", "");
                    }
                }
            }
            else
            {
                cfgstr = "自动计时器\r\n彩蛋\r\n大吉|小吉";
                TrySaveStartupConfig(cfgpath, cfgstr, userSettings);
            }

            if (cfgstr != "")
            {
                bool isOldCfg = false;
                string[] spli = cfgstr.Split('\n');
                if (spli.Length > 0)
                {
                    this.Title = spli[0];
                }
                if (spli.Length > 4)
                {
                    this.ColorEgg = spli[4];
                    isOldCfg = true;
                }
                if (spli.Length > 5)
                {
                    this.Lucks = spli[5].Split('|');
                    isOldCfg = true;
                }
                if (!isOldCfg)
                {
                    if (spli.Length > 1)
                    {
                        this.ColorEgg = spli[1];
                    }
                    if (spli.Length > 2)
                    {
                        this.Lucks = spli[2].Split('|');
                    }
                }
                else
                {
                    string updatecfgstr = this.Title + "\r\n" + this.ColorEgg + "\r\n";
                    for (int i = 0; i < this.Lucks.Length; ++i)
                    {
                        updatecfgstr += this.Lucks[i];
                        if (i < (this.Lucks.Length - 1))
                        {
                            updatecfgstr += "|";
                        }
                    }
                    TrySaveStartupConfig(cfgpath, updatecfgstr, userSettings);
                }
            }
        }
        private static void TrySaveStartupConfig(string path, string text, bool userSettings)
        {
            // Loading a portable timer must not require write permission.
            // Keep the in-memory/default settings when this directory is read-only.
            try {
                if (userSettings)
                    TimerUserSettings.WriteText("config.txt", text, Encoding.UTF8);
                else File.WriteAllText(path, text, Encoding.UTF8);
            }
            catch (TimerSettingsException) { throw; }
            catch (UnauthorizedAccessException ex) { StartupDependencies.WriteLog("config-write-skipped path=" + Path.GetFullPath(path) + " " + ex.GetType().Name); }
            catch (IOException ex) { StartupDependencies.WriteLog("config-write-skipped path=" + Path.GetFullPath(path) + " " + ex.GetType().Name); }
        }
        private int LuckIdx = -1;
        public string Luck(bool IsReset = false)
        {
            if (IsReset || LuckIdx < 0)
            {
                Random r = new Random(DateTime.Now.Millisecond);
                LuckIdx = r.Next(0, Lucks.Length);
            }
            return Lucks[LuckIdx];
        }
    }
}
