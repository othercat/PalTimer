using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Pal98Timer;

namespace KeyChanger
{
    public partial class MainForm : NoneBoardFormEx
    {
        private const int TIMERCALL = 0x8822;
        private const int TSTAT = 1;
        private const int TEDIT = 2;
        private const int TEXIT = 3;
        private const int TENABLE = 4;
        private const int TDISABLE = 5;
        private const int TBLOCKCTRLENTER = 6;
        private const int TSHOW = 7;
        private readonly bool showKeyboardOnStart;
        private bool wasHardcore;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == TIMERCALL)
            {
                int dt = m.LParam.ToInt32();
                switch (m.WParam.ToInt32())
                {
                    case TSHOW:
                        ShowKeyboard(); m.Result = (IntPtr)1;
                        break;
                    case TSTAT:
                        RefreshHardcoreProtection();
                        m.Result = (IntPtr)(kc.IsEnable ? 1 : 0);
                        break;
                    case TEDIT:
                        OpenSetting();
                        break;
                    case TEXIT:
                        Exit();
                        break;
                    case TENABLE:
                        kc.IsEnable = !RefreshHardcoreProtection();
                        ShowKCEnable();
                        break;
                    case TDISABLE:
                        kc.IsEnable = false;
                        ShowKCEnable();
                        break;
                    case TBLOCKCTRLENTER:
                        bool val = (dt == 1) && !RefreshHardcoreProtection();
                        if (BlockCtrlEnter != val)
                        {
                            BlockCtrlEnter = val;
                            ShowBCEEnable();
                        }
                        break;
                }
            }
        }

        private KeyboardLib _keyboardHook = null;
        private bool IsKeyInEdit = false;
        private KC kc = new KC("");
        private Func<bool> readHardcoreRequested = new Pal98Timer.HardcoreRequestedProcesses().Read;
        private Action<int, int> injectKey = (value, flags) => KeyboardLib.keybd_event(value, KeyboardLib.MapVirtualKey((uint)value, 0), flags, 0);
        private bool RefreshHardcoreProtection()
        {
            if (!readHardcoreRequested()) { wasHardcore = false; return false; }
            kc.IsEnable = false;
            BlockCtrlEnter = OnCtrlDown = OnCtrlDown2 = false;
            if (!wasHardcore) { Array.Clear(KeyStat, 0, KeyStat.Length); _hasmodify = 100; }
            wasHardcore = true;
            return true;
        }
        public int CurrentKeyCode = -1;
        public bool BlockCtrlEnter = false;
        public bool OnCtrlDown = false;
        public bool OnCtrlDown2 = false;
        public MainForm() : this(false) { }
        public MainForm(bool showKeyboard)
        {
            showKeyboardOnStart = showKeyboard;
            _keyboardHook = new KeyboardLib();
            _keyboardHook.InstallHook(this.OnKeyPress);
            ApplyKeyChange();
            InitializeComponent();
            SetFormMoveControl(pbMain);

            ShowKCEnable();
            ShowBCEEnable();
            try
            {
                initForPaint();
            }
            catch (TimerSettingsException) { throw; }
            catch
            { }
            if (imgok)
            {
                thdp = new Thread(new ThreadStart(thdPaint));
                thdp.Start();
            }
        }

        private void thdPaint()
        {
            while (true)
            {
                draw();
                Thread.Sleep(40);
            }
        }
        private void ApplyKeyChange()
        {
            try
            {
                string settingsPath = TimerUserSettings.GetPath("keychange.txt");
                if (File.Exists(settingsPath))
                {
                    string keychangestr = "";
                    using (FileStream fileStream = new FileStream(settingsPath, FileMode.Open, FileAccess.Read))
                    {
                        using (StreamReader streamReader = new StreamReader(fileStream, Encoding.Default))
                        {
                            keychangestr = streamReader.ReadToEnd();
                        }
                    }
                    kc = new KC(keychangestr);
                }
            }
            catch (TimerSettingsException) { throw; }
            catch
            { }
            RefreshHardcoreProtection();
        }
        private Thread thdp = null;
        private Image bg = null;
        private Image act = null;
        private Image si = null;
        private Image arr = null;
        private Graphics g = null;
        private Dictionary<int, Rectangle> lay = null;
        private Dictionary<int, Point> keymid = null;
        private bool imgok = false;
        private bool drawok = false;
        private void initForPaint()
        {
            string normalPath = TimerUserSettings.GetPath("keyboard/normal.png"), activePath = TimerUserSettings.GetPath("keyboard/act.png");
            string metadataPath = TimerUserSettings.GetPath("keyboard/keys.meta"), arrowPath = TimerUserSettings.GetPath("keyboard/arr.png");
            if (File.Exists(normalPath) && File.Exists(activePath) && File.Exists(metadataPath))
            {
                bg = Image.FromFile(normalPath);
                act= Image.FromFile(activePath);
                if (File.Exists(arrowPath))
                {
                    arr = Image.FromFile(arrowPath);
                }
                si = (Image)bg.Clone();
                g = Graphics.FromImage(si);
                OBJ o = null;
                using (FileStream fs = new FileStream(metadataPath, FileMode.Open, FileAccess.Read))
                {
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    {
                        o = new OBJ(sr.ReadToEnd());
                    }
                }
                if (o != null)
                {
                    lay = new Dictionary<int, Rectangle>();
                    keymid = new Dictionary<int, Point>();
                    int xoff = o.GetValue<int>("Xoff");
                    int yoff = o.GetValue<int>("Yoff");
                    OBJ ls = o.GetValue<OBJ>("Layout");
                    for (int i = 0; i < ls.Count; ++i)
                    {
                        OBJ cur = ls.GetValue<OBJ>(i);
                        int key = cur.GetValue<int>("key");
                        if (lay.ContainsKey(key)) continue;
                        lay.Add(key, new Rectangle(cur.GetValue<int>("X")+xoff, cur.GetValue<int>("Y")+yoff, cur.GetValue<int>("W"), cur.GetValue<int>("H")));
                        keymid.Add(key, new Point(xoff+ cur.GetValue<int>("X")+ (int)(cur.GetValue<double>("W")*0.5), yoff + cur.GetValue<int>("Y") + (int)(cur.GetValue<double>("H") * 0.5)));
                    }
                }
                pbMain.Image = si;
                imgok = true;
            }
        }
        private void draw()
        {
            if (!imgok) return;
            if (!this.ShowInTaskbar) return;
            if (_hasmodify<=0) return;
            _hasmodify -= 10;
            _draw();
        }
        private void _draw()
        {
            g.DrawImage(bg, 0, 0);
            Dictionary<int, int> mks = new Dictionary<int, int>();
            for (int key = 0; key < MaxKeyCode; ++key)
            {
                int val = KeyStat[key];
                if (val > 0)
                {
                    _drawOne(key);
                    if (val != key)
                    {
                        mks.Add(key, val);
                    }
                }
            }
            if (mks.Count > 0)
            {
                foreach (KeyValuePair<int, int> kv in mks)
                {
                    _drawOneLink(kv.Key, kv.Value);
                }
            }
            drawok = true;
        }
        private void _drawOne(int ori)
        {
            if (lay.ContainsKey(ori))
            {
                Rectangle rc = lay[ori];
                g.DrawImage(act, rc, rc, GraphicsUnit.Pixel);
                if (ori == 13 && lay.ContainsKey(2013))
                {
                    Rectangle rc13 = lay[2013];
                    g.DrawImage(act, rc13, rc13, GraphicsUnit.Pixel);
                }
            }
        }
        private Pen linkpen = new Pen(Color.Purple, 5);
        private void _drawOneLink(int ori, int tar)
        {
            if (arr != null && keymid.ContainsKey(tar) && keymid.ContainsKey(ori))
            {
                //g.DrawLine(linkpen, keymid[ori], keymid[tar]);
                Point from = keymid[ori];
                Point to = keymid[tar];
                var sg = g.Save();
                g.TranslateTransform(from.X, from.Y);
                g.RotateTransform((float)(Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI));
                g.DrawImage(arr, 0, (int)(0.0D - 0.5D * arr.Height), (float)Math.Sqrt(Math.Pow(to.Y - from.Y, 2) + Math.Pow(to.X - from.X, 2)), arr.Height);
                g.Restore(sg);
            }
        }

        private int _hasmodify = 100;
        private const int MaxKeyCode = 2020;
        private int[] KeyStat = new int[MaxKeyCode];
        private void Push(int ori, int tar)
        {
            /*if (ori != tar)
            {
                Console.WriteLine("DOWN: " + ori + " -> " + tar);
            }
            else
            {
                Console.WriteLine("DOWN: " + ori);
            }*/
            KeyStat[ori] = tar;
            _hasmodify = 100;
        }
        private void Pull(int ori, int tar)
        {
            /*if (ori != tar)
            {
                Console.WriteLine("UP: " + ori + " -> " + tar);
            }
            else
            {
                Console.WriteLine("UP: " + ori);
            }*/
            KeyStat[ori] = 0;
            _hasmodify = 100;
        }
        internal static int PhysicalSource(int vk, int scan, int flags, Dictionary<int, int> bindings)
        {
            // No NumLock: the centre keypad key becomes VK_CLEAR. Prefer an
            // explicit binding in that mode, then accept a legacy binding from the other mode.
            if ((flags & 1) == 0 && scan == 0x4c && (vk == 12 || vk == 101) && !bindings.ContainsKey(vk))
            {
                int alternate = vk == 12 ? 101 : 12;
                if (bindings.ContainsKey(alternate)) return alternate;
            }
            return vk;
        }

        internal static int InjectionFlags(int target, int flags)
        {
            // A missing E0 turns a synthetic arrow into a keypad scan in DirectInput.
            return target >= (int)Keys.Left && target <= (int)Keys.Down ? flags | 1 : flags;
        }

        public void OnKeyPress(KeyboardLib.HookStruct hookStruct, out bool handle)
        {
            handle = false; //预设不拦截任何键 
            // Recheck at the actual swallow/injection boundary, including a
            // helper opened independently or an old settings dialog just saved.
            if (RefreshHardcoreProtection()) {
                int physical = hookStruct.vkCode;
                if (physical == 13 && (hookStruct.flags == 1 || hookStruct.flags == 129)) physical = 1013;
                if (physical >= 0 && physical < KeyStat.Length) {
                    if (hookStruct.flags >= 128) Pull(physical, physical); else Push(physical, physical);
                }
                return; // Visualization only: never swallow or inject input.
            }
            // Never pass our injected arrow back through the mapping table.
            if ((hookStruct.flags & 0x10) != 0 && hookStruct.vkCode >= 37 && hookStruct.vkCode <= 40) return;
            int flag = 0;
            if (hookStruct.flags >= 128)
            {
                //up
                flag = 2;
            }
            else
            {
                //down
            }
            int c = hookStruct.vkCode;
            if (c == 13 && (hookStruct.flags == 1 || hookStruct.flags == 129))
            {
                c = 1013;
            }
            if (!IsKeyInEdit)
            {
                if (kc.IsEnable)
                {
                    c = PhysicalSource(c, hookStruct.scanCode, hookStruct.flags, kc.KeyMap);
                    if (kc.KeyMap.ContainsKey(c))
                    {
                        int v = kc.KeyMap[c];
                        if (flag == 0)
                        {
                            Push(c, v);
                        }
                        else
                        {
                            Pull(c, v);
                        }
                        handle = true;
                        injectKey(v, InjectionFlags(v, flag));
                    }
                    else
                    {
                        if (flag == 0)
                        {
                            Push(c, c);
                        }
                        else
                        {
                            Pull(c, c);
                        }
                        if (((Keys)c) == Keys.Enter && (OnCtrlDown || OnCtrlDown2) && BlockCtrlEnter)
                        {
                            handle = true;
                        }
                    }
                }
                else
                {
                    if (flag == 0)
                    {
                        Push(c, c);
                    }
                    else
                    {
                        Pull(c, c);
                    }
                    if (((Keys)c) == Keys.Enter && (OnCtrlDown || OnCtrlDown2) && BlockCtrlEnter)
                    {
                        handle = true;
                    }
                }
            }
            else
            {
                CurrentKeyCode = c;
            }
            
            switch ((Keys)c)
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
        }

        private void btnExit_Click(object sender, EventArgs e)
        {
            Exit();
        }

        private void btnSetKeys_Click(object sender, EventArgs e)
        {
            OpenSetting();
        }

        private void OpenSetting()
        {
            if (RefreshHardcoreProtection()) { ShowKCEnable(); ShowBCEEnable(); return; }
            if (!IsKeyInEdit)
            {
                IsKeyInEdit = true;
                SettingForm kf = new SettingForm(this);
                kf.ShowDialog(this);
                kf.Dispose();
                ApplyKeyChange();
                ShowKCEnable();
                IsKeyInEdit = false;
            }
        }

        private void ShowKCEnable()
        {
            btnEnable.Checked = kc.IsEnable;
        }
        private void ShowBCEEnable()
        {
            btnBlockCE.Checked = BlockCtrlEnter;
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            if (showKeyboardOnStart) ShowKeyboard(); else this.Hide();
            this.Opacity = 1;
        }
        private void ShowKeyboard()
        {
            ShowInTaskbar = true; Opacity = 1; Show(); WindowState = FormWindowState.Normal; Activate();
        }

        private void Exit()
        {
            _keyboardHook.UninstallHook();
            niMain.Dispose();
            Environment.Exit(0);
        }

        private void niMain_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (this.ShowInTaskbar)
            {
                if (!this.TopMost)
                {
                    this.TopMost = true;
                    this.TopMost = false;
                }
            }
            else
            {
                this.Show();
                this.ShowInTaskbar = true;
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                
                this.Hide();
                this.ShowInTaskbar = false;
                return;
            }
        }

        private void btnEnable_Click(object sender, EventArgs e)
        {
            kc.IsEnable = !RefreshHardcoreProtection() && !kc.IsEnable;
            ShowKCEnable();
        }

        private void btnBlockCE_Click(object sender, EventArgs e)
        {
            BlockCtrlEnter = !RefreshHardcoreProtection() && !BlockCtrlEnter;
            ShowBCEEnable();
        }

        private void tmMain_Tick(object sender, EventArgs e)
        {
            if (RefreshHardcoreProtection()) { ShowKCEnable(); ShowBCEEnable(); }
            if(drawok)
            {
                drawok = false;
                pbMain.Refresh();
            }
        }

        private void btnTop_Click(object sender, EventArgs e)
        {
            this.TopMost = !this.TopMost;
            btnTop.Checked = this.TopMost;
        }

        private void btnHide_Click(object sender, EventArgs e)
        {
            this.Hide();
            this.ShowInTaskbar = false;
        }
    }
}
