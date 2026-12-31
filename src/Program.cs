using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Pulso
{
    static class Program
    {
        public static readonly string ExePath = Assembly.GetExecutingAssembly().Location;
        static readonly Version v = Assembly.GetExecutingAssembly().GetName().Version;
        public static readonly Version Version3 = new Version(v.Major, v.Minor, v.Build);
        public static string Version { get { return Version3.ToString(); } }

        [STAThread]
        static int Main(string[] args)
        {
            // Las librerías van dentro del .exe.
            var loaded = new Dictionary<string, Assembly>();
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                var n = new AssemblyName(e.Name).Name; lock (loaded)
                {
                    Assembly a; if (loaded.TryGetValue(n, out a)) return a;
                    using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("lib." + n + ".dll"))
                    { if (r == null) return null; var b = new byte[r.Length]; int o = 0, c; while (o < b.Length && (c = r.Read(b, o, b.Length - o)) > 0) o += c; return loaded[n] = Assembly.Load(b); }
                }
            };
            return Start(args);
        }
        static int Start(string[] args)
        {
            var a = args.Length > 0 ? args[0] : "";
#if DEV
            if (a == "--dev") { Dev.Run(args); return 0; }
#endif
            if (a == "--sensor") { Helper.Run(); return 0; }
            if (a == "--instalar-lector") return HelperSetup.Install();
            if (a == "--quitar-lector") return HelperSetup.Remove();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (o, e) => Report(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (o, e) => Report(e.ExceptionObject as Exception);
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Thread.CurrentThread.CurrentUICulture = Thread.CurrentThread.CurrentCulture;
            if (a == "--desinstalar")
            {
                if (MessageBox.Show("¿Quitar Pulso y sus ajustes de este equipo?", "Pulso", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 1;
                Signal("Salir"); Thread.Sleep(1500); return Installer.Uninstall() ? 0 : 1;
            }
            bool updated = a == "--actualizado", first = !Config.Exists;
            if (!Installer.IsInstalledCopy && !updated && a != "--portatil")
            {
                bool there = File.Exists(Installer.Exe);
                if (there) try { if (AssemblyName.GetAssemblyName(Installer.Exe).Version >= v) { Launch(Installer.Exe, ""); return 0; } } catch { }
                var ans = MessageBox.Show((there ? "¿Reemplazar el Pulso instalado por la versión " + Version + "?" : "¿Instalar Pulso en tu usuario?\n\nNo necesita permisos de administrador. Se abrirá al iniciar Windows, y puedes cambiarlo en Ajustes.") + "\n\nSi eliges No, se abrirá solo por esta vez.", "Pulso " + Version, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (ans == DialogResult.Cancel) return 0;
                if (ans == DialogResult.Yes)
                {
                    try { Signal("Salir"); for (int i = 0; ; i++) try { Installer.Install(); break; } catch (IOException) { if (i > 10) throw; Thread.Sleep(500); } Launch(Installer.Exe, ""); return 0; }
                    catch (Exception e) { MessageBox.Show("No se pudo instalar: " + e.Message + "\n\nPulso se abrirá solo por esta vez.", "Pulso"); }
                }
            }
            bool mine; using (var m = new Mutex(true, @"Local\Pulso.App", out mine))
            {
                if (!mine && updated) try { mine = m.WaitOne(15000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) { Signal("Abrir"); return 0; }
                using (var app = new App(first && !updated)) { app.Updated = updated; Application.Run(app); GC.KeepAlive(m); app.Dispose(); try { m.ReleaseMutex(); } catch { } return app.AfterExit(); }
            }
        }
        static bool told;
        /// <summary>Guarda el error en un archivo local. No se envía a ningún sitio.</summary>
        static void Report(Exception e)
        {
            var f = Path.Combine(Config.Dir, "error.txt");
            try { Directory.CreateDirectory(Config.Dir); if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f); File.AppendAllText(f, DateTime.Now + "  Pulso " + Version + "  " + Environment.OSVersion + "\r\n" + e + "\r\n\r\n"); } catch { }
            if (told) return; told = true;
            MessageBox.Show("Pulso tuvo un problema. El detalle quedó guardado en este equipo:\n\n" + f, "Pulso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        public static void Launch(string exe, string args) { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false }); }
        static void Signal(string n) { EventWaitHandle h; if (EventWaitHandle.TryOpenExisting(@"Local\Pulso." + n, out h)) using (h) h.Set(); }
    }

    class App : ApplicationContext
    {
        public Config Cfg = Config.Load(); public Snapshot Snap = new Snapshot(); public History Hist = new History();
        public Sampler Sensors; public Updater Up; public Journal Log; public bool Updated;
        readonly WidgetWindow widget; readonly SynchronizationContext ui; Flyout fly; SettingsWindow settings; long flyClosed;
        readonly System.Windows.Forms.Timer daily = new System.Windows.Forms.Timer { Interval = 60000 }, save = new System.Windows.Forms.Timer { Interval = 600 };
        readonly EventWaitHandle evOpen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Pulso.Abrir"), evQuit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Pulso.Salir");
        bool handOver, disposed; readonly RegisteredWaitHandle w1, w2;

        public App(bool first)
        {
            ui = new WindowsFormsSynchronizationContext(); SynchronizationContext.SetSynchronizationContext(ui);
            Glyphs.Set = Cfg.Icons; Up = new Updater(this); widget = new WidgetWindow(this);
            Log = new Journal(Cfg, Path.Combine(Config.Dir, "historial")); Sensors = new Sampler(Cfg); Sensors.Read += Log.Add; Sensors.Read += s => Ui(() => OnRead(s)); Sensors.Start();
            widget.Begin();
            w1 = ThreadPool.RegisterWaitForSingleObject(evOpen, (o, t) => Ui(() => ShowSettings(null)), null, -1, false);
            w2 = ThreadPool.RegisterWaitForSingleObject(evQuit, (o, t) => Ui(Quit), null, -1, false);
            daily.Tick += (s, e) => Up.AutoCheck(); daily.Start();
            save.Tick += (s, e) => { save.Stop(); Cfg.Save(); };
            if (!Cfg.SetupDone && !Cfg.SetupSeen) { Cfg.SetupSeen = true; Cfg.Save(); Ui(() => ShowSettings("inicio")); }
        }
#if DEV
        public App(Snapshot s) { Snap = s; Log = new Journal(Cfg, Path.Combine(Config.Dir, "historial")); Up = new Updater(this); }
#endif
        public void Ui(Action a) { if (ui != null) ui.Post(o => { try { a(); } catch (ObjectDisposedException) { } }, null); }
        public string Placement { get { return widget == null ? "" : widget.PlacementNote; } }

        bool confirmed;
        void OnRead(Snapshot s)
        {
            Snap = s; Hist.Push(s); widget.Redraw(); RefreshWindows();
            if (confirmed) return; confirmed = true;
            // Primera lectura correcta tras actualizar: se avisa a la versión anterior de que todo va bien.
            if (Updated) { EventWaitHandle h; if (EventWaitHandle.TryOpenExisting(@"Local\Pulso.Actualizado", out h)) using (h) h.Set(); }
            if (Installer.IsInstalledCopy) Installer.Register();
            if (!Updated) try { File.Delete(Program.ExePath + ".anterior"); } catch { }
        }
        public void RefreshWindows() { if (fly != null) fly.C.Invalidate(); if (settings != null) settings.C.Invalidate(); }
        public void ConfigChanged() { Glyphs.Set = Cfg.Icons; save.Stop(); save.Start(); if (widget != null) widget.Redraw(); if (Sensors != null) Sensors.Wake(); }

        public void ToggleFlyout()
        {
            if (fly != null) { fly.Close(); return; }
            if (DateTime.UtcNow.Ticks - flyClosed < 2500000) return;
            fly = new Flyout(this); fly.FormClosed += (s, e) => { fly = null; flyClosed = DateTime.UtcNow.Ticks; };
            fly.Open(widget.ScreenRect, widget.TaskbarScale, widget.OnTop);
        }
        public void ShowSettings(string tab)
        {
            if (settings == null) { settings = new SettingsWindow(this); settings.FormClosed += (s, e) => { settings = null; Cfg.Save(); }; if (tab != null) settings.Tab = tab; if (tab == "inicio") settings.StartSetup(); settings.Open(); }
            else { if (tab != null) { settings.Tab = tab; settings.C.Scroll = 0; } if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal; settings.Activate(); settings.C.Invalidate(); }
        }
        public void ShowGuide(string id) { ShowSettings("guia"); settings.GuideOpen = id; settings.C.Invalidate(); }
        public void ShowMenu()
        {
            var m = new ContextMenuStrip { ShowImageMargin = false };
            m.Items.Add("Ajustes", null, (s, e) => ShowSettings(null));
            m.Items.Add("Historial de temperatura", null, (s, e) => ShowSettings("historial"));
            m.Items.Add("Administrador de tareas", null, (s, e) => OpenTaskManager());
            m.Items.Add(Up.Available != null ? "Actualizar a la versión " + Up.Available.Version : "Buscar actualizaciones", null, (s, e) => { ShowSettings("actualizar"); if (Up.Available == null) Up.Check(true); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Salir", null, (s, e) => Quit());
            widget.Activate(); m.Show(Cursor.Position, ToolStripDropDownDirection.AboveRight);
        }
        public static void OpenTaskManager() { Open("taskmgr.exe"); }
        public static void Open(string what) { try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); } catch { } }
        public void Uninstall(IWin32Window owner)
        {
            if (MessageBox.Show(owner, "¿Quitar Pulso y sus ajustes de este equipo?", "Pulso", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            save.Stop(); if (settings != null) { settings.Dispose(); settings = null; }
            if (Installer.Uninstall()) ExitThread(); else MessageBox.Show("No se quitó el lector de temperatura, así que Pulso sigue instalado.", "Pulso");
        }
        public void Quit() { Cfg.Save(); ExitThread(); }
        public void HandOver() { handOver = true; Quit(); }

        /// <summary>Tras una actualización: abre la nueva y, si en 40 s no da señales, recupera la anterior.</summary>
        public int AfterExit()
        {
            if (!handOver) return 0;
            using (var ok = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\Pulso.Actualizado"))
            {
                Process p = null; try { p = Process.Start(new ProcessStartInfo(Program.ExePath, "--actualizado") { UseShellExecute = false }); } catch { }
                if (p != null && ok.WaitOne(40000)) return 0;
                try { if (p != null && !p.HasExited) { p.Kill(); p.WaitForExit(5000); } Updater.Rollback(Program.ExePath); Program.Launch(Program.ExePath, ""); } catch { }
                MessageBox.Show("La versión nueva no arrancó bien, así que Pulso volvió a la anterior.", "Pulso");
                return 1;
            }
        }
        protected override void Dispose(bool d)
        {
            if (d && !disposed) { disposed = true; if (w1 != null) { w1.Unregister(null); w2.Unregister(null); } evOpen.Dispose(); evQuit.Dispose(); daily.Dispose(); save.Dispose(); if (settings != null) settings.Dispose(); if (fly != null) fly.Dispose(); if (widget != null) widget.Dispose(); if (Sensors != null) Sensors.Dispose(); }
            base.Dispose(d);
        }
    }
}
