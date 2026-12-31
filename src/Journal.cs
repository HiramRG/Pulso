using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Pulso
{
    /// <summary>Resumen de un minuto.</summary>
    class Minute
    {
        public DateTime T;                       // UTC
        public float Cpu, CpuT, CpuTMax, Gpu, GpuT, GpuTMax, Ram;
        public int Ac = -1;                      // 1 con cargador, 0 con batería, -1 no se sabe
        public bool Full; public string App = "", Top = "";
        static string N(float f) { return float.IsNaN(f) ? "" : f.ToString("0.#", CultureInfo.InvariantCulture); }
        static string Clean(string s) { return s.Replace(';', ',').Replace('\n', ' ').Replace('\r', ' '); }
        public string Line { get { return string.Join(";", T.ToString("yyyy-MM-ddTHH:mm'Z'", CultureInfo.InvariantCulture), N(Cpu), N(CpuT), N(CpuTMax), N(Gpu), N(GpuT), N(GpuTMax), N(Ram), Ac.ToString(), Full ? "1" : "0", Clean(App), Clean(Top)); } }
        public static Minute Parse(string line)
        {
            var p = line.Split(';'); DateTime t; if (p.Length != 12 || !DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return null;
            Func<int, float> f = i => { float v; return float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : float.NaN; };
            return new Minute { T = t, Cpu = f(1), CpuT = f(2), CpuTMax = f(3), Gpu = f(4), GpuT = f(5), GpuTMax = f(6), Ram = f(7), Ac = p[8] == "1" ? 1 : p[8] == "0" ? 0 : -1, Full = p[9] == "1", App = p[10], Top = p[11] };
        }
    }

    /// <summary>Historial local: un archivo de texto por día, 30 días como máximo. Nunca sale del equipo.</summary>
    class Journal
    {
        public const int Days = 30;
        readonly Config cfg; readonly string dir; readonly object gate = new object(); readonly List<Minute> all = new List<Minute>();
        public int Version;
        DateTime cur; readonly List<Snapshot> buf = new List<Snapshot>(); readonly Dictionary<string, int> apps = new Dictionary<string, int>(); int full, ac = -1;
        Dictionary<int, TimeSpan> cpuTimes; DateTime cpuAt;

        public Journal(Config c, string folder) { cfg = c; dir = folder; Load(); }
        void Load()
        {
            try
            {
                if (!Directory.Exists(dir)) return; Prune();
                foreach (var f in Directory.GetFiles(dir, "????-??-??.csv").OrderBy(x => x)) all.AddRange(File.ReadAllLines(f).Select(Minute.Parse).Where(m => m != null));
                all.Sort((a, b) => a.T.CompareTo(b.T)); Version++;
            }
            catch { }
        }
        void Prune()
        {
            foreach (var f in Directory.GetFiles(dir, "????-??-??.csv"))
            {
                DateTime d; if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d < DateTime.Today.AddDays(-Days)) try { File.Delete(f); } catch { }
            }
        }
        public List<Minute> Since(DateTime utc) { lock (gate) return all.Where(m => m.T >= utc).ToList(); }
        public void Clear() { lock (gate) { all.Clear(); Version++; try { foreach (var f in Directory.GetFiles(dir, "????-??-??.csv")) File.Delete(f); } catch { } } }

        /// <summary>Se llama con cada lectura, desde el hilo de lecturas.</summary>
        public void Add(Snapshot s)
        {
            if (!cfg.Log || !cfg.SetupDone) { buf.Clear(); apps.Clear(); full = 0; cpuTimes = null; return; }
            var n = DateTime.UtcNow; var min = new DateTime(n.Year, n.Month, n.Day, n.Hour, n.Minute, 0, DateTimeKind.Utc);
            if (min != cur) { if (buf.Count >= 3) Flush(); buf.Clear(); apps.Clear(); full = 0; cur = min; }
            buf.Add(s);
            try { var p = SystemInformation.PowerStatus; ac = p.PowerLineStatus == PowerLineStatus.Online ? 1 : p.PowerLineStatus == PowerLineStatus.Offline ? 0 : -1; } catch { }
            try
            {
                var h = Native.GetForegroundWindow(); if (h == IntPtr.Zero) return;
                var cls = Native.ClassOf(h); if (cls != "WorkerW" && cls != "Progman" && Native.Covers(h)) full++;
                if (cfg.LogApps) { uint pid; Native.GetWindowThreadProcessId(h, out pid); var a = NameOf((int)pid); if (a != "") { int c; apps.TryGetValue(a, out c); apps[a] = c + 1; } }
            }
            catch { }
        }
        static float Avg(IEnumerable<float> v) { var a = v.Where(x => !float.IsNaN(x)).ToArray(); return a.Length == 0 ? float.NaN : a.Average(); }
        static float Max(IEnumerable<float> v) { var a = v.Where(x => !float.IsNaN(x)).ToArray(); return a.Length == 0 ? float.NaN : a.Max(); }
        void Flush()
        {
            var m = new Minute
            {
                T = cur, Cpu = Avg(buf.Select(x => x.Cpu)), CpuT = Avg(buf.Select(x => x.CpuTemp)), CpuTMax = Max(buf.Select(x => x.CpuTemp)), Gpu = Avg(buf.Select(x => x.Gpu)), GpuT = Avg(buf.Select(x => x.GpuTemp)), GpuTMax = Max(buf.Select(x => x.GpuTemp)),
                Ram = Avg(buf.Select(x => x.RamPct)), Ac = ac, Full = full * 2 > buf.Count, App = apps.Count == 0 ? "" : apps.OrderByDescending(x => x.Value).First().Key, Top = cfg.LogApps ? Busiest() : ""
            };
            lock (gate)
            {
                all.Add(m); var old = DateTime.UtcNow.AddDays(-Days); if (all[0].T < old) { all.RemoveAll(x => x.T < old); }
                Version++;
                try
                {
                    Directory.CreateDirectory(dir); var f = Path.Combine(dir, cur.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv");
                    if (!File.Exists(f)) { Prune(); File.WriteAllText(f, "fecha;cpu;cpu_temp;cpu_temp_max;gpu;gpu_temp;gpu_temp_max;ram;cargador;pantalla_completa;programa;mas_cpu\r\n", Encoding.UTF8); }
                    File.AppendAllText(f, m.Line + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
        }

        // Nombre legible del programa («Adobe Premiere Pro»). No se leen títulos de ventanas.
        readonly Dictionary<string, string> names = new Dictionary<string, string>(); int lastPid; string lastName = "";
        string NameOf(int pid)
        {
            if (pid == lastPid) return lastName;
            string r = ""; try { using (var p = Process.GetProcessById(pid)) r = Friendly(p); } catch { }
            lastPid = pid; return lastName = r;
        }
        string Friendly(Process p)
        {
            var n = p.ProcessName; string v; if (names.TryGetValue(n, out v)) return v;
            if (n == "Pulso" || n == "Idle" || n == "System") v = ""; else if (n == "explorer") v = "Explorador de Windows";
            else { v = n; try { var d = (p.MainModule.FileVersionInfo.FileDescription ?? "").Trim(); if (d.Length > 1 && d.Length < 60) v = d; } catch { } }
            return names[n] = v;
        }
        /// <summary>El programa que más procesador usó en el último minuto, si fue al menos el 8 %.</summary>
        string Busiest()
        {
            var now = DateTime.UtcNow; var t = new Dictionary<int, TimeSpan>(); double best = 0; string name = ""; var wall = (now - cpuAt).TotalSeconds * Environment.ProcessorCount;
            foreach (var p in Process.GetProcesses()) using (p)
                {
                    try
                    {
                        if (p.Id <= 4) continue; var c = p.TotalProcessorTime; t[p.Id] = c; TimeSpan b;
                        if (cpuTimes != null && cpuTimes.TryGetValue(p.Id, out b)) { var d = (c - b).TotalSeconds; if (d > best) { var f = Friendly(p); if (f != "") { best = d; name = f; } } }
                    }
                    catch { }
                }
            bool valid = cpuTimes != null && wall > 0 && best / wall >= .08; cpuTimes = t; cpuAt = now; return valid ? name : "";
        }
    }

    class Episode { public DateTime From, To; public int Minutes, HotCpu, HotGpu; public float CpuMax = float.NaN, GpuMax = float.NaN, Cpu, Gpu; public string App = ""; public int Ac; public bool Crit; }
    class Advice { public int Sev; public string Title, Why, Do, Link, LinkText; }

    /// <summary>Busca patrones en el historial. Todo son reglas fijas que se calculan en el equipo.</summary>
    static class Analyst
    {
        static bool HotC(Minute m, Config c) { return m.CpuT >= c.WarnCpuTemp; }
        static bool HotG(Minute m, Config c) { return m.GpuT >= c.WarnGpuTemp; }
        static float Mx(float a, float b) { return float.IsNaN(a) ? b : float.IsNaN(b) ? a : Math.Max(a, b); }
        static float Mean(IEnumerable<float> v) { var a = v.Where(x => !float.IsNaN(x)).ToArray(); return a.Length == 0 ? float.NaN : a.Average(); }
        static float Median(IEnumerable<float> v) { var a = v.Where(x => !float.IsNaN(x)).OrderBy(x => x).ToArray(); return a.Length == 0 ? float.NaN : a[a.Length / 2]; }
        static string Common(IEnumerable<string> v) { return v.Where(x => x != "").GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? ""; }
        /// <summary>A quién se atribuye: el que más CPU usó si se calentó la CPU; si no, el que estaba en primer plano.</summary>
        static string Blame(Minute m, bool cpu) { return cpu && m.Top != "" ? m.Top : m.App; }

        public static List<Episode> Episodes(List<Minute> ms, Config c)
        {
            var r = new List<Episode>(); var run = new List<Minute>();
            Action close = () =>
            {
                if (run.Count >= 3)
                {
                    int hc = run.Count(m => HotC(m, c)), hg = run.Count(m => HotG(m, c)); var e = new Episode { From = run[0].T, To = run[run.Count - 1].T.AddMinutes(1), Minutes = run.Count, HotCpu = hc, HotGpu = hg, Cpu = Mean(run.Select(m => m.Cpu)), Gpu = Mean(run.Select(m => m.Gpu)) };
                    foreach (var m in run) { e.CpuMax = Mx(e.CpuMax, m.CpuTMax); e.GpuMax = Mx(e.GpuMax, m.GpuTMax); }
                    e.App = Common(run.Select(m => Blame(m, hc > hg))); int on = run.Count(m => m.Ac == 1), off = run.Count(m => m.Ac == 0); e.Ac = on == 0 && off == 0 ? -1 : on >= off ? 1 : 0;
                    e.Crit = run.Any(m => m.CpuT >= c.CritCpuTemp || m.GpuT >= c.CritGpuTemp); r.Add(e);
                }
                run.Clear();
            };
            foreach (var m in ms)
            {
                if (!HotC(m, c) && !HotG(m, c)) continue;
                if (run.Count > 0 && (m.T - run[run.Count - 1].T).TotalMinutes > 3) close(); run.Add(m);
            }
            close(); r.Reverse(); return r;
        }

        static string Kind(string app, List<Minute> hot)
        {
            var a = app.ToLowerInvariant();
            if (new[] { "premiere", "after effects", "afterfx", "media encoder", "davinci", "resolve", "vegas", "capcut", "handbrake", "obs" }.Any(a.Contains)) return "video";
            if (new[] { "blender", "cinema 4d", "maya", "unreal", "unity", "houdini", "3ds max", "keyshot" }.Any(a.Contains)) return "3d";
            if (new[] { "photoshop", "illustrator", "lightroom", "indesign", "figma", "infinite painter", "clip studio", "krita" }.Any(a.Contains)) return "diseno";
            if (new[] { "chrome", "edge", "firefox", "opera", "brave", "vivaldi" }.Any(a.Contains)) return "web";
            if (new[] { "explorador de windows", "antimalware", "windows", "search", "tiworker" }.Any(a.Contains)) return "sistema";
            return hot.Count(m => m.Full) * 2 > hot.Count && Mean(hot.Select(m => m.Gpu)) > 45 ? "juego" : "otro";
        }
        static string Tip(string k, bool cpu)
        {
            switch (k)
            {
                case "juego": return "Limita los cuadros por segundo a 60 o a los de tu pantalla: es lo que más baja el calor. Si no alcanza, reduce sombras y resolución, o activa DLSS o FSR.";
                case "video": return cpu ? "Al exportar en H.264 o HEVC, elige codificación por hardware: pasa el trabajo a la gráfica. Para editar, usa proxies y baja la resolución de reproducción a 1/2 o 1/4." : "Baja la resolución de reproducción a 1/2 o 1/4 y usa proxies. Deja las exportaciones largas para cuando no uses el equipo, con buena ventilación.";
                case "3d": return "Trabaja con la vista previa simple y haz los renders largos cuando no uses el equipo. Pausar entre renders también ayuda.";
                case "diseno": return "Cierra los documentos que no uses y otros programas pesados. Los filtros y archivos muy grandes calientan solo mientras se procesan.";
                case "web": return "Cierra pestañas que no uses, sobre todo las de video, y revisa las extensiones. En el menú del navegador hay un administrador de tareas que muestra cuál pestaña consume más.";
                case "sistema": return "Suele ser una tarea temporal de Windows, como un análisis o una actualización. Si se repite a diario, revisa el Administrador de tareas cuando ocurra.";
                default: return "Ciérralo cuando no lo necesites. Si debe estar abierto, revisa si tiene una actualización o una opción de menor consumo.";
            }
        }
        static string Span(int min) { return min < 60 ? min + " min" : (min / 60) + " h" + (min % 60 == 0 ? "" : " " + min % 60 + " min"); }

        static string Part(int a, int b) { return a >= b ? (b < 60 ? "Los " : "Las ") + Span(b) : Span(a) + " de " + Span(b); }

        public static List<Advice> Advise(List<Minute> ms, Config c, DateTime now)
        {
            var r = new List<Advice>(); if (ms.Count < 30) return r; bool lap = c.Device == "laptop";
            Func<float, string> T = v => Strip.Temp(v, c.Fahrenheit);
            var hotAny = ms.Where(m => HotC(m, c) || HotG(m, c)).ToList(); int crit = ms.Count(m => m.CpuT >= c.CritCpuTemp || m.GpuT >= c.CritGpuTemp);

            // 1. Caliente sin hacer nada
            var idle = ms.Where(m => m.Cpu < 15 && !(m.Gpu >= 15)).ToList(); float ci = Median(idle.Select(m => m.CpuT)), gi = Median(idle.Select(m => m.GpuT));
            if (idle.Count >= 20 && (ci >= c.IdleHot || gi >= c.IdleHot))
                r.Add(new Advice { Sev = 90, Title = "Está caliente aun en reposo", Why = "Con el equipo casi sin trabajo, " + (ci >= c.IdleHot ? "el procesador ronda " + T(ci) : "la gráfica ronda " + T(gi)) + ". Lo esperable es menos de " + T(c.IdleHot) + ".", Do = "Apaga el equipo y limpia las rejillas y ventiladores con aire comprimido. Comprueba que nada tape las salidas de aire" + (lap ? " y que el modo de energía no sea el de máximo rendimiento." : " y que todos los ventiladores giren.") });

            // 2. Caliente con poco uso
            foreach (var cpu in new[] { true, false })
            {
                var hot = ms.Where(m => cpu ? HotC(m, c) : HotG(m, c)).ToList(); if (hot.Count < 10) continue;
                var low = hot.Where(m => (cpu ? m.Cpu : m.Gpu) < (cpu ? 30 : 40)).ToList(); if (low.Count < hot.Count * .4) continue;
                r.Add(new Advice { Sev = 80, Title = (cpu ? "El procesador" : "La gráfica") + " se calienta con poco trabajo", Why = "En " + Span(low.Count) + " de " + Span(hot.Count) + " con calor, el uso no llegaba al " + (cpu ? 30 : 40) + "%.", Do = (lap ? "En una laptop los dos comparten ventilación, así que el calor puede venir del otro. Si no es el caso, l" : "L") + "impia ventiladores y rejillas. Si sigue igual, pide a un técnico que revise el contacto del disipador y cambie la pasta térmica." });
                break;
            }

            // 3. A igual uso, más caliente que antes
            foreach (var cpu in new[] { true, false })
            {
                var rec = ms.Where(m => m.T >= now.AddDays(-7)).ToList(); var old = ms.Where(m => m.T < now.AddDays(-14)).ToList(); float sum = 0; int n = 0;
                for (int b = 30; b < 100; b += 10)
                {
                    Func<Minute, bool> inB = m => { var u = cpu ? m.Cpu : m.Gpu; return u >= b && u < b + 10 + (b == 90 ? 1 : 0); };
                    var x = rec.Where(inB).Select(m => cpu ? m.CpuT : m.GpuT).Where(v => !float.IsNaN(v)).ToList(); var y = old.Where(inB).Select(m => cpu ? m.CpuT : m.GpuT).Where(v => !float.IsNaN(v)).ToList();
                    if (x.Count < 20 || y.Count < 20) continue; int k = Math.Min(x.Count, y.Count); sum += (Median(x) - Median(y)) * k; n += k;
                }
                if (n < 60 || sum / n < 5) continue;
                r.Add(new Advice { Sev = 85, Title = (cpu ? "El procesador" : "La gráfica") + " se calienta más que hace unas semanas", Why = "Con el mismo uso, está unos " + Math.Round(sum / n * (c.Fahrenheit ? 1.8 : 1)) + "° más caliente.", Do = "Lo más común es polvo acumulado: limpia los ventiladores y las rejillas. También cuenta si la habitación está más caliente que antes." });
                break;
            }

            // 4. Un programa concreto
            foreach (var cpu in new[] { false, true })
            {
                var hot = ms.Where(m => cpu ? HotC(m, c) : HotG(m, c)).ToList(); if (hot.Count < 10) continue;
                var g = hot.Where(m => Blame(m, cpu) != "").GroupBy(m => Blame(m, cpu)).OrderByDescending(x => x.Count()).FirstOrDefault(); if (g == null || g.Count() < hot.Count * .4) continue;
                if (r.Any(a => a.Title.EndsWith(" con " + g.Key))) continue;
                var kind = Kind(g.Key, g.ToList());
                r.Add(new Advice { Sev = 60 + (g.Any(m => cpu ? m.CpuT >= c.CritCpuTemp : m.GpuT >= c.CritGpuTemp) ? 12 : 0), Title = (cpu ? "El procesador" : "La gráfica") + " se calienta sobre todo con " + g.Key, Why = Part(g.Count(), hot.Count) + " con calor fueron con ese programa " + (cpu ? "trabajando" : "en pantalla") + ".", Do = Tip(kind, cpu) });
            }

            if (hotAny.Count >= 10)
            {
                // 5. Cómo está colocada
                if (lap && c.Cooling == "cama") r.Add(new Advice { Sev = 75, Title = "Úsala sobre una superficie dura", Why = "Dijiste que la usas en la cama, el sofá o las piernas, y las telas tapan la entrada de aire de abajo.", Do = "Ponla en una mesa o sobre una bandeja rígida, al menos cuando edites o juegues." });
                else if (lap && c.Cooling == "mesa") r.Add(new Advice { Sev = 50, Title = "Levanta la parte de atrás", Why = "Acumuló " + Span(hotAny.Count) + " con calor, y sobre la mesa le entra poco aire por debajo.", Do = "Una base, o algo de 2 o 3 cm bajo la parte trasera, mejora la entrada de aire. No tapes las rejillas." });
                else if (lap && c.Cooling == "base") r.Add(new Advice { Sev = 45, Title = "Revisa si hay polvo", Why = "Acumuló " + Span(hotAny.Count) + " con calor aunque ya usas una base.", Do = "Limpia las rejillas de la laptop y el ventilador de la base, y comprueba que el aire llegue a las entradas." });
                else if (!lap) r.Add(new Advice { Sev = 45, Title = "Mejora el flujo de aire", Why = "Acumuló " + Span(hotAny.Count) + " con calor.", Do = "Separa el gabinete de la pared y limpia sus filtros. " + (c.Cooling == "liquida" ? "Comprueba también que la bomba funcione y que el radiador no tenga polvo." : "Comprueba que haya un ventilador metiendo aire por delante y otro sacándolo por detrás.") });
                // 6. Cargador
                int on = hotAny.Count(m => m.Ac == 1), off = ms.Count(m => m.Ac == 0);
                if (lap && off >= 30 && on >= hotAny.Count * .85) r.Add(new Advice { Sev = 55, Title = "Se calienta casi siempre con el cargador", Why = Part(on, hotAny.Count) + " con calor fueron con ella conectada. Con cargador, las laptops usan más potencia.", Do = "Cuando no necesites toda la potencia, cambia el modo de energía a Equilibrado.", Link = "ms-settings:powersleep", LinkText = "Abrir energía de Windows" });
            }

            // 7. Memoria
            int ram = ms.Count(m => m.Ram >= 90); if (ram >= 30 && ram >= ms.Count * .15)
                r.Add(new Advice { Sev = 40, Title = "La memoria RAM se queda corta", Why = "Estuvo al 90% o más durante " + Span(ram) + ". Eso no calienta el equipo, pero lo vuelve lento.", Do = "Cierra programas y pestañas que no uses. Si trabajas así a diario, considera ampliar la memoria" + (lap ? ", si tu laptop lo permite." : ".") });
            if (crit >= 10 && r.Count > 0) r[r.IndexOf(r.OrderByDescending(a => a.Sev).First())].Why += " Pasó " + Span(crit) + " en rojo.";
            return r.OrderByDescending(a => a.Sev).Take(4).ToList();
        }
    }
}
