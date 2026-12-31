using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Pulso
{
    /// <summary>Juegos de iconos. Todos se dibujan en una caja de 24×24 y pueden llenarse según el nivel.</summary>
    static class Glyphs
    {
        public static readonly string[] Sets = { "linea", "fina", "solida", "insignia", "pixel", "letras" };
        public static readonly string[] Names = { "Línea", "Fina", "Sólida", "Insignia", "Píxel", "Letras" };
        /// <summary>El juego activo. Solo se usa desde el hilo de la interfaz.</summary>
        public static string Set = "linea";

        public static void Paint(Graphics g, string id, RectangleF box, Color c, float level, float level2)
        {
            var st = g.Save(); g.TranslateTransform(box.X, box.Y); g.ScaleTransform(box.Width / 24f, box.Height / 24f);
            if (Set == "solida") Solid(g, id, c, level, level2); else if (Set == "insignia") Badge(g, id, c, level, level2); else if (Set == "pixel") Pixel(g, id, c, level, level2); else Letter(g, id, c, level, level2);
            g.Restore(st);
        }
        static bool Wide(string id) { return id == "gpu" || id == "ram" || id == "bat"; }
        static void R(GraphicsPath p, float x, float y, float w, float h, float r = 0) { using (var q = Draw.Round(new RectangleF(x, y, w, h), r)) p.AddPath(q, false); }

        // ---- Sólida: siluetas con huecos
        static GraphicsPath Shape(string id, bool bolt)
        {
            var p = new GraphicsPath(FillMode.Alternate);
            switch (id)
            {
                case "cpu": foreach (var a in new[] { 7.2f, 14.6f }) { R(p, a, 1, 2.2f, 2.8f); R(p, a, 20.2f, 2.2f, 2.8f); R(p, 1, a, 2.8f, 2.2f); R(p, 20.2f, a, 2.8f, 2.2f); } R(p, 4, 4, 16, 16, 3); R(p, 8.2f, 8.2f, 7.6f, 7.6f, 1.4f); R(p, 10, 10, 4, 4, .8f); break;
                case "gpu": R(p, .8f, 3.4f, 2, 17.4f, .8f); R(p, 3.4f, 5.4f, 19.8f, 12, 2); p.AddEllipse(11.2f, 7.4f, 8, 8); p.AddEllipse(13.7f, 9.9f, 3, 3); R(p, 6, 8.2f, 2.6f, 6.4f, .8f); R(p, 6.4f, 18.4f, 8, 2.4f, .6f); break;
                case "ram": R(p, 1, 4.8f, 22, 12, 1.8f); foreach (var a in new[] { 4f, 9.9f, 15.8f }) R(p, a, 7.8f, 4.2f, 5.8f, .7f); foreach (var a in new[] { 3f, 7f, 14.8f, 18.8f }) R(p, a, 17.8f, 2.2f, 2.6f); break;
                case "vram": foreach (var a in new[] { 2f, 13f }) foreach (var b in new[] { 2f, 13f }) { R(p, a, b, 9, 9, 1.8f); R(p, a + 3.1f, b + 3.1f, 2.8f, 2.8f, .5f); } break;
                case "disk": R(p, 3.6f, 1.6f, 16.8f, 20.8f, 3); p.AddEllipse(7, 4.6f, 10, 10); p.AddEllipse(10.4f, 8, 3.2f, 3.2f); R(p, 7, 17.4f, 5, 2, 1); break;
                case "bat": R(p, 21.4f, 9.6f, 2, 4.8f, .8f); R(p, 1, 5.6f, 19.6f, 12.8f, 3); if (bolt) p.AddPolygon(new[] { new PointF(12.4f, 6.8f), new PointF(6.8f, 12.8f), new PointF(10.2f, 12.8f), new PointF(9.2f, 17.2f), new PointF(14.8f, 11.2f), new PointF(11.4f, 11.2f) }); break;
                case "temp": p.FillMode = FillMode.Winding; R(p, 9, 1.4f, 6, 15, 3); p.AddEllipse(6.8f, 12.2f, 10.4f, 10.4f); break;
            }
            return p;
        }
        static void Arrow(Graphics g, float cx, bool down, Color c)
        {
            Func<float, float> Y = v => down ? v : 24 - v;
            using (var b = new SolidBrush(c)) g.FillPolygon(b, new[] { new PointF(cx - 1.8f, Y(3)), new PointF(cx + 1.8f, Y(3)), new PointF(cx + 1.8f, Y(12.6f)), new PointF(cx + 5.2f, Y(12.6f)), new PointF(cx, Y(21)), new PointF(cx - 5.2f, Y(12.6f)), new PointF(cx - 1.8f, Y(12.6f)) });
        }
        static float Lit(float l) { return l < 0 ? 1 : .35f + .65f * Math.Min(1, l); }
        static RectangleF Part(string id, RectangleF r, float level) { level = Math.Max(0, Math.Min(1, level)); return Wide(id) ? new RectangleF(r.X, r.Y, r.Width * level, r.Height) : new RectangleF(r.X, r.Bottom - r.Height * level, r.Width, r.Height * level); }
        static void Solid(Graphics g, string id, Color c, float level, float level2)
        {
            if (id == "net") { Arrow(g, 6.2f, true, Draw.A(c, Lit(level))); Arrow(g, 17.8f, false, Draw.A(c, Lit(level < 0 ? -1 : level2))); return; }
            using (var p = Shape(id, level2 > 0))
            {
                if (level < 0) { using (var b = new SolidBrush(c)) g.FillPath(b, p); return; }
                using (var b = new SolidBrush(Draw.A(c, .34f))) g.FillPath(b, p);
                if (level <= 0) return; var s = g.Save(); g.SetClip(Part(id, p.GetBounds(), Math.Max(.05f, level)), CombineMode.Intersect); using (var b = new SolidBrush(c)) g.FillPath(b, p); g.Restore(s);
            }
        }

        // ---- Insignia: placa de color con la silueta en blanco
        static void Badge(Graphics g, string id, Color c, float level, float level2)
        {
            float lum = (.299f * c.R + .587f * c.G + .114f * c.B) / 255; Color low, full;
            if (lum < .15f) { low = Color.FromArgb(138, 138, 138); full = Color.FromArgb(30, 30, 30); } else { low = Draw.Mix(c, Color.Black, lum < .45f ? .48f : .62f); full = Draw.Mix(c, Color.Black, lum > .85f ? .45f : lum > .5f ? .3f : .08f); }
            var r = new RectangleF(.6f, .6f, 22.8f, 22.8f);
            Draw.Fill(g, r, 6, level < 0 || id == "net" ? full : low);
            if (level > 0 && id != "net") { var s = g.Save(); g.SetClip(new RectangleF(r.X, r.Bottom - r.Height * Math.Max(.05f, Math.Min(1, level)), r.Width, r.Height), CombineMode.Intersect); Draw.Fill(g, r, 6, full); g.Restore(s); }
            g.TranslateTransform(4.6f, 4.6f); g.ScaleTransform(.617f, .617f); Solid(g, id, Color.White, id == "net" ? level : -1, level2);
        }

        // ---- Píxel: dibujos de 12×12
        static readonly Dictionary<string, string[]> Art = new Dictionary<string, string[]> {
            { "cpu", new[] { "...#....#...", "..########..", "..#......#..", "###.####.###", "..#.#..#.#..", "..#.#..#.#..", "..#.#..#.#..", "..#.#..#.#..", "###.####.###", "..#......#..", "..########..", "...#....#..." } },
            { "gpu", new[] { "............", "##..........", ".###########", ".#.........#", ".#..###..#.#", ".#.#...#.#.#", ".#.#.#.#.#.#", ".#.#...#.#.#", ".#..###..#.#", ".###########", ".#.####.....", ".#.........." } },
            { "ram", new[] { "............", "............", "############", "#..........#", "#.##.##.##.#", "#.##.##.##.#", "#.##.##.##.#", "#..........#", "############", ".##.##.##.#.", ".##.##.##.#.", "............" } },
            { "vram", new[] { "#####..#####", "#...#..#...#", "#.#.#..#.#.#", "#...#..#...#", "#####..#####", "............", "............", "#####..#####", "#...#..#...#", "#.#.#..#.#.#", "#...#..#...#", "#####..#####" } },
            { "disk", new[] { ".##########.", ".#........#.", ".#..####..#.", ".#.#....#.#.", ".#.#.##.#.#.", ".#.#.##.#.#.", ".#.#....#.#.", ".#..####..#.", ".#........#.", ".#.###....#.", ".#........#.", ".##########." } },
            { "net", new[] { "..#......#..", "..#.....###.", "..#....#####", "..#......#..", "..#......#..", "..#......#..", "..#......#..", "..#......#..", "..#......#..", "#####....#..", ".###.....#..", "..#......#.." } },
            { "bat", new[] { "............", "............", "............", "###########.", "#.........#.", "#.##.##.#.##", "#.##.##.#.##", "#.##.##.#.##", "#.........#.", "###########.", "............", "............" } },
            { "carga", new[] { "............", "............", "............", "###########.", "#....##...#.", "#...##....##", "#..#####..##", "#....##...##", "#...##....#.", "###########.", "............", "............" } },
            { "temp", new[] { ".....##.....", "....#..#....", "....#..#....", "....#.##....", "....#..#....", "....####....", "....####....", "...#.##.#...", "...######...", "...######...", "...#.##.#...", "....####...." } },
        };
        static void Pixel(Graphics g, string id, Color c, float level, float level2)
        {
            var a = Art[id == "bat" && level2 > 0 ? "carga" : id]; g.SmoothingMode = SmoothingMode.None; bool wide = Wide(id);
            using (var on = new SolidBrush(c)) using (var off = new SolidBrush(Draw.A(c, .36f)))
            using (var dn = new SolidBrush(Draw.A(c, Lit(level)))) using (var up = new SolidBrush(Draw.A(c, Lit(level < 0 ? -1 : level2))))
                for (int y = 0; y < 12; y++) for (int x = 0; x < 12; x++)
                        if (a[y][x] == '#') g.FillRectangle(id == "net" ? (x < 6 ? dn : up) : level < 0 || (wide ? x + .5f : 11.5f - y) / 12 <= Math.Max(.05f, level) ? on : off, x * 2, y * 2, 2, 2);
        }

        // ---- Letras: inicial de cada componente
        static void Letter(Graphics g, string id, Color c, float level, float level2)
        {
            if (id == "net") { Arrow(g, 6.2f, true, Draw.A(c, Lit(level))); Arrow(g, 17.8f, false, Draw.A(c, Lit(level < 0 ? -1 : level2))); return; }
            var r = new RectangleF(1.4f, 1.4f, 21.2f, 21.2f); Draw.Fill(g, r, 5, Draw.A(c, .12f));
            if (level > 0) { var s = g.Save(); g.SetClip(new RectangleF(r.X, r.Bottom - r.Height * Math.Max(.05f, Math.Min(1, level)), r.Width, r.Height), CombineMode.Intersect); Draw.Fill(g, r, 5, Draw.A(c, .38f)); g.Restore(s); }
            Draw.Line(g, r, 5, c, 1.6f);
            var t = id == "cpu" ? "C" : id == "gpu" ? "G" : id == "ram" ? "R" : id == "vram" ? "V" : id == "disk" ? "D" : id == "bat" ? (level2 > 0 ? "B+" : "B") : "°C";
            // Como trazado, para que quede centrada y nítida a cualquier tamaño.
            using (var p = new GraphicsPath())
            {
                var f = Draw.F(14, true); p.AddString(t, f.FontFamily, (int)f.Style, 14, PointF.Empty, StringFormat.GenericTypographic); var b = p.GetBounds(); float k = Math.Min(1, 14.5f / b.Width);
                using (var m = new Matrix()) { m.Translate(12, 12); m.Scale(k, k); m.Translate(-b.X - b.Width / 2, -b.Y - b.Height / 2); p.Transform(m); }
                using (var br = new SolidBrush(level >= 0 ? Draw.Mix(c, (.299f * c.R + .587f * c.G + .114f * c.B) > 128 ? Color.White : Color.Black, .55f) : c)) g.FillPath(br, p);
            }
        }
    }
}
