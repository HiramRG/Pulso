using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Pulso
{
    class Release { public Version Version; public string Notes = "", Url, Sha256; public long Size; }

    /// <summary>ÚNICO archivo del proyecto que usa internet. Solo hace peticiones GET a GitHub y no adjunta datos del equipo.</summary>
    class Updater
    {
        public const string Repo = "HiramRG/Pulso", Asset = "Pulso.exe";
        const long MaxSize = 100L * 1024 * 1024;
        readonly App app;
        public Release Available; public string Status = ""; public float Progress = -1; public bool Busy;
        DateTime nextTry;
        public Updater(App a) { app = a; }

        static HttpWebRequest Get(string url)
        {
            var u = new Uri(url); if (u.Scheme != "https") throw new InvalidDataException("La dirección no es segura.");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(u); r.UserAgent = "Pulso"; r.Accept = "*/*"; r.Timeout = 20000; r.ReadWriteTimeout = 30000; return r;
        }
        public static Release Parse(string json)
        {
            var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); Version v;
            if (!Version.TryParse(((string)d["tag_name"]).TrimStart('v', 'V'), out v)) return null;
            object body; var r = new Release { Version = v, Notes = d.TryGetValue("body", out body) && body is string ? ((string)body).Replace("\r", "").Replace("**", "").Replace("## ", "").Trim() : "" };
            if (r.Notes.Length > 1500) r.Notes = r.Notes.Substring(0, 1500) + "…";
            foreach (Dictionary<string, object> a in ((IEnumerable)d["assets"]).Cast<Dictionary<string, object>>())
            {
                if ((string)a["name"] != Asset) continue; object dg;
                r.Url = (string)a["browser_download_url"]; r.Size = Convert.ToInt64(a["size"]);
                if (a.TryGetValue("digest", out dg) && dg is string && ((string)dg).StartsWith("sha256:")) r.Sha256 = ((string)dg).Substring(7).ToLowerInvariant();
            }
            return r;
        }
        void Set(string s, bool busy, float p = -1) { app.Ui(() => { Status = s; Busy = busy; Progress = p; app.RefreshWindows(); }); }

        public void AutoCheck() { if (app.Cfg.AutoCheck && !Busy && DateTime.UtcNow > nextTry && (DateTime.UtcNow - app.Cfg.LastCheck).TotalHours >= 24) Check(false); }
        public void Check(bool byUser)
        {
            if (Busy) return; Busy = true; nextTry = DateTime.UtcNow.AddHours(3); if (byUser) Set("Buscando…", true);
            Task.Run(() =>
            {
                try
                {
                    string json; using (var r = Get("https://api.github.com/repos/" + Repo + "/releases/latest").GetResponse()) using (var s = new StreamReader(r.GetResponseStream())) json = s.ReadToEnd();
                    var rel = Parse(json); bool newer = rel != null && rel.Url != null && rel.Version > Program.Version3;
                    app.Ui(() => { Available = newer ? rel : null; app.Cfg.LastCheck = DateTime.UtcNow; app.Cfg.Save(); });
                    Set(newer ? "" : "Ya tienes la versión más reciente.", false);
                }
                catch (WebException e)
                {
                    var h = e.Response as HttpWebResponse; var code = h == null ? 0 : (int)h.StatusCode; if (h != null) h.Close();
                    Set(!byUser ? "" : code == 404 ? "Todavía no hay versiones publicadas." : code == 403 || code == 429 ? "GitHub pide esperar un poco. Inténtalo en una hora." : "No se pudo conectar con GitHub. Revisa tu conexión e inténtalo otra vez.", false);
                }
                catch { Set(byUser ? "GitHub respondió algo inesperado. Inténtalo más tarde." : "", false); }
            });
        }

        public void Install(Release rel)
        {
            if (Busy) return; Busy = true; Set("Descargando…", true, 0);
            Task.Run(() =>
            {
                var exe = Program.ExePath; var fresh = exe + ".nuevo";
                try
                {
                    if (rel.Sha256 == null) throw new InvalidDataException("GitHub no publicó la huella del archivo, así que no se puede comprobar. No se instaló nada.");
                    if (rel.Size <= 0 || rel.Size > MaxSize) throw new InvalidDataException("El tamaño del archivo no es normal. No se instaló nada.");
                    using (var resp = Get(rel.Url).GetResponse())
                    {
                        if (resp.ResponseUri.Scheme != "https") throw new InvalidDataException("La descarga dejó de ser segura. No se instaló nada.");
                        using (var i = resp.GetResponseStream()) using (var o = File.Create(fresh))
                        {
                            var buf = new byte[81920]; long got = 0; int n, lastPct = -1;
                            while ((n = i.Read(buf, 0, buf.Length)) > 0)
                            {
                                o.Write(buf, 0, n); got += n; if (got > rel.Size) throw new InvalidDataException("El archivo no coincide con el publicado. No se instaló nada.");
                                int p = (int)(got * 100 / rel.Size); if (p != lastPct) { lastPct = p; Set("Descargando… " + p + "%", true, p / 100f); }
                            }
                        }
                    }
                    Verify(fresh, rel.Sha256, rel.Version);
                    Set("Instalando…", true, 1);
                    Swap(exe, fresh);
                    app.Ui(() => app.HandOver());
                }
                catch (InvalidDataException e) { Try(() => File.Delete(fresh)); Set(e.Message, false); }
                catch (UnauthorizedAccessException) { Try(() => File.Delete(fresh)); Set("No hay permiso para escribir en la carpeta de Pulso. Instala Pulso en tu usuario y vuelve a intentarlo.", false); }
                catch { Try(() => File.Delete(fresh)); Set("La descarga se interrumpió. Tu versión actual sigue igual. Inténtalo otra vez.", false); }
            });
        }
        public static void Verify(string file, string sha, Version v)
        {
            using (var h = SHA256.Create()) using (var f = File.OpenRead(file))
                if (BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant() != sha) throw new InvalidDataException("El archivo no coincide con el publicado. No se instaló nada.");
            AssemblyName n; try { n = AssemblyName.GetAssemblyName(file); } catch (BadImageFormatException) { throw new InvalidDataException("El archivo descargado no es Pulso. No se instaló nada."); }
            if (n.Name != "Pulso" || n.Version.Major != v.Major || n.Version.Minor != v.Minor || n.Version.Build != Math.Max(0, v.Build)) throw new InvalidDataException("El archivo descargado no es la versión anunciada. No se instaló nada.");
        }
        /// <summary>Windows permite renombrar un .exe en uso: el actual queda como copia de seguridad.</summary>
        public static void Swap(string exe, string fresh)
        {
            var old = exe + ".anterior"; File.Delete(old); File.Move(exe, old);
            try { File.Move(fresh, exe); } catch { File.Move(old, exe); throw; }
        }
        public static void Rollback(string exe) { var old = exe + ".anterior"; if (!File.Exists(old)) return; File.Delete(exe); File.Move(old, exe); }
        static void Try(Action a) { try { a(); } catch { } }
    }
}
