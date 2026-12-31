using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Pulso
{
    class Theme
    {
        public bool Light; public Color Bg, Panel, Hover, Line, Text, Dim, Accent, OnAccent, Good;
        static Color H(string s) { return ColorTranslator.FromHtml(s); }
        public static Theme Current
        {
            get
            {
                return Config.LightApps
                    ? new Theme { Light = true, Bg = H("#F4F5F6"), Panel = H("#FFFFFF"), Hover = H("#ECEEF0"), Line = H("#DCDFE3"), Text = H("#1B1D20"), Dim = H("#5D646C"), Accent = H("#0B66C2"), OnAccent = Color.White, Good = H("#1F7A3A") }
                    : new Theme { Bg = H("#17191C"), Panel = H("#202327"), Hover = H("#2A2E33"), Line = H("#33383E"), Text = H("#F2F3F4"), Dim = H("#A3AAB2"), Accent = H("#5AB0FF"), OnAccent = H("#0C1722"), Good = H("#7FD35B") };
            }
        }
    }

    /// <summary>Lienzo con controles propios: dibuja y registra zonas activas en la misma pasada. Funciona con ratón y teclado.</summary>
    class Canvas : Control
    {
        class Hot { public string Key; public RectangleF R; public Action Click; public Action<float> Slide; public Action<int> Step; }
        readonly List<Hot> hots = new List<Hot>(); string over, focus; Hot drag; bool keys;
        public Graphics G; public Theme T; public float Scale_ = 1; public Action<Canvas> OnDraw;
        public float Scroll, ContentH, ViewH; public bool CanScroll;
        RectangleF? clip; public PointF Mouse;

        public Canvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true; Dock = DockStyle.Fill;
        }
        public float W { get { return Width / Scale_; } }
        public float H { get { return Height / Scale_; } }
        protected override void OnPaint(PaintEventArgs e) { Scale_ = IsHandleCreated ? Native.ScaleOf(Handle) : 1; Paint_(e.Graphics); }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        public void Paint_(Graphics g)
        {
            G = g; T = Theme.Current; hots.Clear(); clip = null;
            g.ResetTransform(); g.Clear(T.Bg); g.ScaleTransform(Scale_, Scale_);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            if (OnDraw != null) OnDraw(this);
            G = null;
        }
        public void Clip(RectangleF r) { clip = r; G.SetClip(r); }
        public void Unclip() { clip = null; G.ResetClip(); }

        bool Zone(string key, RectangleF r, Action click, Action<float> slide = null, Action<int> step = null)
        {
            var vis = r; if (clip.HasValue) vis.Intersect(clip.Value);
            hots.Add(new Hot { Key = key, R = clip.HasValue ? (vis.Width > 0 && vis.Height > 0 ? vis : RectangleF.Empty) : r, Click = click, Slide = slide, Step = step });
            if (keys && focus == key && Focused) Draw.Line(G, RectangleF.Inflate(r, 3, 3), 8, T.Text, 1.6f);
            return over == key;
        }
        public bool Area(string key, RectangleF r, Action click) { return Zone(key, r, click); }

        // ---- piezas ----
        public new void Text(string s, float px, bool bold, Color c, float x, float cy, int align = 0) { Draw.Text(G, s, Draw.F(px, bold), c, x, cy, align); }
        public float Para(string s, float x, float y, float w, Color? c = null, float px = 13) { return Draw.Wrap(G, s, Draw.F(px), c ?? T.Dim, x, y, w); }
        public float Tall(string s, float w, float px = 13) { using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone()) return G.MeasureString(s, Draw.F(px), new SizeF(w, 4000), sf).Height; }
        public float Button(string key, string s, float x, float cy, Action a, bool primary = false, bool enabled = true, bool alignRight = false)
        {
            var f = Draw.F(13, true); float w = Draw.W(G, s, f) + 28; if (alignRight) x -= w; var r = new RectangleF(x, cy - 16, w, 32);
            bool o = enabled && Zone(key, r, a);
            var bg = primary ? (o ? Draw.Mix(T.Accent, T.Text, .15f) : T.Accent) : (o ? T.Hover : T.Panel);
            Draw.Fill(G, r, 6, enabled ? bg : T.Panel); if (!primary || !enabled) Draw.Line(G, r, 6, T.Line);
            Draw.Text(G, s, f, !enabled ? T.Dim : primary ? T.OnAccent : T.Text, x + 14, cy); return w;
        }
        public void Toggle(string key, bool on, float right, float cy, Action a)
        {
            var r = new RectangleF(right - 40, cy - 11, 40, 22); bool o = Zone(key, r, a);
            if (on) Draw.Fill(G, r, 11, o ? Draw.Mix(T.Accent, T.Text, .15f) : T.Accent); else { Draw.Fill(G, r, 11, o ? T.Hover : T.Panel); Draw.Line(G, r, 11, T.Dim, 1.3f); }
            using (var b = new SolidBrush(on ? T.OnAccent : T.Dim)) G.FillEllipse(b, on ? r.Right - 18 : r.X + 5, cy - 6.5f, 13, 13);
        }
        public void Slider(string key, float x, float cy, float w, int min, int max, int step, int val, Action<int> set)
        {
            var hit = new RectangleF(x - 8, cy - 12, w + 16, 24);
            Action<float> sl = px => { var t = Math.Max(0, Math.Min(1, (px - x) / w)); set(Config.Clamp(min + (int)Math.Round(t * (max - min) / step) * step, min, max)); };
            bool o = Zone(key, hit, null, sl, d => set(Config.Clamp(val + d * step, min, max)));
            float p = x + w * (val - min) / (float)(max - min);
            Draw.Fill(G, new RectangleF(x, cy - 2, w, 4), 2, T.Line); Draw.Fill(G, new RectangleF(x, cy - 2, Math.Max(4, p - x), 4), 2, T.Accent);
            float rad = o || drag != null && drag.Key == key ? 9 : 8;
            using (var b = new SolidBrush(T.Accent)) G.FillEllipse(b, p - rad, cy - rad, rad * 2, rad * 2);
        }
        public void Segments(string key, float right, float cy, string[] names, int sel, Action<int> set)
        {
            var f = Draw.F(13); float tot = 0; var ws = new float[names.Length]; for (int i = 0; i < names.Length; i++) tot += ws[i] = Draw.W(G, names[i], Draw.F(13, true)) + 24;
            float x = right - tot; Draw.Fill(G, new RectangleF(x, cy - 16, tot, 32), 7, T.Panel); Draw.Line(G, new RectangleF(x, cy - 16, tot, 32), 7, T.Line);
            for (int i = 0; i < names.Length; i++)
            {
                int n = i; var r = new RectangleF(x + 3, cy - 13, ws[i] - 6, 26); bool o = Zone(key + i, r, () => set(n));
                if (i == sel) Draw.Fill(G, r, 5, T.Accent); else if (o) Draw.Fill(G, r, 5, T.Hover);
                Draw.Text(G, names[i], Draw.F(13, i == sel), i == sel ? T.OnAccent : T.Text, x + ws[i] / 2, cy, 1); x += ws[i];
            }
        }
        public void Drop(string key, string s, float right, float cy, float w, Action a)
        {
            var r = new RectangleF(right - w, cy - 16, w, 32); bool o = Zone(key, r, a); Draw.Fill(G, r, 6, o ? T.Hover : T.Panel); Draw.Line(G, r, 6, T.Line);
            Draw.Fit(G, s, Draw.F(13), T.Text, r.X + 12, cy, w - 40);
            using (var p = new Pen(T.Dim, 1.6f)) G.DrawLines(p, new[] { new PointF(r.Right - 21, cy - 2), new PointF(r.Right - 16, cy + 3), new PointF(r.Right - 11, cy - 2) });
        }
        public void Rule(float x, float y, float w) { using (var p = new Pen(T.Line)) G.DrawLine(p, x, y, x + w, y); }

        // ---- entrada ----
        PointF P(MouseEventArgs e) { return new PointF(e.X / Scale_, e.Y / Scale_); }
        Hot At(PointF p) { for (int i = hots.Count - 1; i >= 0; i--) if (hots[i].R.Contains(p)) return hots[i]; return null; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag != null) { drag.Slide(P(e).X); Invalidate(); return; }
            Mouse = P(e); var h = At(P(e)); var k = h == null ? null : h.Key; if (k != null && k.StartsWith("chart")) Invalidate(); if (k != over) { over = k; Cursor = h == null || h.Click == null && h.Slide == null ? Cursors.Default : Cursors.Hand; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { over = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); keys = false; if (e.Button != MouseButtons.Left) return; var h = At(P(e)); if (h == null) return; focus = h.Key;
            if (h.Slide != null) { drag = h; h.Slide(P(e).X); Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (drag != null) { drag = null; Invalidate(); return; }
            var h = At(P(e)); if (e.Button == MouseButtons.Left && h != null && h.Key == focus && h.Click != null) { h.Click(); Invalidate(); }
        }
        protected override void OnMouseWheel(MouseEventArgs e) { if (CanScroll) ScrollBy(-e.Delta / 120f * 60); }
        public void ScrollBy(float d) { var s = Math.Max(0, Math.Min(Math.Max(0, ContentH - ViewH), Scroll + d)); if (s != Scroll) { Scroll = s; Invalidate(); } }
        protected override bool IsInputKey(Keys k) { return true; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int i = hots.FindIndex(h => h.Key == focus);
            if (e.KeyCode == Keys.Tab && hots.Count > 0) { keys = true; i = i < 0 ? 0 : (i + (e.Shift ? hots.Count - 1 : 1)) % hots.Count; focus = hots[i].Key; if (hots[i].R.IsEmpty) ScrollBy(e.Shift ? -140 : 140); Invalidate(); }
            else if (e.KeyCode == Keys.Escape) { var f = FindForm(); if (f != null) f.Close(); }
            else if (e.KeyCode == Keys.PageDown) ScrollBy(300); else if (e.KeyCode == Keys.PageUp) ScrollBy(-300);
            else if (i >= 0 && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && hots[i].Click != null) { hots[i].Click(); Invalidate(); }
            else if (i >= 0 && hots[i].Step != null && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)) { hots[i].Step(e.KeyCode == Keys.Left ? -1 : 1); Invalidate(); }
        }
    }
}
