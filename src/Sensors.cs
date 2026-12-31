using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;

namespace Pulso
{
    /// <summary>Una lectura completa del equipo. NaN = dato no disponible.</summary>
    public class Snapshot
    {
        public float Cpu = float.NaN, CpuTemp = float.NaN, CpuPower = float.NaN;
        public float Gpu = float.NaN, GpuTemp = float.NaN, GpuHot = float.NaN, GpuPower = float.NaN, VramUsed = float.NaN, VramTotal = float.NaN;
        public string GpuName = "";
        public float RamUsed = float.NaN, RamTotal = float.NaN;           // GB
        public float DiskUsed = float.NaN, DiskFree = float.NaN, DiskActive = float.NaN; public string DiskName = "";
        public float Down = float.NaN, Up = float.NaN;                    // bytes/s
        public float Battery = float.NaN; public bool Charging;

        // Promedio de unos 10 s: los avisos lo usan para no saltar con picos de un instante, que son normales.
        public float CpuCalm = float.NaN, GpuCalm = float.NaN;
        public float CpuHeat { get { return float.IsNaN(CpuCalm) || float.IsNaN(CpuTemp) ? CpuTemp : CpuCalm; } }
        public float GpuHeat { get { return float.IsNaN(GpuCalm) || float.IsNaN(GpuTemp) ? GpuTemp : GpuCalm; } }
        public float RamPct { get { return RamUsed / RamTotal * 100; } }
        public float VramPct { get { return VramUsed / VramTotal * 100; } }
    }

    public class History
    {
        public const int N = 60;
        readonly Dictionary<string, List<float>> d = new Dictionary<string, List<float>>();
        void Add(string k, float v) { List<float> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<float>(); l.Add(v); if (l.Count > N) l.RemoveAt(0); }
        public void Push(Snapshot s)
        {
            Add("cpu", s.Cpu); Add("gpu", s.Gpu); Add("ram", s.RamPct); Add("vram", s.VramPct);
            Add("disk", s.DiskUsed); Add("net", s.Down + s.Up); Add("bat", s.Battery);
        }
        public float[] Get(string k)
        {
            List<float> l; if (!d.TryGetValue(k, out l)) return new float[0];
            var a = l.Select(v => float.IsNaN(v) ? 0 : v).ToArray();
            if (k == "net") { float m = Math.Max(200000f, a.Length == 0 ? 0 : a.Max()); for (int i = 0; i < a.Length; i++) a[i] = a[i] / m * 100; }
            return a;
        }
    }

    /// <summary>Lee el equipo en un hilo aparte, para no bloquear nunca la interfaz.</summary>
    public class Sampler : IDisposable
    {
        readonly Config cfg;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool stop;
        Thread main, pipe;
        IntPtr query, cUtil, cIdle;
        long pIdle, pKernel, pUser;
        long netRx = -1, netTx; DateTime netAt;
        GpuReader gpu;
        volatile float[] helper; long helperTicks;

        public event Action<Snapshot> Read;
        public List<string> GpuNames = new List<string>();
        public bool HelperAlive { get { return helper != null && Age < 6000; } }
        double Age { get { return TimeSpan.FromTicks(DateTime.UtcNow.Ticks - Interlocked.Read(ref helperTicks)).TotalMilliseconds; } }

        public Sampler(Config c) { cfg = c; }

        public void Start()
        {
            main = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "lecturas" }; main.Start();
            pipe = new Thread(PipeLoop) { IsBackground = true, Name = "lector de temperatura" }; pipe.Start();
        }
        public void Wake() { wake.Set(); }

        void Loop()
        {
            try
            {
                if (Native.PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out query) == 0)
                {
                    if (Native.PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out cUtil) != 0) cUtil = IntPtr.Zero;
                    if (Native.PdhAddEnglishCounterW(query, @"\PhysicalDisk(_Total)\% Idle Time", IntPtr.Zero, out cIdle) != 0) cIdle = IntPtr.Zero;
                    Native.PdhCollectQueryData(query);
                }
            }
            catch { query = IntPtr.Zero; }
            CpuTimes();
            wake.WaitOne(250);
            bool tried = false;
            while (!stop)
            {
                var s = new Snapshot();
                Try(() => ReadCpuDisk(s));
                Try(() => ReadRam(s));
                Try(() => ReadDrive(s));
                if (On("net")) Try(() => ReadNet(s)); else netRx = -1;
                if (On("bat")) Try(() => ReadBattery(s));
                if (tried && (On("gpu") || On("vram") || cfg.Log && cfg.SetupDone) && !(cfg.GpuRest && OnBattery())) Try(() => { if (gpu != null) gpu.Fill(s, cfg.Gpu); });
                var h = helper;
                if (h != null && Age < 6000) { s.CpuTemp = h[0]; s.CpuPower = h[1]; }
                s.CpuCalm = Calm(cq, s.CpuTemp); s.GpuCalm = Calm(gq, s.GpuTemp);
                var e = Read; if (e != null && !stop) Try(() => e(s));
                // La gráfica tarda en abrirse: se deja para después de la primera lectura.
                if (!tried) { tried = true; Try(() => { gpu = new GpuReader(); GpuNames = gpu.Names; }); continue; }
                wake.WaitOne(cfg.Interval);
            }
            Try(() => { if (gpu != null) gpu.Close(); });
        }
        // La interfaz puede reordenar la lista mientras se lee: ante un choque se conserva el último estado.
        readonly Dictionary<string, bool> lastOn = new Dictionary<string, bool>();
        bool On(string id) { bool v; try { v = cfg.Modules.Any(m => m.Id == id && m.On); } catch (InvalidOperationException) { lastOn.TryGetValue(id, out v); } return lastOn[id] = v; }
        static bool OnBattery() { try { return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; } catch { return false; } }
        readonly List<KeyValuePair<DateTime, float>> cq = new List<KeyValuePair<DateTime, float>>(), gq = new List<KeyValuePair<DateTime, float>>();
        static float Calm(List<KeyValuePair<DateTime, float>> q, float v)
        {
            var now = DateTime.UtcNow; q.RemoveAll(x => (now - x.Key).TotalSeconds > 10.5 || x.Key > now); if (!float.IsNaN(v)) q.Add(new KeyValuePair<DateTime, float>(now, v));
            return q.Count == 0 ? float.NaN : q.Average(x => x.Value);
        }
        static void Try(Action a) { try { a(); } catch { } }

        float CpuTimes()
        {
            try
            {
                long i, k, u; if (!Native.GetSystemTimes(out i, out k, out u)) return float.NaN;
                long di = i - pIdle, t = (k - pKernel) + (u - pUser); pIdle = i; pKernel = k; pUser = u;
                return t <= 0 ? 0 : 100f * (t - di) / t;
            }
            catch { return float.NaN; }
        }
        static float Pdh(IntPtr c)
        {
            Native.PDH_VALUE v;
            return c != IntPtr.Zero && Native.PdhGetFormattedCounterValue(c, 0x200 | 0x8000, IntPtr.Zero, out v) == 0 && v.Status <= 1 ? (float)v.Value : float.NaN;
        }
        static float Pct(float v) { return float.IsNaN(v) ? v : Math.Max(0, Math.Min(100, v)); }

        void ReadCpuDisk(Snapshot s)
        {
            float basic = CpuTimes(), util = float.NaN;
            if (query != IntPtr.Zero && Native.PdhCollectQueryData(query) == 0) { util = Pdh(cUtil); s.DiskActive = Pct(100 - Pdh(cIdle)); }
            s.Cpu = Pct(float.IsNaN(util) ? basic : util);
        }
        static void ReadRam(Snapshot s)
        {
            var m = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
            if (!Native.GlobalMemoryStatusEx(ref m)) return;
            s.RamTotal = m.ullTotalPhys / 1073741824f; s.RamUsed = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824f;
        }
        void ReadDrive(Snapshot s)
        {
            var name = cfg.Drive.Length > 0 ? cfg.Drive : Path.GetPathRoot(Environment.SystemDirectory);
            var d = new DriveInfo(name); if (!d.IsReady) return;
            s.DiskName = name.TrimEnd('\\'); s.DiskFree = d.TotalFreeSpace / 1073741824f; s.DiskUsed = 100f * (d.TotalSize - d.TotalFreeSpace) / d.TotalSize;
        }
        void ReadNet(Snapshot s)
        {
            long rx = 0, tx = 0;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (n.GetIPProperties().GatewayAddresses.Count == 0) continue;
                var st = n.GetIPStatistics(); rx += st.BytesReceived; tx += st.BytesSent;
            }
            var now = DateTime.UtcNow; var dt = (now - netAt).TotalSeconds;
            if (netRx >= 0 && dt > 0.1) { s.Down = (float)(Math.Max(0, rx - netRx) / dt); s.Up = (float)(Math.Max(0, tx - netTx) / dt); }
            netRx = rx; netTx = tx; netAt = now;
        }
        static void ReadBattery(Snapshot s)
        {
            var p = System.Windows.Forms.SystemInformation.PowerStatus;
            if ((p.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 || p.BatteryLifePercent > 1f) return;
            s.Battery = p.BatteryLifePercent * 100; s.Charging = p.PowerLineStatus == PowerLineStatus.Online;
        }

        // Escucha al lector de temperatura (si está activado) por un canal interno de Windows.
        void PipeLoop()
        {
            while (!stop)
            {
                if (HelperSetup.Installed)
                {
                    try
                    {
                        using (var p = new NamedPipeClientStream(".", Helper.PipeName, PipeDirection.In))
                        {
                            p.Connect(1000);
                            using (var r = new StreamReader(p))
                            {
                                string line;
                                while (!stop && (line = r.ReadLine()) != null)
                                {
                                    var v = line.Split('|').Select(x => { float f; return float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && f > 0 ? f : float.NaN; }).ToArray();
                                    if (v.Length >= 2) { Interlocked.Exchange(ref helperTicks, DateTime.UtcNow.Ticks); helper = v; }
                                }
                            }
                        }
                    }
                    catch { }
                }
                Thread.Sleep(2000);
            }
        }
        public void Dispose() { stop = true; wake.Set(); if (main != null) main.Join(1500); }
    }

    /// <summary>Uso, temperatura y memoria de la gráfica (NVIDIA, AMD o Intel). No necesita permisos de administrador.</summary>
    class GpuReader
    {
        readonly Computer pc; readonly List<IHardware> gpus;
        public List<string> Names { get { return gpus.Select(g => g.Name).ToList(); } }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public GpuReader()
        {
            pc = new Computer { IsGpuEnabled = true }; pc.Open();
            gpus = pc.Hardware.Where(h => h.HardwareType == HardwareType.GpuNvidia || h.HardwareType == HardwareType.GpuAmd || h.HardwareType == HardwareType.GpuIntel).ToList();
        }
        static float Val(IHardware h, SensorType t, params string[] names)
        {
            foreach (var n in names)
            {
                var s = h.Sensors.FirstOrDefault(x => x.SensorType == t && x.Name == n && x.Value.HasValue);
                if (s != null) return s.Value.Value;
            }
            return float.NaN;
        }
        static float Positive(float f) { return f > 0 ? f : float.NaN; }
        public void Fill(Snapshot s, string wanted)
        {
            if (gpus.Count == 0) return;
            var g = gpus.FirstOrDefault(x => x.Name == wanted);
            if (g == null) g = gpus.OrderBy(x => x.HardwareType == HardwareType.GpuNvidia ? 0 : x.HardwareType == HardwareType.GpuAmd ? 1 : 2)
                                   .ThenByDescending(x => { var t = Val(x, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total"); return float.IsNaN(t) ? 0 : t; }).First();
            g.Update();
            s.GpuName = g.Name;
            s.Gpu = Val(g, SensorType.Load, "GPU Core", "D3D 3D");
            s.GpuTemp = Positive(Val(g, SensorType.Temperature, "GPU Core", "GPU Package", "GPU Hot Spot"));
            s.GpuHot = Positive(Val(g, SensorType.Temperature, "GPU Hot Spot"));
            s.GpuPower = Positive(Val(g, SensorType.Power, "GPU Package", "GPU Board Power", "GPU Power", "GPU Core"));
            s.VramUsed = Val(g, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used") / 1024f;
            s.VramTotal = Positive(Val(g, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total") / 1024f);
        }
        public void Close() { pc.Close(); }
    }
}
