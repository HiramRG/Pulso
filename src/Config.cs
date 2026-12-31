using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Pulso
{
    public class ModuleCfg { public string Id { get; set; } public bool On { get; set; } public string Color { get; set; } }

    public class Config
    {
        public static readonly string[] Ids = { "cpu", "gpu", "ram", "vram", "disk", "net", "bat" };

        public List<ModuleCfg> Modules { get; set; }
        public string Style { get; set; } = "vivo";          // vivo, anillo, barra, grafica, simple
        public string Icons { get; set; } = "linea";         // linea, fina, solida, insignia, pixel, letras
        public string ColorMode { get; set; } = "pieza";     // pieza, mono
        public string Font { get; set; } = "Segoe UI";
        public int Size { get; set; } = 100;
        public int Gap { get; set; } = 12;
        public int Background { get; set; } = 0;
        public bool Labels { get; set; } = true;
        public bool CpuTemp { get; set; } = true;
        public bool GpuTemp { get; set; } = true;
        public bool Fahrenheit { get; set; }
        public bool Alerts { get; set; } = true;
        public int WarnUse { get; set; } = 80;
        public int CritUse { get; set; } = 95;
        public int WarnCpuTemp { get; set; } = 88;
        public int CritCpuTemp { get; set; } = 96;
        public int WarnGpuTemp { get; set; } = 82;
        public int CritGpuTemp { get; set; } = 87;
        // Lo que el usuario cuenta en la configuración inicial
        public bool SetupDone { get; set; }
        public bool SetupSeen { get; set; }
        public string Device { get; set; } = "";            // laptop, escritorio
        public List<string> Uses { get; set; } = new List<string>();
        public string Cooling { get; set; } = "";           // mesa, base, cama / aire, liquida, nose
        // Historial (solo en este equipo)
        public bool Log { get; set; } = true;
        public bool LogApps { get; set; } = true;
        public bool GpuRest { get; set; }                   // no leer la gráfica con batería
        public int Interval { get; set; } = 1000;
        public string Gpu { get; set; } = "";
        public string Drive { get; set; } = "";
        public string Side { get; set; } = "izquierda";
        public int Offset { get; set; }
        public bool HideFullscreen { get; set; } = true;
        public bool AutoCheck { get; set; } = true;
        public DateTime LastCheck { get; set; }

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pulso"); } }
        static string FilePath { get { return Path.Combine(Dir, "ajustes.json"); } }

        public static string DefaultColor(string id)
        {
            switch (id)
            {
                case "cpu": return "#5AB0FF";
                case "gpu": return "#7FD35B";
                case "ram": return "#C39BFF";
                case "vram": return "#FF9CCB";
                case "disk": return "#45D0C1";
                case "net": return "#9DB2FF";
                default: return "#C9D36B";
            }
        }
        public static string NameOf(string id)
        {
            switch (id)
            {
                case "cpu": return "Procesador (CPU)";
                case "gpu": return "Gráfica (GPU)";
                case "ram": return "Memoria RAM";
                case "vram": return "Memoria de video (VRAM)";
                case "disk": return "Disco";
                case "net": return "Red";
                default: return "Batería";
            }
        }

        public void Fix()
        {
            if (Modules == null) Modules = new List<ModuleCfg>();
            Modules = Modules.Where(m => m != null && Ids.Contains(m.Id)).GroupBy(m => m.Id).Select(g => g.First()).ToList();
            foreach (var id in Ids)
                if (Modules.All(m => m.Id != id))
                    Modules.Add(new ModuleCfg { Id = id, On = id == "cpu" || id == "gpu" || id == "ram", Color = DefaultColor(id) });
            foreach (var m in Modules) if (!IsColor(m.Color)) m.Color = DefaultColor(m.Id);
            if (!new[] { "vivo", "anillo", "barra", "grafica", "simple" }.Contains(Style)) Style = "vivo";
            if (!Glyphs.Sets.Contains(Icons)) Icons = "linea";
            if (string.IsNullOrEmpty(Font)) Font = "Segoe UI";
            Gpu = Gpu ?? ""; Drive = Drive ?? "";
            Size = Clamp(Size, 80, 130); Gap = Clamp(Gap, 4, 32); Background = Clamp(Background, 0, 100);
            WarnUse = Clamp(WarnUse, 30, 99); CritUse = Clamp(CritUse, WarnUse + 1, 100);
            WarnCpuTemp = Clamp(WarnCpuTemp, 50, 104); CritCpuTemp = Clamp(CritCpuTemp, WarnCpuTemp + 1, 105);
            WarnGpuTemp = Clamp(WarnGpuTemp, 50, 99); CritGpuTemp = Clamp(CritGpuTemp, WarnGpuTemp + 1, 100);
            Uses = Uses ?? new List<string>(); Device = Device ?? ""; Cooling = Cooling ?? "";
            Interval = Clamp(Interval, 500, 10000); Offset = Clamp(Offset, 0, 800);
        }
        public static int Clamp(int v, int a, int b) { return v < a ? a : v > b ? b : v; }

        public static bool IsColor(string s)
        {
            int n; return s != null && s.Length == 7 && s[0] == '#' && int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n);
        }
        public static Color ToColor(string s) { return ColorTranslator.FromHtml(s); }
        public static string ToHex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public static bool Exists { get { return File.Exists(FilePath); } }

        public static Config Load()
        {
            Config c = null;
            try { if (File.Exists(FilePath)) c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath)); } catch { }
            c = c ?? new Config();
            c.Fix();
            return c;
        }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch { }
        }

        static int Reg(string key, string name, int def)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(key)) { var v = k == null ? null : k.GetValue(name); return v is int ? (int)v : def; } } catch { return def; }
        }
        const string Pers = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        public static string CpuName
        {
            get { try { using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) return ((k == null ? null : k.GetValue("ProcessorNameString") as string) ?? "").Trim(); } catch { return ""; } }
        }
        /// <summary>
        /// Límites de partida: CPU ámbar, CPU rojo, GPU ámbar, GPU rojo.
        /// Casi todas las CPU de Intel se frenan a 100° o más; las Ryzen de escritorio 7000 y 9000 trabajan a 95° por diseño, y las X3D a 89°.
        /// Las gráficas NVIDIA de laptop suelen tener 87° como máximo de trabajo.
        /// </summary>
        public static int[] Recommended(string device, string cpu)
        {
            if (device == "laptop") return new[] { 92, 98, 82, 87 };
            if (cpu.Contains("Ryzen") && cpu.Contains("X3D")) return new[] { 84, 90, 82, 88 };
            if (System.Text.RegularExpressions.Regex.IsMatch(cpu, @"Ryzen \d (PRO )?[79]\d{3}")) return new[] { 92, 97, 82, 88 };
            return new[] { 85, 95, 82, 88 };
        }
        public void UseRecommended() { var r = Recommended(Device, CpuName); WarnCpuTemp = r[0]; CritCpuTemp = r[1]; WarnGpuTemp = r[2]; CritGpuTemp = r[3]; }
        public bool AtRecommended { get { var r = Recommended(Device, CpuName); return WarnCpuTemp == r[0] && CritCpuTemp == r[1] && WarnGpuTemp == r[2] && CritGpuTemp == r[3]; } }
        /// <summary>Temperatura en reposo a partir de la cual conviene revisar el equipo.</summary>
        public int IdleHot { get { return Device == "escritorio" ? 60 : 65; } }

        public static bool LightTaskbar { get { return Reg(Pers, "SystemUsesLightTheme", 0) == 1; } }
        public static bool LightApps { get { return Reg(Pers, "AppsUseLightTheme", 0) == 1; } }
    }
}
