// Moteur de PlaceNette : parcours du disque, recherche des fichiers inutiles, suppression.
// Écrit en C# 5 pour être compilé par le csc.exe déjà présent dans Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace PlaceNette
{
    /// <summary>État partagé entre le travail en arrière-plan et la fenêtre.</summary>
    public class Suivi
    {
        public volatile bool Annule;
        public volatile string Texte = "";
    }

    public static class Natif
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct Trouve
        {
            public uint Attributs;
            public uint CreationBas, CreationHaut;
            public uint AccesBas, AccesHaut;
            public uint EcritureBas, EcritureHaut;
            public uint TailleHaut, TailleBas;
            public uint Etiquette, Reserve1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Nom;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string NomCourt;

            public long Taille { get { return ((long)TailleHaut << 32) | TailleBas; } }
            public long Creation { get { return ((long)CreationHaut << 32) | CreationBas; } }
            public long Acces { get { return ((long)AccesHaut << 32) | AccesBas; } }
            public long Ecriture { get { return ((long)EcritureHaut << 32) | EcritureBas; } }
            public bool EstDossier { get { return (Attributs & 0x10) != 0; } }

            /// <summary>Lien symbolique ou jonction : ne jamais le suivre.</summary>
            public bool EstLien
            {
                get { return (Attributs & 0x400) != 0 && (Etiquette == 0xA000000C || Etiquette == 0xA0000003); }
            }

            /// <summary>Fichier OneDrive (ou autre) qui n'est que dans le cloud.</summary>
            public bool EstDansLeCloud { get { return (Attributs & (0x1000 | 0x400000)) != 0; } }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string chemin, int niveau, out Trouve t, int op, IntPtr filtre, int drapeaux);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool FindNextFileW(IntPtr h, out Trouve t);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFileW(string chemin);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool RemoveDirectoryW(string chemin);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetFileAttributesW(string chemin, uint attributs);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetFileAttributesW(string chemin);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetCompressedFileSizeW(string chemin, out uint haut);
        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint d, IntPtr jeton, out IntPtr chemin);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Op64
        {
            public IntPtr hwnd; public uint fonc; public string de; public string vers; public ushort drapeaux;
            public int annule; public IntPtr noms; public string titre;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        struct Op32
        {
            public IntPtr hwnd; public uint fonc; public string de; public string vers; public ushort drapeaux;
            public int annule; public IntPtr noms; public string titre;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        static extern int Operation64(ref Op64 op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        static extern int Operation32(ref Op32 op);

        [StructLayout(LayoutKind.Sequential)]
        struct InfoCorbeille64 { public int cb; public long taille; public long nombre; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct InfoCorbeille32 { public int cb; public long taille; public long nombre; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        static extern int TailleCorbeille64(string racine, ref InfoCorbeille64 i);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        static extern int TailleCorbeille32(string racine, ref InfoCorbeille32 i);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBinW(IntPtr hwnd, string racine, uint drapeaux);

        public static string Long(string chemin)
        {
            if (chemin.StartsWith(@"\\")) return chemin;
            return @"\\?\" + chemin;
        }

        public delegate void Visite(ref Trouve t);

        /// <summary>Liste un dossier. Renvoie false s'il est inaccessible.</summary>
        public static bool Lister(string dossier, Visite visite)
        {
            Trouve t;
            // Niveau 1 = sans nom court, drapeau 2 = lecture par gros blocs : moins d'accès disque.
            IntPtr h = FindFirstFileExW(Long(Path.Combine(dossier, "*")), 1, out t, 0, IntPtr.Zero, 2);
            if (h == new IntPtr(-1)) return false;
            try
            {
                do
                {
                    if (t.Nom == "." || t.Nom == "..") continue;
                    visite(ref t);
                } while (FindNextFileW(h, out t));
            }
            finally { FindClose(h); }
            return true;
        }

        public static long TailleReelle(string dossier, ref Trouve t)
        {
            if (t.EstDansLeCloud) return 0;
            if ((t.Attributs & (0x200 | 0x800)) == 0) return t.Taille;
            uint haut;
            uint bas = GetCompressedFileSizeW(Long(Path.Combine(dossier, t.Nom)), out haut);
            if (bas == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0) return t.Taille;
            return ((long)haut << 32) | bas;
        }

        public static uint Attributs(string chemin) { return GetFileAttributesW(Long(chemin)); }

        public static bool Existe(string chemin) { return Attributs(chemin) != 0xFFFFFFFF; }

        public static bool SupprimerFichier(string chemin)
        {
            string l = Long(chemin);
            if (DeleteFileW(l)) return true;
            if (Marshal.GetLastWin32Error() != 5) return false;
            uint a = GetFileAttributesW(l);
            if (a == 0xFFFFFFFF || (a & 1) == 0) return false;
            SetFileAttributesW(l, a & ~1u);
            if (DeleteFileW(l)) return true;
            SetFileAttributesW(l, a);
            return false;
        }

        /// <summary>Ne supprime le dossier que s'il est vide.</summary>
        public static bool SupprimerDossierVide(string chemin) { return RemoveDirectoryW(Long(chemin)); }

        /// <summary>
        /// Envoie à la Corbeille. Windows prévient lui-même si un élément ne peut pas y aller
        /// et serait supprimé définitivement.
        /// </summary>
        public static void VersCorbeille(IntPtr fenetre, IList<string> chemins)
        {
            if (chemins.Count == 0) return;
            StringBuilder s = new StringBuilder();
            foreach (string c in chemins) s.Append(c).Append('\0');
            s.Append('\0');
            // ALLOWUNDO | NOCONFIRMATION | WANTNUKEWARNING
            const ushort d = 0x40 | 0x10 | 0x4000;
            if (IntPtr.Size == 8)
            {
                Op64 o = new Op64(); o.hwnd = fenetre; o.fonc = 3; o.de = s.ToString(); o.drapeaux = d;
                Operation64(ref o);
            }
            else
            {
                Op32 o = new Op32(); o.hwnd = fenetre; o.fonc = 3; o.de = s.ToString(); o.drapeaux = d;
                Operation32(ref o);
            }
        }

        public static void TailleCorbeille(out long taille, out long nombre)
        {
            taille = 0; nombre = 0;
            if (IntPtr.Size == 8)
            {
                InfoCorbeille64 i = new InfoCorbeille64(); i.cb = Marshal.SizeOf(i);
                if (TailleCorbeille64(null, ref i) == 0) { taille = i.taille; nombre = i.nombre; }
            }
            else
            {
                InfoCorbeille32 i = new InfoCorbeille32(); i.cb = Marshal.SizeOf(i);
                if (TailleCorbeille32(null, ref i) == 0) { taille = i.taille; nombre = i.nombre; }
            }
        }

        public static bool ViderCorbeille() { return SHEmptyRecycleBinW(IntPtr.Zero, null, 7) == 0; }

        public static string DossierConnu(string guid)
        {
            IntPtr p;
            if (SHGetKnownFolderPath(new Guid(guid), 0x4000, IntPtr.Zero, out p) != 0) return null;
            string s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }

        public static bool EstAdmin()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    /// <summary>Emplacements utilisés. Modifiables pour que les tests n'approchent pas des vrais fichiers.</summary>
    public static class Lieux
    {
        public static string Temp = Path.GetTempPath().TrimEnd('\\');
        public static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static string Itinerant = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        public static string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        public static string Commun = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        public static string Profil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string Telechargements =
            Natif.DossierConnu("374DE290-123F-4565-9164-39C4925E467B") ?? Path.Combine(Profil, "Downloads");
    }

    public static class Format
    {
        public static string Taille(long o)
        {
            if (o < 1024) return o + " o";
            double v = o; int i = 0;
            string[] u = { "o", "Ko", "Mo", "Go", "To" };
            while (v >= 1024 && i < 4) { v /= 1024; i++; }
            return v.ToString(v >= 100 || i == 1 ? "0" : "0.0") + " " + u[i];
        }

        public static string Anciennete(DateTime d)
        {
            int j = (int)(DateTime.Now - d).TotalDays;
            if (j <= 0) return "aujourd'hui";
            if (j == 1) return "hier";
            if (j < 60) return "il y a " + j + " jours";
            if (j < 730) return "il y a " + (j / 30) + " mois";
            return "il y a " + (j / 365) + " ans";
        }
    }

    /// <summary>Empêche de jeter ce qui ferait tomber Windows, un programme ou tout un dossier personnel.</summary>
    public static class Protection
    {
        static List<string> zones, reperes;
        static readonly string[] Jeux = { "steamapps", "SteamLibrary", "XboxGames", "Epic Games", "Riot Games" };

        static void Preparer()
        {
            if (zones != null) return;
            List<string> z = new List<string>(), r = new List<string>();
            Ajouter(z, Lieux.Windows);
            Ajouter(z, Environment.GetEnvironmentVariable("ProgramFiles"));
            Ajouter(z, Environment.GetEnvironmentVariable("ProgramW6432"));
            Ajouter(z, Environment.GetEnvironmentVariable("ProgramFiles(x86)"));
            Ajouter(z, Lieux.Commun);
            Ajouter(z, Path.Combine(Lieux.Profil, "AppData"));
            Ajouter(z, System.Reflection.Assembly.GetExecutingAssembly().Location);

            Ajouter(r, Lieux.Profil);
            Ajouter(r, Lieux.Telechargements);
            Ajouter(r, Environment.GetEnvironmentVariable("PUBLIC"));
            Ajouter(r, Environment.GetEnvironmentVariable("OneDrive"));
            foreach (Environment.SpecialFolder f in new[] {
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic,
                Environment.SpecialFolder.MyVideos })
                Ajouter(r, Environment.GetFolderPath(f));
            reperes = r; zones = z;
        }

        static void Ajouter(List<string> l, string c)
        {
            if (!string.IsNullOrEmpty(c)) l.Add(c.TrimEnd('\\'));
        }

        public static bool Dans(string chemin, string parent)
        {
            return chemin.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
                   chemin.StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Renvoie la raison du refus, ou null si l'élément peut aller à la Corbeille.</summary>
        public static string Raison(string chemin)
        {
            Preparer();
            string c = chemin.TrimEnd('\\');
            if (c.Length <= 2) return "C'est un disque entier.";
            foreach (string z in zones)
                if (Dans(c, z) || Dans(z, c))
                    return "Cet élément appartient à Windows ou à un programme. Pour enlever un programme, allez dans « Programmes ».";
            foreach (string r in reperes)
                if (Dans(r, c)) return "C'est un dossier personnel principal. Ouvrez-le pour choisir ce qu'il contient.";

            foreach (string s in c.Split('\\'))
                foreach (string j in Jeux)
                    if (s.Equals(j, StringComparison.OrdinalIgnoreCase))
                        return "Ce sont des jeux. Pour en enlever un, allez dans « Programmes ».";

            string racine = Path.GetPathRoot(c);
            string reste = c.Substring(racine.Length);
            int i = reste.IndexOf('\\');
            string premier = (i < 0 ? reste : reste.Substring(0, i)).ToLowerInvariant();
            if (premier.StartsWith("$") || premier == "system volume information" || premier == "recovery" ||
                premier == "boot" || premier == "efi" || premier == "windows" || premier == "windows.old" ||
                premier == "documents and settings" || premier == "bootmgr" || (i < 0 && premier.EndsWith(".sys")))
                return "Cet élément est géré par Windows.";
            uint a = Natif.Attributs(c);
            if (a != 0xFFFFFFFF && (a & 0x4) != 0) return "Ce fichier est marqué « système » par Windows.";
            return null;
        }

        public static bool SynchroniseOneDrive(string chemin)
        {
            string o = Environment.GetEnvironmentVariable("OneDrive");
            return !string.IsNullOrEmpty(o) && Dans(chemin, o);
        }
    }

    /// <summary>Traduit les noms techniques en mots de tous les jours.</summary>
    public static class Explication
    {
        static readonly Dictionary<string, string> Noms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Users", "Utilisateurs" }, { "Program Files", "Programmes" }, { "Program Files (x86)", "Programmes (suite)" },
            { "ProgramData", "Données des programmes" }, { "$Recycle.Bin", "Corbeille" }, { "Downloads", "Téléchargements" },
            { "Desktop", "Bureau" }, { "Pictures", "Images" }, { "Videos", "Vidéos" }, { "Music", "Musique" },
            { "AppData", "Réglages des programmes" }, { "pagefile.sys", "Mémoire de secours" }, { "swapfile.sys", "Mémoire de secours (suite)" },
            { "hiberfil.sys", "Mise en veille" } };

        static readonly Dictionary<string, string> Details = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Users", "Vos documents, photos et téléchargements" },
            { "Program Files", "Programmes et jeux installés" }, { "Program Files (x86)", "Programmes et jeux installés" },
            { "ProgramData", "Utile à vos programmes, ne pas toucher" }, { "Windows", "Fait marcher votre PC, ne pas toucher" },
            { "$Recycle.Bin", "Ce que vous avez jeté. À vider dans « Nettoyer »" },
            { "pagefile.sys", "Géré par Windows, ne pas toucher" }, { "swapfile.sys", "Géré par Windows, ne pas toucher" },
            { "hiberfil.sys", "Géré par Windows, ne pas toucher" }, { "AppData", "Utile à vos programmes, ne pas toucher" },
            { "Downloads", "Ce que vous avez téléchargé" }, { "Desktop", "Ce qui est posé sur votre Bureau" },
            { "Documents", "Vos documents" }, { "Pictures", "Vos photos et images" }, { "Videos", "Vos vidéos" }, { "Music", "Votre musique" },
            { "Riot Games", "Jeux installés" }, { "steamapps", "Jeux Steam installés" }, { "SteamLibrary", "Jeux Steam installés" },
            { "Epic Games", "Jeux installés" }, { "XboxGames", "Jeux installés" } };

        public static string Nom(string chemin)
        {
            string n = Path.GetFileName(chemin), r;
            return Connu(chemin) && Noms.TryGetValue(n, out r) ? r : n;
        }

        public static string Detail(string chemin, bool dossier)
        {
            string n = Path.GetFileName(chemin), r;
            if (Connu(chemin) && Details.TryGetValue(n, out r)) return r;
            if (dossier && chemin.Equals(Lieux.Profil, StringComparison.OrdinalIgnoreCase)) return "Vos fichiers personnels";
            string parent = Path.GetFileName(Path.GetDirectoryName(chemin) ?? "");
            if (dossier && parent.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase)) return "Programme ou jeu installé";
            if (Protection.Raison(chemin) != null) return "Protégé, ne pas toucher";
            return dossier ? "Dossier" : Type(n);
        }

        // « Windows » ou « Users » ne veulent dire cela qu'à la racine du disque, « Downloads » que dans le profil.
        static bool Connu(string chemin)
        {
            string p = Path.GetDirectoryName(chemin);
            return p == null || p.Length <= 3 || p.Equals(Lieux.Profil, StringComparison.OrdinalIgnoreCase) ||
                   p.EndsWith(@"\Steam", StringComparison.OrdinalIgnoreCase) || p.StartsWith(@"C:\Program Files", StringComparison.OrdinalIgnoreCase) && p.IndexOf('\\', 3) < 0;
        }

        public static string Type(string nom)
        {
            string e = Path.GetExtension(nom).ToLowerInvariant();
            if (e == "") return "Fichier";
            string x = e + ".";
            if (".mp4.mkv.avi.mov.webm.wmv.m4v.".Contains(x)) return "Vidéo";
            if (".jpg.jpeg.png.gif.bmp.heic.webp.tif.tiff.raw.dng.psd.".Contains(x)) return "Image";
            if (".mp3.wav.flac.m4a.ogg.aac.wma.".Contains(x)) return "Musique ou son";
            if (".zip.rar.7z.gz.tar.".Contains(x)) return "Dossier compressé";
            if (".exe.msi.msix.jar.".Contains(x)) return "Programme";
            if (".iso.img.vhd.vhdx.vmdk.vdi.".Contains(x)) return "Copie de disque";
            if (".pdf.doc.docx.odt.txt.xls.xlsx.ods.csv.ppt.pptx.odp.".Contains(x)) return "Document";
            return "Fichier " + e.Substring(1).ToUpperInvariant();
        }
    }

    // ------------------------------------------------------------------ Analyse du disque

    public class Noeud
    {
        public string Nom;
        public long Taille;
        public Noeud Parent;
        public List<Noeud> Enfants;

        public string Chemin
        {
            get { return Parent == null ? Nom : Path.Combine(Parent.Chemin, Nom); }
        }
    }

    public class Fichier
    {
        public string Chemin;
        public long Taille;
        public DateTime Usage, Modif;
    }

    /// <summary>Garde seulement les N plus gros fichiers : la mémoire reste constante.</summary>
    public class PlusGros
    {
        readonly int max;
        readonly List<Fichier> tas = new List<Fichier>();
        public PlusGros(int n) { max = n; }
        public bool Accepte(long taille) { return tas.Count < max || taille > tas[0].Taille; }

        public void Ajouter(Fichier f)
        {
            if (tas.Count < max)
            {
                tas.Add(f);
                int i = tas.Count - 1;
                while (i > 0 && tas[(i - 1) / 2].Taille > tas[i].Taille) { Echanger(i, (i - 1) / 2); i = (i - 1) / 2; }
                return;
            }
            if (f.Taille <= tas[0].Taille) return;
            tas[0] = f;
            int k = 0;
            while (true)
            {
                int g = 2 * k + 1, m = k;
                if (g < tas.Count && tas[g].Taille < tas[m].Taille) m = g;
                if (g + 1 < tas.Count && tas[g + 1].Taille < tas[m].Taille) m = g + 1;
                if (m == k) return;
                Echanger(k, m); k = m;
            }
        }

        void Echanger(int a, int b) { Fichier t = tas[a]; tas[a] = tas[b]; tas[b] = t; }

        public List<Fichier> Trier()
        {
            List<Fichier> l = new List<Fichier>(tas);
            l.Sort(delegate(Fichier a, Fichier b) { return b.Taille.CompareTo(a.Taille); });
            return l;
        }
    }

    /// <summary>Un seul passage sur le disque alimente les dossiers, les gros fichiers et les fichiers oubliés.</summary>
    public class AnalyseDisque
    {
        const long SeuilDossier = 1024 * 1024;       // en dessous, le dossier est regroupé dans « petits éléments »
        const long SeuilOublie = 1024 * 1024;

        public Noeud Racine;
        public List<Fichier> Gros, Oublies;
        public long NbFichiers;
        public int Refuses;
        /// <summary>
        /// Faux quand un antivirus ou une sauvegarde a relu presque tous les fichiers : la date de
        /// dernier accès ne dit alors plus rien, et on se fie à la date de modification.
        /// </summary>
        public bool AccesFiable;
        int nbAnciens, nbAnciensRelus;

        readonly PlusGros gros = new PlusGros(300), nonOuverts = new PlusGros(2000), nonModifies = new PlusGros(2000);
        readonly long limite = DateTime.UtcNow.AddDays(-90).ToFileTimeUtc(), recent = DateTime.UtcNow.AddDays(-14).ToFileTimeUtc();
        Suivi suivi;

        // Dossiers de programmes ou de jeux : leurs fichiers paraissent vieux mais servent encore.
        static readonly HashSet<string> Exclus = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "AppData", "Windows", "Windows.old", "Program Files", "Program Files (x86)", "ProgramData", "$Recycle.Bin",
            "System Volume Information", "Recovery", "steamapps", "SteamLibrary", "XboxGames", "Epic Games",
            "Riot Games", "node_modules", "WindowsApps" };

        public static AnalyseDisque Lancer(string racine, Suivi s)
        {
            AnalyseDisque a = new AnalyseDisque();
            a.suivi = s;
            a.Racine = new Noeud();
            a.Racine.Nom = racine;
            a.Parcourir(a.Racine, racine, true);
            a.Gros = a.gros.Trier();
            a.AccesFiable = a.nbAnciens < 20 || a.nbAnciensRelus * 2 < a.nbAnciens;
            a.Oublies = (a.AccesFiable ? a.nonOuverts : a.nonModifies).Trier();
            if (!a.AccesFiable)
            {
                foreach (Fichier f in a.Gros) f.Usage = f.Modif;
                foreach (Fichier f in a.Oublies) f.Usage = f.Modif;
            }
            return a;
        }

        void Parcourir(Noeud n, string chemin, bool personnel)
        {
            if (suivi.Annule) return;
            suivi.Texte = "Recherche en cours… " + NbFichiers.ToString("N0") + " fichiers vus. Vous pouvez continuer à utiliser votre PC.";
            List<string> sous = null;
            long total = 0;
            bool corbeille = chemin.IndexOf(@"\$Recycle.Bin", StringComparison.OrdinalIgnoreCase) >= 0;
            bool ok = Natif.Lister(chemin, delegate(ref Natif.Trouve t)
            {
                if (t.EstLien) return;
                if (t.EstDossier)
                {
                    if (sous == null) sous = new List<string>();
                    sous.Add(t.Nom);
                    return;
                }
                NbFichiers++;
                long taille = Natif.TailleReelle(chemin, ref t);
                total += taille;
                if (taille < SeuilOublie || corbeille) return;
                bool g = personnel && (t.Attributs & 0x4) == 0 && gros.Accepte(taille);
                long modif = Math.Max(t.Ecriture, t.Creation), u = Math.Max(t.Acces, modif);
                bool ancien = personnel && modif < limite && (t.Attributs & 0x4) == 0;
                if (ancien) { nbAnciens++; if (t.Acces > recent) nbAnciensRelus++; }
                bool o = ancien && u < limite && nonOuverts.Accepte(taille), m = ancien && nonModifies.Accepte(taille);
                if (!g && !o && !m) return;
                Fichier f = new Fichier();
                f.Chemin = Path.Combine(chemin, t.Nom);
                f.Taille = taille;
                f.Usage = DepuisFichier(u);
                f.Modif = DepuisFichier(modif);
                if (g) gros.Ajouter(f);
                if (o) nonOuverts.Ajouter(f);
                if (m) nonModifies.Ajouter(f);
            });
            if (!ok) Refuses++;
            if (sous != null)
                foreach (string nom in sous)
                {
                    Noeud e = new Noeud();
                    e.Nom = nom; e.Parent = n;
                    Parcourir(e, Path.Combine(chemin, nom), personnel && !Exclus.Contains(nom) && nom[0] != '.');
                    total += e.Taille;
                    if (e.Taille < SeuilDossier) continue;
                    if (n.Enfants == null) n.Enfants = new List<Noeud>(4);
                    n.Enfants.Add(e);
                }
            n.Taille = total;
        }

        public static DateTime DepuisFichier(long t)
        {
            try { return DateTime.FromFileTime(t); } catch { return DateTime.Now; }
        }
    }

    // ------------------------------------------------------------------ Nettoyage

    public class Element
    {
        public string Chemin;
        public long Taille;
        public bool Dossier;
        public string Processus;     // ne pas toucher si ce programme est ouvert
    }

    public class Categorie
    {
        public string Nom, Description, Note = "";
        public bool Coche, Admin, VersCorbeille, EstCorbeille;
        public List<Element> Elements = new List<Element>();
        public long Taille;
        public int Nombre;
        public Action<Categorie, Suivi> Chercher;

        public void Ajouter(string chemin, long taille, string processus)
        {
            Element e = new Element();
            e.Chemin = chemin; e.Taille = taille; e.Processus = processus;
            Elements.Add(e);
            Taille += taille; Nombre++;
        }
    }

    public class Bilan
    {
        public long Libere;
        public int Supprimes, Ignores;
    }

    public static class Nettoyage
    {
        static readonly TimeSpan DeuxJours = TimeSpan.FromDays(2);

        public static List<Categorie> Categories()
        {
            List<Categorie> l = new List<Categorie>();
            l.Add(Creer("Fichiers provisoires", "Créés par vos programmes, qui n'en ont plus besoin.", true, false, false,
                delegate(Categorie c, Suivi s)
                {
                    // Un PC mal réglé peut avoir TEMP = « D:\ » : on refuse tout dossier qui n'en porte pas le nom.
                    string n = Path.GetFileName(Lieux.Temp).ToLowerInvariant();
                    if (n.Contains("temp") || n.Contains("tmp")) Vieux(c, s, Lieux.Temp, DeuxJours, null);
                    else c.Note = "Dossier temporaire inhabituel, ignoré par sécurité";
                }));
            l.Add(Creer("Téléchargements interrompus", "Jamais terminés, donc inutilisables.", true, false, false, Interrompus));
            l.Add(Creer("Traces des sites visités", "Vos mots de passe et vos favoris sont conservés.", true, false, false, Navigateurs));
            l.Add(Creer("Rapports de plantage", "Notes prises quand un programme plante.", true, false, false,
                delegate(Categorie c, Suivi s)
                {
                    Vieux(c, s, Path.Combine(Lieux.Local, "CrashDumps"), DeuxJours, null);
                    Vieux(c, s, Path.Combine(Lieux.Local, @"Microsoft\Windows\WER"), DeuxJours, null);
                }));
            l.Add(Creer("Téléchargements en double", "Le même fichier en plusieurs fois. Un exemplaire est gardé.", false, false, true, Doublons));
            l.Add(Creer("Dossiers compressés déjà ouverts", "Fichiers ZIP dont le contenu existe déjà à côté.", false, false, true, Archives));
            l.Add(Creer("Anciens installateurs", "Ils ont servi à installer un programme, il y a plus de 30 jours.", false, false, true, Installateurs));
            l.Add(Creer("Fichiers provisoires de Discord et autres", "Recréés tout seuls si besoin. Vos messages restent.", true, false, false, Applications));
            Categorie corb = Creer("Corbeille", "Ce que vous avez déjà jeté. Impossible à récupérer ensuite.", false, false, false,
                delegate(Categorie c, Suivi s)
                {
                    long t, n; Natif.TailleCorbeille(out t, out n);
                    c.Taille = t; c.Nombre = (int)Math.Min(n, int.MaxValue);
                });
            corb.EstCorbeille = true;
            l.Add(corb);
            l.Add(Creer("Fichiers temporaires de Windows", "Windows n'en a plus besoin.", true, true, false,
                delegate(Categorie c, Suivi s) { Vieux(c, s, Path.Combine(Lieux.Windows, "Temp"), DeuxJours, null); }));
            l.Add(Creer("Restes de mises à jour", "Fichiers qui ont servi à mettre Windows à jour.", false, true, false,
                delegate(Categorie c, Suivi s) { Vieux(c, s, Path.Combine(Lieux.Windows, @"SoftwareDistribution\Download"), TimeSpan.FromDays(10), null); }));
            l.Add(Creer("Rapports de plantage de Windows", "Notes prises quand Windows plante.", true, true, false,
                delegate(Categorie c, Suivi s)
                {
                    Vieux(c, s, Path.Combine(Lieux.Windows, "Minidump"), DeuxJours, null);
                    Vieux(c, s, Path.Combine(Lieux.Commun, @"Microsoft\Windows\WER\ReportArchive"), DeuxJours, null);
                    Vieux(c, s, Path.Combine(Lieux.Commun, @"Microsoft\Windows\WER\ReportQueue"), DeuxJours, null);
                }));
            return l;
        }

        static Categorie Creer(string nom, string desc, bool coche, bool admin, bool corbeille, Action<Categorie, Suivi> f)
        {
            Categorie c = new Categorie();
            c.Nom = nom; c.Description = desc; c.Coche = coche; c.Admin = admin; c.VersCorbeille = corbeille; c.Chercher = f;
            return c;
        }

        public static void Analyser(List<Categorie> cats, bool admin, Suivi s)
        {
            foreach (Categorie c in cats)
            {
                if (s.Annule) return;
                s.Texte = c.Nom;
                if (c.Admin && !admin) { c.Note = "À débloquer avec le bouton en bas à gauche"; continue; }
                try { c.Chercher(c, s); }
                catch (Exception e) { c.Note = "Analyse incomplète : " + e.Message; }
            }
        }

        /// <summary>Ajoute tout ce qui, sous « dossier », n'a été ni créé ni modifié depuis « age ».</summary>
        static void Vieux(Categorie c, Suivi s, string dossier, TimeSpan age, string processus)
        {
            uint a = Natif.Attributs(dossier);
            if (a == 0xFFFFFFFF || (a & 0x400) != 0) return;
            Descendre(c, s, dossier, DateTime.UtcNow.Subtract(age).ToFileTimeUtc(), processus);
        }

        static void Descendre(Categorie c, Suivi s, string dossier, long limite, string processus)
        {
            if (s.Annule) return;
            List<KeyValuePair<string, bool>> sous = null;
            Natif.Lister(dossier, delegate(ref Natif.Trouve t)
            {
                if ((t.Attributs & 0x400) != 0) return;   // aucun lien, même exotique, n'est suivi ni supprimé
                bool vieux = Math.Max(t.Creation, t.Ecriture) < limite;
                string p = Path.Combine(dossier, t.Nom);
                if (t.EstDossier)
                {
                    if (sous == null) sous = new List<KeyValuePair<string, bool>>();
                    sous.Add(new KeyValuePair<string, bool>(p, vieux));
                }
                else if (vieux) c.Ajouter(p, Natif.TailleReelle(dossier, ref t), processus);
            });
            if (sous == null) return;
            foreach (KeyValuePair<string, bool> d in sous)
            {
                Descendre(c, s, d.Key, limite, processus);
                if (!d.Value) continue;
                Element e = new Element();        // retiré ensuite seulement s'il est vide
                e.Chemin = d.Key; e.Dossier = true; e.Processus = processus;
                c.Elements.Add(e);
            }
        }

        public static bool EstOuvert(string processus)
        {
            Process[] p = Process.GetProcessesByName(processus);
            foreach (Process x in p) x.Dispose();
            return p.Length > 0;
        }

        static void Cache(Categorie c, Suivi s, string programme, string processus, params string[] dossiers)
        {
            bool present = false;
            foreach (string d in dossiers) if (Directory.Exists(d)) { present = true; break; }
            if (!present) return;
            if (EstOuvert(processus))
            {
                c.Note += (c.Note == "" ? "Pour gagner encore plus, fermez " : ", ") + programme;
                return;
            }
            foreach (string d in dossiers) Vieux(c, s, d, TimeSpan.Zero, processus);
        }

        static void Navigateurs(Categorie c, Suivi s)
        {
            Chromium(c, s, "Chrome", "chrome", Path.Combine(Lieux.Local, @"Google\Chrome\User Data"));
            Chromium(c, s, "Edge", "msedge", Path.Combine(Lieux.Local, @"Microsoft\Edge\User Data"));
            Chromium(c, s, "Brave", "brave", Path.Combine(Lieux.Local, @"BraveSoftware\Brave-Browser\User Data"));
            Chromium(c, s, "Vivaldi", "vivaldi", Path.Combine(Lieux.Local, @"Vivaldi\User Data"));
            Chromium(c, s, "Opera", "opera", Path.Combine(Lieux.Local, @"Opera Software"));
            string ff = Path.Combine(Lieux.Local, @"Mozilla\Firefox\Profiles");
            if (Directory.Exists(ff))
            {
                List<string> l = new List<string>();
                foreach (string p in Directory.GetDirectories(ff)) l.Add(Path.Combine(p, "cache2"));
                Cache(c, s, "Firefox", "firefox", l.ToArray());
            }
        }

        static void Chromium(Categorie c, Suivi s, string nom, string processus, string donnees)
        {
            if (!Directory.Exists(donnees)) return;
            List<string> l = new List<string>();
            foreach (string profil in Directory.GetDirectories(donnees))
            {
                CachesDe(l, profil);
                CachesDe(l, Path.Combine(profil, "Default"));   // Opera récent
            }
            Cache(c, s, nom, processus, l.ToArray());
        }

        static void CachesDe(List<string> l, string profil)
        {
            foreach (string n in new[] { "Cache", "Code Cache", "GPUCache" }) l.Add(Path.Combine(profil, n));
        }

        static void Applications(Categorie c, Suivi s)
        {
            List<string> l = new List<string>();
            CachesDe(l, Path.Combine(Lieux.Itinerant, "discord"));
            Cache(c, s, "Discord", "Discord", l.ToArray());
            l.Clear();
            CachesDe(l, Path.Combine(Lieux.Itinerant, "Code"));
            l.Add(Path.Combine(Lieux.Itinerant, @"Code\CachedData"));
            Cache(c, s, "VS Code", "Code", l.ToArray());
            Cache(c, s, "Node.js", "node", Path.Combine(Lieux.Local, @"npm-cache\_cacache"));
            Cache(c, s, "Python", "python", Path.Combine(Lieux.Local, @"pip\cache"));
        }

        static void Interrompus(Categorie c, Suivi s)
        {
            HashSet<string> ext = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                ".crdownload", ".part", ".partial", ".opdownload", ".download" };
            foreach (FileInfo f in Telecharges(DeuxJours))
                if (ext.Contains(f.Extension)) c.Ajouter(f.FullName, f.Length, null);
        }

        static IEnumerable<FileInfo> Telecharges(TimeSpan age)
        {
            DirectoryInfo d = new DirectoryInfo(Lieux.Telechargements);
            if (!d.Exists) yield break;
            DateTime limite = DateTime.UtcNow - age;
            foreach (FileInfo f in d.GetFiles())
            {
                // Ignore les fichiers système et ceux qui ne sont que dans le cloud.
                if (((int)f.Attributes & (0x4 | 0x1000 | 0x400000)) != 0) continue;
                if (f.LastWriteTimeUtc < limite && f.CreationTimeUtc < limite) yield return f;
            }
        }

        static void Installateurs(Categorie c, Suivi s)
        {
            foreach (FileInfo f in Telecharges(TimeSpan.FromDays(30)))
            {
                string e = f.Extension.ToLowerInvariant();
                if (e != ".exe" && e != ".msi" && e != ".msix") continue;
                if (Protection.Raison(f.FullName) == null) c.Ajouter(f.FullName, f.Length, null);
            }
        }

        static void Archives(Categorie c, Suivi s)
        {
            foreach (FileInfo f in Telecharges(DeuxJours))
            {
                string e = f.Extension.ToLowerInvariant();
                if (e != ".zip" && e != ".rar" && e != ".7z") continue;
                string d = Path.Combine(f.DirectoryName, Path.GetFileNameWithoutExtension(f.Name));
                if (Directory.Exists(d) && Directory.GetFileSystemEntries(d).Length > 0) c.Ajouter(f.FullName, f.Length, null);
            }
        }

        static void Doublons(Categorie c, Suivi s)
        {
            // « photo (1).jpg » n'est retenu que si « photo.jpg » existe avec exactement le même contenu.
            Regex r = new Regex(@"^(.+?) ?\(\d+\)$");
            foreach (FileInfo f in Telecharges(TimeSpan.Zero))
            {
                if (s.Annule) return;
                Match m = r.Match(Path.GetFileNameWithoutExtension(f.Name));
                if (!m.Success || f.Length == 0) continue;
                FileInfo o = new FileInfo(Path.Combine(f.DirectoryName, m.Groups[1].Value + f.Extension));
                if (!o.Exists || o.Length != f.Length) continue;
                if (((int)o.Attributes & (0x1000 | 0x400000)) != 0) continue;
                try { if (MemeContenu(o.FullName, f.FullName, s)) c.Ajouter(f.FullName, f.Length, null); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        static bool MemeContenu(string a, string b, Suivi s)
        {
            byte[] x = new byte[65536], y = new byte[65536];
            using (FileStream f = File.OpenRead(a))
            using (FileStream g = File.OpenRead(b))
                while (true)
                {
                    if (s.Annule) return false;
                    int n = Lire(f, x), m = Lire(g, y);
                    if (n != m) return false;
                    if (n == 0) return true;
                    for (int i = 0; i < n; i++) if (x[i] != y[i]) return false;
                }
        }

        static int Lire(Stream f, byte[] t)
        {
            int total = 0, n;
            while (total < t.Length && (n = f.Read(t, total, t.Length - total)) > 0) total += n;
            return total;
        }

        public static Bilan Nettoyer(IEnumerable<Categorie> cats, IntPtr fenetre, Suivi s)
        {
            Bilan b = new Bilan();
            Dictionary<string, bool> ouverts = new Dictionary<string, bool>();
            foreach (Categorie c in cats)
            {
                if (s.Annule) break;
                s.Texte = "Nettoyage : " + c.Nom;
                if (c.EstCorbeille)
                {
                    if (c.Nombre == 0) continue;
                    if (Natif.ViderCorbeille()) { b.Libere += c.Taille; b.Supprimes += c.Nombre; }
                    else b.Ignores += c.Nombre;
                    continue;
                }
                if (c.VersCorbeille)
                {
                    List<string> l = new List<string>();
                    foreach (Element e in c.Elements) if (Natif.Existe(e.Chemin)) l.Add(e.Chemin);
                    Natif.VersCorbeille(fenetre, l);
                    foreach (Element e in c.Elements)
                        if (Natif.Existe(e.Chemin)) b.Ignores++; else { b.Supprimes++; b.Libere += e.Taille; }
                    continue;
                }
                foreach (Element e in c.Elements)
                {
                    if (s.Annule) break;
                    if (e.Processus != null)
                    {
                        bool o;
                        if (!ouverts.TryGetValue(e.Processus, out o)) ouverts[e.Processus] = o = EstOuvert(e.Processus);
                        if (o) { if (!e.Dossier) b.Ignores++; continue; }
                    }
                    if (e.Dossier) Natif.SupprimerDossierVide(e.Chemin);
                    else if (Natif.SupprimerFichier(e.Chemin)) { b.Supprimes++; b.Libere += e.Taille; }
                    else b.Ignores++;
                }
            }
            return b;
        }
    }
}
