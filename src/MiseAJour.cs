// Mises à jour depuis les « Releases » GitHub. PlaceNette tient en un seul fichier : il se remplace lui-même.
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace PlaceNette
{
    public static class MiseAJour
    {
        const int TailleMax = 5 * 1024 * 1024;
        static byte[] nouveau;
        static volatile string prete;

        /// <summary>Version téléchargée et vérifiée, ou null.</summary>
        public static string Prete { get { return prete; } }

        /// <summary>Cherche une fois, en arrière-plan. Hors ligne, il ne se passe rien.</summary>
        public static void Chercher(string programme, Action trouvee)
        {
            if (Infos.Api == "") return;
            Thread t = new Thread((ThreadStart)delegate
            {
                Thread.Sleep(3000);     // laisse la fenêtre s'ouvrir, et l'ancienne version se fermer
                try { File.Delete(programme + ".ancien"); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                try { if (Telecharger()) trouvee(); }
                catch (WebException) { }
                catch (IOException) { }
                catch (InvalidOperationException) { }   // fenêtre déjà fermée
            });
            t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        static bool Telecharger()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            string json = System.Text.Encoding.UTF8.GetString(Lire(Infos.Api));
            Match v = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v(\\d+\\.\\d+\\.\\d+)\"");
            MatchCollection e = Regex.Matches(json, "\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"");
            // Une seule empreinte attendue : sans elle, on n'installe rien.
            if (!v.Success || e.Count != 1) return false;
            if (new Version(v.Groups[1].Value) <= new Version(Infos.Version)) return false;
            byte[] exe = Lire(Infos.Telechargement + "v" + v.Groups[1].Value + "/PlaceNette.exe");
            using (SHA256 s = SHA256.Create())
                if (!BitConverter.ToString(s.ComputeHash(exe)).Replace("-", "").Equals(e[0].Groups[1].Value, StringComparison.OrdinalIgnoreCase)) return false;
            nouveau = exe; prete = v.Groups[1].Value;
            return true;
        }

        static byte[] Lire(string url)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "PlaceNette/" + Infos.Version; r.Timeout = r.ReadWriteTimeout = 20000;
            using (WebResponse rep = r.GetResponse())
            using (Stream de = rep.GetResponseStream())
            using (MemoryStream vers = new MemoryStream())
            {
                byte[] b = new byte[32768]; int n;
                while ((n = de.Read(b, 0, b.Length)) > 0)
                {
                    vers.Write(b, 0, n);
                    if (vers.Length > TailleMax) throw new IOException("Fichier trop gros.");
                }
                return vers.ToArray();
            }
        }

        /// <summary>À la fermeture : un programme ouvert peut être renommé, puis remplacé.</summary>
        public static void Installer(string programme)
        {
            if (prete == null) return;
            string ancien = programme + ".ancien", temp = programme + ".nouveau";
            try
            {
                File.Delete(ancien);
                File.WriteAllBytes(temp, nouveau);
                File.Move(programme, ancien);
                try { File.Move(temp, programme); }
                catch (Exception) { File.Move(ancien, programme); throw; }
            }
            catch (IOException) { }                     // dossier en lecture seule, clé retirée… :
            catch (UnauthorizedAccessException) { }     // la version actuelle reste en place
        }
    }
}
