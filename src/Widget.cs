using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Pulso
{
    /// <summary>Averigua dónde están los botones de la barra para no taparlos.</summary>
    class TaskbarScout
    {
        public volatile bool StartAtLeft; volatile int widgetsRight;   // relativo al borde izquierdo de la barra
        public int WidgetsRight { get { return widgetsRight; } }
        public volatile bool Done;
        volatile bool stop;
        public void Start()
        {
            new Thread(() => { while (!stop) { try { Look(); } catch { } Done = true; Thread.Sleep(4000); } }) { IsBackground = true, Name = "barra" }.Start();
        }
        public void Stop() { stop = true; }
        static MethodInfo fromHandle; static object everything;
        void Look()
        {
            var tray = Native.FindWindow("Shell_TrayWnd", null); Native.RECT tr;
            if (tray == IntPtr.Zero || !Native.GetWindowRect(tray, out tr)) return;
            if (fromHandle == null)
            {
                var asm = Assembly.Load("UIAutomationClient, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35");
                everything = asm.GetType("System.Windows.Automation.Condition").GetField("TrueCondition").GetValue(null);
                fromHandle = asm.GetType("System.Windows.Automation.AutomationElement").GetMethod("FromHandle");
            }
            dynamic root = fromHandle.Invoke(null, new object[] { tray });
            var scope = Enum.ToObject(Assembly.Load("UIAutomationTypes, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35").GetType("System.Windows.Automation.TreeScope"), 4);
            var find = ((object)root).GetType().GetMethod("FindAll");
            dynamic all = find.Invoke((object)root, new[] { scope, everything });
            int right = 0; bool startLeft = false, sawStart = false;
            foreach (dynamic e in all)
            {
                string id, cls; System.Windows.Rect r;
                try { id = e.Current.AutomationId; cls = e.Current.ClassName; r = e.Current.BoundingRectangle; } catch { continue; }
                if (r.IsEmpty) continue;
                if (id == "WidgetsButton" && r.Left - tr.Left < tr.Width / 3) right = (int)r.Right - tr.Left;
                if (id == "StartButton" || cls == "Start") { sawStart = true; startLeft = r.Left - tr.Left < tr.Width / 8; }
            }
            widgetsRight = right; if (sawStart) StartAtLeft = startLeft;
        }
    }

    class WidgetWindow : Form
    {
        readonly App app; readonly TaskbarScout scout = new TaskbarScout();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 200 };
        readonly DateTime born = DateTime.UtcNow; readonly Native.WinEventProc hookProc; IntPtr hook;
        Point at; Size size; bool shown, hover, light; IntPtr tray; Native.RECT trayRect; float scale = 1;

        public WidgetWindow(App a)
        {
            app = a; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Pulso"; AutoScaleMode = AutoScaleMode.None;
            hookProc = (h, e, w, o, c, t, m) => { if (IsHandleCreated && !IsDisposed) Track(); };
            timer.Tick += (s, e) => Track();
        }
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; return p; }  // layered, tool, noactivate, topmost
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        public void Begin()
        {
            var h = Handle; scout.Start(); timer.Start();
            hook = Native.SetWinEventHook(3, 3, IntPtr.Zero, hookProc, 0, 0, 0);   // cambio de ventana activa
            Track();
        }
        public Rectangle ScreenRect { get { return new Rectangle(at, size); } }
        public float TaskbarScale { get { return scale; } }
        public bool OnTop { get { return trayRect.Top > 100; } }

        bool Fullscreen()
        {
            var f = Native.GetForegroundWindow(); if (f == IntPtr.Zero || f == tray || f == Handle) return false;
            var cls = Native.ClassOf(f);
            if (cls == "WorkerW" || cls == "Progman" || cls == "Shell_TrayWnd" || cls == "XamlExplorerHostIslandWindow" || cls == "Windows.UI.Core.CoreWindow" || cls == "ForegroundStaging" || cls == "MultitaskingViewFrame") return false;
            return Native.MonitorFromWindow(f, 2) == Native.MonitorFromWindow(tray, 2) && Native.Covers(f);
        }

        void Track()
        {
            if (!scout.Done && (DateTime.UtcNow - born).TotalSeconds < 3) return;
            tray = Native.FindWindow("Shell_TrayWnd", null); Native.RECT r;
            bool ok = tray != IntPtr.Zero && Native.IsWindowVisible(tray) && Native.GetWindowRect(tray, out r) && r.Width > r.Height;
            if (!ok || (app.Cfg.HideFullscreen && Fullscreen())) { if (shown) { Hide(); shown = false; } return; }
            Native.GetWindowRect(tray, out r);
            var sc = Native.ScaleOf(tray);
            bool changed = r.Left != trayRect.Left || r.Top != trayRect.Top || r.Right != trayRect.Right || r.Bottom != trayRect.Bottom || sc != scale;
            trayRect = r; scale = sc;
            if (hover && !ScreenRect.Contains(Cursor.Position)) { hover = false; changed = true; }
            if (changed || !shown || Place() != at) Redraw();
            if (!shown) { Show(); shown = true; Redraw(); }
            Raise();
        }
        void Raise()
        {
            // Solo si la barra quedó por encima del widget.
            var h = Handle;
            for (int i = 0; i < 400 && (h = Native.GetWindow(h, 3)) != IntPtr.Zero; i++)
                if (h == tray) { Native.SetWindowPos(Handle, Native.TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); return; }
        }
        Point Place()
        {
            int m = (int)(6 * scale), off = (int)(app.Cfg.Offset * scale), x;
            bool right = app.Cfg.Side == "derecha" || scout.StartAtLeft;
            if (right)
            {
                int edge = trayRect.Right; Native.RECT n; var notify = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
                if (notify != IntPtr.Zero && Native.GetWindowRect(notify, out n) && n.Width > 0) edge = n.Left;
                x = edge - size.Width - m - off;
            }
            else x = trayRect.Left + (scout.WidgetsRight > 0 ? scout.WidgetsRight : 0) + m + off;
            x = Math.Max(trayRect.Left, Math.Min(x, trayRect.Right - size.Width));
            return new Point(x, trayRect.Top);
        }
        public string PlacementNote
        {
            get
            {
                if (app.Cfg.Side == "izquierda" && scout.StartAtLeft) return "El botón Inicio ocupa la esquina izquierda, así que el widget se colocó junto al reloj. Para tenerlo a la izquierda, centra los iconos en la configuración de la barra de Windows.";
                if (app.Cfg.Side == "izquierda" && scout.WidgetsRight > 0) return "El widget del clima de Windows ocupa la esquina, así que Pulso se colocó justo a su derecha. Si desactivas el del clima, Pulso pasa a la esquina.";
                return "";
            }
        }

        public void Redraw()
        {
            if (trayRect.Height <= 0 || !IsHandleCreated) return;
            light = Config.LightTaskbar; int hh = trayRect.Height; int w;
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b)) w = (int)Math.Ceiling(Strip.Render(g, app.Cfg, app.Snap, app.Hist, 0, 0, hh, scale, light, hover, false));
            size = new Size(Math.Max(1, w), hh); at = Place();
            IntPtr screen = Native.GetDC(IntPtr.Zero), dc = Native.CreateCompatibleDC(screen), bits, dib = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = size.Width, biHeight = -size.Height, biPlanes = 1, biBitCount = 32 };
                dib = Native.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0); if (dib == IntPtr.Zero) return;
                using (var bmp = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(1, 0, 0, 0));   // casi invisible, pero recibe clics
                    Strip.Render(g, app.Cfg, app.Snap, app.Hist, 0, 0, size.Height, scale, light, hover, true);
                    g.Flush();
                }
                old = Native.SelectObject(dc, dib);
                var dst = new Native.POINT(at.X, at.Y); var sz = new Native.SIZE(size.Width, size.Height); var src = new Native.POINT(0, 0);
                var bf = new Native.BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
                Native.UpdateLayeredWindow(Handle, screen, ref dst, ref sz, dc, ref src, 0, ref bf, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(dc, old); if (dib != IntPtr.Zero) Native.DeleteObject(dib);
                Native.DeleteDC(dc); Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // no robar el foco
            base.WndProc(ref m);
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (!hover) { hover = true; Redraw(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) app.ToggleFlyout(); else if (e.Button == MouseButtons.Right) app.ShowMenu();
        }
        protected override void Dispose(bool d)
        {
            if (d) { timer.Dispose(); scout.Stop(); if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook); }
            base.Dispose(d);
        }
    }
}
