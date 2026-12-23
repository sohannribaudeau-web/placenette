// Programmes installés et programmes lancés au démarrage.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace PlaceNette
{
    public class Programme
    {
        public string Nom, Editeur, Dossier, Desinstallation;
        public long Taille;
        public DateTime? Usage;
    }

    public static class Programmes
    {
        const string Cle = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<Programme> Lister(Suivi s)
        {
            Dictionary<string, Programme> l = new Dictionary<string, Programme>(StringComparer.OrdinalIgnoreCase);
            Lire(l, RegistryHive.LocalMachine, RegistryView.Registry64);
            Lire(l, RegistryHive.LocalMachine, RegistryView.Registry32);
            Lire(l, RegistryHive.CurrentUser, RegistryView.Default);
            List<KeyValuePair<string, DateTime>> usages = Usages();
            List<Programme> r = new List<Programme>(l.Values);
            foreach (Programme p in r)
            {
                if (s.Annule) break;
                s.Texte = p.Nom;
                p.Usage = DernierUsage(p, usages);
                if (p.Taille == 0 && DossierSur(p.Dossier)) p.Taille = TailleDossier(p.Dossier, s);
            }
            return r;
        }

        static void Lire(Dictionary<string, Programme> l, RegistryHive ruche, RegistryView vue)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(ruche, vue))
            using (RegistryKey k = b.OpenSubKey(Cle))
            {
                if (k == null) return;
                foreach (string n in k.GetSubKeyNames())
                    try
                    {
                        using (RegistryKey c = k.OpenSubKey(n))
                        {
                            if (c == null) continue;
                            string nom = c.GetValue("DisplayName") as string;
                            string des = c.GetValue("UninstallString") as string;
                            if (string.IsNullOrWhiteSpace(nom) || string.IsNullOrWhiteSpace(des)) continue;
                            if (Convert.ToString(c.GetValue("SystemComponent")) == "1" || c.GetValue("ParentKeyName") != null) continue;
                            if (l.ContainsKey(nom)) continue;
                            Programme p = new Programme();
                            p.Nom = nom.Trim();
                            p.Editeur = c.GetValue("Publisher") as string ?? "";
                            p.Desinstallation = des;
                            object t = c.GetValue("EstimatedSize");
                            if (t is int) p.Taille = (long)(uint)(int)t * 1024;
                            p.Dossier = Propre(c.GetValue("InstallLocation") as string);
                            if (p.Dossier == null)
                            {
                                string ico = Propre(c.GetValue("DisplayIcon") as string);
                                int v = ico == null ? -1 : ico.LastIndexOf(',');
                                if (v > 0) ico = ico.Substring(0, v);
                                try { if (ico != null) p.Dossier = Path.GetDirectoryName(ico.Trim('"')); } catch (ArgumentException) { }
                            }
                            l[nom] = p;
                        }
                    }
                    catch (System.Security.SecurityException) { }
            }
        }

        static string Propre(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            return s.Trim().Trim('"').TrimEnd('\\');
        }

        /// <summary>Vrai si le dossier est propre au programme (et non « Program Files » ou « Windows »).</summary>
        static bool DossierSur(string d)
        {
            if (string.IsNullOrEmpty(d) || d.Length < 4 || !Directory.Exists(d)) return false;
            if (Protection.Dans(d, Lieux.Windows) || Protection.Dans(Lieux.Profil, d) || Protection.Dans(Lieux.Local, d)) return false;
            foreach (string v in new[] { "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "ProgramData", "CommonProgramFiles" })
            {
                string x = Environment.GetEnvironmentVariable(v);
                if (!string.IsNullOrEmpty(x) && Protection.Dans(x, d)) return false;
            }
            return true;
        }

        static long TailleDossier(string d, Suivi s)
        {
            long total = 0;
            List<string> sous = new List<string>();
            Natif.Lister(d, delegate(ref Natif.Trouve t)
            {
                if (t.EstLien) return;
                if (t.EstDossier) sous.Add(Path.Combine(d, t.Nom)); else total += Natif.TailleReelle(d, ref t);
            });
            foreach (string x in sous) { if (s.Annule) break; total += TailleDossier(x, s); }
            return total;
        }

        // Windows note chaque programme lancé par l'utilisateur dans UserAssist (noms décalés de 13 lettres).
        static List<KeyValuePair<string, DateTime>> Usages()
        {
            List<KeyValuePair<string, DateTime>> l = new List<KeyValuePair<string, DateTime>>();
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist"))
            {
                if (k == null) return l;
                foreach (string g in k.GetSubKeyNames())
                    using (RegistryKey c = k.OpenSubKey(g + @"\Count"))
                    {
                        if (c == null) continue;
                        foreach (string v in c.GetValueNames())
                        {
                            byte[] d = c.GetValue(v) as byte[];
                            if (d == null || d.Length < 68) continue;
                            long t = BitConverter.ToInt64(d, 60);
                            if (t <= 0) continue;
                            l.Add(new KeyValuePair<string, DateTime>(Resoudre(Rot13(v)), AnalyseDisque.DepuisFichier(t)));
                        }
                    }
            }
            return l;
        }

        static string Rot13(string s)
        {
            StringBuilder b = new StringBuilder(s.Length);
            foreach (char c in s)
                if (c >= 'a' && c <= 'z') b.Append((char)((c - 'a' + 13) % 26 + 'a'));
                else if (c >= 'A' && c <= 'Z') b.Append((char)((c - 'A' + 13) % 26 + 'A'));
                else b.Append(c);
            return b.ToString();
        }

        static string Resoudre(string p)
        {
            Guid g;
            if (p.Length > 38 && p[0] == '{' && Guid.TryParse(p.Substring(0, 38), out g))
            {
                string d = Natif.DossierConnu(g.ToString());
                if (d != null) return d + p.Substring(38);
            }
            return p;
        }

        static DateTime? DernierUsage(Programme p, List<KeyValuePair<string, DateTime>> usages)
        {
            bool sur = DossierSur(p.Dossier);
            DateTime? r = null;
            foreach (KeyValuePair<string, DateTime> u in usages)
            {
                bool ok = sur && Protection.Dans(u.Key, p.Dossier);
                if (!ok && u.Key.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string n = u.Key.Substring(u.Key.LastIndexOf('\\') + 1);
                    n = n.Substring(0, n.Length - 4);
                    ok = p.Nom.Equals(n, StringComparison.OrdinalIgnoreCase) ||
                         (n.Length >= 4 && p.Nom.StartsWith(n + " ", StringComparison.OrdinalIgnoreCase));
                }
                if (ok && (r == null || u.Value > r.Value)) r = u.Value;
            }
            return r;
        }

        /// <summary>Sépare « programme.exe » de ses options, avec ou sans guillemets.</summary>
        public static void Separer(string commande, out string exe, out string args)
        {
            string c = Environment.ExpandEnvironmentVariables(commande.Trim());
            exe = c; args = "";
            if (c.StartsWith("\"") && c.IndexOf('"', 1) > 0)
            {
                int f = c.IndexOf('"', 1);
                exe = c.Substring(1, f - 1); args = c.Substring(f + 1).Trim();
            }
            else if (!File.Exists(c))
            {
                int f = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (f > 0) { exe = c.Substring(0, f + 4); args = c.Substring(f + 4).Trim(); }
            }
        }

        /// <summary>Lance le désinstallateur du programme, comme le font les Paramètres de Windows.</summary>
        public static void Desinstaller(Programme p)
        {
            string exe, args;
            Separer(p.Desinstallation, out exe, out args);
            if (exe.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase))
                args = args.Replace("/I{", "/X{").Replace("/i{", "/X{");
            ProcessStartInfo i = new ProcessStartInfo(exe, args);
            i.UseShellExecute = true;
            using (Process.Start(i)) { }
        }
    }

    public class Demarrage
    {
        public string Nom, Commande, Titre, Conseil;
        public bool Actif, Admin;
        RegistryHive ruche; string approuve;

        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approuves = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        public static List<Demarrage> Lister()
        {
            List<Demarrage> l = new List<Demarrage>();
            Cles(l, RegistryHive.CurrentUser, RegistryView.Registry64, "Run");
            Cles(l, RegistryHive.LocalMachine, RegistryView.Registry64, "Run");
            if (Environment.Is64BitOperatingSystem) Cles(l, RegistryHive.LocalMachine, RegistryView.Registry32, "Run32");
            Raccourcis(l, RegistryHive.CurrentUser, Environment.SpecialFolder.Startup);
            Raccourcis(l, RegistryHive.LocalMachine, Environment.SpecialFolder.CommonStartup);
            return l;
        }

        static void Cles(List<Demarrage> l, RegistryHive r, RegistryView v, string approuve)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(r, v))
            using (RegistryKey k = b.OpenSubKey(Run))
            {
                if (k == null) return;
                foreach (string n in k.GetValueNames())
                    if (n != "") Ajouter(l, r, approuve, n, Convert.ToString(k.GetValue(n)));
            }
        }

        static void Raccourcis(List<Demarrage> l, RegistryHive r, Environment.SpecialFolder f)
        {
            string d = Environment.GetFolderPath(f);
            if (d == "" || !Directory.Exists(d)) return;
            foreach (string x in Directory.GetFiles(d))
            {
                string n = Path.GetFileName(x);
                if (!n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) Ajouter(l, r, "StartupFolder", n, x);
            }
        }

        static void Ajouter(List<Demarrage> l, RegistryHive r, string approuve, string nom, string commande)
        {
            Demarrage d = new Demarrage();
            d.Nom = nom; d.Commande = commande; d.ruche = r; d.approuve = approuve;
            d.Admin = r == RegistryHive.LocalMachine;
            d.Actif = true;
            using (RegistryKey b = RegistryKey.OpenBaseKey(r, RegistryView.Registry64))
            using (RegistryKey k = b.OpenSubKey(Approuves + approuve))
            {
                byte[] v = k == null ? null : k.GetValue(nom) as byte[];
                if (v != null && v.Length > 0) d.Actif = (v[0] & 1) == 0;
            }
            d.Presenter();
            l.Add(d);
        }

        static bool Contient(string texte, string motif)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(texte, motif, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        /// <summary>Donne un nom lisible et un conseil prudent : dans le doute, on conseille de garder.</summary>
        void Presenter()
        {
            Titre = Nom;
            string editeur = "";
            try
            {
                string exe, args;
                Programmes.Separer(Commande, out exe, out args);
                if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe))
                {
                    FileVersionInfo v = FileVersionInfo.GetVersionInfo(exe);
                    editeur = v.CompanyName ?? "";
                    string t = (v.FileDescription ?? "").Trim();
                    if (t.Length > 2 && t.Length < 50 && !Contient(t, "update|electron|launcher|setup|squirrel")) Titre = t;
                }
            }
            catch (ArgumentException) { }
            catch (IOException) { }
            if (Titre.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) Titre = Titre.Substring(0, Titre.Length - 4);
            if (Nom == "SecurityHealth") Titre = "Sécurité Windows (antivirus)";

            string tout = Nom + " " + Titre + " " + editeur;
            if (Contient(tout, "SecurityHealth|defender|antivirus|avast|avg|norton|mcafee|kaspersky|bitdefender|malwarebytes|eset"))
                Conseil = "À garder : protège votre PC";
            else if (Contient(tout, @"realtek|rtk|\bamd|advanced micro|nvidia|intel|synaptics|elan|logitech|lghub|razer|corsair"))
                Conseil = "À garder : fait marcher un appareil (son, écran, souris…)";
            else if (Contient(tout, "onedrive|dropbox|google drive|icloud"))
                Conseil = "À garder si vous l'utilisez pour sauvegarder vos fichiers";
            else if (Contient(tout, "vpn|surfshark|vanguard"))
                Conseil = "À garder si vous vous en servez";
            else if (Contient(tout, "steam|discord|spotify|epic|riotclient|roblox|teams|skype|adobe|medal|curseforge|faceit|firefox|chrome|edge|opera|whatsapp|zoom|signalrgb"))
                Conseil = "Peut être désactivé : vous l'ouvrirez vous-même";
            else Conseil = "Si vous ne le connaissez pas, n'y touchez pas";
        }

        /// <summary>Même mécanisme que le Gestionnaire des tâches : rien n'est supprimé, tout est réversible.</summary>
        public void Regler(bool actif)
        {
            byte[] v = new byte[12];
            v[0] = (byte)(actif ? 2 : 3);
            if (!actif) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(v, 4);
            using (RegistryKey b = RegistryKey.OpenBaseKey(ruche, RegistryView.Registry64))
            using (RegistryKey k = b.CreateSubKey(Approuves + approuve))
                k.SetValue(Nom, v, RegistryValueKind.Binary);
            Actif = actif;
        }
    }
}
