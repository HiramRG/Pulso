#if DEV
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
namespace Pulso
{
    // Solo para pruebas: dibuja las pantallas con datos de ejemplo y prueba el actualizador. No se incluye en la versión publicada.
    static class Dev
    {
        static void Png(string f, int w, int h, Action<Graphics> a) { using (var b = new Bitmap(w, h, PixelFormat.Format32bppArgb)) { using (var g = Graphics.FromImage(b)) a(g); b.Save(f, ImageFormat.Png); } }
        static void Check(string n, bool ok) { Console.WriteLine((ok ? "OK    " : "FALLO ") + n); }
        static bool Throws(Action a) { try { a(); return false; } catch (InvalidDataException) { return true; } }
        static List<Minute> Make(int daysAgo, int start, int count, float cpu, float ct, float gpu, float gt, string a, string top, int ac, bool full)
        {
            var rnd = new Random(start + daysAgo); var d = DateTime.UtcNow.Date.AddDays(-daysAgo).AddMinutes(start); var r = new List<Minute>();
            for (int i = 0; i < count; i++) { float n = (float)rnd.NextDouble() * 3 - 1.5f; r.Add(new Minute { T = d.AddMinutes(i), Cpu = cpu + n, CpuT = ct + n, CpuTMax = ct + n + 3, Gpu = gpu + n, GpuT = gt + n, GpuTMax = gt + n + 2, Ram = 60, Ac = ac, Full = full, App = a, Top = top }); }
            return r;
        }
        static void Synthetic(App app)
        {
            var l = new List<Minute>(); for (int d = 6; d >= 1; d--) { l.AddRange(Make(d, 600, 200, 8, 52, 4, 45, "Google Chrome", "", d % 2, false)); if (d % 2 == 0) l.AddRange(Make(d, 900, 70, 40, 90, 95, 86, "Hades II", "", 1, true)); if (d % 3 == 0) l.AddRange(Make(d, 1100, 34, 92, 96, 50, 78, "Adobe Premiere Pro", "Adobe Premiere Pro", 1, false)); }
            var dir = Path.Combine(Config.Dir, "historial"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); File.WriteAllLines(Path.Combine(dir, DateTime.Today.ToString("yyyy-MM-dd") + ".csv"), l.ConvertAll(m => m.Line));
            app.Log = new Journal(app.Cfg, dir);
        }
        static void TestHistory()
        {
            var c = new Config { Device = "laptop", Cooling = "mesa" }; c.Fix(); c.UseRecommended(); var now = DateTime.UtcNow;
            var m = Make(1, 600, 1, 34.5f, 58, 71, float.NaN, "Juego; raro", "x", 1, true)[0]; var b = Minute.Parse(m.Line); Check("historial: guarda y lee una línea", b != null && b.T == m.T && float.IsNaN(b.GpuT) && b.App == "Juego, raro" && b.Full && b.Ac == 1 && Minute.Parse("basura") == null && Minute.Parse("fecha;cpu") == null);
            var cool = Make(1, 600, 200, 20, 60, 20, 55, "A", "", 1, false); Check("sin calor no recomienda nada", Analyst.Advise(cool, c, now).Count == 0 && Analyst.Episodes(cool, c).Count == 0);
            Check("con pocos datos no opina", Analyst.Advise(Make(1, 0, 20, 90, 99, 90, 90, "A", "", 1, false), c, now).Count == 0);
            var game = Make(1, 0, 100, 8, 50, 3, 45, "A", "", 0, false); game.AddRange(Make(1, 600, 60, 40, 80, 95, 86, "Juego X", "", 1, true)); var ad = Analyst.Advise(game, c, now); var ep = Analyst.Episodes(game, c);
            Check("reconoce el juego que calienta", ad.Exists(a => a.Title.Contains("gráfica se calienta sobre todo con Juego X") && a.Do.Contains("cuadros por segundo"))); Check("reconoce el patrón del cargador", ad.Exists(a => a.Title.Contains("cargador"))); Check("un solo momento de 60 min", ep.Count == 1 && ep[0].Minutes == 60 && ep[0].App == "Juego X" && ep[0].HotCpu == 0);
            var bg = Make(1, 0, 60, 95, 96, 20, 60, "Google Chrome", "Adobe Media Encoder", 1, false); Check("culpa al que trabaja, no al que está delante", Analyst.Advise(bg, c, now).Exists(a => a.Title.EndsWith("Adobe Media Encoder") && a.Do.Contains("codificación por hardware")));
            Check("caliente en reposo", Analyst.Advise(Make(1, 0, 60, 5, 72, 2, 50, "", "", 1, false), c, now).Exists(a => a.Title.Contains("reposo")));
            Check("caliente con poco uso", Analyst.Advise(Make(1, 0, 60, 22, 95, 20, 60, "", "", 1, false), c, now).Exists(a => a.Title.Contains("poco trabajo")));
            var tr = Make(20, 0, 120, 65, 75, 20, 60, "", "", 1, false); tr.AddRange(Make(2, 0, 120, 65, 84, 20, 60, "", "", 1, false)); Check("detecta que empeora con las semanas", Analyst.Advise(tr, c, now).Exists(a => a.Title.Contains("hace unas semanas")));
            var st = Make(20, 0, 120, 65, 80, 20, 60, "", "", 1, false); st.AddRange(Make(2, 0, 120, 65, 82, 20, 60, "", "", 1, false)); Check("no exagera cambios pequeños", Analyst.Advise(st, c, now).Count == 0);
            var brief = Make(1, 0, 60, 30, 70, 20, 60, "", "", 1, false); brief[20].CpuT = 97; Check("un pico no cuenta como momento de calor", Analyst.Episodes(brief, c).Count == 0);
            Check("límites según el equipo", Config.Recommended("laptop", "")[0] == 92 && Config.Recommended("escritorio", "AMD Ryzen 7 7800X3D 8-Core")[1] == 90 && Config.Recommended("escritorio", "AMD Ryzen 9 7950X 16-Core")[0] == 92 && Config.Recommended("escritorio", "Intel(R) Core(TM) i7-13700K")[0] == 85);
            var old = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Config>("{\"Style\":\"barra\",\"WarnTemp\":75,\"CritTemp\":88,\"Modules\":[{\"Id\":\"ram\",\"On\":true,\"Color\":\"#112233\"}]}"); old.Fix(); Check("conserva los ajustes de la 1.0", old.Style == "barra" && old.Modules[0].Color == "#112233" && !old.SetupDone && old.WarnCpuTemp == 88);
            var d = Path.Combine(Config.Dir, "prueba"); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); File.WriteAllLines(Path.Combine(d, "2020-01-01.csv"), new[] { m.Line }); File.WriteAllLines(Path.Combine(d, DateTime.Today.ToString("yyyy-MM-dd") + ".csv"), new[] { "fecha;cpu", m.Line }); var jn = new Journal(c, d); Check("borra lo de más de 30 días", !File.Exists(Path.Combine(d, "2020-01-01.csv")) && jn.Since(DateTime.MinValue).Count == 1); jn.Clear(); Check("borra el historial", Directory.GetFiles(d).Length == 0 && jn.Since(DateTime.MinValue).Count == 0);
        }
        public static void Run(string[] args)
        {
            var o = args[1]; Directory.CreateDirectory(o);
            var s = new Snapshot { Cpu = 34, CpuTemp = 58, CpuPower = 62, Gpu = 71, GpuTemp = 78, GpuPower = 210, GpuName = "GeForce", RamUsed = 21.4f, RamTotal = 31.7f, VramUsed = 6.2f, VramTotal = 12, DiskUsed = 97, DiskFree = 42, DiskActive = 12, DiskName = "C:", Down = 12400000, Up = 380000, Battery = 64, Charging = true };
            var app = new App(s); app.Cfg = new Config(); app.Cfg.Fix(); app.Cfg.Device = "laptop"; app.Cfg.UseRecommended(); var rnd = new Random(4); float a1 = 30, a2 = 60;
            for (int i = 0; i < 60; i++) { a1 = Math.Max(5, Math.Min(95, a1 + rnd.Next(-12, 13))); a2 = Math.Max(5, Math.Min(95, a2 + rnd.Next(-9, 10))); app.Hist.Push(new Snapshot { Cpu = a1, Gpu = a2, RamUsed = 20 + i / 40f, RamTotal = 32, VramUsed = 5 + i / 50f, VramTotal = 12, DiskActive = rnd.Next(0, 30), Down = rnd.Next(0, 12000000), Up = 0 }); }
            Png(o + "/tiras.png", 1500, 1000, g =>
            {
                g.Clear(Color.FromArgb(32, 34, 38)); int y = 0;
                foreach (var light in new[] { false, true }) foreach (var st in new[] { "vivo", "anillo", "barra", "grafica", "simple" })
                { if (light) using (var b = new SolidBrush(Color.FromArgb(240, 243, 246))) g.FillRectangle(b, 0, y, 1500, 100); var c = new Config { Style = st }; c.Fix(); foreach (var m in c.Modules) m.On = true; Strip.Render(g, c, s, app.Hist, 10, y + 2, 96, 2, light, st == "simple", true); y += 100; }
            });
            Png(o + "/juegos.png", 1500, 1200, g =>
            {
                g.Clear(Color.FromArgb(32, 34, 38)); int y = 0;
                foreach (var light in new[] { false, true }) foreach (var st in Glyphs.Sets)
                { if (light) using (var b = new SolidBrush(Color.FromArgb(240, 243, 246))) g.FillRectangle(b, 0, y, 1500, 100); var c = new Config { Icons = st, WarnUse = 99, CritUse = 100 }; c.Fix(); foreach (var m in c.Modules) m.On = true; float w1 = Strip.Render(g, c, s, app.Hist, 10, y + 2, 96, 1.5f, light, false, true); c.Style = "simple"; c.ColorMode = "mono"; foreach (var m in c.Modules) m.On = m.Id != "net" && m.Id != "bat"; Strip.Render(g, c, s, app.Hist, w1 + 20, y + 25, 48, 1, light, false, true); y += 100; }
            });
            Png(o + "/real.png", 700, 96, g => { g.Clear(Color.FromArgb(32, 34, 38)); Strip.Render(g, app.Cfg, s, app.Hist, 6, 0, 48, 1, false, false, true); var c = new Config { Style = "simple", Labels = false, ColorMode = "mono" }; c.Fix(); Strip.Render(g, c, s, app.Hist, 6, 48, 48, 1, false, false, true); });
            Png(o + "/icono.png", 256, 256, g => { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; Draw.Fill(g, new RectangleF(8, 8, 240, 240), 54, ColorTranslator.FromHtml("#17191C")); Draw.Icon(g, "cpu", new RectangleF(40, 40, 176, 176), ColorTranslator.FromHtml("#5AB0FF"), .55f); });
            foreach (var m in app.Cfg.Modules) m.On = m.Id != "bat";
            Synthetic(app);
            var w = new SettingsWindow(app); w.ClientSize = new Size(860, 650);
            app.Cfg.SetupDone = false; s.CpuTemp = float.NaN; w.Tab = "inicio"; w.StartSetup();
            for (int st = 0; st < 5; st++) { w.Step = st; if (st == 4) app.Cfg.Device = "laptop"; if (st == 4) app.Cfg.UseRecommended(); w.Pre(); Png(o + "/inicio" + st + ".png", 860, 650, g => w.C.Paint_(g)); }
            app.Cfg.SetupDone = true; app.Cfg.Cooling = "mesa";
            foreach (var t in new[] { "historial", "guia", "datos", "diseno", "alertas", "posicion", "actualizar", "privacidad" })
                foreach (var scr in new[] { 0, 2000, t == "historial" ? 560 : 2000 })
                {
                    if (scr > 0 && t != "datos" && t != "diseno" && t != "historial") continue;
                    if (t == "actualizar") app.Up.Available = new Release { Version = new Version(1, 1, 0), Notes = "Novedades\n- Nuevo estilo de iconos\n- Lectura más rápida" }; else app.Up.Available = null;
                    if (t == "datos") s.CpuTemp = float.NaN; else s.CpuTemp = 58;
                    w.Tab = t; w.ClientSize = new Size(860, 650); w.C.Scroll = scr; w.C.Scale_ = 1;
                    Png(o + "/aj-" + t + (scr == 560 ? "3" : scr > 0 ? "2" : "") + ".png", 860, 650, g => { w.C.Paint_(g); w.C.Paint_(g); });
                }
            app.Up.Available = null; var f = new Flyout(app); f.Apps = new List<KeyValuePair<string, float>> { new KeyValuePair<string, float>("Adobe Premiere Pro", 7.8f), new KeyValuePair<string, float>("chrome", 4.1f), new KeyValuePair<string, float>("Photoshop", 3.3f), new KeyValuePair<string, float>("claude", 1.2f) };
            f.ClientSize = new Size(720, (int)(f.Tall * 2)); f.C.Scale_ = 2; Png(o + "/panel.png", 720, (int)(f.Tall * 2), g => f.C.Paint_(g));

            // --- pruebas de lógica ---
            TestHistory(); var ic = new Config { Icons = "nada" }; ic.Fix(); Check("juego de iconos desconocido vuelve a línea", ic.Icons == "linea");
            var j = "{\"tag_name\":\"v1.2.0\",\"body\":\"Hola\",\"assets\":[{\"name\":\"otro.zip\",\"browser_download_url\":\"x\",\"size\":1},{\"name\":\"Pulso.exe\",\"browser_download_url\":\"https://github.com/a\",\"size\":5,\"digest\":\"sha256:ABCD\"}]}";
            var r = Updater.Parse(j); Check("lee la versión publicada", r.Version == new Version(1, 2, 0) && r.Sha256 == "abcd" && r.Size == 5);
            var d = Path.Combine(o, "swap"); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); var exe = Path.Combine(d, "Pulso.exe"); File.WriteAllText(exe, "viejo"); File.WriteAllText(exe + ".nuevo", "nuevo");
            Updater.Swap(exe, exe + ".nuevo"); Check("cambia el archivo", File.ReadAllText(exe) == "nuevo" && File.ReadAllText(exe + ".anterior") == "viejo");
            Updater.Rollback(exe); Check("recupera el anterior", File.ReadAllText(exe) == "viejo");
            string sha; using (var h = SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(Program.ExePath))).Replace("-", "").ToLowerInvariant();
            Check("acepta el archivo auténtico", !Throws(() => Updater.Verify(Program.ExePath, sha, Program.Version3)));
            Check("rechaza huella distinta", Throws(() => Updater.Verify(Program.ExePath, new string('0', 64), Program.Version3)));
            Check("rechaza versión distinta", Throws(() => Updater.Verify(Program.ExePath, sha, new Version(9, 0, 0))));
            app.Cfg.Style = "anillo"; app.Cfg.LastCheck = DateTime.UtcNow; app.Cfg.Save(); var back = Config.Load(); Check("guarda y recupera ajustes", back.Style == "anillo" && back.Modules.Count == 7 && Math.Abs((back.LastCheck.ToUniversalTime() - app.Cfg.LastCheck).TotalSeconds) < 1);
            app.Cfg.Save(); Check("guarda dos veces", Config.Load().Style == "anillo");
            var bad = new Config { Style = "x", Size = 900, WarnUse = 99, CritUse = 10, Modules = new List<ModuleCfg> { new ModuleCfg { Id = "cpu", Color = "rojo" }, new ModuleCfg { Id = "cpu" }, null } }; bad.Fix(); Check("corrige ajustes dañados", bad.Style == "vivo" && bad.Size == 130 && bad.Modules.Count == 7 && bad.CritUse == 100);
            var pc = new LibreHardwareMonitor.Hardware.Computer(); Check("carga la librería de sensores integrada", pc != null);
        }
    }
}
#endif
