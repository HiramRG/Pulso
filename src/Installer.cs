using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Pulso
{
    static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", UnKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Pulso";
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Pulso"); } }
        public static string Exe { get { return Path.Combine(Dir, "Pulso.exe"); } }
        public static bool IsInstalledCopy { get { return string.Equals(Program.ExePath, Exe, StringComparison.OrdinalIgnoreCase); } }
        static string Link { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Pulso.lnk"); } }

        public static bool AutoStart
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Pulso") != null; } catch { return false; } }
            set { try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (value) k.SetValue("Pulso", "\"" + Program.ExePath + "\" --inicio"); else k.DeleteValue("Pulso", false); } catch { } }
        }
        public static void Install()
        {
            bool first = !File.Exists(Exe); Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Exe, File.ReadAllBytes(Program.ExePath));
            if (first) using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue("Pulso", "\"" + Exe + "\" --inicio");
            Register();
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(Link);
                l.TargetPath = Exe; l.WorkingDirectory = Dir; l.Description = "Estado del equipo en la barra de tareas"; l.Save();
            }
            catch { }
        }
        /// <summary>Deja a Pulso en «Aplicaciones instaladas» con la versión correcta.</summary>
        public static void Register()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(UnKey))
                {
                    k.SetValue("DisplayName", "Pulso"); k.SetValue("DisplayVersion", Program.Version); k.SetValue("Publisher", "HiramRG"); k.SetValue("DisplayIcon", Exe); k.SetValue("InstallLocation", Dir);
                    k.SetValue("UninstallString", "\"" + Exe + "\" --desinstalar"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
                }
            }
            catch { }
        }
        public static bool Uninstall()
        {
            if (HelperSetup.Installed && !HelperSetup.Elevate("--quitar-lector")) return false;
            AutoStart = false;
            try { Registry.CurrentUser.DeleteSubKeyTree(UnKey, false); } catch { }
            try { File.Delete(Link); } catch { }
            try { if (Directory.Exists(Config.Dir)) Directory.Delete(Config.Dir, true); } catch { }
            // Un .exe no puede borrarse a sí mismo mientras corre: se borra su carpeta al terminar.
            if (IsInstalledCopy) Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + Dir + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
            return true;
        }
    }
}
