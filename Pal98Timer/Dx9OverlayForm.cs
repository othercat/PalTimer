using HFrame.OS;
using System;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Pal98Timer
{
    internal struct Dx9OverlayTimelineEntry
    {
        public readonly bool HasValue;
        public readonly bool IsCurrent;
        public readonly bool IsCompleted;
        public readonly string Name;
        public readonly string Best;
        public readonly string Current;
        public readonly long ComparisonSeconds;

        public Dx9OverlayTimelineEntry(
            string name,
            string best,
            string current,
            long comparisonSeconds,
            bool isCurrent,
            bool isCompleted)
        {
            HasValue = true;
            IsCurrent = isCurrent;
            IsCompleted = isCompleted;
            Name = name ?? "";
            Best = best ?? "";
            Current = current ?? "";
            ComparisonSeconds = comparisonSeconds;
        }
    }

    internal sealed class Dx9OverlaySnapshot
    {
        public readonly IntPtr GameWindowHandle;
        public readonly string FontFamily;
        public readonly string MainTimer;
        public readonly string BattleTimer;
        public readonly string IdleTimer;
        public readonly string Resources;
        public readonly int ManualPauseCount;
        public readonly string ManualPauseTime;
        public readonly string RestartTime;
        public readonly string PauseLabel;
        public readonly Dx9OverlayTimelineEntry TimelineFirst;
        public readonly Dx9OverlayTimelineEntry TimelineSecond;
        public readonly Dx9OverlayTimelineEntry TimelineThird;
        public readonly string State;
        public readonly string TimingModeLabel;
        public readonly string FooterText;
        // Null retains the original three timeline rows and footer cloud ID.
        public readonly string IdentityLine;
        public readonly string HardcoreStatus;
        public readonly string HardcoreDevice;
        public readonly string IntegrityStatus;
        public readonly bool IsAntiCheatPaused;
        public readonly bool IsPaused;

        // Preserve the existing reflection/plug-in constructor shape.
        public Dx9OverlaySnapshot(IntPtr gameWindowHandle, string fontFamily, string mainTimer, string battleTimer,
            string idleTimer, string resources, int manualPauseCount, Dx9OverlayTimelineEntry timelineFirst,
            Dx9OverlayTimelineEntry timelineSecond, Dx9OverlayTimelineEntry timelineThird, string state,
            bool isAntiCheatPaused, bool isPaused, string timingModeLabel, string hardcoreStatus, string hardcoreDevice)
            : this(gameWindowHandle, fontFamily, mainTimer, battleTimer, idleTimer, resources, manualPauseCount,
                timelineFirst, timelineSecond, timelineThird, state, isAntiCheatPaused, isPaused, timingModeLabel, hardcoreStatus, hardcoreDevice, "") { }

        public Dx9OverlaySnapshot(
            IntPtr gameWindowHandle,
            string fontFamily,
            string mainTimer,
            string battleTimer,
            string idleTimer,
            string resources,
            int manualPauseCount,
            Dx9OverlayTimelineEntry timelineFirst,
            Dx9OverlayTimelineEntry timelineSecond,
            Dx9OverlayTimelineEntry timelineThird,
            string state,
            bool isAntiCheatPaused,
            bool isPaused,
            string timingModeLabel = "",
            string hardcoreStatus = "",
            string hardcoreDevice = "",
            string integrityStatus = "")
            : this(gameWindowHandle, fontFamily, mainTimer, battleTimer, idleTimer, resources, manualPauseCount,
                timelineFirst, timelineSecond, timelineThird, state, isAntiCheatPaused, isPaused,
                timingModeLabel, hardcoreStatus, hardcoreDevice, integrityStatus, -1) { }

        public Dx9OverlaySnapshot(
            IntPtr gameWindowHandle, string fontFamily, string mainTimer, string battleTimer,
            string idleTimer, string resources, int manualPauseCount, Dx9OverlayTimelineEntry timelineFirst,
            Dx9OverlayTimelineEntry timelineSecond, Dx9OverlayTimelineEntry timelineThird, string state,
            bool isAntiCheatPaused, bool isPaused, string timingModeLabel, string hardcoreStatus,
            string hardcoreDevice, string integrityStatus, int cloudId)
            : this(gameWindowHandle, fontFamily, mainTimer, battleTimer, idleTimer, resources, manualPauseCount,
                timelineFirst, timelineSecond, timelineThird, state, isAntiCheatPaused, isPaused,
                timingModeLabel, hardcoreStatus, hardcoreDevice, integrityStatus, cloudId, "") { }

        public Dx9OverlaySnapshot(
            IntPtr gameWindowHandle, string fontFamily, string mainTimer, string battleTimer,
            string idleTimer, string resources, int manualPauseCount, Dx9OverlayTimelineEntry timelineFirst,
            Dx9OverlayTimelineEntry timelineSecond, Dx9OverlayTimelineEntry timelineThird, string state,
            bool isAntiCheatPaused, bool isPaused, string timingModeLabel, string hardcoreStatus,
            string hardcoreDevice, string integrityStatus, int cloudId, string pluginText)
            : this(gameWindowHandle, fontFamily, mainTimer, battleTimer, idleTimer, resources, manualPauseCount,
                timelineFirst, timelineSecond, timelineThird, state, isAntiCheatPaused, isPaused, timingModeLabel,
                hardcoreStatus, hardcoreDevice, integrityStatus, cloudId, pluginText, null) { }

        public Dx9OverlaySnapshot(
            IntPtr gameWindowHandle, string fontFamily, string mainTimer, string battleTimer,
            string idleTimer, string resources, int manualPauseCount, Dx9OverlayTimelineEntry timelineFirst,
            Dx9OverlayTimelineEntry timelineSecond, Dx9OverlayTimelineEntry timelineThird, string state,
            bool isAntiCheatPaused, bool isPaused, string timingModeLabel, string hardcoreStatus,
            string hardcoreDevice, string integrityStatus, int cloudId, string pluginText, string identityLine)
            : this(gameWindowHandle, fontFamily, mainTimer, battleTimer, idleTimer, resources, manualPauseCount,
                timelineFirst, timelineSecond, timelineThird, state, isAntiCheatPaused, isPaused, timingModeLabel,
                hardcoreStatus, hardcoreDevice, integrityStatus, cloudId, pluginText, identityLine, "00:00:00") { }

        public Dx9OverlaySnapshot(
            IntPtr gameWindowHandle, string fontFamily, string mainTimer, string battleTimer,
            string idleTimer, string resources, int manualPauseCount, Dx9OverlayTimelineEntry timelineFirst,
            Dx9OverlayTimelineEntry timelineSecond, Dx9OverlayTimelineEntry timelineThird, string state,
            bool isAntiCheatPaused, bool isPaused, string timingModeLabel, string hardcoreStatus,
            string hardcoreDevice, string integrityStatus, int cloudId, string pluginText, string identityLine,
            string manualPauseTime)
        {
            GameWindowHandle = gameWindowHandle;
            FontFamily = fontFamily ?? "SimSun";
            MainTimer = mainTimer ?? "";
            BattleTimer = battleTimer ?? "";
            IdleTimer = idleTimer ?? "";
            Resources = resources ?? "";
            ManualPauseCount = Math.Max(0, manualPauseCount);
            TimelineFirst = timelineFirst;
            TimelineSecond = timelineSecond;
            TimelineThird = timelineThird;
            State = state ?? "";
            ManualPauseTime = manualPauseTime;
            PauseLabel = "暂停 " + manualPauseCount + " 次";
            RestartTime = IdleTimer.Length == 0 ? "00:00:00.00" : IdleTimer;
            TimingModeLabel = (timingModeLabel ?? "").Trim();
            IdentityLine = identityLine;
            // BR plug-ins may pad their main-window output with full-width spaces.
            // Use their cached display value without introducing another Flush/read.
            StringBuilder footer = new StringBuilder((pluginText ?? "").Trim());
            if (cloudId >= 0 && identityLine == null)
            {
                if (footer.Length != 0) footer.Append(' ');
                footer.Append("云ID:").Append(cloudId.ToString(CultureInfo.InvariantCulture));
            }
            if (TimingModeLabel.Length != 0)
            {
                if (footer.Length != 0) footer.Append(' ');
                footer.Append(TimingModeLabel);
            }
            FooterText = footer.ToString();
            HardcoreStatus = hardcoreStatus ?? "";
            HardcoreDevice = hardcoreDevice ?? "";
            IntegrityStatus = integrityStatus ?? "";
            IsAntiCheatPaused = isAntiCheatPaused;
            IsPaused = isPaused;
        }
    }

    internal static class Dx9OverlaySettings
    {
        internal static string ConfigFileName { get { return TimerUserSettings.GetPath("dx9_overlay"); } }
        internal static string LayoutConfigFileName { get { return TimerUserSettings.GetPath("dx9_overlay_layout"); } }

        public static bool LoadEnabled()
        {
            try
            {
                if (!File.Exists(ConfigFileName))
                {
                    return false;
                }

                return File.ReadAllText(ConfigFileName, Encoding.UTF8).Trim() == "1";
            }
            catch
            {
                return false;
            }
        }

        public static void SaveEnabled(bool enabled)
        {
            TimerUserSettings.WriteText("dx9_overlay", enabled ? "1" : "0", new UTF8Encoding(false));
        }

        public static Dx9OverlayLayoutSettings LoadLayout()
        { return LoadLayout("dx9_overlay_layout"); }

        internal static Dx9OverlayLayoutSettings LoadLayout(string settingsName)
        {
            string layoutPath = TimerUserSettings.GetPath(settingsName);
            Dx9OverlayLayoutSettings result = Dx9OverlayLayoutSettings.CreateDefault();
            bool hasWindowLeft = false;
            bool hasWindowTop = false;
            try
            {
                if (!File.Exists(layoutPath))
                {
                    return result;
                }

                string[] lines = File.ReadAllLines(layoutPath, Encoding.UTF8);
                foreach (string rawLine in lines)
                {
                    int separator = rawLine.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }

                    string key = rawLine.Substring(0, separator).Trim();
                    string value = rawLine.Substring(separator + 1).Trim();
                    float number;
                    int integer;
                    switch (key)
                    {
                        case "position_x":
                            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) result.PositionX = number;
                            break;
                        case "position_y":
                            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) result.PositionY = number;
                            break;
                        case "scale":
                            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) result.Scale = number;
                            break;
                        case "font_family":
                            result.FontFamily = value;
                            break;
                        case "font_size":
                            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) result.FontSize = number;
                            break;
                        case "font_style":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer)) result.FontStyle = (FontStyle)integer;
                            break;
                        case "font_color":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer)) result.FontColorArgb = integer;
                            break;
                        case "toggle_hotkey":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer)) result.ToggleHotkey = (Keys)integer;
                            break;
                        case "capture_window":
                            result.CaptureWindow = value != "0";
                            break;
                        case "window_left":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer))
                            {
                                result.WindowLeft = integer;
                                hasWindowLeft = true;
                            }
                            break;
                        case "window_top":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer))
                            {
                                result.WindowTop = integer;
                                hasWindowTop = true;
                            }
                            break;
                    }
                }
            }
            catch
            {
                return Dx9OverlayLayoutSettings.CreateDefault();
            }

            result.HasWindowPosition = hasWindowLeft && hasWindowTop;
            result.Normalize();
            return result;
        }

        public static void SaveLayout(Dx9OverlayLayoutSettings settings)
        { SaveLayout(settings, "dx9_overlay_layout"); }

        internal static void SaveLayout(Dx9OverlayLayoutSettings settings, string settingsName)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            Dx9OverlayLayoutSettings value = settings.Clone();
            value.Normalize();
            string family = (value.FontFamily ?? "").Replace("\r", "").Replace("\n", "");
            StringBuilder text = new StringBuilder();
            text.AppendLine("version=3");
            text.AppendLine("capture_window=" + (value.CaptureWindow ? "1" : "0"));
            text.AppendLine("position_x=" + value.PositionX.ToString("0.0000", CultureInfo.InvariantCulture));
            text.AppendLine("position_y=" + value.PositionY.ToString("0.0000", CultureInfo.InvariantCulture));
            text.AppendLine("scale=" + value.Scale.ToString("0.0000", CultureInfo.InvariantCulture));
            text.AppendLine("font_family=" + family);
            text.AppendLine("font_size=" + value.FontSize.ToString("0.00", CultureInfo.InvariantCulture));
            text.AppendLine("font_style=" + ((int)value.FontStyle).ToString(CultureInfo.InvariantCulture));
            text.AppendLine("font_color=" + value.FontColorArgb.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("toggle_hotkey=" + ((int)value.ToggleHotkey).ToString(CultureInfo.InvariantCulture));
            if (value.HasWindowPosition)
            {
                text.AppendLine("window_left=" + value.WindowLeft.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("window_top=" + value.WindowTop.ToString(CultureInfo.InvariantCulture));
            }
            TimerUserSettings.WriteText(settingsName, text.ToString(), new UTF8Encoding(false));
        }

        public static string ValidateToggleHotkey(Keys hotkey, Keys soundToggleHotkey)
        {
            if (hotkey == Keys.None)
            {
                return "";
            }

            Keys keyCode = hotkey & Keys.KeyCode;
            Keys modifiers = hotkey & Keys.Modifiers;
            if (keyCode >= Keys.F1 && keyCode <= Keys.F12)
            {
                return "F1-F12 已由常规计时器功能保留。";
            }
            if (keyCode == Keys.Enter && (modifiers & Keys.Control) == Keys.Control)
            {
                return "Ctrl+Enter 已由计时器功能保留。";
            }
            if (modifiers == Keys.None)
            {
                return "请至少配合 Ctrl、Shift 或 Alt 使用，避免占用游戏按键。";
            }
            if (soundToggleHotkey != Keys.None && hotkey == soundToggleHotkey)
            {
                return "该组合已用于节点音效开关。";
            }
            return "";
        }

        public static string FormatToggleHotkey(Keys hotkey)
        {
            if (hotkey == Keys.None)
            {
                return "未设置";
            }

            StringBuilder text = new StringBuilder();
            Keys modifiers = hotkey & Keys.Modifiers;
            if ((modifiers & Keys.Control) == Keys.Control) text.Append("Ctrl+");
            if ((modifiers & Keys.Shift) == Keys.Shift) text.Append("Shift+");
            if ((modifiers & Keys.Alt) == Keys.Alt) text.Append("Alt+");
            text.Append((hotkey & Keys.KeyCode).ToString());
            return text.ToString();
        }
    }

    internal sealed class Dx9OverlayLayoutSettings
    {
        internal const float MinimumScale = 0.50F;
        internal const float MaximumScale = 2.00F;
        internal const float MinimumFontSize = 6.00F;
        internal const float MaximumFontSize = 18.00F;
        internal const float DefaultFontSize = 9.00F;

        public float PositionX;
        public float PositionY;
        public float Scale;
        public string FontFamily;
        public float FontSize;
        public FontStyle FontStyle;
        public int FontColorArgb;
        public Keys ToggleHotkey;
        public bool CaptureWindow;
        public bool HasWindowPosition;
        public int WindowLeft;
        public int WindowTop;

        public static Dx9OverlayLayoutSettings CreateDefault()
        {
            return new Dx9OverlayLayoutSettings
            {
                PositionX = 1.0F,
                PositionY = 1.0F,
                Scale = 1.0F,
                FontFamily = "",
                FontSize = DefaultFontSize,
                FontStyle = FontStyle.Regular,
                FontColorArgb = 0,
                ToggleHotkey = Keys.None,
                CaptureWindow = true,
                HasWindowPosition = false,
                WindowLeft = 0,
                WindowTop = 0,
            };
        }

        public Dx9OverlayLayoutSettings Clone()
        {
            return new Dx9OverlayLayoutSettings
            {
                PositionX = PositionX,
                PositionY = PositionY,
                Scale = Scale,
                FontFamily = FontFamily,
                FontSize = FontSize,
                FontStyle = FontStyle,
                FontColorArgb = FontColorArgb,
                ToggleHotkey = ToggleHotkey,
                CaptureWindow = CaptureWindow,
                HasWindowPosition = HasWindowPosition,
                WindowLeft = WindowLeft,
                WindowTop = WindowTop,
            };
        }

        public void Normalize()
        {
            PositionX = Clamp(PositionX, 0.0F, 1.0F);
            PositionY = Clamp(PositionY, 0.0F, 1.0F);
            Scale = Clamp(Scale, MinimumScale, MaximumScale);
            FontSize = Clamp(FontSize, MinimumFontSize, MaximumFontSize);
            FontFamily = (FontFamily ?? "").Trim();
            FontStyle &= FontStyle.Bold | FontStyle.Italic;
            if (FontColorArgb != 0)
            {
                Color color = Color.FromArgb(FontColorArgb);
                FontColorArgb = Color.FromArgb(255, color.R, color.G, color.B).ToArgb();
            }
        }

        private static float Clamp(float value, float minimum, float maximum)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return minimum;
            }
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }

    internal sealed class Dx9OverlayHotkeyForm : Form
    {
        private readonly TextBox HotkeyTextBox;
        private readonly Label ValidationLabel;
        private readonly Func<Keys, string> Validator;

        public Keys SelectedHotkey { get; private set; }

        public Dx9OverlayHotkeyForm(Keys currentHotkey, Func<Keys, string> validator)
            : this(currentHotkey, validator, "配置 OBS 独立遮罩快捷键")
        {
        }

        public Dx9OverlayHotkeyForm(Keys currentHotkey, Func<Keys, string> validator, string windowTitle)
        {
            Validator = validator ?? throw new ArgumentNullException("validator");
            SelectedHotkey = currentHotkey;

            Text = string.IsNullOrEmpty(windowTitle) ? "配置快捷键" : windowTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(430, 162);

            Label instructionLabel = new Label();
            instructionLabel.AutoSize = true;
            instructionLabel.Location = new Point(14, 14);
            instructionLabel.Text = "在下方按下组合键。必须包含 Ctrl、Shift 或 Alt，且不能使用 F1-F12。";

            HotkeyTextBox = new TextBox();
            HotkeyTextBox.Location = new Point(17, 42);
            HotkeyTextBox.Size = new Size(280, 23);
            HotkeyTextBox.ReadOnly = true;
            HotkeyTextBox.Text = Dx9OverlaySettings.FormatToggleHotkey(SelectedHotkey);
            HotkeyTextBox.KeyDown += HotkeyTextBox_KeyDown;

            Button clearButton = new Button();
            clearButton.Location = new Point(307, 40);
            clearButton.Size = new Size(105, 27);
            clearButton.Text = "清除快捷键";
            clearButton.Click += delegate {
                SelectedHotkey = Keys.None;
                HotkeyTextBox.Text = Dx9OverlaySettings.FormatToggleHotkey(SelectedHotkey);
                ValidationLabel.Text = "";
                HotkeyTextBox.Focus();
            };

            ValidationLabel = new Label();
            ValidationLabel.AutoEllipsis = true;
            ValidationLabel.ForeColor = Color.Firebrick;
            ValidationLabel.Location = new Point(17, 73);
            ValidationLabel.Size = new Size(395, 32);

            Button okButton = new Button();
            okButton.Location = new Point(245, 121);
            okButton.Size = new Size(80, 28);
            okButton.Text = "确定";
            okButton.Click += OkButton_Click;

            Button cancelButton = new Button();
            cancelButton.DialogResult = DialogResult.Cancel;
            cancelButton.Location = new Point(332, 121);
            cancelButton.Size = new Size(80, 28);
            cancelButton.Text = "取消";

            Controls.Add(instructionLabel);
            Controls.Add(HotkeyTextBox);
            Controls.Add(clearButton);
            Controls.Add(ValidationLabel);
            Controls.Add(okButton);
            Controls.Add(cancelButton);
            AcceptButton = okButton;
            CancelButton = cancelButton;
            Shown += delegate { HotkeyTextBox.Focus(); };
        }

        private void HotkeyTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (IsModifierKey(e.KeyCode))
            {
                return;
            }

            SelectedHotkey = e.KeyData;
            HotkeyTextBox.Text = Dx9OverlaySettings.FormatToggleHotkey(SelectedHotkey);
            ValidationLabel.Text = Validator(SelectedHotkey);
        }

        private void OkButton_Click(object sender, EventArgs e)
        {
            string error = Validator(SelectedHotkey);
            if (!string.IsNullOrEmpty(error))
            {
                ValidationLabel.Text = error;
                HotkeyTextBox.Focus();
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        private static bool IsModifierKey(Keys key)
        {
            return key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey ||
                key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey ||
                key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu;
        }
    }

    internal sealed class Dx9OverlayForm : Form
    {
        internal const string ObsWindowTitle = "仙剑98自动计时器 - OBS独立遮罩";
        private const int RefreshIntervalMilliseconds = 100;
        private const float MinimumWidthLogicalPixels = 200.0F;
        private float OverlayWidthLogicalPixels = MinimumWidthLogicalPixels;
        private float timeColumn = 72.0F;
        private float mainWidth = 158.0F;
        private string measuredRows;
        private const int WM_NCHITTEST = 0x0084;
        private const int HTTRANSPARENT = -1;
        private const int WS_EX_APPWINDOW = 0x00040000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const float DefaultSmallFontLogicalPoints = 9.0F;
        private const float DefaultTimerFontLogicalPoints = 20.0F;
        private const float ResizeHandleLogicalPixels = 16.0F;
        private const float EditHeaderLogicalPixels = 22.0F;

        private static readonly Color TransparentColor = Color.Magenta;
        private readonly Func<Dx9OverlaySnapshot> SnapshotProvider;
        private readonly Timer RefreshTimer;
        private Dx9OverlaySnapshot CurrentSnapshot;
        private Dx9OverlayLayoutSettings LayoutSettings;
        private Rectangle CurrentMovementBounds = Rectangle.Empty;
        private Rectangle LastGameAnchor = Rectangle.Empty;
        private float CurrentAutomaticScale = 1.0F;
        private float CurrentScale = 1.0F;
        private bool EditMode;
        private bool nativeMove;
        private bool Dragging;
        private bool Resizing;
        private Point DragStartScreen;
        private Rectangle DragStartBounds;
        public event EventHandler EditModeChanged;
        public event Action<Exception> LayoutSaveFailed;
        private readonly Action<Dx9OverlayLayoutSettings> saveLayout;

        public Dx9OverlayForm(Func<Dx9OverlaySnapshot> snapshotProvider)
            : this(snapshotProvider, Dx9OverlaySettings.LoadLayout())
        {
        }

        internal Dx9OverlayForm(
            Func<Dx9OverlaySnapshot> snapshotProvider,
            Dx9OverlayLayoutSettings layoutSettings)
            : this(snapshotProvider, layoutSettings, Dx9OverlaySettings.SaveLayout) { }

        internal Dx9OverlayForm(Func<Dx9OverlaySnapshot> snapshotProvider,
            Dx9OverlayLayoutSettings layoutSettings, Action<Dx9OverlayLayoutSettings> saveLayout)
        {
            if (snapshotProvider == null)
            {
                throw new ArgumentNullException("snapshotProvider");
            }

            SnapshotProvider = snapshotProvider;
            this.saveLayout = saveLayout ?? throw new ArgumentNullException("saveLayout");
            LayoutSettings = layoutSettings == null ? Dx9OverlayLayoutSettings.CreateDefault() : layoutSettings.Clone();
            LayoutSettings.Normalize();
            AutoScaleMode = AutoScaleMode.None;
            Text = ObsWindowTitle;
            BackColor = TransparentColor;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            ApplyWindowStyle();
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            RefreshTimer = new Timer();
            RefreshTimer.Interval = RefreshIntervalMilliseconds;
            RefreshTimer.Tick += RefreshTimer_Tick;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                if (LayoutSettings != null && LayoutSettings.CaptureWindow)
                    cp.ExStyle |= WS_EX_APPWINDOW;
                else if (!EditMode)
                    cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        internal bool CaptureWindow => LayoutSettings.CaptureWindow;

        private void ApplyWindowStyle()
        {
            // The ordinary unowned, opaque top-level window is enumerable by
            // capture tools. Magenta is the source's removable colour key.
            TransparencyKey = CaptureWindow ? Color.Empty : TransparentColor;
            AllowTransparency = !CaptureWindow;
            FormBorderStyle = CaptureWindow ? FormBorderStyle.FixedSingle : FormBorderStyle.None;
            MaximizeBox = false;
            TopMost = !CaptureWindow;
        }

        internal void LoadLayout(Dx9OverlayLayoutSettings layout)
        {
            bool previousMode = CaptureWindow;
            if (EditMode) EndEditMode();
            LayoutSettings = layout.Clone();
            if (previousMode != CaptureWindow) { ApplyWindowStyle(); UpdateStyles(); }
            LastGameAnchor = Rectangle.Empty;
            RefreshOverlay();
        }

        internal void SetCaptureWindow(bool enabled)
        {
            if (enabled == CaptureWindow) return;
            var updated = LayoutSettings.Clone();
            updated.CaptureWindow = enabled;
            saveLayout(updated);
            LayoutSettings = updated;
            ApplyWindowStyle();
            UpdateStyles();
            RefreshOverlay();
        }

        protected override void OnResizeBegin(EventArgs e)
        {
            nativeMove = CaptureWindow;
            base.OnResizeBegin(e);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (!nativeMove) return;
            nativeMove = false;
            UpdateNormalizedPosition();
            SaveLayoutAfterInteraction();
        }

        public bool IsInEditMode
        {
            get { return EditMode; }
        }

        public string ConfiguredFontFamily
        {
            get { return LayoutSettings.FontFamily; }
        }

        public float ConfiguredFontSize
        {
            get { return LayoutSettings.FontSize; }
        }

        public FontStyle ConfiguredFontStyle
        {
            get { return LayoutSettings.FontStyle; }
        }

        public int ConfiguredFontColorArgb
        {
            get { return LayoutSettings.FontColorArgb; }
        }

        public Keys ConfiguredToggleHotkey
        {
            get { return LayoutSettings.ToggleHotkey; }
        }

        public void Start()
        {
            RefreshTimer.Start();
            RefreshOverlay();
        }

        public void Stop()
        {
            RefreshTimer.Stop();
            if (Visible)
            {
                Hide();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                RefreshTimer.Stop();
                RefreshTimer.Tick -= RefreshTimer_Tick;
                RefreshTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            if (LayoutSettings != null && !CaptureWindow && !EditMode && m.Msg == WM_NCHITTEST)
            {
                m.Result = new IntPtr(HTTRANSPARENT);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Dx9OverlaySnapshot snapshot = CurrentSnapshot;
            if (snapshot == null)
            {
                return;
            }

            float scale = GetScaleFactor();
            float margin = Math.Max(2.0F, 7.0F * scale - 3.0F);
            float editHeaderHeight = EditMode ? EditHeaderLogicalPixels * scale : 0.0F;
            float timerHeight = GetTimerHeightLogicalPixels() * scale;
            float infoHeight = GetInfoHeightLogicalPixels() * scale;
            int lines = RowCount();
            float rowGap = Math.Max(0f, (ClientSize.Height - editHeaderHeight - 16f * scale -
                timerHeight - infoHeight * lines) / lines);
            float contentWidth = Math.Max(1.0F, ClientSize.Width - margin * 2);
            RectangleF timerRect = new RectangleF(margin, editHeaderHeight + 7f*scale,
                Math.Min(contentWidth * .72f, mainWidth*scale), timerHeight);

            if (EditMode)
            {
                using (SolidBrush editBackground = new SolidBrush(Color.FromArgb(48, 50, 48)))
                using (Pen editBorder = new Pen(Color.FromArgb(184, 169, 122), Math.Max(1.0F, scale)))
                using (SolidBrush resizeHandle = new SolidBrush(Color.FromArgb(184, 169, 122)))
                {
                    e.Graphics.FillRectangle(editBackground, ClientRectangle);
                    e.Graphics.DrawRectangle(editBorder, 0, 0, Math.Max(0, ClientSize.Width - 1), Math.Max(0, ClientSize.Height - 1));
                    Rectangle handle = GetResizeHandleRectangle();
                    e.Graphics.FillRectangle(resizeHandle, handle);
                }
            }

            // Color-key transparency and antialiasing create magenta fringes around text.
            // Single-bit glyph edges keep the transparent overlay neutral and readable.
            e.Graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            string fontFamily = string.IsNullOrEmpty(LayoutSettings.FontFamily) ? snapshot.FontFamily : LayoutSettings.FontFamily;
            bool hasCustomFontColor = LayoutSettings.FontColorArgb != 0;
            Color primaryColor = hasCustomFontColor ? Color.FromArgb(LayoutSettings.FontColorArgb) : Color.FromArgb(226, 226, 216);
            Color secondaryColor = hasCustomFontColor ? DimColor(primaryColor, 0.72F) : Color.FromArgb(166, 176, 172);
            Color runningColor = hasCustomFontColor ? primaryColor : Color.FromArgb(190, 207, 187);
            Color currentColor = hasCustomFontColor ? primaryColor : Color.FromArgb(205, 185, 128);
            using (Font smallFont = new Font(fontFamily, LayoutSettings.FontSize * scale, LayoutSettings.FontStyle, GraphicsUnit.Point))
            using (Font timerFont = new Font(fontFamily, GetTimerFontLogicalPoints() * scale, LayoutSettings.FontStyle, GraphicsUnit.Point))
            using (SolidBrush primaryBrush = new SolidBrush(primaryColor))
            using (SolidBrush secondaryBrush = new SolidBrush(secondaryColor))
            using (SolidBrush runningBrush = new SolidBrush(runningColor))
            using (SolidBrush currentBrush = new SolidBrush(currentColor))
            using (SolidBrush fasterBrush = new SolidBrush(Color.FromArgb(125, 164, 137)))
            using (SolidBrush slowerBrush = new SolidBrush(Color.FromArgb(180, 121, 116)))
            using (SolidBrush pauseBrush = new SolidBrush(hasCustomFontColor ? primaryColor : Color.Turquoise))
            using (SolidBrush shadowBrush = new SolidBrush(Color.Black))
            using (StringFormat rightFormat = new StringFormat())
            {
                rightFormat.Alignment = StringAlignment.Far;
                rightFormat.LineAlignment = StringAlignment.Near;
                rightFormat.Trimming = StringTrimming.EllipsisCharacter;
                rightFormat.FormatFlags = StringFormatFlags.NoWrap;

                SolidBrush timerBrush = snapshot.IsAntiCheatPaused ? slowerBrush : (snapshot.IsPaused ? currentBrush : runningBrush);
                using (var left = new StringFormat(rightFormat) { Alignment = StringAlignment.Near })
                using (var center = new StringFormat(rightFormat) { Alignment = StringAlignment.Center })
                {
                    DrawOutlinedText(e.Graphics, snapshot.MainTimer, timerFont, timerBrush, shadowBrush, timerRect, left, scale);
                    var status = new RectangleF(timerRect.Right, timerRect.Y+(timerHeight-infoHeight)/2,
                        contentWidth - timerRect.Width, infoHeight);
                    DrawOutlinedText(e.Graphics, snapshot.State, smallFont, snapshot.IsAntiCheatPaused ? slowerBrush : currentBrush, shadowBrush, status, rightFormat, scale);
                    var resources = new RectangleF(margin, timerRect.Bottom + rowGap, contentWidth, infoHeight);
                    DrawOutlinedText(e.Graphics, snapshot.Resources, smallFont, primaryBrush, shadowBrush, resources, center, scale);

                    // Labels and values share the same three cells. Leave the
                    // widest cell for the restart clock with hundredths.
                    float top = resources.Bottom + rowGap;
                    float middleWidth = contentWidth * .39f;
                    float firstWidth = contentWidth * .27f;
                    for (int i = 0; i < 3; i++)
                    {
                        var cell = new RectangleF(margin + (i == 0 ? 0 : i == 1 ? firstWidth : firstWidth + middleWidth),
                            top, i == 0 ? firstWidth : i == 1 ? middleWidth : contentWidth-firstWidth-middleWidth, infoHeight);
                        string label = i == 0 ? "战斗" : i == 1 ? (snapshot.IdentityLine == null ? "重开" : "空闲") : snapshot.PauseLabel;
                        string value = i == 0 ? snapshot.BattleTimer : i == 1 ? snapshot.RestartTime : snapshot.ManualPauseTime;
                        var align = i == 0 ? left : i == 1 ? center : rightFormat;
                        DrawOutlinedText(e.Graphics, label, smallFont, i == 2 ? pauseBrush : secondaryBrush, shadowBrush, cell, align, scale);
                        cell.Y += infoHeight + rowGap;
                        DrawOutlinedText(e.Graphics, value, smallFont, i == 2 ? pauseBrush : primaryBrush, shadowBrush, cell, align, scale);
                    }
                }

                float y = timerRect.Bottom + rowGap + 3 * (infoHeight + rowGap);
                RectangleF row = new RectangleF(margin, y, contentWidth, infoHeight);
                DrawTimelineEntry(e.Graphics, snapshot.TimelineFirst, smallFont, primaryBrush, secondaryBrush, currentBrush, fasterBrush, slowerBrush, shadowBrush, rightFormat, margin, y, contentWidth, infoHeight, scale);
                y += infoHeight + rowGap;
                DrawTimelineEntry(e.Graphics, snapshot.TimelineSecond, smallFont, primaryBrush, secondaryBrush, currentBrush, fasterBrush, slowerBrush, shadowBrush, rightFormat, margin, y, contentWidth, infoHeight, scale);
                if (snapshot.IdentityLine != null)
                {
                    y += infoHeight + rowGap;
                    row.Y = y;
                    DrawOutlinedText(e.Graphics, snapshot.IdentityLine, smallFont, primaryBrush, shadowBrush, row, rightFormat, scale);
                }
                y += infoHeight + rowGap;
                row.Y = y;
                DrawOutlinedText(e.Graphics, snapshot.FooterText, smallFont, primaryBrush, shadowBrush, row, rightFormat, scale);

                if (snapshot.HardcoreStatus.Length != 0)
                {
                    y += infoHeight + rowGap;
                    row = new RectangleF(margin, y, contentWidth, infoHeight);
                    DrawOutlinedText(e.Graphics, snapshot.HardcoreStatus, smallFont, primaryBrush, shadowBrush, row, rightFormat, scale);
                    y += infoHeight + rowGap;
                    row = new RectangleF(margin, y, contentWidth, infoHeight);
                    DrawOutlinedText(e.Graphics, snapshot.HardcoreDevice, smallFont, primaryBrush, shadowBrush, row, rightFormat, scale);
                }

                if (snapshot.IntegrityStatus.Length != 0)
                {
                    y += infoHeight + rowGap;
                    row = new RectangleF(margin, y, contentWidth, GetIntegrityRows(snapshot.IntegrityStatus) * (infoHeight + rowGap));
                    using (var integrityFormat = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Near })
                        DrawOutlinedText(e.Graphics, snapshot.IntegrityStatus, smallFont, currentBrush, shadowBrush, row, integrityFormat, scale);
                }

                if (EditMode)
                {
                    using (StringFormat leftFormat = new StringFormat())
                    {
                        leftFormat.Alignment = StringAlignment.Near;
                        leftFormat.LineAlignment = StringAlignment.Near;
                        leftFormat.FormatFlags = StringFormatFlags.NoWrap;
                        RectangleF editHint = new RectangleF(margin, 2.0F * scale, contentWidth, EditHeaderLogicalPixels * scale);
                        DrawOutlinedText(e.Graphics, "拖动移动  右下角缩放  右键完成", smallFont, currentBrush, shadowBrush, editHint, leftFormat, scale);
                    }
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!EditMode)
            {
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                EndEditMode();
                return;
            }
            if (e.Button != MouseButtons.Left || CurrentMovementBounds.IsEmpty)
            {
                return;
            }

            Dragging = true;
            Resizing = GetResizeHandleRectangle().Contains(e.Location);
            DragStartScreen = MousePosition;
            DragStartBounds = Bounds;
            Capture = true;
            Cursor = Resizing ? Cursors.SizeNWSE : Cursors.SizeAll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!EditMode)
            {
                return;
            }
            if (!Dragging)
            {
                Cursor = GetResizeHandleRectangle().Contains(e.Location) ? Cursors.SizeNWSE : Cursors.SizeAll;
                return;
            }

            Point mouse = MousePosition;
            int deltaX = mouse.X - DragStartScreen.X;
            int deltaY = mouse.Y - DragStartScreen.Y;
            if (Resizing)
            {
                ResizeFromDrag(deltaX, deltaY);
            }
            else
            {
                MoveFromDrag(deltaX, deltaY);
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!Dragging || e.Button != MouseButtons.Left)
            {
                return;
            }

            Dragging = false;
            Resizing = false;
            Capture = false;
            SaveLayoutAfterInteraction();
        }

        public bool BeginEditMode()
        {
            if (EditMode)
            {
                return Visible;
            }

            EditMode = true;
            if (!CaptureWindow) RecreateHandle();
            RefreshOverlay();
            if (!Visible)
            {
                EditMode = false;
                if (!CaptureWindow) RecreateHandle();
                OnEditModeChanged();
                return false;
            }

            OnEditModeChanged();
            Invalidate();
            return true;
        }

        public void EndEditMode()
        {
            if (!EditMode)
            {
                return;
            }

            Dragging = false;
            Resizing = false;
            Capture = false;
            SaveLayoutAfterInteraction();
            EditMode = false;
            if (!CaptureWindow) RecreateHandle();
            RefreshOverlay();
            OnEditModeChanged();
        }

        public void ApplyFont(string family, float size, FontStyle style)
        {
            Dx9OverlayLayoutSettings previous = LayoutSettings.Clone();
            LayoutSettings.FontFamily = family ?? "";
            LayoutSettings.FontSize = size;
            LayoutSettings.FontStyle = style;
            LayoutSettings.Normalize();
            try
            {
                saveLayout(LayoutSettings);
            }
            catch
            {
                LayoutSettings = previous;
                throw;
            }
            RefreshOverlay();
        }

        public void ApplyFontColor(Color color)
        {
            if (color.R == TransparentColor.R && color.G == TransparentColor.G && color.B == TransparentColor.B)
            {
                throw new ArgumentException("洋红色用于叠加窗口透明色键，不能作为字体颜色。", "color");
            }

            Dx9OverlayLayoutSettings previous = LayoutSettings.Clone();
            LayoutSettings.FontColorArgb = Color.FromArgb(255, color.R, color.G, color.B).ToArgb();
            LayoutSettings.Normalize();
            try
            {
                saveLayout(LayoutSettings);
            }
            catch
            {
                LayoutSettings = previous;
                throw;
            }
            RefreshOverlay();
        }

        public void ApplyToggleHotkey(Keys hotkey)
        {
            Dx9OverlayLayoutSettings previous = LayoutSettings.Clone();
            LayoutSettings.ToggleHotkey = hotkey;
            try
            {
                saveLayout(LayoutSettings);
            }
            catch
            {
                LayoutSettings = previous;
                throw;
            }
        }

        public void ResetLayout()
        {
            Dx9OverlayLayoutSettings previous = LayoutSettings;
            LayoutSettings = Dx9OverlayLayoutSettings.CreateDefault();
            try
            {
                saveLayout(LayoutSettings);
            }
            catch
            {
                LayoutSettings = previous;
                throw;
            }
            ApplyWindowStyle();
            UpdateStyles();
            RefreshOverlay();
        }

        private void DrawTimelineEntry(
            Graphics graphics,
            Dx9OverlayTimelineEntry entry,
            Font font,
            SolidBrush primaryBrush,
            SolidBrush secondaryBrush,
            SolidBrush currentBrush,
            SolidBrush fasterBrush,
            SolidBrush slowerBrush,
            SolidBrush shadowBrush,
            StringFormat rightFormat,
            float left,
            float top,
            float width,
            float height,
            float scale)
        {
            if (!entry.HasValue)
            {
                return;
            }

            float bestWidth = Math.Min(width * .31f, timeColumn * scale);
            float currentWidth = bestWidth;
            float nameWidth = Math.Max(1.0F, width - bestWidth - currentWidth);
            RectangleF nameRect = new RectangleF(left, top, nameWidth, height);
            RectangleF bestRect = new RectangleF(nameRect.Right, top, bestWidth, height);
            RectangleF currentRect = new RectangleF(bestRect.Right, top, currentWidth, height);
            SolidBrush nameBrush = entry.IsCurrent ? currentBrush : (entry.IsCompleted ? primaryBrush : secondaryBrush);

            string name = entry.IsCurrent ? "> " + entry.Name : entry.Name;
            using (var leftFormat = new StringFormat(rightFormat) { Alignment = StringAlignment.Near })
                DrawOutlinedText(graphics, name, font, nameBrush, shadowBrush, nameRect, leftFormat, scale);
            DrawOutlinedText(graphics, entry.Best, font, currentBrush, shadowBrush, bestRect, rightFormat, scale);
            if (entry.Current != "")
            {
                SolidBrush currentTimeBrush = entry.ComparisonSeconds < 0
                    ? fasterBrush
                    : (entry.ComparisonSeconds > 0 ? slowerBrush : currentBrush);
                DrawOutlinedText(graphics, entry.Current, font, currentTimeBrush, shadowBrush, currentRect, rightFormat, scale);
            }
        }

        private void RefreshTimer_Tick(object sender, EventArgs e)
        {
            RefreshOverlay();
        }

        private static readonly Dx9OverlaySnapshot WaitingForTimer = new Dx9OverlaySnapshot(
            IntPtr.Zero, "SimSun", "--:--:--", "", "", "等待计时数据", 0,
            default(Dx9OverlayTimelineEntry), default(Dx9OverlayTimelineEntry),
            default(Dx9OverlayTimelineEntry), "", false, true);

        private void RefreshOverlay()
        {
            if (nativeMove) return;
            Dx9OverlaySnapshot snapshot;
            try { snapshot = SnapshotProvider(); }
            catch { snapshot = null; }
            if (snapshot == null && !CaptureWindow) { HideOverlay(); return; }
            if (snapshot == null) snapshot = WaitingForTimer;

            CurrentSnapshot = snapshot;
            CurrentAutomaticScale = 1.0F;
            float logicalHeight = GetOverlayHeightLogicalPixels();
            Rectangle movementBounds = SystemInformation.VirtualScreen;
            CurrentMovementBounds = movementBounds;
            float maximumFittingScale = Math.Min(
                movementBounds.Width / (OverlayWidthLogicalPixels * CurrentAutomaticScale),
                movementBounds.Height / (logicalHeight * CurrentAutomaticScale));
            float effectiveUserScale = Math.Min(LayoutSettings.Scale, Math.Max(0.10F, maximumFittingScale));
            CurrentScale = CurrentAutomaticScale * effectiveUserScale;
            int overlayWidth = Math.Min(movementBounds.Width, (int)Math.Ceiling(OverlayWidthLogicalPixels * CurrentScale));
            int overlayHeight = Math.Min(movementBounds.Height, (int)Math.Ceiling(logicalHeight * CurrentScale));
            if (CaptureWindow)
            {
                Size outer = SizeFromClientSize(new Size(overlayWidth, overlayHeight));
                overlayWidth = Math.Min(movementBounds.Width, outer.Width);
                overlayHeight = Math.Min(movementBounds.Height, outer.Height);
            }
            Point? initialPosition = GetWindowPosition(snapshot, overlayWidth, overlayHeight, movementBounds);
            if (!initialPosition.HasValue) { HideOverlay(); return; }
            int overlayLeft = Clamp(initialPosition.Value.X, movementBounds.Left, movementBounds.Right - overlayWidth);
            int overlayTop = Clamp(initialPosition.Value.Y, movementBounds.Top, movementBounds.Bottom - overlayHeight);
            if (Left != overlayLeft || Top != overlayTop || Width != overlayWidth || Height != overlayHeight)
            {
                SetBounds(overlayLeft, overlayTop, overlayWidth, overlayHeight);
            }
            if (!Visible)
            {
                Show();
            }
            Invalidate();
        }

        private void HideOverlay()
        {
            CurrentSnapshot = null;
            CurrentMovementBounds = Rectangle.Empty;
            if (Visible)
            {
                Hide();
            }
        }

        private Point? GetWindowPosition(
            Dx9OverlaySnapshot snapshot,
            int overlayWidth,
            int overlayHeight,
            Rectangle movementBounds)
        {
            if (LayoutSettings.HasWindowPosition)
            {
                return new Point(LayoutSettings.WindowLeft, LayoutSettings.WindowTop);
            }

            if (CaptureWindow)
            {
                // Standalone source stays available before the game is started,
                // while minimized, and between runs; keep it off the game anchor.
                var area = Screen.PrimaryScreen.WorkingArea;
                return new Point(area.Right - overlayWidth, area.Bottom - overlayHeight);
            }
            Rectangle anchor = LastGameAnchor;
            if (snapshot.GameWindowHandle != IntPtr.Zero && IsWindowVisible(snapshot.GameWindowHandle) && !IsIconic(snapshot.GameWindowHandle))
            {
                RECT clientRect = new RECT();
                POINT clientOrigin = new POINT();
                if (Win32API.GetClientRect(snapshot.GameWindowHandle, ref clientRect) != 0 &&
                    Win32API.ClientToScreen(snapshot.GameWindowHandle, ref clientOrigin))
                {
                    int width = clientRect.right - clientRect.left;
                    int height = clientRect.bottom - clientRect.top;
                    if (width > 0 && height > 0)
                    {
                        anchor = new Rectangle(clientOrigin.x, clientOrigin.y, width, height);
                        LastGameAnchor = anchor;
                    }
                }
            }

            if (anchor.IsEmpty)
            {
                // Wait for the game on first use. Never pin an automatic layout
                // to a desktop fallback before the game window has appeared.
                return null;
            }
            int availableWidth = Math.Max(0, anchor.Width - overlayWidth);
            int availableHeight = Math.Max(0, anchor.Height - overlayHeight);
            return new Point(
                anchor.Left + (int)Math.Round(availableWidth * LayoutSettings.PositionX),
                anchor.Top + (int)Math.Round(availableHeight * LayoutSettings.PositionY));
        }

        private static int Clamp(int value, int minimum, int maximum)
        {
            if (maximum < minimum)
            {
                return minimum;
            }
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private float GetScaleFactor()
        {
            return CurrentScale;
        }

        private float GetTimerFontLogicalPoints()
        {
            return LayoutSettings.FontSize * DefaultTimerFontLogicalPoints / DefaultSmallFontLogicalPoints;
        }

        private float GetTimerHeightLogicalPixels()
        {
            return Math.Max(32.0F, GetTimerFontLogicalPoints() * 1.6F);
        }

        private float GetInfoHeightLogicalPixels()
        {
            return Math.Max(18.0F, LayoutSettings.FontSize * 2.0F);
        }

        private int RowCount()
        {
            var s = CurrentSnapshot;
            return 6 + (s?.IdentityLine == null ? 0 : 1) +
                (s != null && s.HardcoreStatus.Length != 0 ? 2 : 0) +
                (s != null && s.IntegrityStatus.Length != 0 ? GetIntegrityRows(s.IntegrityStatus) : 0);
        }

        private float GetOverlayHeightLogicalPixels()
        {
            float height = 16f + GetTimerHeightLogicalPixels() + RowCount() * (GetInfoHeightLogicalPixels() + 2f);
            MeasureRows(height);
            // Keep the captured client at 16:10. Long names can use a little
            // extra space; one exceptionally long label cannot stretch OBS.
            return (float)Math.Ceiling(OverlayWidthLogicalPixels / 1.6f) + (EditMode ? EditHeaderLogicalPixels : 0f);
        }

        // Measure the same font and rows we paint. Normalize clock digits
        // to keep the capture bounds stable as milliseconds advance.
        private static string ClockWidthSample(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; ++i)
                if (chars[i] >= '0' && chars[i] <= '9') chars[i] = '8';
            return new string(chars);
        }

        private void MeasureRows(float height)
        {
            var s = CurrentSnapshot;
            float minimum = Math.Max(MinimumWidthLogicalPixels, (float)Math.Ceiling(height * 1.6f));
            if (s == null) { measuredRows = null; OverlayWidthLogicalPixels = minimum; return; }
            string family = string.IsNullOrEmpty(LayoutSettings.FontFamily) ? s.FontFamily : LayoutSettings.FontFamily;
            var first = s.TimelineFirst;
            var second = s.TimelineSecond;
            string key = string.Join("\0", family, LayoutSettings.FontSize.ToString(CultureInfo.InvariantCulture),
                LayoutSettings.FontStyle.ToString(), ClockWidthSample(s.MainTimer), ClockWidthSample(s.RestartTime),
                ClockWidthSample(s.BattleTimer), ClockWidthSample(s.ManualPauseTime), s.PauseLabel,
                s.State, ClockWidthSample(s.Resources), first.Name, second.Name,
                ClockWidthSample(first.Best), ClockWidthSample(first.Current), ClockWidthSample(second.Best),
                ClockWidthSample(second.Current), s.IdentityLine, s.FooterText, s.HardcoreStatus, s.HardcoreDevice,
                s.IntegrityStatus, RowCount().ToString(CultureInfo.InvariantCulture));
            if (measuredRows == key) return;
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            using (var small = new Font(family, LayoutSettings.FontSize, LayoutSettings.FontStyle))
            using (var clock = new Font(family, GetTimerFontLogicalPoints(), LayoutSettings.FontStyle))
            using (var format = new StringFormat { FormatFlags = StringFormatFlags.NoWrap })
            {
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                Func<string, float> width = text => string.IsNullOrEmpty(text) ? 0 :
                    g.MeasureString(text, small, int.MaxValue, format).Width;
                float times = width("88:88:88.88");
                foreach (var time in new[] { first.Best, first.Current, second.Best, second.Current })
                    times = Math.Max(times, width(ClockWidthSample(time)));
                timeColumn = (float)Math.Ceiling(times + 5);
                mainWidth = (float)Math.Ceiling(g.MeasureString(ClockWidthSample(s.MainTimer), clock, int.MaxValue, format).Width) + 4f;
                float longest = mainWidth + width(s.State) + 10f;
                foreach (string text in new[] { ClockWidthSample(s.Resources), s.IdentityLine,
                    s.FooterText, s.HardcoreStatus, s.HardcoreDevice, s.IntegrityStatus })
                    longest = Math.Max(longest, width(text));
                longest = Math.Max(longest, width(ClockWidthSample(s.RestartTime)) / .39f);
                longest = Math.Max(longest, width(ClockWidthSample(s.BattleTimer)) / .27f);
                longest = Math.Max(longest, Math.Max(width(s.PauseLabel),width(ClockWidthSample(s.ManualPauseTime))) / .34f);
                longest = Math.Max(longest, 2*timeColumn + Math.Max(width("> " + first.Name), width("> " + second.Name)));
                OverlayWidthLogicalPixels = Math.Max(minimum, (float)Math.Ceiling(Math.Min(minimum*1.12f, longest + 14f)));
            }
            measuredRows = key;
        }

        private static int GetIntegrityRows(string text)
        {
            int lines = 1;
            foreach (char ch in text) if (ch == '\n') ++lines;
            return lines;
        }

        private Rectangle GetResizeHandleRectangle()
        {
            int size = Math.Max(10, (int)Math.Ceiling(ResizeHandleLogicalPixels * Math.Max(0.5F, CurrentScale)));
            return new Rectangle(Math.Max(0, ClientSize.Width - size), Math.Max(0, ClientSize.Height - size), size, size);
        }

        private void MoveFromDrag(int deltaX, int deltaY)
        {
            int maximumLeft = Math.Max(CurrentMovementBounds.Left, CurrentMovementBounds.Right - Width);
            int maximumTop = Math.Max(CurrentMovementBounds.Top, CurrentMovementBounds.Bottom - Height);
            int left = Math.Max(CurrentMovementBounds.Left, Math.Min(maximumLeft, DragStartBounds.Left + deltaX));
            int top = Math.Max(CurrentMovementBounds.Top, Math.Min(maximumTop, DragStartBounds.Top + deltaY));
            SetBounds(left, top, Width, Height);
            UpdateNormalizedPosition();
        }

        private void ResizeFromDrag(int deltaX, int deltaY)
        {
            float logicalHeight = GetOverlayHeightLogicalPixels();
            float widthScale = (DragStartBounds.Width + deltaX) / (OverlayWidthLogicalPixels * CurrentAutomaticScale);
            float heightScale = (DragStartBounds.Height + deltaY) / (logicalHeight * CurrentAutomaticScale);
            float requestedScale = Math.Abs(deltaX) >= Math.Abs(deltaY) ? widthScale : heightScale;
            float fitScale = Math.Min(
                (CurrentMovementBounds.Right - DragStartBounds.Left) / (OverlayWidthLogicalPixels * CurrentAutomaticScale),
                (CurrentMovementBounds.Bottom - DragStartBounds.Top) / (logicalHeight * CurrentAutomaticScale));
            LayoutSettings.Scale = Math.Max(
                Dx9OverlayLayoutSettings.MinimumScale,
                Math.Min(Dx9OverlayLayoutSettings.MaximumScale, Math.Min(requestedScale, fitScale)));
            LayoutSettings.Normalize();

            CurrentScale = CurrentAutomaticScale * LayoutSettings.Scale;
            int width = Math.Min(CurrentMovementBounds.Width, (int)Math.Ceiling(OverlayWidthLogicalPixels * CurrentScale));
            int height = Math.Min(CurrentMovementBounds.Height, (int)Math.Ceiling(logicalHeight * CurrentScale));
            SetBounds(DragStartBounds.Left, DragStartBounds.Top, width, height);
            UpdateNormalizedPosition();
        }

        private void UpdateNormalizedPosition()
        {
            int availableWidth = Math.Max(0, CurrentMovementBounds.Width - Width);
            int availableHeight = Math.Max(0, CurrentMovementBounds.Height - Height);
            LayoutSettings.PositionX = availableWidth == 0 ? 0.0F : (Left - CurrentMovementBounds.Left) / (float)availableWidth;
            LayoutSettings.PositionY = availableHeight == 0 ? 0.0F : (Top - CurrentMovementBounds.Top) / (float)availableHeight;
            LayoutSettings.HasWindowPosition = true;
            LayoutSettings.WindowLeft = Left;
            LayoutSettings.WindowTop = Top;
            LayoutSettings.Normalize();
        }

        private void SaveLayoutAfterInteraction()
        {
            try
            {
                saveLayout(LayoutSettings);
            }
            catch (Exception ex)
            {
                Action<Exception> handler = LayoutSaveFailed;
                if (handler != null)
                {
                    handler(ex);
                }
            }
        }

        private void OnEditModeChanged()
        {
            EventHandler handler = EditModeChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private static Color DimColor(Color color, float factor)
        {
            return Color.FromArgb(
                255,
                Math.Max(0, Math.Min(255, (int)Math.Round(color.R * factor))),
                Math.Max(0, Math.Min(255, (int)Math.Round(color.G * factor))),
                Math.Max(0, Math.Min(255, (int)Math.Round(color.B * factor))));
        }

        private static void DrawOutlinedText(
            Graphics graphics,
            string text,
            Font font,
            Brush foreground,
            Brush shadow,
            RectangleF bounds,
            StringFormat format,
            float scale)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            // Capture and transparent modes use the same drawing metrics.
            // Fit only the overflowing line. Never wrap or ellipsize its tail.
            if (bounds.Width <= 1 || bounds.Height <= 1) return;
            var extent = graphics.MeasureString(text, font, int.MaxValue, format);
            float fit = Math.Min(1f, Math.Min((bounds.Width-1)/Math.Max(1f,extent.Width),
                bounds.Height/Math.Max(1f,extent.Height)));
            GraphicsState saved = null;
            if (fit < 1f)
            {
                saved = graphics.Save();
                graphics.TranslateTransform(bounds.Left, bounds.Top + Math.Max(0,(bounds.Height-extent.Height*fit)/2));
                graphics.ScaleTransform(fit,fit);
                bounds = new RectangleF(0,0,bounds.Width/fit,bounds.Height/fit);
            }
            try
            {
                RectangleF shadowBounds = bounds;
                shadowBounds.Offset(Math.Max(1.0F, scale), Math.Max(1.0F, scale));
                graphics.DrawString(text, font, shadow, shadowBounds, format);
                graphics.DrawString(text, font, foreground, bounds, format);
            }
            finally { if (saved != null) graphics.Restore(saved); }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
    }
}
