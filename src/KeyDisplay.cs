using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("KeyDisplay")]
[assembly: AssemblyDescription("全局键盘按键悬浮显示")]
[assembly: AssemblyProduct("KeyDisplay")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace KeyDisplay
{
    internal static class Program
    {
        internal const string AppKeyPath = @"Software\KeyDisplay";
        internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string RunValueName = "KeyDisplay";
        internal static readonly int ShowExistingMessage = RegisterWindowMessage("KeyDisplay.ShowExistingInstance");

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (var mutex = new System.Threading.Mutex(true, @"Local\KeyDisplay.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    if (ShowExistingMessage != 0)
                    {
                        PostMessage(new IntPtr(0xFFFF), ShowExistingMessage, IntPtr.Zero, IntPtr.Zero);
                    }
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
            }
        }

        // 首次运行时写入开机自启，之后完全由用户在右键菜单里控制，不再覆盖用户选择。
        private static void EnsureAutoStartRegistered()
        {
            try
            {
                bool configured = false;
                using (var key = Registry.CurrentUser.OpenSubKey(AppKeyPath))
                {
                    if (key != null && key.GetValue("AutoStartConfigured") != null)
                    {
                        configured = true;
                    }
                }

                if (configured)
                {
                    // 若用户开启了开机自启后移动了 exe，自动修正为当前路径；已手动关闭则不重新开启。
                    if (AutoStart.HasEntry() && !AutoStart.IsEnabled())
                    {
                        AutoStart.TrySetEnabled(true);
                    }
                    return;
                }

                if (!AutoStart.TrySetEnabled(true))
                {
                    return;
                }

                using (var key = Registry.CurrentUser.CreateSubKey(AppKeyPath))
                {
                    if (key != null)
                    {
                        key.SetValue("AutoStartConfigured", 1, RegistryValueKind.DWord);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 注册表被策略或安全软件限制时不阻断启动，只是这次没能写开机自启。
            }
            catch (SecurityException)
            {
                // 同上：权限不足就跳过，程序照常运行。
            }
            catch (IOException)
            {
                // 注册表写入异常时不阻断启动。
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }

    internal static class AutoStart
    {
        private static string ReadRawValue()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Program.RunKeyPath))
                {
                    if (key == null)
                    {
                        return null;
                    }
                    return key.GetValue(Program.RunValueName) as string;
                }
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
            catch (SecurityException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        internal static bool HasEntry()
        {
            string raw = ReadRawValue();
            return !string.IsNullOrWhiteSpace(raw);
        }

        internal static bool IsEnabled()
        {
            string raw = ReadRawValue();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string registeredPath = ExtractExecutablePath(raw);
            if (registeredPath.Length == 0)
            {
                return false;
            }

            string currentPath = Application.ExecutablePath;
            try
            {
                string normalizedRegistered = Path.GetFullPath(registeredPath);
                string normalizedCurrent = Path.GetFullPath(currentPath);
                return string.Equals(normalizedRegistered, normalizedCurrent, StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException)
            {
                return string.Equals(registeredPath, currentPath, StringComparison.OrdinalIgnoreCase);
            }
            catch (NotSupportedException)
            {
                return string.Equals(registeredPath, currentPath, StringComparison.OrdinalIgnoreCase);
            }
            catch (PathTooLongException)
            {
                return string.Equals(registeredPath, currentPath, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static string ExtractExecutablePath(string command)
        {
            if (string.IsNullOrEmpty(command))
            {
                return string.Empty;
            }

            string trimmed = command.Trim();
            if (trimmed.Length == 0)
            {
                return string.Empty;
            }

            if (trimmed[0] == '"')
            {
                int endQuote = trimmed.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    return trimmed.Substring(1, endQuote - 1).Trim();
                }
                return trimmed.Substring(1).Trim();
            }

            int exeArgsIndex = trimmed.IndexOf(".exe ", StringComparison.OrdinalIgnoreCase);
            if (exeArgsIndex >= 0)
            {
                return trimmed.Substring(0, exeArgsIndex + 4).Trim();
            }

            return trimmed;
        }

        internal static bool TrySetEnabled(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Program.RunKeyPath))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    if (enabled)
                    {
                        key.SetValue(Program.RunValueName, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(Program.RunValueName, false);
                    }
                }
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (SecurityException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }

    internal sealed class KeyboardHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int LLKHF_EXTENDED = 0x01;
        private const int VK_PROCESSKEY = 0xE5;
        private const int VK_PACKET = 0xE7;
        private const int VK_VENDOR_NONE = 0xFF;
        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;

        internal const int WM_APP_KEYDOWN = 0x8001;
        internal const int FlagExtended = 0x10;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        private readonly HookProc _proc;
        private IntPtr _hook;
        private IntPtr _targetHwnd;

        internal KeyboardHook()
        {
            _proc = HookCallback;
        }

        internal bool Install(IntPtr targetHwnd)
        {
            if (targetHwnd == IntPtr.Zero)
            {
                return false;
            }

            _targetHwnd = targetHwnd;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero)
            {
                _targetHwnd = IntPtr.Zero;
                return false;
            }
            return true;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
                {
                    int vkCode = Marshal.ReadInt32(lParam, 0);
                    if (vkCode > 0 && vkCode <= 255 &&
                        vkCode != VK_PROCESSKEY &&
                        vkCode != VK_PACKET &&
                        vkCode != VK_VENDOR_NONE)
                    {
                        int flags = Marshal.ReadInt32(lParam, 8);
                        int state = CaptureModifierMask();
                        if ((flags & LLKHF_EXTENDED) != 0)
                        {
                            state |= FlagExtended;
                        }

                        // 钩子回调内仅投递消息，避免同步 UI 操作超时导致被系统静默卸载。
                        IntPtr target = _targetHwnd;
                        if (target != IntPtr.Zero)
                        {
                            Program.PostMessage(target, WM_APP_KEYDOWN, new IntPtr(vkCode), new IntPtr(state));
                        }
                    }
                }
            }
            catch
            {
                // 系统钩子回调里不能让异常逃逸，否则会被 Windows 静默卸载。
            }

            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        private static int CaptureModifierMask()
        {
            int mask = 0;
            if (IsKeyDown(VK_CONTROL))
            {
                mask |= KeyNames.ModCtrl;
            }
            if (IsKeyDown(VK_MENU))
            {
                mask |= KeyNames.ModAlt;
            }
            if (IsKeyDown(VK_SHIFT))
            {
                mask |= KeyNames.ModShift;
            }
            if (IsKeyDown(VK_LWIN) || IsKeyDown(VK_RWIN))
            {
                mask |= KeyNames.ModWin;
            }
            return mask;
        }

        private static bool IsKeyDown(int virtualKey)
        {
            return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
        }

        public void Dispose()
        {
            _targetHwnd = IntPtr.Zero;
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

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string moduleName);
    }

    internal static class KeyNames
    {
        internal const int ModCtrl = 1;
        internal const int ModAlt = 2;
        internal const int ModShift = 4;
        internal const int ModWin = 8;

        private static readonly string[] Names = BuildTable();
        private static readonly string[] ModifierLabels = BuildModifierLabels();

        internal static string Get(int vkCode, bool extended)
        {
            if (vkCode == (int)Keys.Return && extended)
            {
                return "NumEnter";
            }
            if (vkCode >= 0 && vkCode < Names.Length)
            {
                return Names[vkCode];
            }
            return "VK" + vkCode.ToString(CultureInfo.InvariantCulture);
        }

        internal static int ModifierBit(int vkCode)
        {
            switch ((Keys)vkCode)
            {
                case Keys.ShiftKey:
                case Keys.LShiftKey:
                case Keys.RShiftKey:
                    return ModShift;
                case Keys.ControlKey:
                case Keys.LControlKey:
                case Keys.RControlKey:
                    return ModCtrl;
                case Keys.Menu:
                case Keys.LMenu:
                case Keys.RMenu:
                    return ModAlt;
                case Keys.LWin:
                case Keys.RWin:
                    return ModWin;
                default:
                    return 0;
            }
        }

        internal static string FormatModifiers(int mask)
        {
            return ModifierLabels[mask & 0x0F];
        }

        private static string[] BuildTable()
        {
            var table = new string[256];
            for (int i = 0; i < table.Length; i++)
            {
                table[i] = "VK" + i.ToString(CultureInfo.InvariantCulture);
            }

            for (int code = (int)Keys.A; code <= (int)Keys.Z; code++)
            {
                table[code] = ((char)code).ToString();
            }
            for (int code = (int)Keys.D0; code <= (int)Keys.D9; code++)
            {
                table[code] = ((char)('0' + code - (int)Keys.D0)).ToString();
            }
            for (int code = (int)Keys.F1; code <= (int)Keys.F24; code++)
            {
                table[code] = "F" + (code - (int)Keys.F1 + 1).ToString(CultureInfo.InvariantCulture);
            }
            for (int code = (int)Keys.NumPad0; code <= (int)Keys.NumPad9; code++)
            {
                table[code] = "Num" + (code - (int)Keys.NumPad0).ToString(CultureInfo.InvariantCulture);
            }

            Set(table, Keys.Space, "Space");
            Set(table, Keys.Return, "Enter");
            Set(table, Keys.Back, "Backspace");
            Set(table, Keys.Tab, "Tab");
            Set(table, Keys.Escape, "Esc");
            Set(table, Keys.Delete, "Del");
            Set(table, Keys.Insert, "Ins");
            Set(table, Keys.Home, "Home");
            Set(table, Keys.End, "End");
            Set(table, Keys.PageUp, "PgUp");
            Set(table, Keys.PageDown, "PgDn");
            Set(table, Keys.Up, "\u2191");
            Set(table, Keys.Down, "\u2193");
            Set(table, Keys.Left, "\u2190");
            Set(table, Keys.Right, "\u2192");
            Set(table, Keys.Capital, "Caps");
            Set(table, Keys.NumLock, "Num");
            Set(table, Keys.Scroll, "Scroll");
            Set(table, Keys.PrintScreen, "PrtSc");
            Set(table, Keys.Pause, "Pause");
            Set(table, Keys.Apps, "Menu");
            Set(table, Keys.Clear, "Clear");
            Set(table, Keys.ShiftKey, "Shift");
            Set(table, Keys.LShiftKey, "Shift");
            Set(table, Keys.RShiftKey, "Shift");
            Set(table, Keys.ControlKey, "Ctrl");
            Set(table, Keys.LControlKey, "Ctrl");
            Set(table, Keys.RControlKey, "Ctrl");
            Set(table, Keys.Menu, "Alt");
            Set(table, Keys.LMenu, "Alt");
            Set(table, Keys.RMenu, "Alt");
            Set(table, Keys.LWin, "Win");
            Set(table, Keys.RWin, "Win");
            Set(table, (Keys)0xBA, ";");
            Set(table, (Keys)0xBB, "=");
            Set(table, (Keys)0xBC, ",");
            Set(table, (Keys)0xBD, "-");
            Set(table, (Keys)0xBE, ".");
            Set(table, (Keys)0xBF, "/");
            Set(table, (Keys)0xC0, "`");
            Set(table, (Keys)0xDB, "[");
            Set(table, (Keys)0xDC, "\\");
            Set(table, (Keys)0xDD, "]");
            Set(table, (Keys)0xDE, "'");
            Set(table, (Keys)0xE2, "\\");
            Set(table, Keys.Multiply, "*");
            Set(table, Keys.Add, "+");
            Set(table, Keys.Subtract, "-");
            Set(table, Keys.Divide, "/");
            Set(table, Keys.Decimal, ".");
            Set(table, Keys.VolumeUp, "Vol+");
            Set(table, Keys.VolumeDown, "Vol-");
            Set(table, Keys.VolumeMute, "Mute");
            Set(table, Keys.MediaNextTrack, "Next");
            Set(table, Keys.MediaPreviousTrack, "Prev");
            Set(table, Keys.MediaPlayPause, "Play");
            Set(table, Keys.MediaStop, "Stop");
            Set(table, Keys.BrowserBack, "Back");
            Set(table, Keys.BrowserForward, "Fwd");
            Set(table, Keys.BrowserRefresh, "Refresh");
            Set(table, Keys.BrowserStop, "Stop");
            Set(table, Keys.BrowserSearch, "Search");
            Set(table, Keys.BrowserFavorites, "Fav");
            Set(table, Keys.BrowserHome, "Home");
            Set(table, Keys.LaunchMail, "Mail");
            Set(table, Keys.SelectMedia, "Media");
            Set(table, Keys.LaunchApplication1, "App1");
            Set(table, Keys.LaunchApplication2, "Calc");
            Set(table, Keys.Sleep, "Sleep");
            return table;
        }

        private static void Set(string[] table, Keys key, string label)
        {
            int index = (int)key;
            if (index >= 0 && index < table.Length)
            {
                table[index] = label;
            }
        }

        private static string[] BuildModifierLabels()
        {
            var labels = new string[16];
            labels[0] = string.Empty;
            for (int mask = 1; mask < labels.Length; mask++)
            {
                var sb = new System.Text.StringBuilder(24);
                AppendModifier(sb, (mask & ModCtrl) != 0, "Ctrl");
                AppendModifier(sb, (mask & ModAlt) != 0, "Alt");
                AppendModifier(sb, (mask & ModShift) != 0, "Shift");
                AppendModifier(sb, (mask & ModWin) != 0, "Win");
                labels[mask] = sb.ToString();
            }
            return labels;
        }

        private static void AppendModifier(System.Text.StringBuilder sb, bool active, string name)
        {
            if (!active)
            {
                return;
            }
            if (sb.Length > 0)
            {
                sb.Append(" + ");
            }
            sb.Append(name);
        }
    }

    internal sealed class OverlayForm : Form
    {
        private const int BaseWidth = 180;
        private const int BaseHeight = 76;
        private const float ActiveOpacity = 0.62f;

        // 连续 5 秒没有新按键就淡出并隐藏，休眠时窗口不占屏幕。
        private const int FadeDelayMilliseconds = 5000;
        private const int FadeStepMilliseconds = 16;
        private const int FadeDurationMilliseconds = 600;
        private const int InitialTrimDelayMilliseconds = 5000;
        private const int TrimCooldownSeconds = 300;
        private const int MinVisibleOverlap = 32;

        private const int WM_MOVE = 0x0003;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_DPICHANGED = 0x02E0;
        private const int HTCAPTION = 0x0002;
        private const int MA_NOACTIVATE = 3;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;

        private static readonly FontFamily UiFontFamily = ResolveFontFamily();
        private static readonly double TicksToMilliseconds = 1000.0 / Stopwatch.Frequency;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private readonly KeyboardHook _hook;
        private readonly Timer _idleTimer;
        private readonly Timer _saveTimer;
        private readonly Timer _fadeTimer;
        private readonly ContextMenuStrip _menu;
        private readonly SolidBrush _keyBrush;
        private readonly SolidBrush _subBrush;
        private readonly StringFormat _textFormat;

        private Timer _trimTimer;
        private string _modifierText = string.Empty;
        private string _keyText = "就绪";
        private bool _ready;
        private bool _hidden;
        private bool _hasTrimmed;
        private long _lastActivityTick;
        private long _lastTrimTick;
        private long _fadeStartTick;
        private float _scale = 1f;
        private Font _keyFont;
        private Font _modifierFont;
        private Font _menuFont;
        private Pen _borderPen;
        private GraphicsPath _borderPath;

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

            _keyBrush = new SolidBrush(Color.FromArgb(242, 246, 252));
            _subBrush = new SolidBrush(Color.FromArgb(168, 178, 194));
            _textFormat = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };

            _hook = new KeyboardHook();
            _idleTimer = new Timer { Interval = FadeDelayMilliseconds };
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

            // 淡出用独立的高频计时器，按真实流逝时间插值以保证平滑。
            _fadeTimer = new Timer { Interval = FadeStepMilliseconds };
            _fadeTimer.Tick += OnFadeTick;

            _lastActivityTick = Stopwatch.GetTimestamp();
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
                // 工具窗口样式：不在 Alt+Tab 与任务视图中出现。
                cp.ExStyle |= WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyScale(ResolveScale());
            RestorePosition();

            // 若上次保存的位置在另一 DPI 的显示器上，按目标显示器 DPI 重新调整尺寸。
            float restoredScale = ResolveScale();
            if (Math.Abs(restoredScale - _scale) > 0.001f)
            {
                ApplyScale(restoredScale);
                if (!IsVisibleOnScreen(Bounds))
                {
                    MoveToDefault();
                }
            }

            _lastActivityTick = Stopwatch.GetTimestamp();

            if (!_hook.Install(Handle))
            {
                MessageBox.Show("键盘监听安装失败，程序将退出。", "按键显示", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
                return;
            }

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            _trimTimer = new Timer { Interval = InitialTrimDelayMilliseconds };
            _trimTimer.Tick += (sender, args) =>
            {
                if (_trimTimer != null)
                {
                    _trimTimer.Stop();
                    _trimTimer.Dispose();
                    _trimTimer = null;
                }
                TrimWorkingSet();
            };
            _trimTimer.Start();

            _ready = true;
            ScheduleIdleTimer(FadeDelayMilliseconds);
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(HandleDisplaySettingsChanged));
                }
                catch (InvalidOperationException)
                {
                    // 含 ObjectDisposedException：句柄已销毁或正在关闭时忽略。
                }
                return;
            }

            HandleDisplaySettingsChanged();
        }

        private void HandleDisplaySettingsChanged()
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }

            float currentScale = ResolveScale();
            if (Math.Abs(currentScale - _scale) > 0.001f)
            {
                ApplyScale(currentScale);
            }

            if (!IsVisibleOnScreen(Bounds))
            {
                MoveToDefault();
            }

            Invalidate();
        }

        private void ApplyScale(float scale)
        {
            _scale = scale;
            Size = new Size(Scale(BaseWidth), Scale(BaseHeight));
            RebuildResources();
            UpdateRegion();
        }

        private void RebuildResources()
        {
            Font oldKeyFont = _keyFont;
            _keyFont = new Font(UiFontFamily, 22f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            if (oldKeyFont != null)
            {
                oldKeyFont.Dispose();
            }

            Font oldModifierFont = _modifierFont;
            _modifierFont = new Font(UiFontFamily, 10f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            if (oldModifierFont != null)
            {
                oldModifierFont.Dispose();
            }

            if (_menu != null)
            {
                // 使用 Pixel 单位避免 Point 在高 DPI 下与 _scale 发生双重缩放；先赋值新字体再释放旧的自建字体。
                Font oldMenuFont = _menuFont;
                _menuFont = new Font(UiFontFamily, 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
                _menu.Font = _menuFont;
                if (oldMenuFont != null)
                {
                    oldMenuFont.Dispose();
                }
            }

            float penWidth = Math.Max(1f, _scale);
            Pen oldBorderPen = _borderPen;
            _borderPen = new Pen(Color.FromArgb(88, 108, 146, 210), penWidth);
            if (oldBorderPen != null)
            {
                oldBorderPen.Dispose();
            }

            float inset = penWidth / 2f;
            RectangleF borderBounds = new RectangleF(
                inset,
                inset,
                Math.Max(1f, Width - penWidth),
                Math.Max(1f, Height - penWidth));
            float borderRadius = Math.Max(1f, 11f * _scale - inset);
            GraphicsPath oldBorderPath = _borderPath;
            _borderPath = CreateRoundedPath(borderBounds, borderRadius);
            if (oldBorderPath != null)
            {
                oldBorderPath.Dispose();
            }
        }

        private float ResolveScale()
        {
            if (IsHandleCreated)
            {
                try
                {
                    uint windowDpi = GetDpiForWindow(Handle);
                    if (windowDpi >= 96)
                    {
                        return windowDpi / 96f;
                    }
                }
                catch (EntryPointNotFoundException)
                {
                }
                catch (DllNotFoundException)
                {
                }
            }

            using (Graphics g = CreateGraphics())
            {
                if (g.DpiX >= 96f)
                {
                    return g.DpiX / 96f;
                }
            }

            return 1f;
        }

        private void UpdateRegion()
        {
            using (GraphicsPath path = CreateRoundedPath(new RectangleF(0f, 0f, Width, Height), 11f * _scale))
            {
                Region previous = Region;
                Region = new Region(path);
                if (previous != null)
                {
                    previous.Dispose();
                }
            }
        }

        private void OnGlobalKeyDown(int vkCode, int modifierMask, bool extended)
        {
            string nextKey = KeyNames.Get(vkCode, extended);
            int selfBit = KeyNames.ModifierBit(vkCode);
            string nextMod = KeyNames.FormatModifiers(modifierMask & ~selfBit);
            bool changed = !string.Equals(_keyText, nextKey, StringComparison.Ordinal) ||
                           !string.Equals(_modifierText, nextMod, StringComparison.Ordinal);
            bool wasHiddenOrFading = _hidden || _fadeTimer.Enabled;

            _keyText = nextKey;
            _modifierText = nextMod;

            ShowOverlay();
            if (changed || wasHiddenOrFading)
            {
                Invalidate();
            }
        }

        private void ScheduleIdleTimer(int delayMs)
        {
            int interval = Math.Max(50, delayMs);
            _idleTimer.Stop();
            _idleTimer.Interval = interval;
            _idleTimer.Start();
        }

        private static double ElapsedMilliseconds(long startTick)
        {
            return (Stopwatch.GetTimestamp() - startTick) * TicksToMilliseconds;
        }

        private void OnIdleTick(object sender, EventArgs e)
        {
            if (_hidden || _fadeTimer.Enabled)
            {
                _idleTimer.Stop();
                return;
            }

            if (_menu != null && _menu.Visible)
            {
                ScheduleIdleTimer(250);
                return;
            }

            double remaining = FadeDelayMilliseconds - ElapsedMilliseconds(_lastActivityTick);
            if (remaining > 20.0)
            {
                ScheduleIdleTimer((int)Math.Ceiling(remaining));
                return;
            }

            _idleTimer.Stop();

            if (!_hasTrimmed || ElapsedMilliseconds(_lastTrimTick) >= TrimCooldownSeconds * 1000.0)
            {
                TrimWorkingSet();
            }

            _fadeStartTick = Stopwatch.GetTimestamp();
            _fadeTimer.Start();
        }

        private void OnFadeTick(object sender, EventArgs e)
        {
            if (_menu != null && _menu.Visible)
            {
                ShowOverlay();
                return;
            }

            double progress = ElapsedMilliseconds(_fadeStartTick) / (double)FadeDurationMilliseconds;
            double next = ActiveOpacity * (1.0 - progress);
            if (progress >= 1.0 || next <= 0.01)
            {
                _fadeTimer.Stop();
                _idleTimer.Stop();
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
            _lastActivityTick = Stopwatch.GetTimestamp();
            if (_fadeTimer.Enabled)
            {
                _fadeTimer.Stop();
            }

            if (Math.Abs(Opacity - ActiveOpacity) > 0.001)
            {
                Opacity = ActiveOpacity;
            }

            if (_hidden)
            {
                Show();
                _hidden = false;
                EnsureTopMost();
            }

            if (!_idleTimer.Enabled)
            {
                ScheduleIdleTimer(FadeDelayMilliseconds);
            }
        }

        private void EnsureTopMost()
        {
            if (IsHandleCreated)
            {
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
        }

        private void TrimWorkingSet()
        {
            _hasTrimmed = true;
            _lastTrimTick = Stopwatch.GetTimestamp();
            try
            {
                SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
            }
            catch (Exception)
            {
                // 裁剪失败只是多占内存，不影响显示。
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_keyFont == null || _modifierFont == null || _borderPen == null || _borderPath == null)
            {
                return;
            }

            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;

            g.DrawPath(_borderPen, _borderPath);

            float padX = 10f * _scale;
            float contentWidth = Math.Max(1f, Width - padX * 2f);
            if (_modifierText.Length > 0)
            {
                var subRect = new RectangleF(padX, 8f * _scale, contentWidth, 16f * _scale);
                DrawFittedString(g, _modifierText, _modifierFont, _subBrush, subRect);

                var keyRect = new RectangleF(padX, 24f * _scale, contentWidth, Math.Max(1f, Height - 28f * _scale));
                DrawFittedString(g, _keyText, _keyFont, _keyBrush, keyRect);
            }
            else
            {
                var keyRect = new RectangleF(padX, 0f, contentWidth, Height);
                DrawFittedString(g, _keyText, _keyFont, _keyBrush, keyRect);
            }
        }

        private void DrawFittedString(Graphics g, string text, Font font, Brush brush, RectangleF rect)
        {
            SizeF measured = g.MeasureString(text, font, PointF.Empty, _textFormat);
            if (measured.Width <= rect.Width || measured.Width <= 0f || rect.Width <= 0f)
            {
                g.DrawString(text, font, brush, rect, _textFormat);
                return;
            }

            float fit = rect.Width / measured.Width;
            float cx = rect.Left + rect.Width / 2f;
            float cy = rect.Top + rect.Height / 2f;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                g.ScaleTransform(fit, fit);
                g.TranslateTransform(-cx, -cy);
                g.DrawString(text, font, brush, new PointF(cx, cy), _textFormat);
            }
            finally
            {
                g.Restore(state);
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
            if (m.Msg == KeyboardHook.WM_APP_KEYDOWN)
            {
                int vkCode = (int)(m.WParam.ToInt64() & 0xFFFF);
                int state = (int)(m.LParam.ToInt64() & 0xFFFF);
                OnGlobalKeyDown(vkCode, state & 0x0F, (state & KeyboardHook.FlagExtended) != 0);
                return;
            }

            if (Program.ShowExistingMessage != 0 && m.Msg == Program.ShowExistingMessage)
            {
                ShowOverlay();
                EnsureTopMost();
                Invalidate();
                return;
            }

            if (m.Msg == WM_MOUSEACTIVATE)
            {
                // 仅在左键拖动时阻止激活，避免影响右键菜单在失焦或按 Esc 时自动关闭。
                int mouseMsg = (int)((m.LParam.ToInt64() >> 16) & 0xFFFF);
                if (mouseMsg == WM_LBUTTONDOWN)
                {
                    m.Result = new IntPtr(MA_NOACTIVATE);
                    return;
                }
            }

            if (m.Msg == WM_DPICHANGED)
            {
                int newDpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                if (newDpi >= 96)
                {
                    _scale = newDpi / 96f;
                    RECT suggested = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    SetBounds(suggested.Left, suggested.Top, Scale(BaseWidth), Scale(BaseHeight));
                    RebuildResources();
                    UpdateRegion();
                    Invalidate();
                    m.Result = IntPtr.Zero;
                    return;
                }
            }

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

            var autoStartItem = new ToolStripMenuItem("开机自启");
            autoStartItem.CheckOnClick = false;
            autoStartItem.Checked = AutoStart.IsEnabled();
            autoStartItem.Click += (sender, e) =>
            {
                bool target = !AutoStart.IsEnabled();
                bool ok = AutoStart.TrySetEnabled(target);
                autoStartItem.Checked = AutoStart.IsEnabled();
                if (!ok)
                {
                    MessageBox.Show(
                        "无法修改开机自启设置，请检查系统权限或安全软件拦截。",
                        "按键显示",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            };
            menu.Items.Add(autoStartItem);

            var resetItem = new ToolStripMenuItem("重置位置");
            resetItem.Click += (sender, e) =>
            {
                ShowOverlay();
                MoveToDefault();
                SavePosition();
                _saveTimer.Stop();
            };
            menu.Items.Add(resetItem);

            menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += (sender, e) => Close();
            menu.Items.Add(exitItem);

            // 菜单打开时同步自启状态并重置空闲计时，关闭后重新开始 5 秒倒计时。
            menu.Opening += (sender, e) =>
            {
                ShowOverlay();
                autoStartItem.Checked = AutoStart.IsEnabled();
            };
            menu.Closed += (sender, e) => ShowOverlay();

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
            catch (SecurityException)
            {
                // 同上。
            }
            catch (IOException)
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
            if (!area.IntersectsWith(Bounds))
            {
                Location = area.Location;
            }

            float primaryScale = ResolveScale();
            if (Math.Abs(primaryScale - _scale) > 0.001f)
            {
                ApplyScale(primaryScale);
            }

            area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(
                area.Left + (area.Width - Width) / 2,
                area.Top + area.Height - Height - Scale(48));
        }

        private bool IsVisibleOnScreen(Rectangle bounds)
        {
            Screen[] screens = Screen.AllScreens;
            var areas = new Rectangle[screens.Length];
            for (int i = 0; i < screens.Length; i++)
            {
                areas[i] = screens[i].WorkingArea;
            }
            return IsBoundsVisibleOnAreas(bounds, areas, Scale(MinVisibleOverlap));
        }

        internal static bool IsBoundsVisibleOnAreas(Rectangle bounds, Rectangle[] workingAreas, int minOverlap)
        {
            int requiredWidth = Math.Min(bounds.Width, Math.Max(1, minOverlap));
            int requiredHeight = Math.Min(bounds.Height, Math.Max(1, minOverlap));

            for (int i = 0; i < workingAreas.Length; i++)
            {
                Rectangle overlap = Rectangle.Intersect(workingAreas[i], bounds);
                if (overlap.Width >= requiredWidth && overlap.Height >= requiredHeight)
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
                    if (key != null)
                    {
                        key.SetValue("X", Location.X.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
                        key.SetValue("Y", Location.Y.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 注册表写入被策略或安全软件拦截时，位置仅在本次会话内有效。
            }
            catch (SecurityException)
            {
                // 同上。
            }
            catch (IOException)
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

        private static GraphicsPath CreateRoundedPath(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            float diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            if (diameter <= 2f)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180f, 90f);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270f, 90f);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0f, 90f);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private static FontFamily ResolveFontFamily()
        {
            string[] candidates = new string[] { "Microsoft YaHei UI", "Segoe UI" };
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    return new FontFamily(candidates[i]);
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
            if (_trimTimer != null)
            {
                _trimTimer.Stop();
            }
            _hook.Dispose();
            if (_ready)
            {
                SavePosition();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _idleTimer.Dispose();
            _saveTimer.Dispose();
            _fadeTimer.Dispose();
            if (_trimTimer != null)
            {
                _trimTimer.Dispose();
                _trimTimer = null;
            }
            if (_menu != null)
            {
                _menu.Dispose();
            }
            if (_menuFont != null)
            {
                _menuFont.Dispose();
                _menuFont = null;
            }
            if (_keyFont != null)
            {
                _keyFont.Dispose();
                _keyFont = null;
            }
            if (_modifierFont != null)
            {
                _modifierFont.Dispose();
                _modifierFont = null;
            }
            if (_borderPen != null)
            {
                _borderPen.Dispose();
                _borderPen = null;
            }
            if (_borderPath != null)
            {
                _borderPath.Dispose();
                _borderPath = null;
            }
            _keyBrush.Dispose();
            _subBrush.Dispose();
            _textFormat.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int x,
            int y,
            int cx,
            int cy,
            uint uFlags);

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