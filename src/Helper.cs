using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace Pulso
{
    /// <summary>
    /// Lector de temperatura de CPU. Es la única parte con permisos elevados.
    /// No recibe órdenes, no escribe archivos y no usa la red: solo emite "temperatura|vatios".
    /// </summary>
    static class Helper
    {
        public const string PipeName = "Pulso.Sensor.v1";
        static readonly object gate = new object();
        static Computer pc; static IHardware[] cpus; static string last = "|"; static DateTime at;

        public static void Run()
        {
            bool first; using (var m = new Mutex(true, @"Global\Pulso.Sensor", out first))
            {
                if (!first) return;
                for (int i = 0; i < 3; i++) new Thread(Serve) { IsBackground = true }.Start();
                Serve();
            }
        }
        static void Serve()
        {
            var sec = new PipeSecurity();
            sec.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
            while (true)
            {
                try
                {
                    using (var p = new NamedPipeServerStream(PipeName, PipeDirection.Out, 4, PipeTransmissionMode.Byte, PipeOptions.None, 0, 256, sec))
                    {
                        p.WaitForConnection();
                        while (p.IsConnected)
                        {
                            var b = Encoding.ASCII.GetBytes(Sample() + "\n");
                            p.Write(b, 0, b.Length); Thread.Sleep(1000);
                        }
                    }
                }
                catch (IOException) { }
                catch { Thread.Sleep(5000); }
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static string Sample()
        {
            lock (gate)
            {
                if ((DateTime.UtcNow - at).TotalMilliseconds < 800) return last;
                at = DateTime.UtcNow;
                try
                {
                    if (pc == null) { var c = new Computer { IsCpuEnabled = true }; c.Open(); pc = c; cpus = c.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToArray(); }
                    float t = 0, w = 0;
                    foreach (var c in cpus)
                    {
                        c.Update();
                        t = Math.Max(t, Pick(c, SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max", "Core Average"));
                        w += Pick(c, SensorType.Power, "CPU Package", "Package");
                    }
                    last = t.ToString("0.0", CultureInfo.InvariantCulture) + "|" + w.ToString("0.0", CultureInfo.InvariantCulture);
                }
                catch { last = "|"; }
                return last;
            }
        }
        static float Pick(IHardware h, SensorType t, params string[] names)
        {
            foreach (var n in names) { var s = h.Sensors.FirstOrDefault(x => x.SensorType == t && x.Name == n && x.Value > 0); if (s != null) return s.Value.Value; }
            return 0;
        }
    }

    static class HelperSetup
    {
        const string Task = "Pulso Sensor";
        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Pulso"); } }
        static string Exe { get { return Path.Combine(Dir, "PulsoSensor.exe"); } }
        public static bool Installed { get { return File.Exists(Exe); } }
        public static bool DriverInstalled
        {
            get
            {
                try
                {
                    foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                        using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                        using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO")) if (k != null) return true;
                }
                catch { }
                return false;
            }
        }

        /// <summary>Lanza este mismo programa con permisos (Windows pide confirmación). True si terminó bien.</summary>
        public static bool Elevate(string arg)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Program.ExePath, arg) { UseShellExecute = true, Verb = "runas" })) { p.WaitForExit(); return p.ExitCode == 0; }
            }
            catch { return false; }
        }
        static int Sch(string args)
        {
            using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); return p.ExitCode; }
        }
        static void StopRunning()
        {
            Sch("/end /tn \"" + Task + "\"");
            foreach (var p in Process.GetProcessesByName("PulsoSensor")) try { p.Kill(); p.WaitForExit(3000); } catch { }
        }
        // Estos dos métodos corren ya con permisos.
        public static int Install()
        {
            try
            {
                StopRunning();
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(Exe, File.ReadAllBytes(Program.ExePath));
                var xml = Path.Combine(Dir, "tarea.xml");
                File.WriteAllText(xml, @"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>Lee la temperatura del procesador para el widget Pulso. No usa internet.</Description></RegistrationInfo>
  <Triggers><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author""><Exec><Command>" + System.Security.SecurityElement.Escape(Exe) + @"</Command><Arguments>--sensor</Arguments></Exec></Actions>
</Task>", Encoding.Unicode);
                int r = Sch("/create /f /tn \"" + Task + "\" /xml \"" + xml + "\"");
                File.Delete(xml);
                if (r == 0) r = Sch("/run /tn \"" + Task + "\"");
                if (r != 0) Remove();
                return r;
            }
            catch { return 1; }
        }
        public static int Remove()
        {
            try { StopRunning(); Sch("/delete /f /tn \"" + Task + "\""); if (Directory.Exists(Dir)) Directory.Delete(Dir, true); return 0; } catch { return 1; }
        }
    }
}
