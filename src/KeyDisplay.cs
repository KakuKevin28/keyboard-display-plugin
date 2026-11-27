using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KeyDisplay
{
    internal static class Program
    {
        internal const string AppKeyPath = @"Software\KeyDisplay";
        internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string RunValueName = "KeyDisplay";

        [STAThread]
        private static void Main()
        {
            using (var mutex = new System.Threading.Mutex(true, @"Local\KeyDisplay.SingleInstance", out bool createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                Application.ThreadException += (sender, args) =>
                    MessageBox.Show("程序出错：" + args.Exception.Message, "按键显示", MessageBoxButtons.OK, MessageBoxIcon.Error);

                EnsureAutoStartRegistered();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new OverlayForm())
                {
                    Application.Run(form);
                }
                GC.KeepAlive(mutex);
            }
        }

        // 首次运行时写入开机自启，之后完全由用户在右键菜单里控制，不再覆盖用户选择。
        private static void EnsureAutoStartRegistered()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(AppKeyPath))
                {
                    if (key.GetValue("AutoStartConfigured") != null)
                    {
                        return;
                    }
                }

                AutoStart.SetEnabled(true);
                using (var key = Registry.CurrentUser.CreateSubKey(AppKeyPath))
                {
                    key.SetValue("AutoStartConfigured", 1, RegistryValueKind.DWord);
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 注册表被策略或安全软件限制时不阻断启动，只是这次没能写开机自启。
            }
            catch (System.Security.SecurityException)
            {
                // 同上：权限不足就跳过，程序照常运行。
            }
        }
    }

    internal static class AutoStart
    {
        internal static bool IsEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Program.RunKeyPath))
            {
                return key != null && key.GetValue(Program.RunValueName) is string;
            }
        }

        internal static void SetEnabled(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Program.RunKeyPath))
            {
                if (enabled)
                {
                    key.SetValue(Program.RunValueName, "\"" + Application.ExecutablePath + "\"");
                }
                else
                {
                    key.DeleteValue(Program.RunValueName, false);
                }
            }
        }
    }

    internal sealed class KeyboardHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        private readonly HookProc _proc;
        private readonly Action<Keys> _onKeyDown;
        private IntPtr _hook;

        internal KeyboardHook(Action<Keys> onKeyDown)
        {
            _onKeyDown = onKeyDown;
            _proc = HookCallback;
        }

        internal bool Install()
        {
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            return _hook != IntPtr.Zero;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                int message = wParam.ToInt32();
                if (nCode >= 0 && (message == WM_KEYDOWN || message == WM_SYSKEYDOWN))
                {
                    _onKeyDown((Keys)Marshal.ReadInt32(lParam));
                }
            }
            catch
            {
                // 系统钩子回调里不能让异常逃逸，否则会被 Windows 静默卸载。
            }

            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string moduleName);
    }

    internal static class KeyNames
    {
        private static readonly Dictionary<Keys, string> Map = BuildMap();

        internal static string Get(Keys key)
        {
            string name;
            if (Map.TryGetValue(key, out name))
            {
                return name;
            }

            int code = (int)key;
            if (code >= (int)Keys.A && code <= (int)Keys.Z)
            {
                return ((char)code).ToString();
            }
            if (code >= (int)Keys.D0 && code <= (int)Keys.D9)
            {
                return ((char)('0' + code - (int)Keys.D0)).ToString();
            }
            if (code >= (int)Keys.F1 && code <= (int)Keys.F24)
            {
                return "F" + (code - (int)Keys.F1 + 1);
            }
            if (code >= (int)Keys.NumPad0 && code <= (int)Keys.NumPad9)
            {
                return "Num" + (code - (int)Keys.NumPad0);
            }

            return "VK" + code;
        }

        internal static bool IsModifier(Keys key)
        {
            switch (key)
            {
                case Keys.ShiftKey:
                case Keys.LShiftKey:
                case Keys.RShiftKey:
                case Keys.ControlKey:
                case Keys.LControlKey:
                case Keys.RControlKey:
                case Keys.Menu:
                case Keys.LMenu:
                case Keys.RMenu:
                case Keys.LWin:
                case Keys.RWin:
                    return true;
                default:
                    return false;
            }
        }

        private static Dictionary<Keys, string> BuildMap()
        {
            var map = new Dictionary<Keys, string>
            {
                { Keys.Space, "Space" },
                { Keys.Return, "Enter" },
                { Keys.Back, "Backspace" },
                { Keys.Tab, "Tab" },
                { Keys.Escape, "Esc" },
                { Keys.Delete, "Del" },
                { Keys.Insert, "Ins" },
                { Keys.Home, "Home" },
                { Keys.End, "End" },
                { Keys.PageUp, "PgUp" },
                { Keys.PageDown, "PgDn" },
                { Keys.Up, "\u2191" },
                { Keys.Down, "\u2193" },
                { Keys.Left, "\u2190" },
                { Keys.Right, "\u2192" },
                { Keys.Capital, "Caps" },
                { Keys.NumLock, "Num" },
                { Keys.Scroll, "Scroll" },
                { Keys.PrintScreen, "PrtSc" },
                { Keys.Pause, "Pause" },
                { Keys.Apps, "Menu" },
                { Keys.ShiftKey, "Shift" },
                { Keys.LShiftKey, "Shift" },
                { Keys.RShiftKey, "Shift" },
                { Keys.ControlKey, "Ctrl" },
                { Keys.LControlKey, "Ctrl" },
                { Keys.RControlKey, "Ctrl" },
                { Keys.Menu, "Alt" },
                { Keys.LMenu, "Alt" },
                { Keys.RMenu, "Alt" },
                { Keys.LWin, "Win" },
                { Keys.RWin, "Win" },
                { (Keys)0xBA, ";" },
                { (Keys)0xBB, "=" },
                { (Keys)0xBC, "," },
                { (Keys)0xBD, "-" },
                { (Keys)0xBE, "." },
                { (Keys)0xBF, "/" },
                { (Keys)0xC0, "`" },
                { (Keys)0xDB, "[" },
                { (Keys)0xDC, "\\" },
                { (Keys)0xDD, "]" },
                { (Keys)0xDE, "'" },
                { (Keys)0xE2, "\\" },
                { Keys.Multiply, "*" },
                { Keys.Add, "+" },
                { Keys.Subtract, "-" },
                { Keys.Divide, "/" },
                { Keys.Decimal, "." },
                { Keys.VolumeUp, "Vol+" },
                { Keys.VolumeDown, "Vol-" },
                { Keys.VolumeMute, "Mute" },
                { Keys.MediaNextTrack, "Next" },
                { Keys.MediaPreviousTrack, "Prev" },
                { Keys.MediaPlayPause, "Play" },
                { Keys.MediaStop, "Stop" },
                { Keys.Sleep, "Sleep" }
            };
            return map;
        }
    }

    internal sealed class OverlayForm : Form
    {
        private const int BaseWidth = 180;
        private const int BaseHeight = 76;
        private const float ActiveOpacity = 0.62f;

        // 连续 5 秒没有新按键就淡出并隐藏，休眠时窗口不占屏幕。
        private const int FadeDelayMilliseconds = 5000;
        private const int FadeStepMilliseconds = 40;
        private const int FadeDurationMilliseconds = 600;
        private const int InitialTrimDelayMilliseconds = 5000;
        private const int TrimCooldownSeconds = 300;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_MOVE = 0x0003;
        private const int HTCAPTION = 0x0002;

        private static readonly FontFamily UiFontFamily = ResolveFontFamily();

        private readonly KeyboardHook _hook;
        private readonly Timer _idleTimer;
        private readonly Timer _saveTimer;
        private readonly Timer _fadeTimer;
        private readonly ContextMenuStrip _menu;

        private string _modifierText = string.Empty;
        private string _keyText = "就绪";
        private bool _ready;
        private bool _hidden;
        private DateTime _lastActivity = DateTime.UtcNow;
        private DateTime _lastTrim = DateTime.MinValue;
        private float _scale = 1f;
        private Font _keyFont;
        private Font _modifierFont;

        internal OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(16, 18, 24);
            DoubleBuffered = true;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
                true);
            Opacity = ActiveOpacity;

            _hook = new KeyboardHook(OnGlobalKeyDown);
            _idleTimer = new Timer { Interval = 250 };
            _idleTimer.Tick += OnIdleTick;

            // 拖动结束后不一定能收到 WM_EXITSIZEMOVE，用移动后的静默计时兜底记录位置。
            _saveTimer = new Timer { Interval = 600 };
            _saveTimer.Tick += (sender, args) =>
            {
                _saveTimer.Stop();
                if (_ready)
                {
                    SavePosition();
                }
            };

            _menu = BuildMenu();
            ContextMenuStrip = _menu;

            // 淡出用独立的高频计时器，避免把 250ms 的空闲检查当成动画帧。
            _fadeTimer = new Timer { Interval = FadeStepMilliseconds };
            _fadeTimer.Tick += OnFadeTick;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyScale();
            RestorePosition();
            _lastActivity = DateTime.UtcNow;
            

            if (!_hook.Install())
            {
                MessageBox.Show("键盘监听安装失败，程序将退出。", "按键显示", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
                return;
            }

            var trimTimer = new Timer { Interval = InitialTrimDelayMilliseconds };
            trimTimer.Tick += (sender, args) =>
            {
                trimTimer.Stop();
                trimTimer.Dispose();
                TrimWorkingSet();
            };
            trimTimer.Start();
            _ready = true;
            _idleTimer.Start();
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            ApplyScale();
            Invalidate();
        }

        private void ApplyScale()
        {
            _scale = ResolveScale();
            Size = new Size(Scale(BaseWidth), Scale(BaseHeight));
            _keyFont?.Dispose();
            _modifierFont?.Dispose();
            _keyFont = new Font(UiFontFamily, 22f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _modifierFont = new Font(UiFontFamily, 10f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            if (_menu != null)
            {
                _menu.Font?.Dispose();
                _menu.Font = new Font(UiFontFamily, 9f * _scale, FontStyle.Regular, GraphicsUnit.Point);
            }
            UpdateRegion();
        }

        private float ResolveScale()
        {
            int dpi = DeviceDpi;
            if (IsHandleCreated)
            {
                uint windowDpi = GetDpiForWindow(Handle);
                if (windowDpi >= 96)
                {
                    dpi = (int)windowDpi;
                }
            }

            return dpi / 96f;
        }

        private void UpdateRegion()
        {
            using (GraphicsPath path = CreateRoundedPath(new Rectangle(0, 0, Width, Height), Scale(11)))
            {
                Region previous = Region;
                Region = new Region(path);
                previous?.Dispose();
            }
        }

        private void OnGlobalKeyDown(Keys key)
        {
            _lastActivity = DateTime.UtcNow;
            bool modifier = KeyNames.IsModifier(key);
            _keyText = KeyNames.Get(key);
            _modifierText = modifier ? string.Empty : CurrentModifierText();

            
            ShowOverlay();
            Invalidate();
        }

        private static string CurrentModifierText()
        {
            bool ctrl = IsKeyDown(0x11) || IsKeyDown(0xA2) || IsKeyDown(0xA3);
            bool alt = IsKeyDown(0x12) || IsKeyDown(0xA4) || IsKeyDown(0xA5);
            bool shift = IsKeyDown(0x10) || IsKeyDown(0xA0) || IsKeyDown(0xA1);
            bool win = IsKeyDown(0x5B) || IsKeyDown(0x5C);
            if (!ctrl && !alt && !shift && !win)
            {
                return string.Empty;
            }

            var parts = new List<string>(4);
            if (ctrl)
            {
                parts.Add("Ctrl");
            }
            if (alt)
            {
                parts.Add("Alt");
            }
            if (shift)
            {
                parts.Add("Shift");
            }
            if (win)
            {
                parts.Add("Win");
            }
            return string.Join(" + ", parts);
        }

        private static bool IsKeyDown(int virtualKey)
        {
            return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
        }

        private void OnIdleTick(object sender, EventArgs e)
        {
            
            if (_hidden || _fadeTimer.Enabled)
            {
                return;
            }

            if ((DateTime.UtcNow - _lastActivity).TotalMilliseconds < FadeDelayMilliseconds)
            {
                return;
            }

            if ((DateTime.UtcNow - _lastTrim).TotalSeconds >= TrimCooldownSeconds)
            {
                TrimWorkingSet();
            }

            
            _fadeTimer.Start();
        }

        private void OnFadeTick(object sender, EventArgs e)
        {
            double step = ActiveOpacity / Math.Max(1, FadeDurationMilliseconds / FadeStepMilliseconds);
            double next = Opacity - step;
            
            if (next <= 0.02)
            {
                _fadeTimer.Stop();
                Hide();
                _hidden = true;
                // 隐藏后把透明度调回目标值，下次 Show() 直接以正常透明度出现。
                Opacity = ActiveOpacity;
                return;
            }

            Opacity = next;
        }

        // 有新的按键或鼠标交互时把窗口叫回来，并重新开始 5 秒倒计时。
        private void ShowOverlay()
        {
            
            _lastActivity = DateTime.UtcNow;
            if (_fadeTimer.Enabled)
            {
                _fadeTimer.Stop();
            }

            Opacity = ActiveOpacity;
            if (_hidden)
            {
                Show();
                _hidden = false;
                TopMost = true;
            }

            if (!_idleTimer.Enabled)
            {
                _idleTimer.Start();
            }
        }

        private void TrimWorkingSet()
        {
            _lastTrim = DateTime.UtcNow;
            try
            {
                SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
            }
            catch (Exception)
            {
                // 裁剪失败只是多占内存，不影响显示
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;

            Color keyColor = Color.FromArgb(242, 246, 252);
            Color subColor = Color.FromArgb(168, 178, 194);
            Color borderColor = Color.FromArgb(88, 108, 146, 210);

            using (GraphicsPath path = CreateRoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Scale(11)))
            using (var fill = new SolidBrush(Color.FromArgb(16, 18, 24)))
            using (var border = new Pen(borderColor, Math.Max(1f, _scale)))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            using (var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            })
            using (var keyBrush = new SolidBrush(keyColor))
            using (var subBrush = new SolidBrush(subColor))
            {
                if (_modifierText.Length > 0)
                {
                    var subRect = new RectangleF(0, 7 * _scale, Width, 16 * _scale);
                    g.DrawString(_modifierText, _modifierFont, subBrush, subRect, format);
                }

                g.DrawString(_keyText, _keyFont, keyBrush, new RectangleF(0, 0, Width, Height), format);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            ShowOverlay();
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOVE && _ready)
            {
                // 合成拖动收不到 WM_EXITSIZEMOVE，用「移动后静默 600ms」兜底保存位置。
                _saveTimer.Stop();
                _saveTimer.Start();
            }

            base.WndProc(ref m);
        }

        private ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();

            // 菜单开着的时候不要让浮窗淡出，否则点了「重置位置」看不到结果。
            menu.Opening += (sender, e) => ShowOverlay();

            var autoStartItem = new ToolStripMenuItem("开机自启");
            autoStartItem.CheckOnClick = true;
            autoStartItem.Checked = AutoStart.IsEnabled();
            autoStartItem.CheckedChanged += (sender, e) => AutoStart.SetEnabled(autoStartItem.Checked);
            menu.Items.Add(autoStartItem);

            var resetItem = new ToolStripMenuItem("重置位置");
            resetItem.Click += (sender, e) =>
            {
                ShowOverlay();
                MoveToDefault();
                SavePosition();
            };
            menu.Items.Add(resetItem);

            menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += (sender, e) => Close();
            menu.Items.Add(exitItem);

            return menu;
        }

        private void RestorePosition()
        {
            int x = int.MinValue;
            int y = int.MinValue;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Program.AppKeyPath))
                {
                    if (key != null)
                    {
                        x = ReadInt(key, "X", x);
                        y = ReadInt(key, "Y", y);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 读取被策略拦截时退回默认位置，不影响悬浮窗显示。
            }
            catch (System.Security.SecurityException)
            {
                // 同上。
            }

            Size size = Size;
            if (x == int.MinValue || y == int.MinValue || !IsVisibleOnScreen(new Rectangle(x, y, size.Width, size.Height)))
            {
                MoveToDefault();
                return;
            }

            Location = new Point(x, y);
        }

        private void MoveToDefault()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(
                area.Left + (area.Width - Width) / 2,
                area.Top + area.Height - Height - Scale(48));
        }

        private static bool IsVisibleOnScreen(Rectangle bounds)
        {
            foreach (Screen screen in Screen.AllScreens)
            {
                if (screen.WorkingArea.IntersectsWith(bounds))
                {
                    return true;
                }
            }

            return false;
        }

        private void SavePosition()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Program.AppKeyPath))
                {
                    key.SetValue("X", Location.X.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
                    key.SetValue("Y", Location.Y.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 注册表写入被策略或安全软件拦截时，位置仅在本次会话内有效。
            }
            catch (System.Security.SecurityException)
            {
                // 同上。
            }
        }

        private static int ReadInt(RegistryKey key, string name, int fallback)
        {
            var raw = key.GetValue(name) as string;
            int value;
            if (raw != null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }

            return fallback;
        }

        private int Scale(int value)
        {
            return (int)Math.Round(value * _scale);
        }

        private static GraphicsPath CreateRoundedPath(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int diameter = radius * 2;
            if (diameter <= 2)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static FontFamily ResolveFontFamily()
        {
            foreach (string name in new[] { "Microsoft YaHei UI", "Segoe UI" })
            {
                try
                {
                    return new FontFamily(name);
                }
                catch (ArgumentException)
                {
                }
            }

            return SystemFonts.MessageBoxFont.FontFamily;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            _idleTimer.Stop();
            _fadeTimer.Stop();
            _saveTimer.Stop();
            _hook.Dispose();
            if (_ready)
            {
                SavePosition();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            _saveTimer.Dispose();
            _fadeTimer.Dispose();
            _menu?.Dispose();
            _keyFont?.Dispose();
            _modifierFont?.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimum, IntPtr maximum);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}