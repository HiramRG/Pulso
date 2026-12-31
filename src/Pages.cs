using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Pulso
{
    partial class SettingsWindow
    {
        // ------------------------------------------------------------------ Historial
        int range = 1; string cacheKey; List<Minute> cMin; List<Episode> cEp; List<Advice> cAd;
        static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-MX"); static readonly int[] Ranges = { 1, 7, 30 };
        void Analyze()
        {
            var k = string.Join("|", app.Log.Version, range, Cfg.WarnCpuTemp, Cfg.CritCpuTemp, Cfg.WarnGpuTemp, Cfg.CritGpuTemp, Cfg.Device, Cfg.Cooling, Cfg.Fahrenheit, DateTime.UtcNow.ToString("yyyyMMddHHmm")); if (k == cacheKey) return; cacheKey = k;
            var now = DateTime.UtcNow; cMin = app.Log.Since(now.AddDays(-Ranges[range])); cEp = Analyst.Episodes(cMin, Cfg); cAd = Analyst.Advise(cMin, Cfg, now);
        }
        float Card(Canvas c, string title, string body, float x, float y, float w, string btn = null, Action act = null, string body2 = null)
        {
            float h1 = body == null ? 0 : c.Tall(body, w - 36), h2 = body2 == null ? 0 : c.Tall(body2, w - 36, 14) + 8, h = 42 + h1 + h2 + (btn == null ? 12 : 58);
            Draw.Fill(c.G, new RectangleF(x, y, w, h), 8, c.T.Panel); c.Text(title, 14, true, c.T.Text, x + 18, y + 22);
            if (body != null) c.Para(body, x + 18, y + 38, w - 36); if (body2 != null) c.Para(body2, x + 18, y + 46 + h1, w - 36, c.T.Text, 14);
            if (btn != null) c.Button("card" + title, btn, x + 18, y + h - 30, act); return y + h + 10;
        }
        static string Day(DateTime local) { var d = (DateTime.Today - local.Date).Days; return d == 0 ? "Hoy" : d == 1 ? "Ayer" : local.ToString("ddd d 'de' MMM", Es).Replace(".", ""); }

        float Historial(Canvas c, float x, float y, float w)
        {
            var T = c.T;
            if (!Cfg.SetupDone) { y = Head(c, "Historial de temperatura", x, y); return Card(c, "Primero, cuéntale a Pulso cómo es tu equipo", "Son cuatro preguntas. Con eso ajusta los límites y empieza a registrar cuándo se calienta y con qué programas.", x, y, w, "Configurar mi equipo", () => Go("inicio")); }
            Analyze();
            c.Segments("rg", x + w, y + 8, new[] { "24 horas", "7 días", "30 días" }, range, i => { range = i; });
            y = Head(c, "Qué conviene hacer", x, y) + 6;
            if (!Cfg.Log) y = Card(c, "El historial está apagado", "Actívalo más abajo para que Pulso registre las temperaturas y pueda recomendarte cambios.", x, y, w);
            else if (cMin.Count < 30) y = Card(c, "Todavía no hay datos suficientes", "Pulso lleva " + cMin.Count + " min registrados en este periodo. Con 30 min da las primeras recomendaciones, y mejoran con varios días de uso normal.", x, y, w);
            else if (cAd.Count == 0) y = Card(c, "No hace falta cambiar nada", cEp.Count == 0 ? "Las temperaturas registradas se mantuvieron dentro de tus límites." : "Hubo ratos de calor, pero cortos o sin un patrón claro.", x, y, w);
            else foreach (var a in cAd) { var l = a.Link; y = Card(c, a.Title, a.Why, x, y, w, a.LinkText, () => App.Open(l), a.Do); }
            if (Cfg.Log && cMin.Count > 0 && cMin.All(m => float.IsNaN(m.CpuT))) y = Card(c, "Falta la temperatura del procesador", "Por ahora solo se analiza la gráfica. Para incluir el procesador, activa su lector.", x, y, w, "Activar", () => Go("datos"));

            y += 16; y = Head(c, "Temperatura", x, y); y = Chart(c, x, y, w) + 24;
            y = Head(c, "Momentos de calor", x, y);
            if (cEp.Count == 0) y += c.Para("Ninguno en este periodo. Aquí aparecen los ratos de 3 minutos o más por encima del límite ámbar.", x, y, w) + 16;
            foreach (var e in cEp.Take(15))
            {
                var a = e.From.ToLocalTime(); float rx = x + w;
                if (e.HotGpu > 0) { var s = "GPU " + Strip.Temp(e.GpuMax, Cfg.Fahrenheit); c.Text(s, 14, true, Strip.Alert(e.GpuMax >= Cfg.CritGpuTemp ? 2 : 1, T.Light), rx, y + 12, 2); rx -= Draw.W(c.G, s, Draw.F(14, true)) + 16; }
                if (e.HotCpu > 0) c.Text("CPU " + Strip.Temp(e.CpuMax, Cfg.Fahrenheit), 14, true, Strip.Alert(e.CpuMax >= Cfg.CritCpuTemp ? 2 : 1, T.Light), rx, y + 12, 2);
                c.Text(Day(a) + ", " + a.ToString("HH:mm") + ", " + Dur(e.To - e.From), 14, false, T.Text, x, y + 12);
                var det = (e.App != "" ? "Con " + e.App + ". " : "") + "Uso medio: CPU " + Strip.Pct(e.Cpu) + (float.IsNaN(e.Gpu) ? "" : ", GPU " + Strip.Pct(e.Gpu)) + "." + (Cfg.Device != "laptop" || e.Ac < 0 ? "" : e.Ac == 1 ? " Con cargador." : " Con batería.");
                Draw.Fit(c.G, det, Draw.F(13), T.Dim, x, y + 32, w); y += 50; c.Rule(x, y - 4, w);
            }
            if (cEp.Count > 15) y += c.Para("Y " + (cEp.Count - 15) + " más en este periodo.", x, y + 4, w) + 12;
            y += 18; y = Head(c, "Registro", x, y);
            y = Row(c, "Guardar historial", "Un resumen por minuto, solo en este equipo. Se borra a los 30 días.", x, y, w, (r, cy) => c.Toggle("lg", Cfg.Log, r, cy, () => Set(() => Cfg.Log = !Cfg.Log)));
            y = Row(c, "Incluir nombres de programas", "Permite saber con cuál se calienta. No guarda títulos de ventanas, archivos ni páginas.", x, y, w, (r, cy) => c.Toggle("la", Cfg.LogApps, r, cy, () => Set(() => Cfg.LogApps = !Cfg.LogApps)));
            c.Button("lc", "Borrar historial", x, y + 18, () => { if (MessageBox.Show(this, "¿Borrar todo el historial de este equipo? No se puede deshacer.", "Pulso", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) { app.Log.Clear(); cacheKey = null; } });
            return y + 40;
        }
        static string Dur(TimeSpan t) { int m = Math.Max(1, (int)Math.Round(t.TotalMinutes)); return m < 60 ? m + " min" : m / 60 + " h" + (m % 60 == 0 ? "" : " " + m % 60 + " min"); }

        float Chart(Canvas c, float x, float y, float w)
        {
            var T = c.T; const float h = 170, left = 34; var p = new RectangleF(x + left, y + 26, w - left, h); float lo = 30, hi = 105;
            Color cc = Strip.Adapt(Config.ToColor(Cfg.Modules.First(m => m.Id == "cpu").Color), T.Light), gc = Strip.Adapt(Config.ToColor(Cfg.Modules.First(m => m.Id == "gpu").Color), T.Light);
            Func<float, float> Y = v => p.Bottom - p.Height * (Math.Max(lo, Math.Min(hi, v)) - lo) / (hi - lo);
            foreach (var v in new[] { 40, 60, 80, 100 }) { c.Rule(p.X, Y(v), p.Width); c.Text(Strip.Temp(v, Cfg.Fahrenheit), 12, false, T.Dim, p.X - 8, Y(v), 2); }
            float lx = p.X; foreach (var k in new[] { new { n = "CPU", col = cc }, new { n = "GPU", col = gc } }) { using (var b = new SolidBrush(k.col)) c.G.FillRectangle(b, lx, y + 7, 14, 3); c.Text(k.n, 12, false, T.Text, lx + 20, y + 9); lx += 62; }
            using (var pn = new Pen(T.Dim, 1.4f) { DashStyle = DashStyle.Dash }) c.G.DrawLine(pn, lx, y + 8.5f, lx + 16, y + 8.5f); c.Text("Límite ámbar", 12, false, T.Text, lx + 22, y + 9);
            var end = DateTime.UtcNow; double total = Ranges[range] * 1440.0; int n = Math.Max(20, (int)(p.Width / 2)); var bc = new float[n]; var bg = new float[n]; for (int i = 0; i < n; i++) bc[i] = bg[i] = float.NaN;
            foreach (var m in cMin) { int i = (int)((1 - (end - m.T).TotalMinutes / total) * n); if (i < 0 || i >= n) continue; if (!(m.CpuT <= bc[i])) bc[i] = float.IsNaN(m.CpuT) ? bc[i] : m.CpuT; if (!(m.GpuT <= bg[i])) bg[i] = float.IsNaN(m.GpuT) ? bg[i] : m.GpuT; }
            foreach (var q in new[] { new { l = Cfg.WarnCpuTemp, col = cc }, new { l = Cfg.WarnGpuTemp, col = gc } }) using (var pn = new Pen(Draw.A(q.col, .75f), 1.2f) { DashStyle = DashStyle.Dash }) c.G.DrawLine(pn, p.X, Y(q.l), p.Right, Y(q.l));
            float step = p.Width / n;
            foreach (var s in new[] { new { v = bc, col = cc }, new { v = bg, col = gc } }) using (var pn = new Pen(s.col, 2.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var b = new SolidBrush(s.col))
                {
                    var run = new List<PointF>();
                    for (int i = 0; i <= n; i++)
                    {
                        if (i < n && !float.IsNaN(s.v[i])) { run.Add(new PointF(p.X + (i + .5f) * step, Y(s.v[i]))); continue; }
                        if (run.Count > 1) c.G.DrawLines(pn, run.ToArray()); else if (run.Count == 1) c.G.FillEllipse(b, run[0].X - 2.4f, run[0].Y - 2.4f, 4.8f, 4.8f); run.Clear();
                    }
                }
            for (int i = 0; i <= 4; i++) { var t = end.AddMinutes(-total * (1 - i / 4.0)).ToLocalTime(); c.Text(i == 4 ? "Ahora" : range == 0 ? t.ToString("HH:mm") : t.ToString("d MMM", Es).Replace(".", ""), 12, false, T.Dim, p.X + p.Width * i / 4, p.Bottom + 14, i == 0 ? 0 : i == 4 ? 2 : 1); }
            if (cMin.Count == 0) c.Text("Sin datos en este periodo", 13, false, T.Dim, p.X + p.Width / 2, p.Y + p.Height / 2, 1);
            if (c.Area("chart", p, null))
            {
                var mouse = c.Mouse; int i = Config.Clamp((int)((mouse.X - p.X) / step), 0, n - 1); float mx = p.X + (i + .5f) * step; using (var pn = new Pen(T.Dim)) c.G.DrawLine(pn, mx, p.Y, mx, p.Bottom);
                var t = end.AddMinutes(-total * (1 - (i + .5) / n)).ToLocalTime(); var s = Day(t) + ", " + t.ToString("HH:mm") + (float.IsNaN(bc[i]) ? "" : "  CPU " + Strip.Temp(bc[i], Cfg.Fahrenheit)) + (float.IsNaN(bg[i]) ? "" : "  GPU " + Strip.Temp(bg[i], Cfg.Fahrenheit)); if (float.IsNaN(bc[i]) && float.IsNaN(bg[i])) s += "  Sin datos";
                c.Text(s, 12, true, T.Text, p.Right, y + 9, 2);
            }
            return p.Bottom + 26;
        }

        // ------------------------------------------------------------------ Guía
        public string GuideOpen = "cpu";
        struct Topic { public string Id, Icon, Title, What, When, Do; }
        IEnumerable<Topic> Topics()
        {
            bool lap = Cfg.Device == "laptop"; Func<int, string> t = v => Strip.Temp(v, Cfg.Fahrenheit);
            yield return new Topic { Id = "cpu", Icon = "cpu", Title = "Uso del procesador", What = "Qué parte de la capacidad del procesador (CPU) está trabajando. Es quien coordina todo lo que haces.", When = "Al exportar video, comprimir archivos, instalar programas o abrir varias cosas a la vez. Llegar al 100% durante una exportación es normal.", Do = "Si está alto sin que hagas nada, abre el Administrador de tareas y busca qué programa lo usa. Cierra lo que no necesites y revisa qué programas se abren con Windows." };
            yield return new Topic { Id = "cput", Icon = "temp", Title = "Temperatura del procesador", What = "El calor en el interior del procesador. En tu configuración avisa en ámbar desde " + t(Cfg.WarnCpuTemp) + " y en rojo desde " + t(Cfg.CritCpuTemp) + ".", When = "Sube en segundos con tareas pesadas y baja igual de rápido. Los picos cortos son normales. Importa cuando se mantiene alta varios minutos.", Do = (lap ? "Usa la laptop sobre una superficie dura con la parte trasera levantada, limpia las rejillas y elige el modo de energía Equilibrado." : "Limpia el polvo del disipador y los filtros, y comprueba que los ventiladores giren.") + " Si se calienta con poco uso, puede hacer falta cambiar la pasta térmica." };
            yield return new Topic { Id = "gpu", Icon = "gpu", Title = "Uso de la gráfica", What = "Qué parte de la tarjeta gráfica (GPU) está trabajando. Dibuja los juegos y acelera efectos, color y exportaciones.", When = "En juegos es normal verla entre 90 y 100%: está dando todo lo que puede. También sube con efectos de video, 3D y herramientas de IA.", Do = "No es un problema si no se sobrecalienta. Para bajarlo en juegos, limita los cuadros por segundo. Si está alta en el escritorio, busca en el Administrador de tareas qué programa la usa." };
            yield return new Topic { Id = "gput", Icon = "temp", Title = "Temperatura de la gráfica", What = "El calor en el chip de la gráfica. En tu configuración avisa en ámbar desde " + t(Cfg.WarnGpuTemp) + " y en rojo desde " + t(Cfg.CritGpuTemp) + ".", When = "Sube poco a poco en juegos y renders, y se estabiliza en 10 o 15 minutos. Cerca de su límite, la gráfica baja su velocidad para protegerse.", Do = "Limita los cuadros por segundo, baja la calidad gráfica o deja más espacio para el aire. " + (lap ? "En una laptop suele compartir ventilación con el procesador, así que bajar uno ayuda al otro." : "Revisa que el gabinete tenga buena entrada de aire.") };
            yield return new Topic { Id = "ram", Icon = "ram", Title = "Memoria RAM", What = "El espacio de trabajo de los programas abiertos. Windows usa parte de la libre para ir más rápido, así que un 50 o 60% es normal.", When = "Con muchas pestañas, proyectos grandes o varios programas de Adobe abiertos a la vez.", Do = "Si pasa del 90% a menudo, cierra programas y pestañas. En Premiere y After Effects puedes elegir cuánta memoria usan. Si ocurre a diario, considera ampliarla." };
            yield return new Topic { Id = "vram", Icon = "vram", Title = "Memoria de video", What = "La memoria propia de la gráfica (VRAM). Guarda texturas, cuadros de video y efectos.", When = "Con juegos en alta resolución, videos 4K o más, 3D y modelos de IA.", Do = "Si se llena aparecen tirones o errores al exportar. Baja la calidad de las texturas o la resolución de reproducción, y cierra otros programas que usen la gráfica." };
            yield return new Topic { Id = "disk", Icon = "disk", Title = "Disco", What = "Cuánto espacio está ocupado. La actividad, en el panel, es qué tan ocupado está el disco leyendo o escribiendo.", When = "El espacio baja con proyectos, cachés de video y descargas. La actividad sube al copiar archivos o cargar proyectos.", Do = "Deja libre al menos el 10 o 15%. Limpia la caché multimedia de Premiere y After Effects, y mueve proyectos terminados a otro disco." };
            yield return new Topic { Id = "net", Icon = "net", Title = "Red", What = "Cuánto se está descargando (↓) y subiendo (↑) en este momento.", When = "Al descargar, ver video en línea, sincronizar con la nube o actualizar programas.", Do = "Si hay tráfico alto sin que hagas nada, revisa la sincronización de la nube y las actualizaciones. En el Administrador de tareas puedes ordenar los programas por uso de red." };
            yield return new Topic { Id = "bat", Icon = "bat", Title = "Batería", What = "La carga que queda. Avisa en ámbar al 20% y en rojo al 10%, si no está conectada.", When = "Baja más rápido con brillo alto, juegos y edición de video.", Do = "Para trabajos pesados, conecta el cargador. Si casi siempre está conectada, busca en la app del fabricante la opción de limitar la carga al 80%: alarga la vida de la batería." };
        }
        string GuideLive(string id) { var s = app.Snap; return id == "cput" ? Strip.Temp(s.CpuTemp, Cfg.Fahrenheit) : id == "gput" ? Strip.Temp(s.GpuTemp, Cfg.Fahrenheit) : id == "cpu" ? Strip.Pct(s.Cpu) : id == "gpu" ? Strip.Pct(s.Gpu) : id == "disk" && float.IsNaN(s.DiskUsed) || id == "net" && float.IsNaN(s.Down) || id == "vram" && float.IsNaN(s.VramPct) ? "" : Live(id); }
        float Guia(Canvas c, float x, float y, float w)
        {
            var T = c.T; y = Head(c, "Qué significa cada dato", x, y);
            foreach (var t in Topics())
            {
                if (t.Id == "bat" && Cfg.Device == "escritorio") continue;
                var k = t.Id; bool open = GuideOpen == k; string[] hd = { "Qué mide", "Cuándo sube", "Si pasa seguido" }, tx = { t.What, t.When, t.Do }; if (k == "bat") hd[1] = "Cuándo baja";
                float tw = w - 48 - 118 - 16, body = open ? tx.Sum(s => Math.Max(18, c.Tall(s, tw, 14)) + 12) + 6 : 0; var r = new RectangleF(x - 10, y, w + 20, 44 + body); var hr = new RectangleF(x - 10, y, w + 20, 44);
                if (open) Draw.Fill(c.G, r, 8, T.Panel); if (c.Area("gd" + k, hr, () => GuideOpen = open ? "" : k) && !open) Draw.Fill(c.G, hr, 8, T.Panel);
                var mod = k == "cput" ? "cpu" : k == "gput" ? "gpu" : k; Draw.Icon(c.G, t.Icon, new RectangleF(x + 2, y + 11, 22, 22), Strip.Adapt(Config.ToColor(Cfg.Modules.First(m => m.Id == mod).Color), T.Light), t.Icon == "temp" ? -1 : .6f, 1);
                c.Text(t.Title, 14, open, T.Text, x + 38, y + 22); c.Text(GuideLive(k), 13, false, T.Dim, x + w - 26, y + 22, 2);
                float d = open ? -1 : 1; using (var pn = new Pen(T.Dim, 1.7f)) c.G.DrawLines(pn, new[] { new PointF(x + w - 14, y + 22 - 2.5f * d), new PointF(x + w - 9, y + 22 + 2.5f * d), new PointF(x + w - 4, y + 22 - 2.5f * d) });
                y += 44; if (open) { for (int i = 0; i < 3; i++) { c.Text(hd[i], 13, true, T.Dim, x + 38, y + 9); y += Math.Max(18, c.Para(tx[i], x + 38 + 118, y, tw, T.Text, 14)) + 12; } y += 6; }
                y += 4;
            }
            return y + 10;
        }

        // ------------------------------------------------------------------ Alertas
        float Alertas(Canvas c, float x, float y, float w)
        {
            y = Head(c, "Tu equipo", x, y); var cpu = Config.CpuName;
            y = Row(c, Cfg.Device == "laptop" ? "Laptop" : Cfg.Device == "escritorio" ? "De escritorio" : "Sin configurar", (cpu == "" ? "" : cpu + ". ") + (Cfg.SetupDone ? "Los límites recomendados dependen de estos datos." : "Responde unas preguntas para ajustar los límites a tu equipo."), x, y, w, (r, cy) => c.Button("rc", Cfg.SetupDone ? "Cambiar" : "Configurar", r, cy, () => Go("inicio"), !Cfg.SetupDone, true, true), 120);
            y += 12; y = Head(c, "Avisos por color", x, y);
            y = Row(c, "Cambiar de color cuando algo va alto", "Ámbar al acercarse al límite y rojo al pasarlo. La temperatura se promedia unos 10 segundos, para no avisar por picos que son normales.", x, y, w, (r, cy) => c.Toggle("al", Cfg.Alerts, r, cy, () => Set(() => Cfg.Alerts = !Cfg.Alerts)));
            y += 12; y = Head(c, "Temperatura del procesador", x, y);
            y = SliderRow(c, "wc", "Ámbar", null, x, y, w, 50, 104, 1, Cfg.WarnCpuTemp, Strip.Temp(Cfg.WarnCpuTemp, Cfg.Fahrenheit), v => Cfg.WarnCpuTemp = v);
            y = SliderRow(c, "cc", "Rojo", null, x, y, w, 51, 105, 1, Cfg.CritCpuTemp, Strip.Temp(Cfg.CritCpuTemp, Cfg.Fahrenheit), v => { Cfg.CritCpuTemp = v; Cfg.WarnCpuTemp = Math.Min(Cfg.WarnCpuTemp, v - 1); });
            y += 12; y = Head(c, "Temperatura de la gráfica", x, y);
            y = SliderRow(c, "wg", "Ámbar", null, x, y, w, 50, 99, 1, Cfg.WarnGpuTemp, Strip.Temp(Cfg.WarnGpuTemp, Cfg.Fahrenheit), v => Cfg.WarnGpuTemp = v);
            y = SliderRow(c, "cg", "Rojo", null, x, y, w, 51, 100, 1, Cfg.CritGpuTemp, Strip.Temp(Cfg.CritGpuTemp, Cfg.Fahrenheit), v => { Cfg.CritGpuTemp = v; Cfg.WarnGpuTemp = Math.Min(Cfg.WarnGpuTemp, v - 1); });
            if (Cfg.Device != "" && !Cfg.AtRecommended) { c.Button("ur", "Usar los recomendados para mi equipo", x, y + 18, () => Set(Cfg.UseRecommended)); y += 48; }
            y += 12; y = Head(c, "Uso de CPU, GPU, memoria y disco", x, y);
            y = SliderRow(c, "wu", "Ámbar", null, x, y, w, 30, 99, 1, Cfg.WarnUse, Cfg.WarnUse + "%", v => Cfg.WarnUse = v);
            y = SliderRow(c, "cu", "Rojo", null, x, y, w, 31, 100, 1, Cfg.CritUse, Cfg.CritUse + "%", v => { Cfg.CritUse = v; Cfg.WarnUse = Math.Min(Cfg.WarnUse, v - 1); });
            return y;
        }

        // ------------------------------------------------------------------ Configuración inicial
        public int Step; string dDev = "", dCool = ""; readonly HashSet<string> dUses = new HashSet<string>(); bool dLog, dApps, detected;
        public void StartSetup()
        {
            Step = 0; dUses.Clear(); foreach (var u in Cfg.Uses) dUses.Add(u); dCool = Cfg.Cooling; dLog = Cfg.Log; dApps = Cfg.LogApps; dDev = Cfg.Device; detected = false;
            if (dDev == "") try { dDev = (SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 ? "laptop" : "escritorio"; detected = true; } catch { }
        }
        static readonly string[][] Uses = { new[] { "juegos", "Juegos" }, new[] { "video", "Edición de video" }, new[] { "diseno", "Diseño e ilustración" }, new[] { "3d", "3D, render o IA" }, new[] { "oficina", "Oficina y navegación" } };
        static readonly string[][] CoolL = { new[] { "mesa", "Sobre una mesa", "Apoyada directamente" }, new[] { "base", "Con base", "Elevada o con ventilador" }, new[] { "cama", "Cama, sofá o piernas", "Al menos con frecuencia" } };
        static readonly string[][] CoolD = { new[] { "aire", "Aire", "Disipador con ventilador" }, new[] { "liquida", "Líquida", "Con radiador" }, new[] { "nose", "No lo sé", "Puedes cambiarlo después" } };
        bool Heavy { get { return dUses.Contains("juegos") || dUses.Contains("video") || dUses.Contains("3d"); } }
#if DEV
        public void Pre() { dUses.Add("video"); dUses.Add("juegos"); dCool = "mesa"; dDev = "laptop"; }
#endif
        void Apply()
        {
            Set(() =>
            {
                Cfg.Device = dDev; Cfg.Uses = dUses.ToList(); Cfg.Cooling = dCool; Cfg.Log = dLog; Cfg.LogApps = dApps; Cfg.UseRecommended(); Cfg.SetupDone = Cfg.SetupSeen = true;
                if (Heavy) Cfg.Modules.First(m => m.Id == "vram").On = true;
            }); Cfg.Save();
        }
        bool Choice(Canvas c, string key, RectangleF r, bool sel, string title, string sub, Action a, Action<RectangleF, Color> icon = null)
        {
            var T = c.T; bool o = c.Area(key, r, a); Draw.Fill(c.G, r, 8, o ? T.Hover : T.Panel); Draw.Line(c.G, r, 8, sel ? T.Accent : T.Line, sel ? 2 : 1);
            float tx = r.X + 20, cy = r.Y + r.Height / 2; if (icon != null) { icon(new RectangleF(r.X + 22, cy - 22, 52, 44), sel ? T.Accent : T.Dim); tx = r.X + 94; }
            if (sub == null) c.Text(title, 15, sel, T.Text, tx, cy); else { c.Text(title, 15, sel, T.Text, tx, cy - 10); c.Text(sub, 13, false, T.Dim, tx, cy + 11); } return o;
        }
        static void Machine(Graphics g, RectangleF b, Color c, bool lap)
        {
            using (var p = new Pen(c, 2.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                if (lap) { using (var s = Draw.Round(new RectangleF(b.X + 8, b.Y + 6, b.Width - 16, 25), 3)) g.DrawPath(p, s); g.DrawLines(p, new[] { new PointF(b.X + 7, b.Y + 33), new PointF(b.X + 1, b.Y + 39), new PointF(b.Right - 1, b.Y + 39), new PointF(b.Right - 7, b.Y + 33) }); }
                else { using (var s = Draw.Round(new RectangleF(b.X + 1, b.Y + 5, 31, 23), 3)) g.DrawPath(p, s); g.DrawLine(p, b.X + 16.5f, b.Y + 29, b.X + 16.5f, b.Y + 37); g.DrawLine(p, b.X + 9, b.Y + 38, b.X + 24, b.Y + 38); using (var s = Draw.Round(new RectangleF(b.X + 38, b.Y + 5, 13, 34), 2.5f)) g.DrawPath(p, s); g.DrawLine(p, b.X + 42.5f, b.Y + 12, b.X + 46.5f, b.Y + 12); }
        }

        void Inicio(Canvas c, float w, float h)
        {
            var T = c.T; float cw = Math.Min(640, w - 80), x = (w - cw) / 2, foot = 76; bool lap = dDev == "laptop"; const int N = 4;
            c.ViewH = h - foot; c.Clip(new RectangleF(0, 0, w, h - foot)); float y = 44 - c.Scroll, y0 = y;
            string[] ti = { "¿Qué equipo es?", "¿Para qué lo usas?", lap ? "¿Dónde la usas normalmente?" : "¿Cómo se enfría el procesador?", "¿Guardar un historial?", lap ? "Listo para tu laptop" : "Listo para tu equipo" };
            string[] de = { "Las laptops trabajan más calientes que los equipos de escritorio, así que sus límites son distintos.", "Elige todas las que quieras.", lap ? "La entrada de aire suele estar debajo, y cambia mucho la temperatura." : "Sirve para que las recomendaciones encajen con tu equipo.", "Con él, Pulso puede decirte cuándo y con qué se calienta tu equipo, y qué conviene cambiar.", "Puedes cambiar todo esto cuando quieras en Alertas." };
            if (Step < N) { c.Text("Paso " + (Step + 1) + " de " + N, 13, false, T.Dim, x, y + 6); y += 30; }
            c.Text(ti[Step], 26, true, T.Text, x, y + 14); y += 42; y += c.Para(de[Step], x, y, cw, T.Dim, 15) + 26;
            switch (Step)
            {
                case 0:
                    float bw = (cw - 14) / 2;
                    Choice(c, "dl", new RectangleF(x, y, bw, 96), lap, "Laptop", null, () => { if (dDev != "laptop") dCool = ""; dDev = "laptop"; detected = false; }, (r, k) => Machine(c.G, r, k, true));
                    Choice(c, "dd", new RectangleF(x + bw + 14, y, bw, 96), dDev == "escritorio", "De escritorio", null, () => { if (dDev != "escritorio") dCool = ""; dDev = "escritorio"; detected = false; }, (r, k) => Machine(c.G, r, k, false)); y += 114;
                    if (detected) y += c.Para(lap ? "Elegimos laptop porque tu equipo tiene batería. Cámbialo si no es así." : "Elegimos escritorio porque no se detecta batería. Cámbialo si no es así.", x, y, cw) + 10; break;
                case 1:
                    foreach (var u in Uses) { var k = u[0]; Choice(c, "us" + k, new RectangleF(x, y, cw, 50), dUses.Contains(k), u[1], null, () => { if (!dUses.Remove(k)) dUses.Add(k); }); if (dUses.Contains(k)) using (var p = new Pen(T.Accent, 2.4f)) c.G.DrawLines(p, new[] { new PointF(x + cw - 36, y + 25), new PointF(x + cw - 30, y + 31), new PointF(x + cw - 19, y + 19) }); y += 60; } break;
                case 2:
                    foreach (var o in lap ? CoolL : CoolD) { var k = o[0]; Choice(c, "co" + k, new RectangleF(x, y, cw, 68), dCool == k, o[1], o[2], () => dCool = k); y += 78; } break;
                case 3:
                    y = Row(c, "Guardar temperaturas y uso", "Un resumen por minuto. Se queda en este equipo y se borra a los 30 días.", x, y, cw, (r, cy) => c.Toggle("s1", dLog, r, cy, () => dLog = !dLog)) + 8;
                    if (dLog) y = Row(c, "Incluir los nombres de los programas", "Sirve para saber con cuál se calienta. No guarda títulos de ventanas, archivos ni páginas.", x, y, cw, (r, cy) => c.Toggle("s2", dApps, r, cy, () => dApps = !dApps)) + 8;
                    break;
                default:
                    Draw.Fill(c.G, new RectangleF(x, y, cw, 112), 8, T.Panel); c.Text("Ámbar", 13, false, T.Dim, x + cw - 120, y + 20, 2); c.Text("Rojo", 13, false, T.Dim, x + cw - 24, y + 20, 2);
                    for (int i = 0; i < 2; i++) { float cy = y + 50 + i * 36; int a = i == 0 ? Cfg.WarnCpuTemp : Cfg.WarnGpuTemp, b = i == 0 ? Cfg.CritCpuTemp : Cfg.CritGpuTemp; c.Text(i == 0 ? "Temperatura del procesador" : "Temperatura de la gráfica", 14, false, T.Text, x + 18, cy); c.Text(Strip.Temp(a, Cfg.Fahrenheit), 17, true, Strip.Alert(1, T.Light), x + cw - 120, cy, 2); c.Text(Strip.Temp(b, Cfg.Fahrenheit), 17, true, Strip.Alert(2, T.Light), x + cw - 24, cy, 2); }
                    y += 128; y += c.Para((Cfg.Log ? "El historial ya está registrando. Con 30 minutos de uso da las primeras recomendaciones." : "El historial está apagado. Puedes activarlo en Historial.") + (Heavy ? " También activamos la memoria de video, útil para lo que haces." : ""), x, y, cw, T.Text, 14) + 20;
                    if (float.IsNaN(app.Snap.CpuTemp)) { c.Text("Falta un dato: la temperatura del procesador", 16, true, T.Text, x, y + 8); y += 32; y = CpuCard(c, x, y, cw); }
                    break;
            }
            c.Unclip(); c.ContentH = y - y0 + 60; if (c.Scroll > Math.Max(0, c.ContentH - c.ViewH)) { c.Scroll = Math.Max(0, c.ContentH - c.ViewH); c.Invalidate(); }
            c.Rule(0, h - foot, w); float fy = h - foot / 2;
            if (Step == N) { c.Button("fin", "Empezar a usar Pulso", x + cw, fy, () => { Close(); }, true, true, true); c.Button("mas", "Ver ajustes", x, fy, () => Go("datos")); return; }
            if (Step > 0) c.Button("atr", "Atrás", x, fy, () => { Step--; c.Scroll = 0; }); else c.Button("omi", Cfg.SetupDone ? "Cancelar" : "Ahora no", x, fy, () => Go("alertas"));
            bool ok = Step == 0 ? dDev != "" : Step == 1 ? dUses.Count > 0 : Step == 2 ? dCool != "" : true;
            c.Button("sig", Step == N - 1 ? "Terminar" : "Siguiente", x + cw, fy, () => { if (Step == N - 1) Apply(); Step++; c.Scroll = 0; }, true, ok, true);
        }
    }
}
