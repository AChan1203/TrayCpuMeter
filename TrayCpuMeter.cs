// TrayCpuMeter —— 任务栏 CPU 温度 / 占用指示器
// 单文件 .NET Framework 4.x WinForms 程序：无需管理员权限、无第三方依赖。
// 设计要点：
//   * 系统托盘的 XAML 层没有可插入的控件位，因此在任务栏上放一个分层(layered)窗口，
//     紧贴托盘图标左侧，视觉上属于托盘区域，且不遮挡时钟/电池等系统图标。
//   * CPU 占用来自 GetSystemTimes；温度来自 Windows 性能计数器
//     "Thermal Zone Information"（ACPI 热区，非管理员可读）。
//   * 右键可重新定位 / 开关开机自启 / 退出。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace TrayCpuMeter
{
    internal static class Program
    {
        private static Mutex singleInstance;

        [STAThread]
        private static void Main(string[] args)
        {
            Diag.Init();
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--diag", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        Diag.InitFrom(args[i + 1]);
                }
                if (args.Length >= 2 && string.Equals(args[0], "--preview", StringComparison.OrdinalIgnoreCase))
                {
                    PreviewWriter.Write(args[1], ParsePreviewSettings(args));
                    return;
                }
            }

            bool statsOnly = args != null && args.Length > 0 &&
                             string.Equals(args[0], "--stats", StringComparison.OrdinalIgnoreCase);
            bool trafficOnly = args != null && args.Length > 0 &&
                               string.Equals(args[0], "--traffic", StringComparison.OrdinalIgnoreCase);
            // --stats / --traffic 是独立辅助窗口，不占用常驻实例的互斥量；
            // 否则统计窗口打开期间，常驻读数会被误判为重复启动而无法运行。
            if (!statsOnly && !trafficOnly)
            {
                bool createdNew;
                singleInstance = new Mutex(true, @"Local\TrayCpuMeter.SingleInstance", out createdNew);
                if (!createdNew)
                {
                    singleInstance.Dispose();
                    singleInstance = null;
                    return;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (statsOnly)
                {
                    Application.Run(new EnergyForm(new EnergyStore(EnergyStore.DefaultPath)));
                    return;
                }
                if (trafficOnly)
                {
                    Application.Run(new TrafficForm(new TrafficStore(TrafficStore.DefaultPath)));
                    return;
                }
                else
                    Application.Run(new MeterForm());
            }
            catch (Exception ex)
            {
                Diag.Log("fatal: " + ex);
            }
            finally
            {
                if (singleInstance != null)
                {
                    try { singleInstance.ReleaseMutex(); }
                    catch { }
                    singleInstance.Dispose();
                    singleInstance = null;
                }
            }
            GC.KeepAlive(singleInstance);
        }

        // --preview 的可选参数：--layout horizontal|vertical  --components weather,cpu,memory,power,energy,net,traffic
        private static MeterSettings ParsePreviewSettings(string[] args)
        {
            MeterSettings settings = MeterSettings.CreateDefault();
            for (int i = 2; i < args.Length; i++)
            {
                string arg = args[i] ?? "";
                if (string.Equals(arg, "--layout", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string v = (args[i + 1] ?? "").Trim().ToLowerInvariant();
                    settings.Orientation = (v == "horizontal" || v == "h" || v == "横排")
                        ? MeterOrientation.Horizontal : MeterOrientation.Vertical;
                    i++;
                }
                else if (string.Equals(arg, "--components", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    string raw = (args[i + 1] ?? "").Trim().ToLowerInvariant();
                    // 先全部关闭，再打开列表里列出的部件；"all" 表示全部打开。
                    settings.ShowWeather = false;
                    settings.ShowCpu = false;
                    settings.ShowMemory = false;
                    settings.ShowPower = false;
                    settings.ShowEnergy = false;
                    settings.ShowNetSpeed = false;
                    settings.ShowTraffic = false;
                    foreach (string part in raw.Split(new char[] { ',', '，', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        switch (part.Trim())
                        {
                            case "all": settings.EnableAll(); break;
                            case "weather": settings.ShowWeather = true; break;
                            case "cpu": settings.ShowCpu = true; break;
                            case "memory": case "mem": settings.ShowMemory = true; break;
                            case "power": settings.ShowPower = true; break;
                            case "energy": settings.ShowEnergy = true; break;
                            case "net": case "netspeed": settings.ShowNetSpeed = true; break;
                            case "traffic": settings.ShowTraffic = true; break;
                        }
                    }
                    if (!settings.AnyVisible) settings.EnableAll();
                    i++;
                }
            }
            return settings;
        }
    }

    // ------------------------------------------------------------------
    // 诊断日志：默认关闭，仅在 diag.flag / TCM_DIAG=1 / --diag 时启用
    // ------------------------------------------------------------------
    internal static class Diag
    {
        private static readonly object Sync = new object();
        private static string path;

        public static bool Enabled
        {
            get { return path != null; }
        }

        public static void Init()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            if (System.IO.File.Exists(System.IO.Path.Combine(dir, "diag.flag")))
            {
                InitFrom(System.IO.Path.Combine(dir, "diag.log"));
                return;
            }
            if (Environment.GetEnvironmentVariable("TCM_DIAG") == "1")
                InitFrom(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TrayCpuMeter.diag.log"));
        }

        public static void InitFrom(string file)
        {
            try
            {
                System.IO.File.WriteAllText(file, DateTime.Now.ToString("s") + " start" + Environment.NewLine);
                path = file;
            }
            catch
            {
                path = null;
            }
        }

        public static void Log(string message)
        {
            if (path == null) return;
            try
            {
                lock (Sync)
                {
                    System.IO.File.AppendAllText(path,
                        DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
                }
            }
            catch
            {
            }
        }
    }

    // ------------------------------------------------------------------
    // Win32 互操作
    // ------------------------------------------------------------------
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int Cx, Cy;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitCount;
            public uint Compression;
            public uint SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public uint ClrUsed;
            public uint ClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public BITMAPINFOHEADER Header;
            public uint Colors;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int Size;
            public RECT Monitor;
            public RECT Work;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct FILETIME
        {
            public uint Low;
            public uint High;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_NOOWNERZORDER = 0x0200;

        public const int ULW_ALPHA = 0x00000002;
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;

        public const int WM_ERASEBKGND = 0x0014;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_ACTIVATE = 1;
        public const int MA_NOACTIVATE = 3;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string name);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int index, int value);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hWnd, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr dstDc, ref POINT dst, ref SIZE size,
            IntPtr srcDc, ref POINT src, uint colorKey, ref BLENDFUNCTION blend, int flags);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder buffer, int max);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO info, uint usage,
            out IntPtr bits, IntPtr section, uint offset);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
    }

    // ------------------------------------------------------------------
    // 用 UI Automation 找系统托盘的左边界（Win10/11 通用，无需猜测宽度）
    // ------------------------------------------------------------------
    internal static class TrayProbe
    {
        public static int FindTrayLeft(IntPtr taskbar)
        {
            try
            {
                System.Windows.Automation.AutomationElement root =
                    System.Windows.Automation.AutomationElement.FromHandle(taskbar);
                if (root == null) return 0;

                System.Windows.Automation.AutomationElementCollection items =
                    root.FindAll(System.Windows.Automation.TreeScope.Descendants,
                        System.Windows.Automation.Condition.TrueCondition);

                double best = double.MaxValue;
                foreach (System.Windows.Automation.AutomationElement item in items)
                {
                    string automationId = item.Current.AutomationId;
                    // 托盘图标 + 左侧的天气/小组件按钮都算作不可遮挡区域。
                    bool relevant = automationId == "SystemTrayIcon" ||
                                    automationId == "WidgetsButton" ||
                                    automationId == "WeatherButton";
                    if (!relevant) continue;
                    System.Windows.Rect box = item.Current.BoundingRectangle;
                    if (box.Width <= 1 || box.Height <= 1) continue;
                    if (double.IsInfinity(box.Left) || box.Left <= 0) continue;
                    if (box.Left < best) best = box.Left;
                }
                return best == double.MaxValue ? 0 : (int)Math.Round(best);
            }
            catch
            {
                return 0;
            }
        }
    }

    // ------------------------------------------------------------------
    // 主窗口
    // ------------------------------------------------------------------
    internal sealed class MeterForm : Form
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "TrayCpuMeter";
        private const float DividerWidth = 1.6f;

        // 竖排固定较高药丸，横排为单行用较矮药丸与较大字号；竖排时可见行数越少字号越大。
        internal static double PillHeightRatioFor(MeterOrientation orientation)
        {
            return orientation == MeterOrientation.Horizontal ? 0.62 : 0.88;
        }

        internal static double FontHeightRatioFor(MeterOrientation orientation, int verticalRowCount)
        {
            if (orientation == MeterOrientation.Horizontal) return 0.28;
            if (verticalRowCount <= 1) return 0.28;
            if (verticalRowCount == 2) return 0.245;
            return 0.215;
        }

        internal static int PillHeightFor(int barHeight, MeterSettings settings)
        {
            MeterOrientation orientation = settings == null ? MeterOrientation.Vertical : settings.Orientation;
            return Math.Max(20, (int)Math.Round(barHeight * PillHeightRatioFor(orientation)));
        }

        internal static int FontPixelsFor(int barHeight, MeterSettings settings)
        {
            if (settings == null) settings = MeterSettings.CreateDefault();
            int rowCount = BuildRows(settings).Count;
            return Math.Max(11, (int)Math.Round(barHeight * FontHeightRatioFor(settings.Orientation, rowCount)));
        }

        private static readonly MeterComponent[] AllComponents = new MeterComponent[] {
            MeterComponent.Weather, MeterComponent.Cpu, MeterComponent.Memory, MeterComponent.Power,
            MeterComponent.Energy, MeterComponent.NetSpeed, MeterComponent.Traffic
        };

        // 把已启用的部件排成若干行：横排为单行依次并排；竖排按语义分为 天气+CPU / 内存+功耗+用电 / 网速+流量 三组，
        // 关闭的部件自动跳过，整组都关闭则该行消失，剩余行垂直居中分布。
        internal static List<List<MeterComponent>> BuildRows(MeterSettings settings)
        {
            if (settings == null) settings = MeterSettings.CreateDefault();
            List<List<MeterComponent>> rows = new List<List<MeterComponent>>();
            if (settings.Orientation == MeterOrientation.Horizontal)
            {
                List<MeterComponent> row = new List<MeterComponent>();
                foreach (MeterComponent c in AllComponents)
                    if (settings.IsVisible(c)) row.Add(c);
                if (row.Count > 0) rows.Add(row);
                return rows;
            }
            AddVisibleRow(rows, settings, new MeterComponent[] { MeterComponent.Weather, MeterComponent.Cpu });
            AddVisibleRow(rows, settings, new MeterComponent[] { MeterComponent.Memory, MeterComponent.Power, MeterComponent.Energy });
            AddVisibleRow(rows, settings, new MeterComponent[] { MeterComponent.NetSpeed, MeterComponent.Traffic });
            return rows;
        }

        private static void AddVisibleRow(List<List<MeterComponent>> rows, MeterSettings settings, MeterComponent[] candidates)
        {
            List<MeterComponent> row = new List<MeterComponent>();
            foreach (MeterComponent c in candidates)
                if (settings.IsVisible(c)) row.Add(c);
            if (row.Count > 0) rows.Add(row);
        }

        private readonly System.Windows.Forms.Timer tickTimer;
        private MeterSettings settings;
        private MeterSettingsForm settingsForm;
        private ContextMenuStrip menu;
        private ToolStripMenuItem headerItem;
        private ToolStripMenuItem autoStartItem;
        private EnergyForm statsForm;
        private EnergyStore energyStore;
        private TrafficForm trafficForm;
        private TrafficStore trafficStore;
        private NetworkSampler networkSampler;
        private WeatherService weatherService;
        private WeatherReading previewWeather;
        private DateTime lastEnergySampleUtc;
        private bool energyBaseline;
        private DateTime lastEnergySaveUtc;
        private double previewAllTimeKwh = double.NaN;
        private DateTime lastTrafficSaveUtc;
        private double netRxSmooth = double.NaN;
        private double netTxSmooth = double.NaN;
        private string lastLoggedNetworkAdapter = "";
        private double previewNetRx = double.NaN;
        private double previewNetTx = double.NaN;
        private double previewTodayTraffic = double.NaN;

        private Bitmap surface;
        private Font meterFont;
        private int meterFontPixels;

        private ulong prevIdle, prevKernel, prevUser;
        private bool cpuBaseline;
        private double cpuSmooth = double.NaN;
        private double tempSmooth = double.NaN;
        private double memoryUsedGb = double.NaN;
        private int memoryPercent = -1;
        private PowerReader powerReader;
        private double cpuPowerW = double.NaN;
        private double gpuPowerW = double.NaN;
        private double totalPowerW = double.NaN;

        private PerformanceCounter tempCounter;
        private bool tempIsHighPrecision;
        private int counterMisses;

        private IntPtr taskbar;
        private Native.RECT taskbarRect;
        private int trayLeft;
        private bool probing;
        private readonly object probeSync = new object();

        private string drawnKey;
        private Rectangle drawnRect;
        private bool darkTheme = true;
        private int ticks;
        private string lastCoverClass = "";
        private string lastLoggedText = "";

        public MeterForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = "CPU 状态指示器";
            DoubleBuffered = true;
            Location = new Point(-4000, -4000);
            Size = new Size(16, 16);

            darkTheme = ReadDarkTheme();
            settings = MeterSettings.Load(MeterSettings.DefaultPath);

            tickTimer = new System.Windows.Forms.Timer();
            tickTimer.Interval = 1000;
            tickTimer.Tick += OnTick;

            BuildMenu();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle = cp.ExStyle | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        // 分层窗口的内容全部由 UpdateLayeredWindow 提供，这里不参与 GDI 绘制
        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW);
            Diag.Log("handle=" + Handle + " ex=0x" + ex.ToString("X") + " dpi=" + Native.GetDpiForWindow(Handle));
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            SampleCpu();
            SampleTemperature();
            SampleMemory();
            powerReader = new PowerReader();
            SamplePower();
            energyStore = new EnergyStore(EnergyStore.DefaultPath);
            lastEnergySaveUtc = DateTime.UtcNow;
            trafficStore = new TrafficStore(TrafficStore.DefaultPath);
            lastTrafficSaveUtc = DateTime.UtcNow;
            networkSampler = new NetworkSampler();
            weatherService = new WeatherService();
            UpdateLayout(true);
            tickTimer.Start();
        }

        // ---------------- 每秒一次 ----------------
        private void OnTick(object sender, EventArgs e)
        {
            ticks++;
            try
            {
                SampleCpu();
                SampleTemperature();
                SampleMemory();
                SamplePower();
                AccrueEnergy();
                SampleNetwork();
                if (energyStore != null && energyStore.IsDirty &&
                    (DateTime.UtcNow - lastEnergySaveUtc).TotalSeconds >= 30)
                {
                    energyStore.Save();
                    lastEnergySaveUtc = DateTime.UtcNow;
                }
                if (trafficStore != null && trafficStore.IsDirty &&
                    (DateTime.UtcNow - lastTrafficSaveUtc).TotalSeconds >= 30)
                {
                    trafficStore.Save();
                    lastTrafficSaveUtc = DateTime.UtcNow;
                }
                if (ticks % 20 == 0) darkTheme = ReadDarkTheme();
                UpdateLayout(false);
            }
            catch (Exception ex)
            {
                Diag.Log("tick: " + ex.GetType().Name + " " + ex.Message);
            }
        }

        // ---------------- CPU 占用 ----------------
        private void SampleCpu()
        {
            Native.FILETIME idleTime, kernelTime, userTime;
            if (!Native.GetSystemTimes(out idleTime, out kernelTime, out userTime)) return;

            ulong idle = ((ulong)idleTime.High << 32) | idleTime.Low;
            ulong kernel = ((ulong)kernelTime.High << 32) | kernelTime.Low;
            ulong user = ((ulong)userTime.High << 32) | userTime.Low;

            if (!cpuBaseline)
            {
                prevIdle = idle;
                prevKernel = kernel;
                prevUser = user;
                cpuBaseline = true;
                return;
            }

            ulong dIdle = idle - prevIdle;
            ulong dKernel = kernel - prevKernel;
            ulong dUser = user - prevUser;
            prevIdle = idle;
            prevKernel = kernel;
            prevUser = user;

            ulong total = dKernel + dUser;
            if (total == 0) return;

            double busy = total > dIdle ? (double)(total - dIdle) : 0.0;
            double percent = busy * 100.0 / total;
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            cpuSmooth = double.IsNaN(cpuSmooth) ? percent : cpuSmooth * 0.55 + percent * 0.45;
        }

        // ---------------- 内存占用 ----------------
        private void SampleMemory()
        {
            Native.MEMORYSTATUSEX status = new Native.MEMORYSTATUSEX();
            status.Length = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            if (!Native.GlobalMemoryStatusEx(ref status)) return;

            memoryPercent = (int)status.MemoryLoad;
            ulong used = status.TotalPhys > status.AvailPhys ? status.TotalPhys - status.AvailPhys : 0;
            memoryUsedGb = used / 1073741824.0;
        }

        // ---------------- CPU 温度（ACPI 热区） ----------------
        private void SampleTemperature()
        {
            if (tempCounter == null)
            {
                if (counterMisses > 5) return;
                TryCreateCounter();
                if (tempCounter == null) return;
            }

            try
            {
                float value = tempCounter.NextValue();
                double celsius = tempIsHighPrecision ? value / 10.0 - 273.15 : value - 273.15;
                if (celsius < -20 || celsius > 130) throw new InvalidOperationException("implausible");
                counterMisses = 0;
                tempSmooth = double.IsNaN(tempSmooth) ? celsius : tempSmooth * 0.7 + celsius * 0.3;
            }
            catch
            {
                counterMisses++;
                if (counterMisses > 5)
                {
                    try { tempCounter.Dispose(); }
                    catch { }
                    tempCounter = null;
                    tempSmooth = double.NaN;
                }
            }
        }

        private void TryCreateCounter()
        {
            string[] counterNames = new string[] { "High Precision Temperature", "Temperature" };
            foreach (string counterName in counterNames)
            {
                try
                {
                    PerformanceCounterCategory category = new PerformanceCounterCategory("Thermal Zone Information");
                    string[] instances = category.GetInstanceNames();
                    if (instances == null || instances.Length == 0) continue;

                    PerformanceCounter counter = new PerformanceCounter(
                        "Thermal Zone Information", counterName, instances[0], true);
                    float probe = counter.NextValue();
                    if (float.IsNaN(probe))
                    {
                        counter.Dispose();
                        continue;
                    }
                    tempCounter = counter;
                    tempIsHighPrecision = counterName.StartsWith("High", StringComparison.Ordinal);
                    return;
                }
                catch
                {
                }
            }
            counterMisses = 6;
            tempSmooth = double.NaN;
        }

        // ---------------- 定位 ----------------
        private void UpdateLayout(bool force)
        {
            IntPtr trayWnd = Native.FindWindow("Shell_TrayWnd", null);
            if (trayWnd == IntPtr.Zero)
            {
                HideMeter();
                return;
            }

            Native.RECT rect;
            if (!Native.GetWindowRect(trayWnd, out rect))
            {
                HideMeter();
                return;
            }

            int barHeight = rect.Bottom - rect.Top;
            if (barHeight < 16 || barHeight > 200)
            {
                HideMeter();
                return;
            }

            Native.MONITORINFO monitor = new Native.MONITORINFO();
            monitor.Size = Marshal.SizeOf(typeof(Native.MONITORINFO));
            IntPtr monitorHandle = Native.MonitorFromWindow(trayWnd, 2);
            if (monitorHandle == IntPtr.Zero || !Native.GetMonitorInfo(monitorHandle, ref monitor))
            {
                HideMeter();
                return;
            }

            // 任务栏缩回（自动隐藏 / 全屏应用）时不显示
            if (rect.Top >= monitor.Monitor.Bottom - 4)
            {
                HideMeter();
                return;
            }

            bool barChanged = trayWnd != taskbar || rect.Left != taskbarRect.Left ||
                              rect.Top != taskbarRect.Top || rect.Right != taskbarRect.Right ||
                              rect.Bottom != taskbarRect.Bottom;
            if (barChanged || force)
            {
                taskbar = trayWnd;
                taskbarRect = rect;
            }

            if (trayLeft <= 0 || ticks % 10 == 0) StartProbe(trayWnd);

            int pillHeight = PillHeightFor(barHeight, settings);
            int fontPixels = FontPixelsFor(barHeight, settings);
            if (meterFont == null || fontPixels != meterFontPixels)
            {
                if (meterFont != null) meterFont.Dispose();
                meterFont = CreateFont(fontPixels);
                meterFontPixels = fontPixels;
            }

            int pillWidth = MeasurePill(pillHeight);
            int gap = Math.Max(6, (int)Math.Round(barHeight * 0.14));
            int trayEdge = trayLeft > 0
                ? trayLeft
                : monitor.Monitor.Right - (int)Math.Round(421.0 * barHeight / 72.0);
            int x = trayEdge - gap - pillWidth;
            if (x < monitor.Monitor.Left + 4) x = monitor.Monitor.Left + 4;
            int y = rect.Top + (barHeight - pillHeight) / 2;

            Rectangle target = new Rectangle(x, y, pillWidth, pillHeight);
            if (Bounds != target) Bounds = target;

            string key = BuildTextKey();
            if (force || key != drawnKey || target != drawnRect)
            {
                drawnKey = key;
                drawnRect = target;
                Render();
            }

            if (!Visible) Show();
            KeepOnTop();

            if (force || barChanged)
            {
                Diag.Log("layout bar=" + rect.Left + "," + rect.Top + " " + (rect.Right - rect.Left) + "x" + barHeight +
                         " monitor=" + (monitor.Monitor.Right - monitor.Monitor.Left) + "x" +
                         (monitor.Monitor.Bottom - monitor.Monitor.Top) + " trayLeft=" + trayLeft +
                         " pill=" + pillWidth + "x" + pillHeight + " at=" + x + "," + y + " dark=" + darkTheme);
            }
        }

        private static Font CreateFont(int pixelSize)
        {
            try
            {
                return new Font("Segoe UI", pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            catch
            {
                return new Font(FontFamily.GenericSansSerif, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel);
            }
        }

        private void StartProbe(IntPtr trayWnd)
        {
            lock (probeSync)
            {
                if (probing) return;
                probing = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                int left = 0;
                try { left = TrayProbe.FindTrayLeft(trayWnd); }
                catch { left = 0; }
                lock (probeSync)
                {
                    probing = false;
                    if (left > 0 && trayWnd == taskbar) trayLeft = left;
                }
            });
        }

        private void HideMeter()
        {
            if (Visible) Hide();
        }

        private void KeepOnTop()
        {
            if (!Visible) return;
            Native.POINT probe = new Native.POINT();
            probe.X = Left + Width / 2;
            probe.Y = Top + Height / 2;
            IntPtr above = Native.WindowFromPoint(probe);
            string cls = ClassOf(above);
            if (cls != lastCoverClass && above != Handle)
            {
                lastCoverClass = cls;
                Diag.Log("cover=" + above + " class=" + cls + " taskbar=" + taskbar);
            }
            if (above == Handle || above == IntPtr.Zero) return;
            // 只有被任务栏本身压住时才抢回 z 序；开始菜单/系统飞窗弹出时保持让位
            if (above == taskbar || cls == "Shell_TrayWnd")
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            }
        }

        private static string ClassOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            System.Text.StringBuilder buffer = new System.Text.StringBuilder(256);
            Native.GetClassName(hwnd, buffer, 256);
            return buffer.ToString();
        }

        // ---------------- 文本与配色 ----------------
        private string TemperatureText()
        {
            if (double.IsNaN(tempSmooth)) return "--";
            return ((int)Math.Round(tempSmooth)).ToString();
        }

        private string UsageText()
        {
            if (double.IsNaN(cpuSmooth)) return "--";
            int value = (int)Math.Round(cpuSmooth);
            if (value < 0) value = 0;
            if (value > 100) value = 100;
            return value.ToString();
        }

        private string MemoryText()
        {
            if (double.IsNaN(memoryUsedGb)) return "--";
            if (memoryUsedGb >= 100) return ((int)Math.Round(memoryUsedGb)).ToString();
            return memoryUsedGb.ToString("0.0");
        }

        private string MemoryPercentText()
        {
            if (memoryPercent < 0) return "--";
            return memoryPercent.ToString();
        }

        private void SamplePower()
        {
            if (powerReader == null) return;
            double cpu, gpu, total;
            powerReader.Read(out cpu, out gpu, out total);
            cpuPowerW = cpu;
            gpuPowerW = gpu;
            totalPowerW = total;
        }

        // 把实时功耗按时间积分成用电量（Wh）。系统睡眠/休眠造成的大间隔不计入，
        // 避免把睡眠时间也当成满功耗用电。
        private void AccrueEnergy()
        {
            if (energyStore == null) return;
            DateTime nowUtc = DateTime.UtcNow;
            if (double.IsNaN(totalPowerW) || totalPowerW < 0)
            {
                energyBaseline = false;
                return;
            }
            if (!energyBaseline)
            {
                lastEnergySampleUtc = nowUtc;
                energyBaseline = true;
                return;
            }
            double seconds = (nowUtc - lastEnergySampleUtc).TotalSeconds;
            lastEnergySampleUtc = nowUtc;
            if (seconds <= 0.2 || seconds > 15.0) return;
            if (seconds > 5.0) seconds = 5.0;
            energyStore.Add(DateTime.Now, seconds, totalPowerW);
        }

        // ---------------- 网速 / 流量 ----------------
        // 每秒读主网络接口的累计收发字节：速率用于显示（轻平滑），增量按小时累计进 TrafficStore。
        private void SampleNetwork()
        {
            if (networkSampler == null) return;
            double seconds, rxDelta, txDelta, rxRate, txRate;
            bool ok = networkSampler.Sample(out seconds, out rxDelta, out txDelta, out rxRate, out txRate);
            string adapterName = networkSampler.InterfaceName ?? "";
            if (adapterName != lastLoggedNetworkAdapter)
            {
                lastLoggedNetworkAdapter = adapterName;
                Diag.Log("net adapter=\"" + adapterName + "\" index=" + networkSampler.InterfaceIndex +
                         " status=" + networkSampler.Status);
            }
            if (!ok)
            {
                // 采不到有效帧（首帧基线、网卡断开、休眠唤醒后的大间隔）时清空显示，
                // 不把断开前的旧速率一直留在任务栏上。
                netRxSmooth = double.NaN;
                netTxSmooth = double.NaN;
                return;
            }
            netRxSmooth = double.IsNaN(netRxSmooth) ? rxRate : netRxSmooth * 0.5 + rxRate * 0.5;
            netTxSmooth = double.IsNaN(netTxSmooth) ? txRate : netTxSmooth * 0.5 + txRate * 0.5;
            if (trafficStore != null && seconds > 0 && (rxDelta > 0 || txDelta > 0))
                trafficStore.Add(DateTime.Now, seconds, rxDelta, txDelta);
        }

        private double TodayTrafficValue()
        {
            if (!double.IsNaN(previewTodayTraffic)) return previewTodayTraffic;
            if (trafficStore == null) return double.NaN;
            DateTime today = DateTime.Today;
            return trafficStore.TotalBytes(today, today.AddDays(1));
        }

        private string TodayTrafficText()
        {
            double value = TodayTrafficValue();
            if (double.IsNaN(value)) return "--";
            return NetFormat.FormatBytes(value);
        }

        private string NetRxRateText()
        {
            if (!double.IsNaN(previewNetRx)) return NetFormat.FormatRate(previewNetRx, true);
            if (double.IsNaN(netRxSmooth)) return "--";
            return NetFormat.FormatRate(netRxSmooth, true);
        }

        private string NetTxRateText()
        {
            if (!double.IsNaN(previewNetTx)) return NetFormat.FormatRate(previewNetTx, true);
            if (double.IsNaN(netTxSmooth)) return "--";
            return NetFormat.FormatRate(netTxSmooth, true);
        }

        private string NetworkAdapterName()
        {
            if (networkSampler == null) return "";
            return networkSampler.InterfaceName ?? "";
        }

        // 任务栏读数显示“有史以来”的累计用电（全部历史记录），而不是当天用量。
        private double AllTimeKwhValue()
        {
            if (!double.IsNaN(previewAllTimeKwh)) return previewAllTimeKwh;
            if (energyStore == null) return double.NaN;
            return energyStore.TotalWh(DateTime.MinValue, DateTime.MaxValue) / 1000.0;
        }

        private string AllTimeKwhText()
        {
            double value = AllTimeKwhValue();
            if (double.IsNaN(value)) return "--";
            if (value < 0) value = 0;
            if (value < 100.0) return value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            return value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        // 天气读数：预览时用模拟读数，运行时取后台天气服务的最新结果。
        private WeatherReading WeatherNow()
        {
            if (previewWeather != null) return previewWeather;
            return weatherService == null ? null : weatherService.Read();
        }

        private string WeatherPlaceText()
        {
            WeatherReading reading = WeatherNow();
            if (reading != null && !string.IsNullOrEmpty(reading.Place)) return reading.Place;
            return WeatherService.ResolvePlace();
        }

        private string WeatherTempDigitsText()
        {
            WeatherReading reading = WeatherNow();
            if (reading == null || double.IsNaN(reading.TemperatureC) || double.IsInfinity(reading.TemperatureC))
                return "--";
            int value = (int)Math.Round(reading.TemperatureC);
            if (value == 0) value = 0;
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private string WeatherConditionText()
        {
            WeatherReading reading = WeatherNow();
            if (reading != null)
            {
                if (!string.IsNullOrEmpty(reading.Condition)) return reading.Condition;
                return WeatherCodes.Describe(reading.Code);
            }
            if (weatherService != null && weatherService.Status == "初始化") return "加载中";
            return "暂无";
        }

        private int WeatherIconKind()
        {
            WeatherReading reading = WeatherNow();
            if (reading == null) return 2;
            return WeatherCodes.IconKind(reading.Code);
        }

        private string WeatherKey()
        {
            WeatherReading reading = WeatherNow();
            if (reading == null)
                return "none/" + WeatherConditionText() + "/" + WeatherPlaceText();
            return (reading.Place ?? "") + "/" + reading.TemperatureC.ToString("0.0", CultureInfo.InvariantCulture) +
                   "/" + reading.Code + "/" + reading.Condition + "/" + WeatherConditionText();
        }

        private string PowerText()
        {
            if (double.IsNaN(totalPowerW)) return "--";
            int value = (int)Math.Round(totalPowerW);
            if (value < 0) value = 0;
            return value.ToString();
        }

        private string PowerDetailText()
        {
            if (double.IsNaN(totalPowerW)) return "功耗 --";
            string detail = "功耗 " + PowerText() + "W";
            if (double.IsNaN(cpuPowerW) && double.IsNaN(gpuPowerW)) return detail;
            string parts = "";
            if (!double.IsNaN(cpuPowerW)) parts += "CPU " + ((int)Math.Round(cpuPowerW)) + "W";
            if (!double.IsNaN(gpuPowerW))
            {
                if (parts.Length > 0) parts += " + ";
                parts += "显卡 " + ((int)Math.Round(gpuPowerW)) + "W";
            }
            return detail + "（" + parts + "）";
        }

        private string BuildTextKey()
        {
            return TemperatureText() + "/" + UsageText() + "/" + MemoryText() + "/" + MemoryPercentText() +
                   "/" + PowerText() + "/" + AllTimeKwhText() + "/" + NetRxRateText() + "/" + NetTxRateText() +
                   "/" + TodayTrafficText() + "/" + WeatherKey() + "/" + (darkTheme ? "d" : "l") +
                   "/" + settings.Signature();
        }

        private Color TempColor(double celsius)
        {
            if (double.IsNaN(celsius))
                return darkTheme ? Color.FromArgb(255, 168, 172, 180) : Color.FromArgb(255, 96, 100, 108);
            if (celsius >= 90.0) return Color.FromArgb(255, 226, 66, 60);
            if (celsius >= 80.0)
                return darkTheme ? Color.FromArgb(255, 240, 180, 92) : Color.FromArgb(255, 166, 94, 20);
            return darkTheme ? Color.FromArgb(255, 244, 246, 250) : Color.FromArgb(255, 22, 24, 28);
        }

        private Color NeutralColor()
        {
            return darkTheme ? Color.FromArgb(255, 222, 226, 234) : Color.FromArgb(255, 44, 48, 56);
        }

        private static Color Dim(Color baseColor, int alpha)
        {
            return Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);
        }

        private Color DividerColor()
        {
            return darkTheme ? Color.FromArgb(90, 255, 255, 255) : Color.FromArgb(90, 0, 0, 0);
        }

        private static bool ReadDarkTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("SystemUsesLightTheme");
                        if (value is int) return (int)value == 0;
                    }
                }
            }
            catch
            {
            }
            return true;
        }

        // ---------------- 排版与绘制 ----------------
        private float MeasureText(Graphics g, string text)
        {
            if (meterFont == null) return 0f;
            return g.MeasureString(text, meterFont, new PointF(0, 0), StringFormat.GenericTypographic).Width;
        }

        // 各段宽度：数值槽预留固定宽度，数字位数变化时不在行内左右跳。
        private struct MeterSlots
        {
            public float TempDigits, TempUnit, UsageDigits, UsageUnit;
            public float MemoryDigits, MemoryUnit, MemoryPctDigits, MemoryPctUnit;
            public float PowerDigits, PowerUnit, EnergyLabel, EnergyDigits, EnergyUnit;
            public float WeatherPlace, WeatherTempDigits, WeatherTempUnit, WeatherCond;
            public float ArrowDownW, ArrowUpW, NetRxSlot, NetTxSlot, TodayLabelW, TrafficDigits;
        }

        private int UnitGap() { return Math.Max(3, (int)Math.Round(meterFontPixels * 0.24)); }
        private int DividerGap() { return Math.Max(4, (int)Math.Round(meterFontPixels * 0.45)); }
        private int SidePad() { return Math.Max(2, (int)Math.Round(meterFontPixels * 0.25)); }
        private int WeatherIconGap() { return Math.Max(3, (int)Math.Round(meterFontPixels * 0.24)); }
        private int WeatherIconSize() { return Math.Max(12, (int)Math.Round(meterFontPixels * 1.20)); }
        private int RowGap(int pillHeight) { return Math.Max(2, (int)Math.Round(pillHeight * 0.035)); }
        private int ArrowGap() { return Math.Max(1, (int)Math.Round(meterFontPixels * 0.10)); }

        private MeterSlots MeasureSlots(Graphics g)
        {
            MeterSlots s = new MeterSlots();
            s.TempDigits = Math.Max(MeasureText(g, TemperatureText()), MeasureText(g, "88"));
            s.TempUnit = MeasureText(g, "°C");
            s.UsageDigits = Math.Max(MeasureText(g, UsageText()), MeasureText(g, "99"));
            s.UsageUnit = MeasureText(g, "%");
            s.MemoryDigits = Math.Max(MeasureText(g, MemoryText()), MeasureText(g, "88.8"));
            s.MemoryUnit = MeasureText(g, "G");
            s.MemoryPctDigits = Math.Max(MeasureText(g, MemoryPercentText()), MeasureText(g, "99"));
            s.MemoryPctUnit = MeasureText(g, "%");
            s.PowerDigits = Math.Max(MeasureText(g, PowerText()), MeasureText(g, "888"));
            s.PowerUnit = MeasureText(g, "W");
            s.EnergyLabel = MeasureText(g, "累计");
            s.EnergyDigits = Math.Max(MeasureText(g, AllTimeKwhText()), MeasureText(g, "0.000"));
            s.EnergyUnit = MeasureText(g, "度");

            // 天气段按当前文字宽度排版（天气每 10 分钟才变一次，不需要逐帧防抖预留）。
            s.WeatherPlace = Math.Max(MeasureText(g, WeatherPlaceText()), MeasureText(g, "孝感"));
            s.WeatherTempDigits = MeasureText(g, WeatherTempDigitsText());
            s.WeatherTempUnit = MeasureText(g, "°C");
            s.WeatherCond = Math.Max(MeasureText(g, WeatherConditionText()), MeasureText(g, "晴"));

            // 网速与今日流量：数值槽按常见最大值预留，每位数变化时行内不抖动。
            s.ArrowDownW = MeasureText(g, "↓");
            s.ArrowUpW = MeasureText(g, "↑");
            s.NetRxSlot = Math.Max(MeasureText(g, NetRxRateText()), MeasureText(g, "88.8M/s"));
            s.NetTxSlot = Math.Max(MeasureText(g, NetTxRateText()), MeasureText(g, "88.8M/s"));
            s.TodayLabelW = MeasureText(g, "今日");
            s.TrafficDigits = Math.Max(MeasureText(g, TodayTrafficText()), MeasureText(g, "88.8GB"));
            return s;
        }

        private float ComponentWidth(MeterSlots s, MeterComponent c)
        {
            int unitGap = UnitGap();
            float divGap = DividerGap();
            switch (c)
            {
                case MeterComponent.Weather:
                    return WeatherIconSize() + WeatherIconGap() + s.WeatherPlace + unitGap +
                           s.WeatherTempDigits + s.WeatherTempUnit + unitGap + s.WeatherCond;
                case MeterComponent.Cpu:
                    return s.TempDigits + s.TempUnit + unitGap + s.UsageDigits + s.UsageUnit;
                case MeterComponent.Memory:
                    return s.MemoryDigits + s.MemoryUnit + unitGap + s.MemoryPctDigits + s.MemoryPctUnit;
                case MeterComponent.Power:
                    return s.PowerDigits + s.PowerUnit;
                case MeterComponent.Energy:
                    return s.EnergyLabel + unitGap + s.EnergyDigits + s.EnergyUnit;
                case MeterComponent.NetSpeed:
                    return s.ArrowDownW + ArrowGap() + s.NetRxSlot + divGap +
                           s.ArrowUpW + ArrowGap() + s.NetTxSlot;
                case MeterComponent.Traffic:
                    return s.TodayLabelW + unitGap + s.TrafficDigits;
                default:
                    return 0f;
            }
        }

        private float RowWidth(MeterSlots s, List<MeterComponent> row)
        {
            if (row == null || row.Count == 0) return 0f;
            float width = 0f;
            float dividerBlock = DividerGap() * 2 + DividerWidth;
            for (int i = 0; i < row.Count; i++)
            {
                if (i > 0) width += dividerBlock;
                width += ComponentWidth(s, row[i]);
            }
            return width;
        }

        private int MeasurePill(int pillHeight)
        {
            using (Bitmap scratch = new Bitmap(4, 4))
            using (Graphics g = Graphics.FromImage(scratch))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                MeterSlots s = MeasureSlots(g);
                List<List<MeterComponent>> rows = BuildRows(settings);
                float content = 0f;
                for (int i = 0; i < rows.Count; i++)
                    content = Math.Max(content, RowWidth(s, rows[i]));
                return (int)Math.Ceiling(content) + SidePad() * 2 + 2;
            }
        }

        internal void SetPreviewSettings(MeterSettings value)
        {
            settings = (value ?? MeterSettings.CreateDefault()).Clone();
        }

        internal void ConfigurePreview(int pillHeight, double temp, double usage, bool dark)
        {
            darkTheme = dark;
            tempSmooth = temp;
            cpuSmooth = usage;
            memoryUsedGb = 12.4;
            memoryPercent = 68;
            cpuPowerW = 48;
            gpuPowerW = 30;
            totalPowerW = 78;
            previewAllTimeKwh = 12.345;
            WeatherReading sampleWeather = new WeatherReading();
            sampleWeather.Place = "孝感";
            sampleWeather.TemperatureC = -2;
            sampleWeather.Code = 0;
            sampleWeather.Condition = WeatherCodes.Describe(sampleWeather.Code);
            previewWeather = sampleWeather;
            previewNetRx = 2.45 * 1024 * 1024;
            previewNetTx = 156 * 1024;
            previewTodayTraffic = 1.28 * 1024 * 1024 * 1024;
            int barHeight = (int)Math.Round(pillHeight / PillHeightRatioFor(settings.Orientation));
            int fontPixels = FontPixelsFor(barHeight, settings);
            if (meterFont != null) meterFont.Dispose();
            meterFont = CreateFont(fontPixels);
            meterFontPixels = fontPixels;
        }

        internal int MeasurePillPublic(int pillHeight)
        {
            return MeasurePill(pillHeight);
        }

        private void EnsureSurface(int width, int height)
        {
            if (surface != null && surface.Width == width && surface.Height == height) return;
            if (surface != null) surface.Dispose();
            surface = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        }

        private void Render()
        {
            int width = Width;
            int height = Height;
            if (width < 8 || height < 8) return;
            EnsureSurface(width, height);
            using (Graphics g = Graphics.FromImage(surface))
            {
                g.Clear(Color.Transparent);
                DrawContent(g, width, height);
            }
            PushSurface();
        }

        internal void DrawContent(Graphics g, int width, int height)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // 1/255 的近乎全透明底色：肉眼不可见，但让整块区域可点击（右键菜单），
            // 同时避免文字之间的空隙让鼠标穿透到任务栏。
            using (SolidBrush hitArea = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                g.FillRectangle(hitArea, 0, 0, width, height);

            MeterSlots s = MeasureSlots(g);
            List<List<MeterComponent>> rows = BuildRows(settings);
            if (rows.Count == 0) return;

            if (Diag.Enabled)
            {
                string snapshot = (settings.Orientation == MeterOrientation.Horizontal ? "H/" : "V/") +
                                  settings.Signature() + " " + WeatherPlaceText() + " " +
                                  WeatherTempDigitsText() + "°C " + WeatherConditionText() + " | " +
                                  TemperatureText() + "°C " + UsageText() + "% / " + MemoryText() + "G " +
                                  MemoryPercentText() + "% / " + PowerText() + "W (" +
                                  cpuPowerW.ToString("0") + "+" + gpuPowerW.ToString("0") + ") / 累计 " +
                                  AllTimeKwhText() + "度 / ↓" + NetRxRateText() + " ↑" + NetTxRateText() +
                                  " / 今日流量 " + TodayTrafficText();
                if (snapshot != lastLoggedText)
                {
                    lastLoggedText = snapshot;
                    Diag.Log("text=\"" + snapshot + "\" w=" + width + "h=" + height +
                             " rows=" + rows.Count + " font=" + meterFontPixels);
                }
            }

            float divGap = DividerGap();
            int rowGap = RowGap(height);
            float rowHeight = (height - rowGap * (rows.Count - 1)) / rows.Count;
            for (int r = 0; r < rows.Count; r++)
            {
                List<MeterComponent> row = rows[r];
                float rowWidth = RowWidth(s, row);
                float centerY = rowHeight / 2f + r * (rowHeight + rowGap);
                float cursor = (width - rowWidth) / 2f;
                for (int i = 0; i < row.Count; i++)
                {
                    if (i > 0)
                    {
                        cursor += divGap;
                        DrawDivider(g, cursor, centerY, rowHeight);
                        cursor += DividerWidth + divGap;
                    }
                    cursor = DrawComponent(g, s, row[i], cursor, centerY, rowHeight);
                }
            }
        }

        private void DrawDivider(Graphics g, float x, float centerY, float rowHeight)
        {
            using (SolidBrush dividerBrush = new SolidBrush(DividerColor()))
                g.FillRectangle(dividerBrush,
                    new RectangleF(x, centerY - rowHeight * 0.31f, DividerWidth, rowHeight * 0.62f));
        }

        private float DrawComponent(Graphics g, MeterSlots s, MeterComponent c, float x, float centerY, float rowHeight)
        {
            int unitGap = UnitGap();
            float divGap = DividerGap();
            int arrowGap = ArrowGap();
            Color neutral = NeutralColor();
            using (SolidBrush unitBrush = new SolidBrush(Dim(neutral, 185)))
            using (SolidBrush neutralBrush = new SolidBrush(neutral))
            using (SolidBrush placeBrush = new SolidBrush(Dim(neutral, 205)))
            using (SolidBrush conditionBrush = new SolidBrush(Dim(neutral, 228)))
            using (SolidBrush arrowBrush = new SolidBrush(Dim(neutral, 200)))
            {
                float cursor = x;
                switch (c)
                {
                    case MeterComponent.Weather:
                    {
                        int icon = WeatherIconSize();
                        WeatherIconPainter.Draw(g, WeatherIconKind(), darkTheme, cursor, centerY - icon / 2f, icon);
                        cursor += icon + WeatherIconGap();
                        DrawSegment(g, WeatherPlaceText(), placeBrush, cursor, centerY);
                        cursor += s.WeatherPlace + unitGap;
                        float weatherTempWidth = MeasureText(g, WeatherTempDigitsText());
                        DrawSegment(g, WeatherTempDigitsText(), neutralBrush,
                            cursor + (s.WeatherTempDigits - weatherTempWidth), centerY);
                        cursor += s.WeatherTempDigits;
                        DrawSegment(g, "°C", unitBrush, cursor, centerY);
                        cursor += s.WeatherTempUnit + unitGap;
                        DrawSegment(g, WeatherConditionText(), conditionBrush, cursor, centerY);
                        cursor += s.WeatherCond;
                        break;
                    }
                    case MeterComponent.Cpu:
                    {
                        Color tempColor = TempColor(tempSmooth);
                        using (SolidBrush tempBrush = new SolidBrush(tempColor))
                        using (SolidBrush tempUnitBrush = new SolidBrush(Dim(tempColor, 190)))
                        {
                            float tempWidth = MeasureText(g, TemperatureText());
                            DrawSegment(g, TemperatureText(), tempBrush, cursor + (s.TempDigits - tempWidth), centerY);
                            cursor += s.TempDigits;
                            DrawSegment(g, "°C", tempUnitBrush, cursor, centerY);
                            cursor += s.TempUnit + unitGap;
                        }
                        float usageWidth = MeasureText(g, UsageText());
                        DrawSegment(g, UsageText(), neutralBrush, cursor + (s.UsageDigits - usageWidth), centerY);
                        cursor += s.UsageDigits;
                        DrawSegment(g, "%", unitBrush, cursor, centerY);
                        cursor += s.UsageUnit;
                        break;
                    }
                    case MeterComponent.Memory:
                    {
                        float memoryWidth = MeasureText(g, MemoryText());
                        DrawSegment(g, MemoryText(), neutralBrush, cursor + (s.MemoryDigits - memoryWidth), centerY);
                        cursor += s.MemoryDigits;
                        DrawSegment(g, "G", unitBrush, cursor, centerY);
                        cursor += s.MemoryUnit + unitGap;
                        float memPctWidth = MeasureText(g, MemoryPercentText());
                        DrawSegment(g, MemoryPercentText(), neutralBrush,
                            cursor + (s.MemoryPctDigits - memPctWidth), centerY);
                        cursor += s.MemoryPctDigits;
                        DrawSegment(g, "%", unitBrush, cursor, centerY);
                        cursor += s.MemoryPctUnit;
                        break;
                    }
                    case MeterComponent.Power:
                    {
                        float powerWidth = MeasureText(g, PowerText());
                        DrawSegment(g, PowerText(), neutralBrush, cursor + (s.PowerDigits - powerWidth), centerY);
                        cursor += s.PowerDigits;
                        DrawSegment(g, "W", unitBrush, cursor, centerY);
                        cursor += s.PowerUnit;
                        break;
                    }
                    case MeterComponent.Energy:
                    {
                        DrawSegment(g, "累计", placeBrush, cursor, centerY);
                        cursor += s.EnergyLabel + unitGap;
                        float energyWidth = MeasureText(g, AllTimeKwhText());
                        DrawSegment(g, AllTimeKwhText(), neutralBrush, cursor + (s.EnergyDigits - energyWidth), centerY);
                        cursor += s.EnergyDigits;
                        DrawSegment(g, "度", unitBrush, cursor, centerY);
                        cursor += s.EnergyUnit;
                        break;
                    }
                    case MeterComponent.NetSpeed:
                    {
                        DrawSegment(g, "↓", arrowBrush, cursor, centerY);
                        cursor += s.ArrowDownW + arrowGap;
                        float rxWidth = MeasureText(g, NetRxRateText());
                        DrawSegment(g, NetRxRateText(), neutralBrush, cursor + (s.NetRxSlot - rxWidth), centerY);
                        cursor += s.NetRxSlot + divGap;
                        DrawSegment(g, "↑", arrowBrush, cursor, centerY);
                        cursor += s.ArrowUpW + arrowGap;
                        float txWidth = MeasureText(g, NetTxRateText());
                        DrawSegment(g, NetTxRateText(), neutralBrush, cursor + (s.NetTxSlot - txWidth), centerY);
                        cursor += s.NetTxSlot;
                        break;
                    }
                    case MeterComponent.Traffic:
                    {
                        DrawSegment(g, "今日", placeBrush, cursor, centerY);
                        cursor += s.TodayLabelW + unitGap;
                        float trafficWidth = MeasureText(g, TodayTrafficText());
                        DrawSegment(g, TodayTrafficText(), neutralBrush,
                            cursor + (s.TrafficDigits - trafficWidth), centerY);
                        cursor += s.TrafficDigits;
                        break;
                    }
                }
                return cursor;
            }
        }

        private void DrawSegment(Graphics g, string text, Brush brush, float x, float centerY)
        {
            StringFormat format = StringFormat.GenericTypographic;
            format.FormatFlags = format.FormatFlags | StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            format.LineAlignment = StringAlignment.Center;
            g.DrawString(text, meterFont, brush, new PointF(x, centerY), format);
        }

        // 把预乘 alpha 的位图交给 UpdateLayeredWindow
        private void PushSurface()
        {
            if (surface == null) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr dib = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                Native.BITMAPINFO info = new Native.BITMAPINFO();
                info.Header.Size = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                info.Header.Width = surface.Width;
                info.Header.Height = -surface.Height;
                info.Header.Planes = 1;
                info.Header.BitCount = 32;
                info.Header.Compression = 0;

                IntPtr bits;
                dib = Native.CreateDIBSection(memDc, ref info, 0, out bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero || bits == IntPtr.Zero) return;

                BitmapData data = surface.LockBits(new Rectangle(0, 0, surface.Width, surface.Height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    int rowBytes = surface.Width * 4;
                    byte[] row = new byte[rowBytes];
                    for (int y = 0; y < surface.Height; y++)
                    {
                        Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, rowBytes);
                        Marshal.Copy(row, 0, new IntPtr(bits.ToInt64() + (long)y * rowBytes), rowBytes);
                    }
                }
                finally
                {
                    surface.UnlockBits(data);
                }

                oldBitmap = Native.SelectObject(memDc, dib);

                Native.POINT dst = new Native.POINT();
                dst.X = Left;
                dst.Y = Top;
                Native.SIZE size = new Native.SIZE();
                size.Cx = surface.Width;
                size.Cy = surface.Height;
                Native.POINT src = new Native.POINT();
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = Native.AC_SRC_OVER;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = Native.AC_SRC_ALPHA;

                bool ok = Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0,
                    ref blend, Native.ULW_ALPHA);
                if (!ok)
                {
                    Diag.Log("ulw failed err=" + Marshal.GetLastWin32Error() + " at " + dst.X + "," + dst.Y +
                             " size=" + size.Cx + "x" + size.Cy);
                }
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) Native.SelectObject(memDc, oldBitmap);
                if (dib != IntPtr.Zero) Native.DeleteObject(dib);
                if (memDc != IntPtr.Zero) Native.DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // ---------------- 右键菜单 ----------------
        private void BuildMenu()
        {
            menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;

            headerItem = new ToolStripMenuItem();
            headerItem.Enabled = false;
            menu.Items.Add(headerItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem reposition = new ToolStripMenuItem("重新定位");
            reposition.Click += delegate
            {
                trayLeft = 0;
                UpdateLayout(true);
            };
            menu.Items.Add(reposition);

            ToolStripMenuItem displaySettings = new ToolStripMenuItem("组件与布局…");
            displaySettings.Click += delegate { OpenDisplaySettings(); };
            menu.Items.Add(displaySettings);

            ToolStripMenuItem energyStats = new ToolStripMenuItem("用电统计…");
            energyStats.Click += delegate { OpenEnergyStats(); };
            menu.Items.Add(energyStats);

            ToolStripMenuItem trafficStats = new ToolStripMenuItem("流量统计…");
            trafficStats.Click += delegate { OpenTrafficStats(); };
            menu.Items.Add(trafficStats);

            ToolStripMenuItem refreshWeather = new ToolStripMenuItem("刷新天气");
            refreshWeather.Click += delegate
            {
                if (weatherService != null) weatherService.RefreshNow();
            };
            menu.Items.Add(refreshWeather);

            autoStartItem = new ToolStripMenuItem("开机自动启动");
            autoStartItem.CheckOnClick = true;
            autoStartItem.Checked = IsAutoStartEnabled();
            autoStartItem.Click += delegate
            {
                SetAutoStart(autoStartItem.Checked);
                autoStartItem.Checked = IsAutoStartEnabled();
            };
            menu.Items.Add(autoStartItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem quit = new ToolStripMenuItem("退出");
            quit.Click += delegate { Close(); };
            menu.Items.Add(quit);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                headerItem.Text = "CPU " + TemperatureText() + "°C   占用 " + UsageText() + "%\n内存 " +
                                  MemoryText() + "G " + MemoryPercentText() + "%   " + PowerDetailText() +
                                  "\n累计估算用电（有史以来） " + AllTimeKwhText() + " 度（CPU封装+独显）" +
                                  "\n网速 ↓" + NetRxRateText() + "  ↑" + NetTxRateText() +
                                  "   今日流量 " + TodayTrafficText() +
                                  (NetworkAdapterName().Length > 0 ? "（" + NetworkAdapterName() + "）" : "");
                autoStartItem.Checked = IsAutoStartEnabled();
                menu.Show(Cursor.Position);
            }
        }

        private void OpenEnergyStats()
        {
            try
            {
                if (energyStore != null) energyStore.Save();
                if (statsForm == null || statsForm.IsDisposed)
                    statsForm = new EnergyForm(energyStore);
                statsForm.Show();
                if (statsForm.WindowState == FormWindowState.Minimized)
                    statsForm.WindowState = FormWindowState.Normal;
                statsForm.Activate();
                statsForm.RefreshData();
            }
            catch (Exception ex)
            {
                Diag.Log("open energy stats: " + ex);
            }
        }

        private void OpenTrafficStats()
        {
            try
            {
                if (trafficStore != null) trafficStore.Save();
                if (trafficForm == null || trafficForm.IsDisposed)
                    trafficForm = new TrafficForm(trafficStore);
                trafficForm.Show();
                if (trafficForm.WindowState == FormWindowState.Minimized)
                    trafficForm.WindowState = FormWindowState.Normal;
                trafficForm.Activate();
                trafficForm.RefreshData();
            }
            catch (Exception ex)
            {
                Diag.Log("open traffic stats: " + ex);
            }
        }

        private void OpenDisplaySettings()
        {
            try
            {
                if (settingsForm != null && !settingsForm.IsDisposed)
                {
                    settingsForm.Activate();
                    return;
                }
                MeterSettingsForm dialog = new MeterSettingsForm(settings);
                settingsForm = dialog;
                try
                {
                    if (dialog.ShowDialog() == DialogResult.OK && dialog.Result != null)
                    {
                        settings = dialog.Result.Clone();
                        settings.Save(MeterSettings.DefaultPath);
                        UpdateLayout(true);
                    }
                }
                finally
                {
                    settingsForm = null;
                    dialog.Dispose();
                }
            }
            catch (Exception ex)
            {
                Diag.Log("open display settings: " + ex);
            }
        }

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    if (key == null) return false;
                    object value = key.GetValue(RunValueName);
                    return value is string && ((string)value).Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void SetAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enabled)
                        key.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\"");
                    else
                        key.DeleteValue(RunValueName, false);
                }
            }
            catch
            {
            }
        }

        // ---------------- 消息处理 ----------------
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE)
            {
                // 左键点击不抢焦点，右键（弹出菜单）才激活
                bool rightButton = (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
                m.Result = (IntPtr)(rightButton ? Native.MA_ACTIVATE : Native.MA_NOACTIVATE);
                return;
            }
            if (m.Msg == Native.WM_ERASEBKGND)
            {
                m.Result = (IntPtr)1;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            tickTimer.Stop();
            tickTimer.Dispose();
            if (energyStore != null)
            {
                try { energyStore.Save(); }
                catch { }
            }
            if (trafficStore != null)
            {
                try { trafficStore.Save(); }
                catch { }
            }
            if (statsForm != null && !statsForm.IsDisposed)
            {
                try { statsForm.Close(); } catch { }
            }
            if (trafficForm != null && !trafficForm.IsDisposed)
            {
                try { trafficForm.Close(); } catch { }
            }
            if (weatherService != null)
            {
                try { weatherService.Dispose(); } catch { }
            }
            if (tempCounter != null)
            {
                try { tempCounter.Dispose(); }
                catch { }
            }
            if (surface != null) surface.Dispose();
            if (meterFont != null) meterFont.Dispose();
            if (powerReader != null)
            {
                try { powerReader.Dispose(); }
                catch { }
            }
            base.OnFormClosing(e);
        }
    }

    // ------------------------------------------------------------------
    // 实时功耗：LibreHardwareMonitorLib 读取 AMD APU 封装功耗与 NVIDIA 独显功耗。
    // 初始化/刷新在后台线程进行（首次 Open 可能较慢，不阻塞界面）。
    // ------------------------------------------------------------------
    internal sealed class PowerReader : IDisposable
    {
        private readonly object sync = new object();
        private readonly ManualResetEvent stopSignal = new ManualResetEvent(false);
        private readonly Thread worker;
        private Computer computer;
        private double cpuPower = double.NaN;
        private double gpuPower = double.NaN;
        private bool ready;
        private string status = "未就绪";
        private bool disposed;

        public PowerReader()
        {
            worker = new Thread(Run);
            worker.IsBackground = true;
            worker.Name = "TrayCpuMeter.Power";
            worker.Start();
        }

        public bool IsReady { get { lock (sync) return ready; } }
        public string Status { get { lock (sync) return status; } }

        public void Read(out double cpu, out double gpu, out double total)
        {
            lock (sync)
            {
                cpu = cpuPower;
                gpu = gpuPower;
                total = double.IsNaN(cpu) && double.IsNaN(gpu)
                    ? double.NaN
                    : (double.IsNaN(cpu) ? 0 : cpu) + (double.IsNaN(gpu) ? 0 : gpu);
            }
        }

        private void Run()
        {
            try
            {
                Computer c = new Computer();
                c.IsCpuEnabled = false;
                c.IsGpuEnabled = true;
                c.IsMotherboardEnabled = false;
                c.IsControllerEnabled = false;
                c.IsNetworkEnabled = false;
                c.IsStorageEnabled = false;
                c.IsBatteryEnabled = false;
                c.IsMemoryEnabled = false;
                c.Open();
                lock (sync)
                {
                    computer = c;
                    status = "已启动";
                }
                while (!stopSignal.WaitOne(1000))
                {
                    if (disposed) break;
                    SampleOnce();
                }
            }
            catch (Exception ex)
            {
                lock (sync) status = ex.GetType().Name + ": " + ex.Message;
                Diag.Log("power: " + ex);
            }
        }

        private void SampleOnce()
        {
            Computer c;
            lock (sync) c = computer;
            if (c == null) return;

            double cpuRaw = double.NaN;
            double gpuRaw = double.NaN;
            try
            {
                foreach (IHardware hw in c.Hardware)
                {
                    hw.Update();
                    if (hw.HardwareType == HardwareType.GpuNvidia)
                    {
                        double value = ReadPower(hw, "GPU Package");
                        if (double.IsNaN(value)) value = ReadPower(hw, "GPU Core");
                        if (!double.IsNaN(value))
                            gpuRaw = double.IsNaN(gpuRaw) ? value : gpuRaw + value;
                    }
                    else if (hw.HardwareType == HardwareType.GpuAmd)
                    {
                        // APU 上 ADL 的 GPU Package 报的是整颗封装（CPU+iGPU）功耗；缺失时退化为 Core+SoC。
                        double value = ReadPower(hw, "GPU Package");
                        if (double.IsNaN(value))
                        {
                            double core = ReadPower(hw, "GPU Core");
                            double soc = ReadPower(hw, "GPU SoC");
                            if (!double.IsNaN(core) && !double.IsNaN(soc)) value = core + soc;
                            else if (!double.IsNaN(core)) value = core;
                        }
                        if (!double.IsNaN(value))
                            cpuRaw = double.IsNaN(cpuRaw) ? value : Math.Max(cpuRaw, value);
                    }
                }
            }
            catch (Exception ex)
            {
                lock (sync) status = ex.GetType().Name + ": " + ex.Message;
                Diag.Log("power sample: " + ex.Message);
                return;
            }

            lock (sync)
            {
                cpuPower = Smooth(cpuPower, cpuRaw);
                gpuPower = Smooth(gpuPower, gpuRaw);
                ready = !double.IsNaN(cpuPower) || !double.IsNaN(gpuPower);
            }
        }

        private static double Smooth(double previous, double value)
        {
            if (double.IsNaN(value)) return previous;
            if (double.IsNaN(previous)) return value;
            return previous * 0.6 + value * 0.4;
        }

        private static double ReadPower(IHardware hardware, string name)
        {
            foreach (ISensor sensor in hardware.Sensors)
            {
                if (sensor.SensorType != SensorType.Power || sensor.Name != name) continue;
                float? value = sensor.Value;
                if (value.HasValue && !float.IsNaN(value.Value) && value.Value >= 0)
                    return value.Value;
            }
            return double.NaN;
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed) return;
                disposed = true;
            }
            stopSignal.Set();
            try { worker.Join(400); } catch { }
            Computer c;
            lock (sync) c = computer;
            if (c != null)
            {
                try { c.Close(); } catch { }
            }
        }
    }

    // ------------------------------------------------------------------
    // --preview <png>：在模拟任务栏上出图，用于确认外观
    // ------------------------------------------------------------------
    internal static class PreviewWriter
    {
        public static void Write(string path, MeterSettings settings)
        {
            const int barHeight = 72;
            settings = settings ?? MeterSettings.CreateDefault();
            int pillHeight = MeterForm.PillHeightFor(barHeight, settings);
            int height = barHeight + 28;

            using (MeterForm form = new MeterForm())
            {
                form.SetPreviewSettings(settings);
                form.ConfigurePreview(pillHeight, 47, 23, true);
                int pillWidth = form.MeasurePillPublic(pillHeight);
                int width = Math.Max(600, 20 + pillWidth + 250);

                using (Bitmap canvas = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(canvas))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        using (LinearGradientBrush bg = new LinearGradientBrush(
                            new Rectangle(0, 0, width, height),
                            Color.FromArgb(255, 31, 33, 39), Color.FromArgb(255, 19, 20, 24), 90f))
                        {
                            g.FillRectangle(bg, 0, 0, width, height);
                        }

                        int top = (height - barHeight) / 2;
                        int pillTop = top + (barHeight - pillHeight) / 2;
                        GraphicsState state = g.Save();
                        g.TranslateTransform(20, pillTop);
                        form.DrawContent(g, pillWidth, pillHeight);
                        g.Restore(state);

                        float iconX = 20 + pillWidth + 26;
                        float centerY = top + barHeight / 2f;
                        using (Pen pen = new Pen(Color.FromArgb(225, 232, 236, 244), 1.6f))
                        {
                            pen.StartCap = LineCap.Round;
                            pen.EndCap = LineCap.Round;
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(iconX - 5, centerY + 2), new PointF(iconX, centerY - 3),
                                new PointF(iconX + 5, centerY + 2)
                            });
                            float netX = iconX + 40;
                            g.DrawArc(pen, new RectangleF(netX - 9, centerY - 3, 18, 18), 205, 130);
                            g.DrawArc(pen, new RectangleF(netX - 4, centerY + 1, 8, 9), 205, 130);
                            float volX = iconX + 78;
                            g.DrawRectangle(pen, volX - 8, centerY - 3, 4, 6);
                            g.DrawLines(pen, new PointF[]
                            {
                                new PointF(volX - 4, centerY - 3), new PointF(volX + 1, centerY - 7),
                                new PointF(volX + 1, centerY + 7), new PointF(volX - 4, centerY + 3)
                            });
                            float batX = iconX + 114;
                            g.DrawRectangle(pen, batX, centerY - 6, 18, 12);
                            using (SolidBrush cap = new SolidBrush(Color.FromArgb(225, 232, 236, 244)))
                                g.FillRectangle(cap, batX + 3, centerY - 3, 9, 6);
                        }

                        using (Font clockFont = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (Font dateFont = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (SolidBrush text = new SolidBrush(Color.FromArgb(235, 240, 243, 248)))
                        using (StringFormat format = new StringFormat())
                        {
                            format.Alignment = StringAlignment.Near;
                            format.LineAlignment = StringAlignment.Center;
                            g.DrawString("12:40", clockFont, text, new PointF(iconX + 150, centerY - 8), format);
                            g.DrawString("2026/11/17", dateFont, text, new PointF(iconX + 150, centerY + 8), format);
                        }
                    }
                    canvas.Save(path, ImageFormat.Png);
                }
            }
        }
    }
}
