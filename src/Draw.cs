using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace Pulso
{
    static class Draw
    {
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static HashSet<string> families;
        public static HashSet<string> Families
        {
            get { if (families == null) using (var c = new InstalledFontCollection()) families = new HashSet<string>(c.Families.Select(f => f.Name)); return families; }
        }
        public static Font F(float px, bool bold = false, string family = "Segoe UI")
        {
            var key = family + "|" + px.ToString("0.0") + bold;
            Font f; if (fonts.TryGetValue(key, out f)) return f;
            var fam = family; var st = bold ? FontStyle.Bold : FontStyle.Regular;
            if (bold && Families.Contains(family + " Semibold")) { fam = family + " Semibold"; st = FontStyle.Regular; }
            else if (bold && Families.Contains(family + " SemiBold")) { fam = family + " SemiBold"; st = FontStyle.Regular; }
            if (!Families.Contains(fam)) fam = Families.Contains("Segoe UI") ? "Segoe UI" : "Inter";
            try { f = new Font(fam, px, st, GraphicsUnit.Pixel); }
            catch { f = new Font(FontFamily.GenericSansSerif, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
            return fonts[key] = f;
        }
        public static readonly StringFormat Tight = MakeTight();
        static StringFormat MakeTight() { var s = (StringFormat)StringFormat.GenericTypographic.Clone(); s.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces; return s; }

        public static float W(Graphics g, string s, Font f) { return g.MeasureString(s, f, PointF.Empty, Tight).Width; }
        /// <summary>align: 0 izquierda, 1 centro, 2 derecha. y es el centro vertical.</summary>
        public static void Text(Graphics g, string s, Font f, Color c, float x, float cy, int align = 0)
        {
            if (align != 0) { var w = W(g, s, f); x -= align == 1 ? w / 2 : w; }
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, cy - f.GetHeight(96f) / 2, Tight);
        }
        public static void Fit(Graphics g, string s, Font f, Color c, float x, float cy, float max)
        {
            if (W(g, s, f) > max) { while (s.Length > 1 && W(g, s + "…", f) > max) s = s.Substring(0, s.Length - 1); s = s.TrimEnd() + "…"; }
            Text(g, s, f, c, x, cy);
        }
        public static float Wrap(Graphics g, string s, Font f, Color c, float x, float y, float w)
        {
            using (var b = new SolidBrush(c)) using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                var h = g.MeasureString(s, f, new SizeF(w, 2000), sf).Height;
                g.DrawString(s, f, b, new RectangleF(x, y, w, h + 4), sf); return h;
            }
        }
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2); if (rad <= 0.1f) { p.AddRectangle(r); return p; }
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
        }
        public static void Fill(Graphics g, RectangleF r, float rad, Color c) { using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        public static void Line(Graphics g, RectangleF r, float rad, Color c, float w = 1) { using (var p = Round(r, rad)) using (var b = new Pen(c, w)) g.DrawPath(b, p); }
        public static Color A(Color c, float a) { return Color.FromArgb((int)(Math.Max(0, Math.Min(1, a)) * 255), c); }
        public static Color Mix(Color a, Color b, float t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

        public static void Spark(Graphics g, float[] v, RectangleF r, Color c, float w = 1.5f)
        {
            using (var b = new Pen(A(c, .25f), 1)) g.DrawLine(b, r.X, r.Bottom, r.Right, r.Bottom);
            if (v.Length < 2) return;
            float step = r.Width / (History.N - 1), x0 = r.Right - step * (v.Length - 1);
            var pts = v.Select((y, i) => new PointF(x0 + i * step, r.Bottom - r.Height * Math.Max(0, Math.Min(100, y)) / 100)).ToArray();
            var area = pts.Concat(new[] { new PointF(r.Right, r.Bottom), new PointF(x0, r.Bottom) }).ToArray();
            using (var b = new SolidBrush(A(c, .22f))) g.FillPolygon(b, area);
            using (var p = new Pen(c, w) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts);
        }

        /// <summary>Icono en una caja de 24×24. level 0–1 lo llena según el uso; -1 = sin nivel.</summary>
        public static void Icon(Graphics g, string id, RectangleF box, Color c, float level = -1, float level2 = -1)
        {
            if (Glyphs.Set != "linea" && Glyphs.Set != "fina") { Glyphs.Paint(g, id, box, c, level, level2); return; }
            bool thin = Glyphs.Set == "fina"; soft = thin ? .35f : 1;
            var st = g.Save();
            g.TranslateTransform(box.X, box.Y); g.ScaleTransform(box.Width / 24f, box.Height / 24f);
            using (var pen = new Pen(c, thin ? 1.05f : 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (id)
                {
                    case "cpu":
                        foreach (var p in new[] { 9f, 15f })
                        { g.DrawLine(pen, p, 1.8f, p, 4.4f); g.DrawLine(pen, p, 19.6f, p, 22.2f); g.DrawLine(pen, 1.8f, p, 4.4f, p); g.DrawLine(pen, 19.6f, p, 22.2f, p); }
                        Tank(g, new RectangleF(4.6f, 4.6f, 14.8f, 14.8f), 3, c, level, false, pen);
                        if (level < 0) Fill(g, new RectangleF(9, 9, 6, 6), 1.2f, c);
                        break;
                    case "gpu":
                        g.DrawLines(pen, new[] { new PointF(1.4f, 4), new PointF(3.2f, 4), new PointF(3.2f, 20.5f) });
                        g.DrawLine(pen, 7, 19.6f, 13, 19.6f);
                        Tank(g, new RectangleF(3.2f, 6, 19.4f, 10.8f), 2, c, level, true, pen);
                        g.DrawEllipse(pen, 11.8f, 8.2f, 6.4f, 6.4f);
                        break;
                    case "ram":
                        foreach (var p in new[] { 5f, 9f, 15f, 19f }) g.DrawLine(pen, p, 17, p, 19.6f);
                        Tank(g, new RectangleF(1.8f, 5.6f, 20.4f, 11), 1.8f, c, level, true, pen);
                        if (level < 0) foreach (var p in new[] { 5f, 10.4f, 15.8f }) Fill(g, new RectangleF(p, 8.6f, 3.2f, 5), .6f, c);
                        break;
                    case "vram":
                        for (int i = 0; i < 4; i++)
                        {
                            // Cuatro chips que se llenan uno tras otro.
                            float l = level < 0 ? -1 : Math.Max(0, Math.Min(1, level * 4 - i));
                            Tank(g, new RectangleF(i % 2 == 0 ? 3 : 13.4f, i < 2 ? 13.4f : 3, 7.6f, 7.6f), 1.6f, c, l, false, pen);
                        }
                        break;
                    case "disk":
                        Tank(g, new RectangleF(4.4f, 2.4f, 15.2f, 19.2f), 2.6f, c, level, false, pen);
                        g.DrawEllipse(pen, 8, 5.6f, 8, 8); g.DrawLine(pen, 8.4f, 17.8f, 11, 17.8f);
                        break;
                    case "net":
                        using (var dn = new Pen(level < 0 ? c : A(c, .35f + .65f * level), thin ? 1.3f : 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        using (var up = new Pen(level < 0 ? c : A(c, .35f + .65f * level2), thin ? 1.3f : 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        {
                            g.DrawLine(dn, 7, 4, 7, 19.6f); g.DrawLines(dn, new[] { new PointF(2.8f, 15.4f), new PointF(7, 19.6f), new PointF(11.2f, 15.4f) });
                            g.DrawLine(up, 17, 4.4f, 17, 20); g.DrawLines(up, new[] { new PointF(12.8f, 8.6f), new PointF(17, 4.4f), new PointF(21.2f, 8.6f) });
                        }
                        break;
                    case "bat":
                        g.DrawLine(pen, 22.4f, 10.4f, 22.4f, 13.6f);
                        Tank(g, new RectangleF(1.6f, 6.4f, 18, 11.2f), 2.6f, c, level, true, pen);
                        if (level2 > 0) using (var b = new SolidBrush(c)) g.FillPolygon(b, new[] { new PointF(11.8f, 3), new PointF(6.4f, 12.8f), new PointF(10.2f, 12.8f), new PointF(9.2f, 21), new PointF(14.8f, 10.8f), new PointF(11, 10.8f) });
                        break;
                    case "temp":
                        using (var p = new GraphicsPath())
                        {
                            p.AddArc(9, 2, 6, 6, 180, 180); p.AddArc(7, 12.6f, 10, 9.4f, -53, 286); p.CloseFigure(); g.DrawPath(pen, p);
                        }
                        using (var b = new SolidBrush(c)) g.FillEllipse(b, 9.6f, 15, 4.8f, 4.8f); g.DrawLine(pen, 12, 8, 12, 16);
                        break;
                }
            }
            g.Restore(st);
        }
        static float soft = 1;   // cuánto se redondean las esquinas
        static void Tank(Graphics g, RectangleF r, float rad, Color c, float level, bool horizontal, Pen pen)
        {
            rad *= soft;
            if (level >= 0)
            {
                using (var p = Round(r, rad)) using (var b = new SolidBrush(A(c, .16f))) g.FillPath(b, p);
                level = Math.Min(1, level); if (level > 0) level = Math.Max(.05f, level);
                var i = RectangleF.Inflate(r, -.4f, -.4f);
                var f = horizontal ? new RectangleF(i.X, i.Y, i.Width * level, i.Height) : new RectangleF(i.X, i.Bottom - i.Height * level, i.Width, i.Height * level);
                using (var whole = Round(i, rad)) using (var cut = new Region(f)) using (var b = new SolidBrush(A(c, .68f)))
                { var s = g.Save(); g.SetClip(cut, CombineMode.Intersect); g.FillPath(b, whole); g.Restore(s); }
            }
            using (var p = Round(r, rad)) g.DrawPath(pen, p);
        }
    }

    /// <summary>Dibuja la tira del widget. Lo usan la barra de tareas y la vista previa de Ajustes.</summary>
    static class Strip
    {
        public static readonly Color Warn = Color.FromArgb(255, 176, 32), Crit = Color.FromArgb(255, 84, 74);
        static readonly Color WarnL = Color.FromArgb(176, 98, 0), CritL = Color.FromArgb(204, 32, 26);

        class View { public string Id, Main = "–", Sub = "", MainSlot = "100%", SubSlot = ""; public float Level, Level2 = -1; public int SMain, SSub; public Color Tint; }

        public static string Temp(float c, bool f) { return float.IsNaN(c) ? "" : Math.Round(f ? c * 9 / 5 + 32 : c) + "°"; }
        public static string Pct(float v) { return float.IsNaN(v) ? "–" : Math.Round(v) + "%"; }
        public static string Rate(float b)
        {
            if (float.IsNaN(b)) return "–";
            if (b < 1000 * 1000) return Math.Round(b / 1000) + " KB/s";
            b /= 1000 * 1000; return (b < 10 ? b.ToString("0.0") : Math.Round(b).ToString()) + " MB/s";
        }
        public static int State(float v, int warn, int crit) { return float.IsNaN(v) ? 0 : v >= crit ? 2 : v >= warn ? 1 : 0; }
        public static Color Alert(int s, bool light) { return s == 2 ? (light ? CritL : Crit) : (light ? WarnL : Warn); }
        /// <summary>En barras claras oscurece los colores para que se sigan leyendo.</summary>
        public static Color Adapt(Color c, bool light)
        {
            var lum = (.299f * c.R + .587f * c.G + .114f * c.B) / 255;
            if (light && lum > .42f) return Draw.Mix(c, Color.Black, 1 - .42f / lum);
            if (!light && lum < .35f) return Draw.Mix(c, Color.White, .45f);
            return c;
        }

        static View Make(ModuleCfg m, Config c, Snapshot s, bool light, Color fg)
        {
            var v = new View { Id = m.Id, Tint = c.ColorMode == "mono" ? fg : Adapt(Config.ToColor(m.Color), light) };
            string label = ""; float use = float.NaN, temp = float.NaN, heat = float.NaN; int tw = 0, tc = 0; bool hasTemp = false; string tempSlot = c.Fahrenheit ? "212°" : "100°";
            switch (m.Id)
            {
                case "cpu": label = "CPU"; use = s.Cpu; temp = s.CpuTemp; heat = s.CpuHeat; tw = c.WarnCpuTemp; tc = c.CritCpuTemp; hasTemp = c.CpuTemp && !float.IsNaN(temp); break;
                case "gpu": label = "GPU"; use = s.Gpu; temp = s.GpuTemp; heat = s.GpuHeat; tw = c.WarnGpuTemp; tc = c.CritGpuTemp; hasTemp = c.GpuTemp && !float.IsNaN(temp); break;
                case "ram": label = "RAM"; use = s.RamPct; break;
                case "vram": label = "VRAM"; use = s.VramPct; break;
                case "disk": label = s.DiskName; use = s.DiskUsed; break;
                case "bat":
                    if (float.IsNaN(s.Battery)) return null;
                    label = "BAT"; v.Main = Pct(s.Battery); v.Level = s.Battery / 100; v.Level2 = s.Charging ? 1 : -1;
                    v.Sub = c.Labels ? label : ""; v.SubSlot = v.Sub;
                    if (c.Alerts && !s.Charging) v.SMain = s.Battery <= 10 ? 2 : s.Battery <= 20 ? 1 : 0; return v;
                case "net":
                    v.Main = "↓ " + Rate(s.Down); v.Sub = "↑ " + Rate(s.Up); v.MainSlot = v.SubSlot = "↓ 888 KB/s";
                    v.Level = Act(s.Down); v.Level2 = Act(s.Up); return v;
            }
            v.Main = Pct(use); v.Level = float.IsNaN(use) ? 0 : use / 100;
            if (c.Alerts) { v.SMain = State(use, c.WarnUse, c.CritUse); if (hasTemp) v.SSub = State(heat, tw, tc); }
            v.Sub = c.Labels ? label : ""; v.SubSlot = v.Sub;
            if (hasTemp) { v.Sub += (c.Labels ? " " : "") + Temp(temp, c.Fahrenheit); v.SubSlot += (c.Labels ? " " : "") + tempSlot; }
            return v;
        }
        static float Act(float b) { return float.IsNaN(b) ? 0 : b < 2000 ? 0 : (float)Math.Min(1, Math.Log10(b / 1000) / 4 + .2); }

        /// <summary>Devuelve el ancho en píxeles. Con paint=false solo mide.</summary>
        public static float Render(Graphics g, Config c, Snapshot s, History h, float x, float y, float height, float scale, bool light, bool hover, bool paint)
        {
            var st = g.Save(); var before = Glyphs.Set; Glyphs.Set = c.Icons;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float k = scale * c.Size / 100f * Math.Min(1, height / scale / 40f);
            var fg = light ? Color.FromArgb(26, 26, 26) : Color.White;
            var views = c.Modules.Where(m => m.On).Select(m => Make(m, c, s, light, fg)).Where(v => v != null).ToList();
            float pad = 8 * k, gap = c.Gap * k, cy = y + height / 2, cx = x + pad;
            Font fMain = Draw.F(15 * k, true, c.Font), fSub = Draw.F(11 * k, false, c.Font), fNet = Draw.F(12 * k, false, c.Font);
            var widths = new List<float>();
            foreach (var v in views)
            {
                bool net = v.Id == "net";
                float tw = Math.Max(Draw.W(g, v.MainSlot, net ? fNet : fMain), Math.Max(Draw.W(g, v.SubSlot, net ? fNet : fSub), 0));
                float iw = c.Style == "anillo" ? 32 * k : c.Style == "grafica" && !net ? 40 * k : 24 * k;
                widths.Add(iw + 6 * k + tw);
            }
            float total = pad * 2 + widths.Sum() + gap * Math.Max(0, views.Count - 1);
            if (views.Count == 0) total = 40 * k;
            if (paint)
            {
                float bg = c.Background / 100f; if (hover) bg = Math.Max(bg, .1f);
                var br = new RectangleF(x, y + 4 * scale, total, height - 8 * scale);
                if (c.Background > 0) Draw.Fill(g, br, 6 * scale, Draw.A(light ? Color.FromArgb(243, 243, 243) : Color.FromArgb(28, 30, 34), c.Background / 100f));
                if (hover) Draw.Fill(g, br, 6 * scale, Draw.A(light ? Color.Black : Color.White, light ? .06f : .09f));
                for (int i = 0; i < views.Count; i++)
                {
                    var v = views[i]; int worst = Math.Max(v.SMain, v.SSub); bool net = v.Id == "net";
                    var tint = worst > 0 ? Alert(worst, light) : v.Tint;
                    var cMain = v.SMain > 0 ? Alert(v.SMain, light) : fg; var cSub = v.SSub > 0 ? Alert(v.SSub, light) : Draw.A(fg, .74f);
                    float tx;
                    if (c.Style == "anillo")
                    {
                        float d = 30 * k; var r = new RectangleF(cx + 1 * k, cy - d / 2, d, d);
                        if (!net)
                        {
                            using (var p = new Pen(Draw.A(tint, .24f), 3 * k)) g.DrawEllipse(p, r.X + 1.5f * k, r.Y + 1.5f * k, d - 3 * k, d - 3 * k);
                            float sw = 360 * Math.Max(0, Math.Min(1, v.Level));
                            if (sw > 1) using (var p = new Pen(tint, 3 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, r.X + 1.5f * k, r.Y + 1.5f * k, d - 3 * k, d - 3 * k, -90, sw);
                        }
                        float q = net ? 22 * k : 15 * k; Draw.Icon(g, v.Id, new RectangleF(r.X + (d - q) / 2, cy - q / 2, q, q), tint, net ? v.Level : -1, v.Level2);
                        tx = cx + 38 * k;
                    }
                    else if (c.Style == "grafica" && !net)
                    {
                        var r = new RectangleF(cx, cy - 13 * k, 38 * k, 26 * k);
                        Draw.Fill(g, r, 3 * k, Draw.A(tint, .12f));
                        var all = h.Get(v.Id); var last = all.Skip(Math.Max(0, all.Length - History.N)).ToArray();
                        var sv = g.Save(); using (var clip = Draw.Round(r, 3 * k)) g.SetClip(clip, CombineMode.Intersect);
                        Draw.Spark(g, last, new RectangleF(r.X, r.Y + 2 * k, r.Width, r.Height - 3 * k), tint, 1.4f * k); g.Restore(sv);
                        tx = cx + 46 * k;
                    }
                    else
                    {
                        float q = 24 * k; bool live = c.Style == "vivo" || net;
                        Draw.Icon(g, v.Id, new RectangleF(cx, cy - q / 2 - (c.Style == "barra" && !net ? 1 * k : 0), q, q), tint, live ? v.Level : -1, v.Level2);
                        tx = cx + 30 * k;
                    }
                    if (net) { Draw.Text(g, v.Main, fNet, fg, tx, cy - 8 * k); Draw.Text(g, v.Sub, fNet, fg, tx, cy + 8 * k); }
                    else if (c.Style == "barra")
                    {
                        float w = widths[i] - 30 * k;
                        Draw.Text(g, v.Main, fMain, cMain, tx, cy - (v.Sub.Length > 0 ? 11 : 5) * k);
                        if (v.Sub.Length > 0) Draw.Text(g, v.Sub, fSub, cSub, tx, cy + 5 * k);
                        var bar = new RectangleF(tx, cy + (v.Sub.Length > 0 ? 14 : 8) * k, w, 3.4f * k);
                        Draw.Fill(g, bar, 2 * k, Draw.A(tint, .25f));
                        if (v.Level > .01f) Draw.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * Math.Min(1, v.Level)), bar.Height), 2 * k, tint);
                    }
                    else if (v.Sub.Length == 0) Draw.Text(g, v.Main, fMain, cMain, tx, cy);
                    else { Draw.Text(g, v.Main, fMain, cMain, tx, cy - 7.5f * k); Draw.Text(g, v.Sub, fSub, cSub, tx, cy + 9 * k); }
                    cx += widths[i] + gap;
                }
                if (views.Count == 0) Draw.Icon(g, "cpu", new RectangleF(x + 8 * k, cy - 12 * k, 24 * k, 24 * k), fg);
            }
            g.Restore(st); Glyphs.Set = before;
            return total;
        }
    }
}
