using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Pulso
{
    /// <summary>Panel de detalle que se abre al hacer clic en el widget.</summary>
    class Flyout : Form
    {
        readonly App app; public readonly Canvas C = new Canvas(); volatile bool closed;
        public volatile List<KeyValuePair<string, float>> Apps = new List<KeyValuePair<string, float>>();
        const float WIDTH = 360, ROW = 54;

        public Flyout(App a)
        {
            app = a; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; Text = "Pulso, detalle"; KeyPreview = false;
            C.OnDraw = Paint_; Controls.Add(C);
        }
        List<string> Ids { get { return app.Cfg.Modules.Where(m => m.On && !(m.Id == "bat" && float.IsNaN(app.Snap.Battery))).Select(m => m.Id).ToList(); } }
        public float Tall { get { return 16 + Ids.Count * ROW + 40 + 4 * 24 + 12 + 52; } }
        public void Open(Rectangle anchor, float scale, bool above)
        {
            int w = (int)(WIDTH * scale), h = (int)(Tall * scale), gap = (int)(8 * scale); var scr = Screen.FromRectangle(anchor).Bounds;
            Bounds = new Rectangle(Math.Max(scr.Left + gap, Math.Min(anchor.Left, scr.Right - w - gap)), above ? anchor.Top - h - gap : anchor.Bottom + gap, w, h);
            Show(); Native.Round(Handle); Activate(); C.Focus();
            new Thread(() => { while (!closed) { try { Apps = ReadTop(); } catch { } app.Ui(() => { if (!closed) C.Invalidate(); }); for (int i = 0; i < 15 && !closed; i++) Thread.Sleep(200); } }) { IsBackground = true }.Start();
        }
        static List<KeyValuePair<string, float>> ReadTop()
        {
            var d = new Dictionary<string, float>();
            foreach (var p in Process.GetProcesses()) using (p)
                try { float v; d.TryGetValue(p.ProcessName, out v); d[p.ProcessName] = v + p.WorkingSet64 / 1073741824f; } catch { }
            d.Remove("Memory Compression");
            return d.OrderByDescending(x => x.Value).Take(4).ToList();
        }
        protected override void OnDeactivate(EventArgs e) { if (!closed) Close(); }
        protected override void OnFormClosed(FormClosedEventArgs e) { closed = true; base.OnFormClosed(e); }

        void Paint_(Canvas c)
        {
            var T = c.T; var s = app.Snap; var cfg = app.Cfg; float y = 8;
            foreach (var id in Ids)
            {
                float cy = y + ROW / 2; var gid = id; if (c.Area("g" + id, new RectangleF(8, y + 2, WIDTH - 16, ROW - 4), () => { Close(); app.ShowGuide(gid); })) Draw.Fill(c.G, new RectangleF(8, y + 2, WIDTH - 16, ROW - 4), 6, T.Panel);
                var m = cfg.Modules.First(x => x.Id == id);
                string name = Config.NameOf(id), val, det = ""; int st = 0, sd = 0; float lvl = 0, l2 = -1;
                switch (id)
                {
                    case "cpu": val = Strip.Pct(s.Cpu); lvl = s.Cpu / 100; name = "Procesador"; det = Join(Strip.Temp(s.CpuTemp, cfg.Fahrenheit), Watts(s.CpuPower)); st = Strip.State(s.Cpu, cfg.WarnUse, cfg.CritUse); sd = Strip.State(s.CpuHeat, cfg.WarnCpuTemp, cfg.CritCpuTemp); break;
                    case "gpu": val = Strip.Pct(s.Gpu); lvl = s.Gpu / 100; name = "Gráfica"; det = Join(Strip.Temp(s.GpuTemp, cfg.Fahrenheit), Watts(s.GpuPower)); st = Strip.State(s.Gpu, cfg.WarnUse, cfg.CritUse); sd = Strip.State(s.GpuHeat, cfg.WarnGpuTemp, cfg.CritGpuTemp); break;
                    case "ram": val = Strip.Pct(s.RamPct); lvl = s.RamPct / 100; name = "RAM"; det = Gb(s.RamUsed, s.RamTotal); st = Strip.State(s.RamPct, cfg.WarnUse, cfg.CritUse); break;
                    case "vram": val = Strip.Pct(s.VramPct); lvl = s.VramPct / 100; name = "VRAM"; det = Gb(s.VramUsed, s.VramTotal); st = Strip.State(s.VramPct, cfg.WarnUse, cfg.CritUse); break;
                    case "disk": val = Strip.Pct(s.DiskUsed); lvl = s.DiskUsed / 100; name = "Disco " + s.DiskName; det = float.IsNaN(s.DiskFree) ? "" : Math.Round(s.DiskFree) + " GB libres"; st = Strip.State(s.DiskUsed, cfg.WarnUse, cfg.CritUse); break;
                    case "net": val = "↓ " + Strip.Rate(s.Down); det = "↑ " + Strip.Rate(s.Up); name = "Red"; lvl = l2 = 1; break;
                    default: val = Strip.Pct(s.Battery); lvl = s.Battery / 100; name = "Batería"; det = s.Charging ? "Conectada" : "Sin conectar"; l2 = s.Charging ? 1 : -1; break;
                }
                if (!cfg.Alerts) st = sd = 0;
                var col = Math.Max(st, sd) > 0 ? Strip.Alert(Math.Max(st, sd), T.Light) : Strip.Adapt(Config.ToColor(m.Color), T.Light);
                Draw.Icon(c.G, id, new RectangleF(18, cy - 13, 26, 26), col, float.IsNaN(lvl) ? 0 : lvl, l2);
                bool offer = id == "cpu" && det == "" && cfg.CpuTemp;
                c.Text(name, 13, true, T.Text, 56, cy - 9);
                if (offer)
                {
                    var f = Draw.F(12); var o = c.Area("temp", new RectangleF(54, cy, 118, 20), () => { Close(); app.ShowSettings("datos"); });
                    Draw.Text(c.G, "Activar temperatura", o ? Draw.F(12, true) : f, T.Accent, 56, cy + 9);
                }
                else c.Text(det, 12, false, sd > 0 ? Strip.Alert(sd, T.Light) : T.Dim, 56, cy + 9);
                if (id == "disk") { if (!float.IsNaN(s.DiskActive)) c.Text("Actividad " + Strip.Pct(s.DiskActive), 12, false, T.Dim, 262, cy + 9, 2); }
                else if (id != "bat") Draw.Spark(c.G, app.Hist.Get(id), new RectangleF(178, cy - 14, 84, 28), col);
                c.Text(val, id == "net" ? 13 : 19, true, st > 0 ? Strip.Alert(st, T.Light) : T.Text, WIDTH - 18, cy, 2);
                y += ROW;
            }
            y += 8; c.Rule(18, y, WIDTH - 36); y += 20;
            c.Text("Programas con más memoria", 12, false, T.Dim, 18, y);
            var tm = c.Area("tm", new RectangleF(WIDTH - 158, y - 10, 144, 20), () => { Close(); App.OpenTaskManager(); }); c.Text("Administrador de tareas", 12, tm, T.Accent, WIDTH - 18, y, 2); y += 24;
            foreach (var p in Apps) { Draw.Fit(c.G, p.Key, Draw.F(13), T.Text, 18, y, 240); c.Text(p.Value.ToString("0.0") + " GB", 13, false, T.Text, WIDTH - 18, y, 2); y += 24; }
            float by = Height == 0 || !IsHandleCreated ? Tall - 26 : c.H - 26;
            c.Button("aj", app.Up.Available != null ? "Actualizar a " + app.Up.Available.Version : "Ajustes", 18, by, () => { Close(); app.ShowSettings(app.Up.Available != null ? "actualizar" : null); }, app.Up.Available != null);
            c.Button("hi", "Historial", WIDTH - 18, by, () => { Close(); app.ShowSettings("historial"); }, false, true, true);
        }
        static string Watts(float w) { return float.IsNaN(w) ? "" : Math.Round(w) + " W"; }
        static string Join(string a, string b) { return a == "" ? b : b == "" ? a : a + ", " + b; }
        static string Gb(float a, float b) { return float.IsNaN(a) || float.IsNaN(b) ? "" : a.ToString("0.0") + " de " + Math.Round(b) + " GB"; }
    }
}
