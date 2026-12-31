using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Pulso
{
    partial class SettingsWindow : Form
    {
        readonly App app; public readonly Canvas C = new Canvas(); public string Tab = "datos"; bool busy;
static readonly string[,] Tabs = { { "historial", "Historial" }, { "guia", "Guía" }, { "datos", "Información" }, { "diseno", "Diseño" }, { "alertas", "Alertas" }, { "posicion", "Posición" }, { "actualizar", "Actualizaciones" }, { "privacidad", "Privacidad" } };
        const float NAV = 178, TOP = 92;
        Config Cfg { get { return app.Cfg; } }

        public SettingsWindow(App a)
        {
            app = a; Text = "Pulso, ajustes"; AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual; C.CanScroll = true; C.OnDraw = Paint_; Controls.Add(C);
            try { Icon = Icon.ExtractAssociatedIcon(Program.ExePath); } catch { }
        }
        public void Open()
        {
            var h = Handle; var s = Native.ScaleOf(h); var wa = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size((int)(760 * s), (int)(480 * s));
            Size = new Size(Math.Min((int)(860 * s), wa.Width), Math.Min((int)(690 * s), wa.Height));
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            Native.DarkTitle(h, !Config.LightApps); Show(); Activate(); C.Focus();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x2E0) { var r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT)); Native.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, 0x14); C.Invalidate(); return; }
            base.WndProc(ref m);
        }
        void Go(string t) { if (t == "inicio") StartSetup(); Tab = t; C.Scroll = 0; }
        void Changed() { app.ConfigChanged(); C.Invalidate(); }
        void Set(Action a) { a(); Cfg.Fix(); Changed(); }

        void Paint_(Canvas c)
        {
            var T = c.T; float w = c.W, h = c.H;
            if (Tab == "inicio") { Inicio(c, w, h); return; }
            // Contenido (debajo de la cabecera fija)
            float x = NAV + 28, cw = Math.Min(620, w - x - 28);
            c.ViewH = h - TOP; c.Clip(new RectangleF(NAV, TOP, w - NAV, h - TOP));
            float y = TOP + 26 - c.Scroll, y0 = y;
            switch (Tab)
            {
                case "historial": y = Historial(c, x, y, cw); break;
                case "guia": y = Guia(c, x, y, cw); break;
                case "alertas": y = Alertas(c, x, y, cw); break;
                case "datos": y = Datos(c, x, y, cw); break;
                case "diseno": y = Diseno(c, x, y, cw); break;
                case "posicion": y = Posicion(c, x, y, cw); break;
                case "actualizar": y = Actualizar(c, x, y, cw); break;
                default: y = Privacidad(c, x, y, cw); break;
            }
            c.Unclip(); c.ContentH = y - y0 + 50; if (c.Scroll > Math.Max(0, c.ContentH - c.ViewH)) { c.Scroll = Math.Max(0, c.ContentH - c.ViewH); c.Invalidate(); }
            if (c.ContentH > c.ViewH) { float th = Math.Max(30, c.ViewH * c.ViewH / c.ContentH); Draw.Fill(c.G, new RectangleF(w - 8, TOP + 2 + (c.ViewH - th - 4) * c.Scroll / (c.ContentH - c.ViewH), 4, th), 2, T.Line); }
            // Vista previa: un trozo de barra de tareas con el widget real
            bool lt = Config.LightTaskbar; Draw.Fill(c.G, new RectangleF(0, 0, w, TOP), 0, lt ? Color.FromArgb(226, 232, 238) : Color.FromArgb(12, 13, 15));
            float bar = 56; Draw.Fill(c.G, new RectangleF(0, TOP - bar, w, bar), 0, lt ? Color.FromArgb(240, 243, 246) : Color.FromArgb(32, 34, 38));
            c.Text("Así se ve ahora", 12, false, lt ? Color.FromArgb(80, 86, 92) : Color.FromArgb(163, 170, 178), 16, 18);
            float need = Strip.Render(c.G, Cfg, app.Snap, app.Hist, 0, 0, 48, 1, lt, false, false), z = Math.Min(1, (w - 24) / need);
            Strip.Render(c.G, Cfg, app.Snap, app.Hist, 8, TOP - bar / 2 - 24 * z, 48 * z, z, lt, false, true);
            // Navegación
            for (int i = 0; i < Tabs.GetLength(0); i++)
            {
                var id = Tabs[i, 0]; var r = new RectangleF(12, TOP + 20 + i * 38, NAV - 20, 34); bool o = c.Area("nav" + id, r, () => Go(id)), sel = Tab == id;
                if (sel) Draw.Fill(c.G, r, 6, T.Hover); else if (o) Draw.Fill(c.G, r, 6, T.Panel);
                c.Text(Tabs[i, 1], 14, sel, T.Text, 24, r.Y + 17);
                if (id == "actualizar" && app.Up.Available != null) using (var b = new SolidBrush(T.Accent)) c.G.FillEllipse(b, r.Right - 18, r.Y + 13, 8, 8);
            }
            c.Text("Pulso " + Program.Version, 12, false, T.Dim, 24, h - 22);
        }

        float Head(Canvas c, string s, float x, float y) { c.Text(s, 16, true, c.T.Text, x, y + 8); return y + 34; }
        /// <summary>Fila con título, explicación y un control a la derecha.</summary>
        float Row(Canvas c, string t, string d, float x, float y, float w, Action<float, float> ctl, float ctlW = 60)
        {
            float cy = y + 22; float hh = 44;
            if (string.IsNullOrEmpty(d)) c.Text(t, 14, false, c.T.Text, x, cy);
            else { c.Text(t, 14, false, c.T.Text, x, y + 12); var dh = c.Para(d, x, y + 23, w - ctlW - 24, null, 12.5f); hh = Math.Max(44, 30 + dh); cy = y + hh / 2 - 2; }
            ctl(x + w, cy); return y + hh + 6;
        }
        float SliderRow(Canvas c, string key, string t, string d, float x, float y, float w, int min, int max, int step, int val, string shown, Action<int> set)
        {
            return Row(c, t, d, x, y, w, (r, cy) => { c.Slider(key, r - 236, cy, 172, min, max, step, val, v => Set(() => set(v))); c.Text(shown, 13, false, c.T.Text, r, cy, 2); }, 250);
        }

        string Live(string id)
        {
            var s = app.Snap;
            switch (id)
            {
                case "cpu": return Join(Strip.Pct(s.Cpu), Strip.Temp(s.CpuTemp, Cfg.Fahrenheit));
                case "gpu": return Join(Strip.Pct(s.Gpu), Strip.Temp(s.GpuTemp, Cfg.Fahrenheit));
                case "ram": return Strip.Pct(s.RamPct);
                case "vram": return Strip.Pct(s.VramPct);
                case "disk": return Strip.Pct(s.DiskUsed);
                case "net": return "↓ " + Strip.Rate(s.Down);
                default: return float.IsNaN(s.Battery) ? "Sin batería" : Strip.Pct(s.Battery);
            }
        }
        static string Join(string a, string b) { return b == "" ? a : a + ", " + b; }

        float Datos(Canvas c, float x, float y, float w)
        {
            var T = c.T;
            y = Head(c, "Qué se muestra, y en qué orden", x, y);
            for (int i = 0; i < Cfg.Modules.Count; i++)
            {
                var m = Cfg.Modules[i]; int n = i; float cy = y + 21; var col = Strip.Adapt(Config.ToColor(m.Color), T.Light);
                Arrow(c, "up" + m.Id, x, cy - 8, true, i > 0, () => MoveItem(n, -1)); Arrow(c, "dn" + m.Id, x, cy + 8, false, i < Cfg.Modules.Count - 1, () => MoveItem(n, 1));
                Draw.Icon(c.G, m.Id, new RectangleF(x + 32, cy - 12, 24, 24), m.On ? col : T.Dim, m.Id == "net" ? 1 : m.On ? .55f : 0, 1);
                c.Text(Config.NameOf(m.Id), 14, m.On, m.On ? T.Text : T.Dim, x + 70, cy);
                if (m.On || m.Id == "bat") c.Text(Live(m.Id), 13, false, T.Dim, x + w - 58, cy, 2);
                c.Toggle("on" + m.Id, m.On, x + w, cy, () => Set(() => m.On = !m.On));
                y += 42;
            }
            y += 18; y = Head(c, "Temperaturas", x, y);
            y = Row(c, "Temperatura de la gráfica", null, x, y, w, (r, cy) => c.Toggle("gt", Cfg.GpuTemp, r, cy, () => Set(() => Cfg.GpuTemp = !Cfg.GpuTemp)));
            y = Row(c, "Temperatura del procesador", null, x, y, w, (r, cy) => c.Toggle("ct", Cfg.CpuTemp, r, cy, () => Set(() => Cfg.CpuTemp = !Cfg.CpuTemp)));
            if (Cfg.CpuTemp && float.IsNaN(app.Snap.CpuTemp)) y = CpuCard(c, x, y, w);
            y = Row(c, "Unidad", null, x, y, w, (r, cy) => c.Segments("un", r, cy, new[] { "°C", "°F" }, Cfg.Fahrenheit ? 1 : 0, i => Set(() => Cfg.Fahrenheit = i == 1)));
            y += 12; y = Head(c, "Lecturas", x, y);
            int[] ms = { 500, 1000, 2000, 5000 };
            y = Row(c, "Actualizar cada", null, x, y, w, (r, cy) => c.Segments("iv", r, cy, new[] { "0.5 s", "1 s", "2 s", "5 s" }, Math.Max(0, Array.IndexOf(ms, Cfg.Interval)), i => Set(() => Cfg.Interval = ms[i])));
            y = Row(c, "Gráfica", null, x, y, w, (r, cy) => c.Drop("gpu", Cfg.Gpu == "" ? "Automática" : Cfg.Gpu, r, cy, 260, () => Pick(new[] { "" }.Concat(app.Sensors == null ? new List<string>() : app.Sensors.GpuNames), v => v == "" ? "Automática" : v, Cfg.Gpu, v => Cfg.Gpu = v)));
            if (Cfg.Device == "laptop") y = Row(c, "Pausar la gráfica con batería", "Leer la gráfica dedicada puede impedir que descanse y gastar algo más de batería. Sin cargador, el widget mostrará un guion.", x, y, w, (r, cy) => c.Toggle("gr", Cfg.GpuRest, r, cy, () => Set(() => Cfg.GpuRest = !Cfg.GpuRest)));
            y = Row(c, "Disco", null, x, y, w, (r, cy) => c.Drop("drv", Cfg.Drive == "" ? "El de Windows" : Cfg.Drive, r, cy, 260, () => Pick(new[] { "" }.Concat(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name)), v => v == "" ? "El de Windows" : v, Cfg.Drive, v => Cfg.Drive = v)));
            return y;
        }
        void MoveItem(int i, int d) { Set(() => { var m = Cfg.Modules[i]; Cfg.Modules.RemoveAt(i); Cfg.Modules.Insert(i + d, m); }); }
        void Arrow(Canvas c, string key, float x, float cy, bool up, bool en, Action a)
        {
            bool o = en && c.Area(key, new RectangleF(x - 4, cy - 8, 26, 16), a); float s = up ? 1 : -1;
            using (var p = new Pen(en ? (o ? c.T.Accent : c.T.Dim) : c.T.Line, 1.8f)) c.G.DrawLines(p, new[] { new PointF(x + 4, cy + 2.5f * s), new PointF(x + 9, cy - 2.5f * s), new PointF(x + 14, cy + 2.5f * s) });
        }
        void Pick(IEnumerable<string> items, Func<string, string> show, string cur, Action<string> set)
        {
            var m = new ContextMenuStrip(); foreach (var it in items) { var v = it; m.Items.Add(new ToolStripMenuItem(show(v), null, (s, e) => Set(() => set(v))) { Checked = v == cur }); }
            m.Show(Cursor.Position);
        }
        float CpuCard(Canvas c, float x, float y, float w)
        {
            bool inst = HelperSetup.Installed, drv = HelperSetup.DriverInstalled; float h = 148; var T = c.T;
            Draw.Fill(c.G, new RectangleF(x, y, w, h), 8, T.Panel);
            c.Text(!drv ? "Paso 1 de 2: instala PawnIO" : !inst ? "Paso 2 de 2: activa el lector" : "El lector está activo, pero no llega la temperatura", 14, true, T.Text, x + 18, y + 22);
            c.Para(!drv ? "Windows no deja leer la temperatura del procesador sin un controlador. PawnIO es uno abierto y firmado. Descárgalo de su página oficial, instálalo y vuelve aquí."
                 : !inst ? "Pulso instala un pequeño lector aparte, y Windows te pedirá permiso una sola vez. Solo lee el sensor: no usa internet ni recibe órdenes. El resto de Pulso sigue sin permisos de administrador."
                 : "Espera unos segundos. Si no aparece, reinicia el equipo. Algunos procesadores todavía no son compatibles.", x + 18, y + 38, w - 36);
            float cy = y + h - 28;
            if (!drv) c.Button("paw", "Abrir pawnio.eu", x + 18, cy, () => App.Open("https://pawnio.eu/"), true);
            else if (!inst) c.Button("hin", busy ? "Activando…" : "Activar lector", x + 18, cy, () => Elevated("--instalar-lector"), true, !busy);
            else c.Button("hin", busy ? "Reinstalando…" : "Reinstalar lector", x + 18, cy, () => Elevated("--instalar-lector"), false, !busy);
            return y + h + 14;
        }
        void Elevated(string arg)
        {
            busy = true;
            Task.Run(() => HelperSetup.Elevate(arg)).ContinueWith(t => app.Ui(() => { busy = false; if (!t.Result) MessageBox.Show(this, "No se completó. Puede que se haya cancelado el permiso de Windows.", "Pulso", MessageBoxButtons.OK, MessageBoxIcon.Information); C.Invalidate(); }));
        }

        static readonly string[,] Styles = { { "vivo", "Nivel" }, { "anillo", "Anillo" }, { "barra", "Barra" }, { "grafica", "Gráfica" }, { "simple", "Simple" } };
        static readonly string[][] Presets = {
            new[] { "Pulso", "#5AB0FF", "#7FD35B", "#C39BFF", "#FF9CCB", "#45D0C1", "#9DB2FF", "#C9D36B" },
            new[] { "Océano", "#4FC3F7", "#26C6DA", "#7AA7FF", "#80DEEA", "#4DD0A8", "#90CAF9", "#A5D6A7" },
            new[] { "Neón", "#00E5FF", "#39FF88", "#E05BFF", "#FF5BB0", "#5B8CFF", "#B6FF3B", "#FFF35B" },
            new[] { "Pastel", "#A8D1F5", "#B9E2B1", "#D5C3F0", "#F5C6D9", "#B4E2DC", "#C5CDF2", "#E2E3B0" },
        };
        static bool IsPreset(Config k, string[] p) { return k.Modules.All(m => string.Equals(m.Color, p[1 + Array.IndexOf(Config.Ids, m.Id)], StringComparison.OrdinalIgnoreCase)); }

        float Diseno(Canvas c, float x, float y, float w)
        {
            var T = c.T; bool lt = Config.LightTaskbar;
            y = Head(c, "Iconos", x, y); float gap = 10, iw = (w - gap * 2) / 3;
            for (int i = 0; i < Glyphs.Sets.Length; i++)
            {
                var id = Glyphs.Sets[i]; var r = new RectangleF(x + i % 3 * (iw + gap), y + i / 3 * 88, iw, 78); bool sel = Cfg.Icons == id, o = c.Area("ic" + id, r, () => Set(() => Cfg.Icons = id));
                Draw.Fill(c.G, r, 8, lt ? Color.FromArgb(240, 243, 246) : Color.FromArgb(32, 34, 38)); Draw.Line(c.G, r, 8, sel ? T.Accent : o ? T.Dim : T.Line, sel ? 2 : 1);
                var was = Glyphs.Set; Glyphs.Set = id; string[] show = { "cpu", "gpu", "ram", "disk" };
                for (int j = 0; j < 4; j++) Draw.Icon(c.G, show[j], new RectangleF(r.X + iw / 2 - 71 + j * 38, y + i / 3 * 88 + 14, 28, 28), Cfg.ColorMode == "mono" ? (lt ? Color.Black : Color.White) : Strip.Adapt(Config.ToColor(Cfg.Modules.First(m => m.Id == show[j]).Color), lt), Cfg.Style == "vivo" ? .6f : -1); Glyphs.Set = was;
                c.Text(Glyphs.Names[i], 13, sel, lt ? Color.Black : Color.White, r.X + iw / 2, r.Y + 61, 1);
            }
            y += 2 * 88 + 14; y = Head(c, "Cómo se muestra el nivel", x, y); float cw = (w - gap * 4) / 5;
            for (int i = 0; i < 5; i++)
            {
                var id = Styles[i, 0]; var r = new RectangleF(x + i * (cw + gap), y, cw, 86); bool sel = Cfg.Style == id, o = c.Area("st" + id, r, () => Set(() => Cfg.Style = id));
                Draw.Fill(c.G, r, 8, lt ? Color.FromArgb(240, 243, 246) : Color.FromArgb(32, 34, 38)); Draw.Line(c.G, r, 8, sel ? T.Accent : o ? T.Dim : T.Line, sel ? 2 : 1);
                var one = new Config { Style = id, Icons = Cfg.Icons, ColorMode = Cfg.ColorMode, Font = Cfg.Font, Labels = Cfg.Labels, Alerts = false, Modules = Cfg.Modules.Where(m => m.Id == "cpu").Select(m => new ModuleCfg { Id = m.Id, On = true, Color = m.Color }).ToList() };
                float ww = Strip.Render(c.G, one, Demo, app.Hist, 0, 0, 48, 1, lt, false, false); Strip.Render(c.G, one, Demo, app.Hist, r.X + (cw - ww) / 2, y + 6, 48, 1, lt, false, true);
                c.Text(Styles[i, 1], 13, sel, lt ? Color.Black : Color.White, r.X + cw / 2, y + 70, 1);
            }
            y += 100; if (Cfg.Style == "grafica") y += c.Para("Con Gráfica, la curva ocupa el lugar del icono en la barra de tareas. En el panel sí se ven.", x, y, w); y += 14; y = Head(c, "Color", x, y);
            y = Row(c, "Color de los iconos", null, x, y, w, (r, cy) => c.Segments("cm", r, cy, new[] { "Por componente", "Un solo tono" }, Cfg.ColorMode == "mono" ? 1 : 0, i => Set(() => Cfg.ColorMode = i == 1 ? "mono" : "pieza")));
            if (Cfg.ColorMode != "mono")
            {
                y = Row(c, "Paleta", null, x, y, w, (r, cy) => c.Segments("pa", r, cy, Presets.Select(p => p[0]).ToArray(), Array.FindIndex(Presets, p => IsPreset(Cfg, p)), i => Set(() => { foreach (var m in Cfg.Modules) m.Color = Presets[i][1 + Array.IndexOf(Config.Ids, m.Id)]; })));
                y = Row(c, "Colores propios", "Haz clic en un icono para cambiar su color.", x, y, w, (r, cy) =>
                {
                    for (int i = 0; i < Cfg.Modules.Count; i++)
                    {
                        var m = Cfg.Modules[i]; var q = new RectangleF(r - (Cfg.Modules.Count - i) * 38 + 4, cy - 17, 34, 34); if (c.Area("co" + m.Id, q, () => PickColor(m))) Draw.Fill(c.G, q, 6, T.Hover);
                        Draw.Icon(c.G, m.Id, RectangleF.Inflate(q, -6, -6), Strip.Adapt(Config.ToColor(m.Color), T.Light), .8f, 1);
                    }
                }, 280);
            }
            y += 12; y = Head(c, "Texto y tamaño", x, y);
            y = Row(c, "Nombre de cada componente", null, x, y, w, (r, cy) => c.Toggle("lb", Cfg.Labels, r, cy, () => Set(() => Cfg.Labels = !Cfg.Labels)));
            y = Row(c, "Fuente", null, x, y, w, (r, cy) => c.Drop("fo", Cfg.Font, r, cy, 236, PickFont));
            y = SliderRow(c, "sz", "Tamaño", null, x, y, w, 80, 130, 5, Cfg.Size, Cfg.Size + "%", v => Cfg.Size = v);
            y = SliderRow(c, "gp", "Separación", null, x, y, w, 4, 32, 1, Cfg.Gap, Cfg.Gap + " px", v => Cfg.Gap = v);
            y = SliderRow(c, "bg", "Fondo", null, x, y, w, 0, 100, 5, Cfg.Background, Cfg.Background == 0 ? "Ninguno" : Cfg.Background + "%", v => Cfg.Background = v);
            y += 8; c.Button("rs", "Restablecer diseño", x, y + 16, () => Set(() =>
            {
                var d = new Config(); Cfg.Style = d.Style; Cfg.Icons = d.Icons; Cfg.ColorMode = d.ColorMode; Cfg.Font = d.Font; Cfg.Size = d.Size; Cfg.Gap = d.Gap; Cfg.Background = d.Background; Cfg.Labels = d.Labels; foreach (var m in Cfg.Modules) m.Color = Config.DefaultColor(m.Id);
            }));
            return y + 34;
        }
        static readonly Snapshot Demo = new Snapshot { Cpu = 46, CpuTemp = 58 };
        void PickColor(ModuleCfg m)
        {
            using (var d = new ColorDialog { FullOpen = true, Color = Config.ToColor(m.Color) }) if (d.ShowDialog(this) == DialogResult.OK) Set(() => m.Color = Config.ToHex(d.Color));
        }
        void PickFont()
        {
            using (var d = new FontDialog { Font = new Font(Cfg.Font, 12), ShowEffects = false, AllowScriptChange = false, FontMustExist = true })
                try { if (d.ShowDialog(this) == DialogResult.OK) Set(() => Cfg.Font = d.Font.FontFamily.Name.Replace(" Semibold", "")); }
                catch (ArgumentException) { MessageBox.Show(this, "Esa fuente no es compatible. Prueba con otra de tipo TrueType.", "Pulso"); }
        }

        float Posicion(Canvas c, float x, float y, float w)
        {
            y = Head(c, "Lugar en la barra de tareas", x, y);
            y = Row(c, "Lado", null, x, y, w, (r, cy) => c.Segments("sd", r, cy, new[] { "Esquina izquierda", "Junto al reloj" }, Cfg.Side == "derecha" ? 1 : 0, i => Set(() => Cfg.Side = i == 1 ? "derecha" : "izquierda")));
            y = SliderRow(c, "of", "Distancia al borde", null, x, y, w, 0, 800, 2, Cfg.Offset, Cfg.Offset + " px", v => Cfg.Offset = v);
            var n = app.Placement;
            if (n != "")
            {
                var hh = 88; Draw.Fill(c.G, new RectangleF(x, y, w, hh + 30), 8, c.T.Panel); c.Para(n, x + 18, y + 14, w - 36, c.T.Text);
                c.Button("tb", "Abrir configuración de la barra", x + 18, y + hh, () => App.Open("ms-settings:taskbar")); y += hh + 44;
            }
            y += 12; y = Head(c, "Comportamiento", x, y);
            y = Row(c, "Ocultar en pantalla completa", "Desaparece mientras juegas o ves un video a pantalla completa.", x, y, w, (r, cy) => c.Toggle("fs", Cfg.HideFullscreen, r, cy, () => Set(() => Cfg.HideFullscreen = !Cfg.HideFullscreen)));
            y = Row(c, "Iniciar con Windows", null, x, y, w, (r, cy) => c.Toggle("au", Installer.AutoStart, r, cy, () => { Installer.AutoStart = !Installer.AutoStart; }));
            return y;
        }

        float Actualizar(Canvas c, float x, float y, float w)
        {
            var T = c.T; var u = app.Up; var r0 = u.Available;
            y = Head(c, r0 != null ? "Hay una versión nueva: " + r0.Version : "Tienes la versión " + Program.Version, x, y);
            if (r0 != null && r0.Notes.Length > 0) y += c.Para(r0.Notes, x, y, w, T.Text) + 16;
            if (u.Status.Length > 0) y += c.Para(u.Status, x, y, w) + 14;
            if (u.Progress >= 0) { Draw.Fill(c.G, new RectangleF(x, y, w, 6), 3, T.Line); Draw.Fill(c.G, new RectangleF(x, y, Math.Max(6, w * u.Progress), 6), 3, T.Accent); y += 22; }
            float bx = x;
            if (r0 != null) bx += c.Button("ui", "Actualizar ahora", bx, y + 16, () => app.Up.Install(r0), true, !u.Busy) + 10;
            c.Button("uc", "Buscar actualizaciones", bx, y + 16, () => app.Up.Check(true), r0 == null, !u.Busy);
            y += 58;
            y = Row(c, "Buscar automáticamente", "Una vez al día. Pulso te avisa y tú decides cuándo instalar.", x, y, w, (r, cy) => c.Toggle("ac", Cfg.AutoCheck, r, cy, () => Set(() => Cfg.AutoCheck = !Cfg.AutoCheck)));
            y += 8; y += c.Para("Las versiones se descargan de github.com/" + Updater.Repo + ". Antes de instalar, Pulso comprueba que el archivo sea idéntico al publicado. Si la versión nueva no arranca, recupera la anterior. Tus ajustes se conservan.", x, y, w);
            return y + 10;
        }

        float Privacidad(Canvas c, float x, float y, float w)
        {
            y = Head(c, "Tus datos se quedan en este equipo", x, y);
            y += c.Para("Pulso no tiene cuentas, anuncios ni estadísticas de uso. Tus ajustes, el historial y, si algo falla, un registro del error se guardan solo en este equipo. El historial se borra solo a los 30 días, y puedes apagarlo o borrarlo antes.", x, y, w, c.T.Text, 14) + 26;
            y = Head(c, "La única conexión a internet", x, y);
            y += c.Para("Al buscar o descargar una versión, Pulso visita GitHub. No envía ninguna lectura ni dato del equipo, pero GitHub ve tu dirección IP, como cualquier página que visitas. Con la búsqueda automática apagada, Pulso solo se conecta cuando tú pulsas el botón.", x, y, w, c.T.Text, 14) + 14;
            y = Row(c, "Buscar actualizaciones automáticamente", null, x, y, w, (r, cy) => c.Toggle("ac2", Cfg.AutoCheck, r, cy, () => Set(() => Cfg.AutoCheck = !Cfg.AutoCheck)));
            y += 16; y = Head(c, "Qué lee", x, y);
            y += c.Para("Uso, temperatura y consumo del procesador y la gráfica; memoria, espacio en disco, velocidad de red y batería. También los nombres de los programas: los que más memoria usan, mientras el panel está abierto, y los que estás usando cuando el historial está activo. No lee tus archivos, los títulos de las ventanas ni las páginas que visitas.", x, y, w, c.T.Text, 14) + 24;
            y = Row(c, "Guardar historial en este equipo", null, x, y, w, (r, cy) => c.Toggle("lg2", Cfg.Log, r, cy, () => Set(() => Cfg.Log = !Cfg.Log))) + 8;
            c.Button("dir", "Ver carpeta de ajustes", x, y + 16, () => { Directory.CreateDirectory(Config.Dir); App.Open(Config.Dir); }); y += 48;
            if (HelperSetup.Installed) { c.Button("hrm", busy ? "Quitando…" : "Quitar lector de temperatura", x, y + 16, () => Elevated("--quitar-lector"), false, !busy); y += 48; }
            if (Installer.IsInstalledCopy) { c.Button("un", "Desinstalar Pulso", x, y + 16, () => app.Uninstall(this)); y += 48; }
            return y;
        }
    }
}
