// Interface de PlaceNette (Windows Forms : contrôles natifs, aucun moteur web embarqué).
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("PlaceNette")]
[assembly: AssemblyProduct("PlaceNette")]
[assembly: AssemblyDescription("Nettoyeur de PC léger")]

namespace PlaceNette
{
    static class Programme0
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Fenetre());
        }
    }

    static class Theme
    {
        public static readonly Color Barre = Color.FromArgb(24, 38, 48), BarreActive = Color.FromArgb(43, 63, 77),
            Accent = Color.FromArgb(0, 122, 108), Fond = Color.White, Texte = Color.FromArgb(28, 36, 42),
            Discret = Color.FromArgb(95, 107, 115), Rail = Color.FromArgb(226, 232, 235), Alerte = Color.FromArgb(190, 70, 30);
        public static float Echelle = 1;
        public static int S(int n) { return (int)Math.Round(n * Echelle); }
    }

    class Ligne : ListViewItem
    {
        public IComparable[] Cles;
        public double Part = -1;
        public Ligne(object tag, IComparable[] cles, params string[] textes) : base(textes) { Tag = tag; Cles = cles; }
    }

    class Liste : ListView
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr h, string a, string b);

        int tri = -1; bool inverse;
        readonly int[] poids;
        public int ColonneBarre = -1;

        /// <param name="colonnes">« Titre|largeur » ; la largeur 0 prend la place restante, « &gt; » aligne à droite.</param>
        public Liste(params string[] colonnes)
        {
            View = View.Details; FullRowSelect = true; HideSelection = false; BorderStyle = BorderStyle.None;
            Dock = DockStyle.Fill; DoubleBuffered = true; ShowItemToolTips = true;
            HeaderStyle = ColumnHeaderStyle.Clickable;
            poids = new int[colonnes.Length];
            for (int i = 0; i < colonnes.Length; i++)
            {
                string[] p = colonnes[i].Split('|');
                poids[i] = int.Parse(p[1].TrimEnd('>'));
                Columns.Add(p[0], Theme.S(Math.Max(80, poids[i])), p[1].EndsWith(">") ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetWindowTheme(Handle, "explorer", null);
            Ajuster();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) Ajuster(); }

        void Ajuster()
        {
            int reste = ClientSize.Width - (Items.Count == 0 ? SystemInformation.VerticalScrollBarWidth : 0), libre = -1;
            for (int i = 0; i < poids.Length; i++) if (poids[i] == 0) libre = i; else reste -= Columns[i].Width;
            if (libre >= 0) Columns[libre].Width = Math.Max(Theme.S(140), reste - 2);
        }

        public void ActiverBarre(int colonne)
        {
            ColonneBarre = colonne; OwnerDraw = true;
            DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e) { e.DrawDefault = true; };
            DrawItem += delegate(object s, DrawListViewItemEventArgs e) { e.DrawDefault = false; };
            DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
            {
                Ligne l = (Ligne)e.Item;
                if (e.ColumnIndex != ColonneBarre || l.Part < 0) { e.DrawDefault = true; return; }
                Rectangle r = Rectangle.Inflate(e.Bounds, -Theme.S(8), -Theme.S(8));
                using (Brush b = new SolidBrush(Theme.Rail)) e.Graphics.FillRectangle(b, r);
                r.Width = Math.Max(1, (int)(r.Width * Math.Min(1, l.Part)));
                using (Brush b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, r);
            };
        }

        public void Remplir(List<Ligne> lignes)
        {
            BeginUpdate();
            ListViewItemSorter = null; tri = -1;
            Items.Clear();
            Items.AddRange(lignes.ToArray());
            EndUpdate();
            Ajuster();
        }

        protected override void OnColumnClick(ColumnClickEventArgs e)
        {
            base.OnColumnClick(e);
            if (Items.Count == 0 || ((Ligne)Items[0]).Cles == null || ((Ligne)Items[0]).Cles[e.Column] == null) return;
            inverse = tri == e.Column ? !inverse : !(((Ligne)Items[0]).Cles[e.Column] is string);
            tri = e.Column;
            ListViewItemSorter = new Trieur(tri, inverse);
        }

        class Trieur : IComparer
        {
            readonly int c, sens;
            public Trieur(int colonne, bool inv) { c = colonne; sens = inv ? -1 : 1; }
            public int Compare(object a, object b) { return sens * ((Ligne)a).Cles[c].CompareTo(((Ligne)b).Cles[c]); }
        }
    }

    /// <summary>Grand bouton de l'accueil : un titre et une phrase d'explication.</summary>
    class Carte : Button
    {
        readonly string titre, detail; readonly bool principale; bool survol;
        static readonly Font Gras = new Font("Segoe UI Semibold", 12.5f);
        public Carte(string t, string d, bool p)
        {
            titre = t; detail = d; principale = p; Text = t; AccessibleDescription = d;
            Dock = DockStyle.Fill; Margin = new Padding(0, 0, Theme.S(12), Theme.S(12)); Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { survol = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { survol = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color fond = principale ? (survol ? Color.FromArgb(0, 104, 92) : Theme.Accent) : (survol ? Color.FromArgb(228, 240, 238) : Color.FromArgb(243, 247, 247));
            e.Graphics.Clear(fond);
            Rectangle r = Rectangle.Inflate(ClientRectangle, -Theme.S(18), -Theme.S(12));
            TextRenderer.DrawText(e.Graphics, titre, Gras, r, principale ? Color.White : Theme.Texte, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            r.Y += Theme.S(28); r.Height -= Theme.S(28);
            TextRenderer.DrawText(e.Graphics, detail, Font, r, principale ? Color.White : Theme.Discret, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
        }
    }

    public class Fenetre : Form
    {
        readonly bool admin = Natif.EstAdmin();
        readonly Panel contenu = new Panel(), barre = new Panel(), pied = new Panel();
        readonly Label titre = new Label(), sousTitre = new Label(), etat = new Label();
        readonly ProgressBar progression = new ProgressBar();
        readonly Button annuler;
        readonly System.Windows.Forms.Timer horloge = new System.Windows.Forms.Timer();
        readonly List<Button> menu = new List<Button>();
        readonly Panel[] pages = new Panel[7];
        readonly Action[] ouvertures = new Action[7];
        Suivi enCours;

        const int Accueil = 0, Nettoyer = 1, Place = 2, Gros = 3, Anciens = 4, Progs = 5, Demarre = 6;
        static readonly string[] Onglets = { "Accueil", "Nettoyer", "Qui prend la place ?", "Gros fichiers", "Fichiers anciens", "Programmes", "Démarrage du PC" };
        static readonly string[] Titres = { "Bonjour ! Que voulez-vous faire ?", "Nettoyer mon PC", "Qu'est-ce qui prend de la place ?", "Mes plus gros fichiers",
            "Mes fichiers anciens", "Mes programmes et mes jeux", "Démarrer mon PC plus vite" };
        static readonly string[] Details = {
            "Rien n'est jamais supprimé sans vous demander d'abord.",
            "Cochez ce que vous voulez supprimer, puis cliquez sur « Supprimer ce qui est coché ».",
            "Double-cliquez sur une ligne pour voir ce qu'elle contient. La flèche ← revient en arrière.",
            "Vos photos, vidéos et téléchargements les plus lourds. Supprimez ceux dont vous n'avez plus besoin.",
            "Des fichiers que vous n'avez plus touchés depuis longtemps. En avez-vous encore besoin ?",
            "Désinstallez ceux que vous n'utilisez plus : c'est souvent là qu'on gagne le plus de place.",
            "Ces programmes s'ouvrent tout seuls quand le PC s'allume. Décochez ceux qui sont inutiles : ils ne seront pas supprimés." };

        // Chemin parcouru, pour la flèche de retour (page + dossier affiché).
        struct Etape { public int Page; public Noeud Dossier; }
        readonly Stack<Etape> histoire = new Stack<Etape>();
        readonly Button retour = new Button();
        int page = -1;

        public Fenetre()
        {
            using (Graphics g = CreateGraphics()) Theme.Echelle = g.DpiX / 96f;
            Text = "PlaceNette" + (admin ? " (administrateur)" : "");
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Theme.Fond; ForeColor = Theme.Texte;
            Rectangle ecran = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Theme.S(1060), ecran.Width), Math.Min(Theme.S(680), ecran.Height));
            MinimumSize = new Size(Math.Min(Theme.S(820), ecran.Width), Math.Min(Theme.S(500), ecran.Height));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }

            contenu.Dock = DockStyle.Fill;
            contenu.Padding = new Padding(Theme.S(24), 0, Theme.S(24), Theme.S(12));

            Panel tete = new Panel(); tete.Dock = DockStyle.Top; tete.Height = Theme.S(76);
            titre.Font = new Font("Segoe UI Semibold", 16f); titre.AutoSize = true; titre.Location = new Point(Theme.S(70), Theme.S(12)); titre.UseMnemonic = false;
            sousTitre.ForeColor = Theme.Discret; sousTitre.AutoEllipsis = true;
            sousTitre.SetBounds(Theme.S(73), Theme.S(46), 100, Theme.S(22));
            retour.Text = "←"; retour.AccessibleName = "Retour"; retour.Font = new Font("Segoe UI", 15f); retour.FlatStyle = FlatStyle.Flat;
            retour.FlatAppearance.BorderColor = Theme.Rail; retour.BackColor = Color.White; retour.ForeColor = Theme.Accent;
            retour.SetBounds(Theme.S(24), Theme.S(18), Theme.S(40), Theme.S(40)); retour.Click += delegate { Retour(); };
            new ToolTip().SetToolTip(retour, "Revenir à la page précédente");
            tete.Controls.Add(retour);
            tete.Controls.Add(titre); tete.Controls.Add(sousTitre);
            tete.Resize += delegate { sousTitre.Width = tete.Width - Theme.S(90); };

            pied.Dock = DockStyle.Bottom; pied.Height = Theme.S(38); pied.BackColor = Color.FromArgb(244, 247, 248);
            pied.Padding = new Padding(Theme.S(24), Theme.S(5), Theme.S(12), Theme.S(5));
            etat.Dock = DockStyle.Fill; etat.TextAlign = ContentAlignment.MiddleLeft; etat.AutoEllipsis = true; etat.ForeColor = Theme.Discret;
            progression.Dock = DockStyle.Right; progression.Width = Theme.S(120); progression.Style = ProgressBarStyle.Marquee; progression.Visible = false;
            annuler = Bouton("Arrêter", false); annuler.Dock = DockStyle.Right; annuler.Visible = false;
            annuler.Click += delegate { if (enCours != null) { enCours.Annule = true; annuler.Enabled = false; } };
            pied.Controls.Add(etat); pied.Controls.Add(progression); pied.Controls.Add(annuler);

            CreerMenu();
            Controls.Add(contenu); Controls.Add(tete); Controls.Add(pied); Controls.Add(barre);

            horloge.Interval = 250;
            horloge.Tick += delegate { if (enCours != null) etat.Text = enCours.Texte; };
            Aller(0);
            Shown += delegate
            {
                MiseAJour.Chercher(Application.ExecutablePath, delegate
                {
                    BeginInvoke((MethodInvoker)delegate { if (enCours == null) etat.Text = EtatDisques(); });
                });
            };
            FormClosed += delegate { if (!relance) MiseAJour.Installer(Application.ExecutablePath); };
        }

        bool relance;   // PlaceNette se rouvre en administrateur : la mise à jour attendra la prochaine fermeture

        // ---------------------------------------------------------------- Éléments communs

        void CreerMenu()
        {
            barre.Dock = DockStyle.Left; barre.Width = Theme.S(196); barre.BackColor = Theme.Barre;
            Label nom = new Label(); nom.Text = "PlaceNette"; nom.ForeColor = Color.White; nom.Font = new Font("Segoe UI Semibold", 14f);
            nom.SetBounds(Theme.S(16), Theme.S(16), Theme.S(170), Theme.S(34));
            barre.Controls.Add(nom);
            for (int i = 0; i < Onglets.Length; i++)
            {
                int n = i;
                Button b = BoutonMenu(Onglets[i]);
                b.SetBounds(0, Theme.S(68 + i * 42), barre.Width, Theme.S(42));
                b.Click += delegate { Naviguer(n); };
                barre.Controls.Add(b); menu.Add(b);
            }
            Button part = BoutonMenu("Mettre sur un autre PC");
            part.Dock = DockStyle.Bottom; part.Height = Theme.S(40); part.Click += delegate { Partager(); };
            barre.Controls.Add(part);
            if (!admin)
            {
                Button adm = BoutonMenu("Tout débloquer");
                adm.Dock = DockStyle.Bottom; adm.Height = Theme.S(40); adm.Click += delegate
                {
                    if (Demander("Certains fichiers de Windows ne peuvent être nettoyés qu'avec l'accord de l'administrateur du PC.\n\n" +
                        "PlaceNette va se rouvrir et Windows vous demandera votre accord. Continuer ?")) PasserAdmin();
                };
                barre.Controls.Add(adm);
            }
        }

        static Button BoutonMenu(string t)
        {
            Button b = new Button();
            b.Text = t; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0; b.ForeColor = Color.White; b.BackColor = Theme.Barre;
            b.FlatAppearance.MouseOverBackColor = Theme.BarreActive; b.TextAlign = ContentAlignment.MiddleLeft;
            b.Padding = new Padding(Theme.S(14), 0, 0, 0); b.UseMnemonic = false;
            return b;
        }

        static Button Bouton(string t, bool principal)
        {
            Button b = new Button();
            b.Text = t; b.AutoSize = true; b.AutoSizeMode = AutoSizeMode.GrowAndShrink; b.FlatStyle = FlatStyle.Flat; b.UseMnemonic = false;
            b.Padding = new Padding(Theme.S(8), Theme.S(2), Theme.S(8), Theme.S(2)); b.Margin = new Padding(0, 0, Theme.S(8), 0);
            b.BackColor = principal ? Theme.Accent : Color.White; b.ForeColor = principal ? Color.White : Theme.Texte;
            b.FlatAppearance.BorderColor = principal ? Theme.Accent : Color.FromArgb(180, 190, 196);
            if (principal) b.EnabledChanged += delegate
            {
                b.BackColor = b.Enabled ? Theme.Accent : Theme.Rail;
                b.FlatAppearance.BorderColor = b.BackColor;
            };
            return b;
        }

        static FlowLayoutPanel Outils(params Control[] c)
        {
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.Dock = DockStyle.Top; f.AutoSize = true; f.Padding = new Padding(0, 0, 0, Theme.S(10));
            foreach (Control x in c)
            {
                if (x is Label || x is ComboBox) { x.Margin = new Padding(0, Theme.S(5), Theme.S(8), 0); }
                f.Controls.Add(x);
            }
            return f;
        }

        static Label Texte(string t) { Label l = new Label(); l.Text = t; l.AutoSize = true; return l; }

        /// <summary>Va sur une page en retenant l'endroit actuel pour la flèche de retour.</summary>
        void Naviguer(int i)
        {
            if (i == page && (i != Place || courant == null || courant.Parent == null)) return;
            Memoriser();
            if (i == page) courant = analyse.Racine;
            Aller(i);
        }

        void Memoriser()
        {
            Etape e = new Etape(); e.Page = page; e.Dossier = page == Place ? courant : null;
            histoire.Push(e); retour.Enabled = true;
        }

        void Retour()
        {
            while (histoire.Count > 0)
            {
                Etape e = histoire.Pop();
                if (e.Dossier != null)
                {
                    Noeud r = e.Dossier; while (r.Parent != null) r = r.Parent;
                    // Dossier jeté entre-temps, ou issu d'une ancienne recherche : on remonte encore.
                    if (analyse == null || r != analyse.Racine || !Natif.Existe(e.Dossier.Chemin)) continue;
                    courant = e.Dossier;
                }
                Aller(e.Page);
                break;
            }
            retour.Enabled = histoire.Count > 0;
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == (Keys.Alt | Keys.Left)) { Retour(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void WndProc(ref Message m)
        {
            // Bouton « précédent » de la souris ou du clavier.
            if (m.Msg == 0x319 && (((long)m.LParam >> 16) & 0xFFF) == 1) { Retour(); m.Result = (IntPtr)1; return; }
            base.WndProc(ref m);
        }

        void Aller(int i)
        {
            page = i; retour.Enabled = histoire.Count > 0;
            if (pages[i] == null)
            {
                Panel p = new Panel(); p.Dock = DockStyle.Fill;
                pages[i] = p;
                if (i == Accueil) PageAccueil(p);
                else if (i == Nettoyer) PageNettoyage(p);
                else if (i == Place) PageDossiers(p);
                else if (i == Gros || i == Anciens) PageFichiers(p, i);
                else if (i == Progs) PageProgrammes(p);
                else PageDemarrage(p);
                contenu.Controls.Add(p);
            }
            for (int k = 0; k < menu.Count; k++)
            {
                menu[k].BackColor = k == i ? Theme.BarreActive : Theme.Barre;
                if (pages[k] != null) pages[k].Visible = k == i;
            }
            titre.Text = Titres[i]; sousTitre.Text = Details[i];
            if (enCours == null) etat.Text = EtatDisques();
            if (ouvertures[i] != null) ouvertures[i]();
        }

        static string EtatDisques()
        {
            List<string> l = new List<string>();
            foreach (DriveInfo d in Disques())
                l.Add("Disque " + d.Name.TrimEnd('\\') + " " + Format.Taille(d.AvailableFreeSpace) + " de libre sur " + Format.Taille(d.TotalSize));
            if (MiseAJour.Prete != null) l.Add("Nouvelle version " + MiseAJour.Prete + " prête : elle s'installera à la fermeture");
            return string.Join("     ", l.ToArray());
        }

        static List<DriveInfo> Disques()
        {
            List<DriveInfo> l = new List<DriveInfo>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try { if ((d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady && d.TotalSize > 0) l.Add(d); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            return l;
        }

        /// <summary>Un seul travail à la fois, en priorité basse pour ne pas gêner le reste du PC.</summary>
        void Travailler(Action<Suivi> travail, Action<bool> fin)
        {
            if (enCours != null) { Dire("Une recherche est déjà en cours. Attendez la fin ou cliquez sur « Arrêter » en bas."); return; }
            Suivi s = new Suivi(); enCours = s;
            progression.Visible = annuler.Visible = annuler.Enabled = true;
            horloge.Start();
            Thread t = new Thread((ThreadStart)delegate
            {
                Exception erreur = null;
                try { travail(s); } catch (Exception e) { erreur = e; }
                MethodInvoker suite = delegate
                {
                    enCours = null; horloge.Stop();
                    progression.Visible = annuler.Visible = false;
                    etat.Text = EtatDisques();
                    if (erreur != null) Dire("L'opération n'a pas pu se terminer : " + erreur.Message);
                    else
                    {
                        fin(s.Annule);
                        // Une page ouverte pendant ce travail peut maintenant se remplir.
                        if (!s.Annule && enCours == null && ouvertures[page] != null) ouvertures[page]();
                    }
                    GC.Collect();
                };
                try { BeginInvoke(suite); } catch (InvalidOperationException) { }
            }, 4 * 1024 * 1024);
            t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (enCours != null) enCours.Annule = true;
            base.OnFormClosing(e);
        }

        void Dire(string m) { MessageBox.Show(this, m, "PlaceNette", MessageBoxButtons.OK, MessageBoxIcon.Information); }

        bool Demander(string m)
        {
            return MessageBox.Show(this, m, "PlaceNette", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        static void Montrer(string chemin)
        {
            if (Natif.Existe(chemin)) using (Process.Start("explorer.exe", "/select,\"" + chemin + "\"")) { }
        }

        void PasserAdmin()
        {
            if (enCours != null) { Dire("Attendez la fin de l'opération en cours."); return; }
            ProcessStartInfo i = new ProcessStartInfo(Application.ExecutablePath);
            i.Verb = "runas"; i.UseShellExecute = true;
            try { using (Process.Start(i)) { } relance = true; Close(); }
            catch (Win32Exception) { }   // l'utilisateur a refusé
        }

        void Partager()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Choisissez une clé USB ou un dossier. PlaceNette tient en un seul fichier : il suffit de l'ouvrir sur l'autre PC (Windows 10 ou 11).";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string cible = Path.Combine(d.SelectedPath, "PlaceNette.exe");
                if (cible.Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) return;
                try { File.Copy(Application.ExecutablePath, cible, true); Montrer(cible); }
                catch (Exception e)
                {
                    if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                    Dire("Copie impossible : " + e.Message);
                }
            }
        }

        /// <summary>Envoie les éléments choisis à la Corbeille et renvoie ceux qui sont vraiment partis.</summary>
        List<string> Jeter(List<string> chemins, long taille)
        {
            List<string> partis = new List<string>(), ok = new List<string>();
            if (enCours != null) { Dire("Attendez la fin de l'opération en cours."); return partis; }
            string refus = null; bool cloud = false;
            foreach (string c in chemins)
            {
                string r = Protection.Raison(c);
                if (r != null) refus = Path.GetFileName(c.TrimEnd('\\')) + " : " + r;
                else { ok.Add(c); cloud |= Protection.SynchroniseOneDrive(c); }
            }
            if (refus != null) { Dire("Mieux vaut ne pas supprimer ceci.\n\n" + refus); return partis; }
            if (ok.Count == 0) return partis;
            string quoi = ok.Count == 1 ? "« " + Path.GetFileName(ok[0]) + " »" : ok.Count + " éléments";
            if (!Demander("Mettre " + quoi + " (" + Format.Taille(taille) + ") à la Corbeille ?\n\n" +
                "Vous pourrez encore le récupérer. La place sera gagnée quand vous viderez la Corbeille." +
                (cloud ? "\n\nAttention : ces fichiers sont synchronisés avec OneDrive. Ils disparaîtront aussi du cloud et de vos autres appareils." : "")))
                return partis;
            Natif.VersCorbeille(Handle, ok);
            foreach (string c in ok) if (!Natif.Existe(c)) partis.Add(c);
            if (partis.Count < ok.Count) Dire((ok.Count - partis.Count) + " élément(s) n'ont pas pu être mis à la Corbeille (fichier ouvert ou accès refusé).");
            return partis;
        }

        // ---------------------------------------------------------------- Accueil

        void PageAccueil(Panel p)
        {
            Label phrase = new Label(); phrase.Dock = DockStyle.Top; phrase.Height = Theme.S(30); phrase.Font = new Font("Segoe UI Semibold", 11.5f);
            Panel jauge = new Panel(); jauge.Dock = DockStyle.Top; jauge.Height = Theme.S(34);
            double part = 0;
            jauge.Paint += delegate(object s, PaintEventArgs e)
            {
                Rectangle r = new Rectangle(Theme.S(3), 0, jauge.Width - Theme.S(15), Theme.S(16));
                using (Brush b = new SolidBrush(Theme.Rail)) e.Graphics.FillRectangle(b, r);
                r.Width = (int)(r.Width * part);
                using (Brush b = new SolidBrush(part > 0.9 ? Theme.Alerte : Theme.Accent)) e.Graphics.FillRectangle(b, r);
            };
            jauge.Resize += delegate { jauge.Invalidate(); };
            TableLayoutPanel g = new TableLayoutPanel(); g.Dock = DockStyle.Fill; g.ColumnCount = 2; g.RowCount = 3;
            for (int i = 0; i < 2; i++) g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int i = 0; i < 3; i++) g.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f));
            string[,] c = {
                { "Nettoyer mon PC", "Le plus simple pour commencer : supprime les fichiers inutiles." },
                { "Qu'est-ce qui prend de la place ?", "Voir ce qui remplit le disque, du plus gros au plus petit." },
                { "Mes plus gros fichiers", "Vidéos, téléchargements et autres fichiers très lourds." },
                { "Mes fichiers anciens", "Ce que vous n'avez plus touché depuis des mois." },
                { "Mes programmes et mes jeux", "Enlever ceux dont vous ne vous servez plus." },
                { "Démarrer mon PC plus vite", "Choisir ce qui s'ouvre tout seul à l'allumage." } };
            for (int i = 0; i < 6; i++)
            {
                int n = i + 1;
                Carte k = new Carte(c[i, 0], c[i, 1], i == 0);
                k.Click += delegate { Naviguer(n); };
                g.Controls.Add(k, i % 2, i / 2);
            }
            p.Controls.Add(g); p.Controls.Add(jauge); p.Controls.Add(phrase);
            ouvertures[Accueil] = delegate
            {
                try
                {
                    DriveInfo d = new DriveInfo(Path.GetPathRoot(Lieux.Windows));
                    part = 1 - (double)d.AvailableFreeSpace / d.TotalSize;
                    phrase.Text = (part > 0.9 ? "Votre disque est presque plein : " : part > 0.75 ? "Votre disque commence à se remplir : " : "Il vous reste de la place : ") +
                        Format.Taille(d.AvailableFreeSpace) + " de libre sur " + Format.Taille(d.TotalSize) + ".";
                    jauge.Invalidate();
                }
                catch (IOException) { }
            };
        }

        // ---------------------------------------------------------------- Nettoyage

        List<Categorie> categories;

        void PageNettoyage(Panel p)
        {
            Liste l = new Liste("Quoi ?|280", "Explication|0", "Place gagnée|110>");
            l.CheckBoxes = true; l.ShowGroups = true;
            ListViewGroup sur = new ListViewGroup("Sans risque : vous pouvez tout supprimer"), verif = new ListViewGroup("À vous de choisir : regardez avant de supprimer"),
                verrou = new ListViewGroup("Bloqué : cliquez sur « Tout débloquer » en bas à gauche");
            l.Groups.AddRange(new[] { sur, verif, verrou });
            bool cherche = false;
            Button analyser = Bouton("Chercher à nouveau", false), nettoyer = Bouton("Supprimer ce qui est coché", true), voir = Bouton("Voir les fichiers de cette ligne", false);
            Label total = Texte("");
            nettoyer.Enabled = voir.Enabled = false;
            bool remplissage = false;

            Action totaliser = delegate
            {
                long t = 0;
                foreach (ListViewItem i in l.CheckedItems) t += ((Categorie)i.Tag).Taille;
                nettoyer.Enabled = t > 0;
                total.Text = !cherche ? "Recherche en cours…" : t > 0 ? "Vous allez gagner " + Format.Taille(t) : "Rien n'est coché";
            };
            Action afficher = delegate
            {
                List<Ligne> r = new List<Ligne>();
                foreach (Categorie c in categories)
                {
                    bool bloque = c.Admin && !admin;
                    Ligne x = new Ligne(c, null, c.Nom, c.Note != "" ? c.Note + (bloque ? "" : ".") : c.Description,
                        bloque ? "?" : c.Taille == 0 ? (cherche ? "Rien" : "") : Format.Taille(c.Taille));
                    x.Group = bloque ? verrou : c.VersCorbeille || c.EstCorbeille ? verif : sur;
                    x.Checked = c.Coche && c.Taille > 0;
                    x.ToolTipText = c.Description;
                    if (c.Taille == 0) x.ForeColor = Theme.Discret;
                    r.Add(x);
                }
                remplissage = true; l.Remplir(r); remplissage = false;
                totaliser();
            };
            Action lancer = delegate
            {
                List<Categorie> n = Nettoyage.Categories();
                Travailler(delegate(Suivi s) { Nettoyage.Analyser(n, admin, s); }, delegate(bool annule)
                {
                    if (annule) return;
                    cherche = true; categories = n; afficher();
                });
            };

            l.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (!remplissage && ((Categorie)l.Items[e.Index].Tag).Taille == 0) e.NewValue = CheckState.Unchecked;
            };
            l.ItemChecked += delegate { if (!remplissage) totaliser(); };
            l.SelectedIndexChanged += delegate { voir.Enabled = l.SelectedItems.Count == 1 && ((Categorie)l.SelectedItems[0].Tag).Elements.Count > 0; };
            analyser.Click += delegate { lancer(); };
            voir.Click += delegate { if (l.SelectedItems.Count == 1) VoirElements((Categorie)l.SelectedItems[0].Tag); };
            nettoyer.Click += delegate
            {
                List<Categorie> choix = new List<Categorie>();
                long t = 0; string noms = "";
                foreach (ListViewItem i in l.CheckedItems)
                {
                    Categorie c = (Categorie)i.Tag;
                    if (c.Taille == 0) continue;
                    choix.Add(c); t += c.Taille;
                    noms += "\n• " + c.Nom + " (" + Format.Taille(c.Taille) + ")" + (c.VersCorbeille ? " : récupérable dans la Corbeille" : "");
                }
                if (choix.Count == 0) return;
                // La Corbeille est vidée en premier : ce qui y est envoyé pendant ce nettoyage reste récupérable.
                choix.Sort(delegate(Categorie a, Categorie b) { return b.EstCorbeille.CompareTo(a.EstCorbeille); });
                if (!Demander("Supprimer ces fichiers pour gagner " + Format.Taille(t) + " ?\n" + noms +
                    "\n\nLe reste sera supprimé pour de bon.")) return;
                Bilan b2 = null; IntPtr h = Handle;
                Travailler(delegate(Suivi s) { b2 = Nettoyage.Nettoyer(choix, h, s); }, delegate(bool annule)
                {
                    Dire("Nettoyage " + (annule ? "arrêté" : "terminé") + ".\n\n" + Format.Taille(b2.Libere) + " de fichiers inutiles enlevés." +
                        (b2.Ignores > 0 ? "\n" + b2.Ignores.ToString("N0") + " fichiers gardés car un programme s'en sert. C'est normal." : ""));
                    lancer();
                });
            };
            p.Controls.Add(l); p.Controls.Add(Outils(nettoyer, voir, analyser, total));
            categories = Nettoyage.Categories();
            afficher();
            ouvertures[Nettoyer] = delegate { if (!cherche && enCours == null) lancer(); };
        }

        void VoirElements(Categorie c)
        {
            const int max = 1000;
            using (Form f = new Form())
            {
                f.Text = c.Nom; f.Font = Font; f.Icon = Icon; f.BackColor = Theme.Fond; f.StartPosition = FormStartPosition.CenterParent;
                f.Size = new Size(Theme.S(760), Theme.S(460)); f.ShowInTaskbar = false; f.MinimizeBox = false;
                f.Padding = new Padding(Theme.S(12));
                Liste l = new Liste("Fichier|0", "Taille|90>");
                List<Element> tri = c.Elements.FindAll(delegate(Element e) { return !e.Dossier; });
                tri.Sort(delegate(Element a, Element b) { return b.Taille.CompareTo(a.Taille); });
                List<Ligne> r = new List<Ligne>();
                for (int i = 0; i < tri.Count && i < max; i++)
                    r.Add(new Ligne(tri[i].Chemin, new IComparable[] { tri[i].Chemin, tri[i].Taille }, tri[i].Chemin, Format.Taille(tri[i].Taille)));
                Label n = Texte("Double-cliquez sur un fichier pour voir où il se trouve." + (tri.Count > max ? " Seuls les " + max + " plus gros sur " + tri.Count.ToString("N0") + " sont affichés." : ""));
                l.DoubleClick += delegate { if (l.SelectedItems.Count == 1) Montrer((string)l.SelectedItems[0].Tag); };
                f.Controls.Add(l); f.Controls.Add(Outils(n));
                l.Remplir(r);
                f.ShowDialog(this);
            }
        }

        // ---------------------------------------------------------------- Analyse du disque

        AnalyseDisque analyse;
        Noeud courant;
        string disque;
        event Action AnalyseChangee;

        /// <summary>Choix du disque + bouton, partagés par les trois pages alimentées par la même analyse.</summary>
        Control[] OutilsDisque()
        {
            ComboBox c = new ComboBox(); c.DropDownStyle = ComboBoxStyle.DropDownList; c.Width = Theme.S(70);
            foreach (DriveInfo d in Disques()) c.Items.Add(d.Name);
            if (disque == null) disque = Path.GetPathRoot(Lieux.Windows);
            c.SelectedItem = disque;
            if (c.SelectedIndex < 0 && c.Items.Count > 0) c.SelectedIndex = 0;
            c.Visible = c.Items.Count > 1;
            Button b = Bouton("Chercher à nouveau", false);
            AnalyseChangee += delegate { c.SelectedItem = disque; };
            c.SelectionChangeCommitted += delegate { AnalyserDisque((string)c.SelectedItem); };
            b.Click += delegate { AnalyserDisque(c.SelectedItem == null ? disque : (string)c.SelectedItem); };
            return new Control[] { c, b };
        }

        void AnalyserDisque(string choisi)
        {
            AnalyseDisque a = null;
            Travailler(delegate(Suivi s) { a = AnalyseDisque.Lancer(choisi, s); }, delegate(bool annule)
            {
                if (annule) return;
                analyse = a; courant = a.Racine; disque = choisi;
                if (AnalyseChangee != null) AnalyseChangee();
            });
        }

        const string Patience = "La recherche peut prendre quelques minutes. La liste s'affichera ici.";

        void PageDossiers(Panel p)
        {
            Liste l = new Liste("Nom|230", "C'est quoi ?|0", "Part du dossier|130", "Taille|85>");
            l.ActiverBarre(2); l.MultiSelect = false;
            Button ouvrir = Bouton("Voir où c'est", false), jeter = Bouton("Mettre à la Corbeille", true);
            Label chemin = new Label(); chemin.Dock = DockStyle.Top; chemin.Height = Theme.S(26); chemin.AutoEllipsis = true; chemin.ForeColor = Theme.Discret;
            chemin.Text = Patience; string position = "";
            ouvrir.Enabled = jeter.Enabled = false;

            Action afficher = delegate
            {
                if (courant == null) return;
                string ici = courant.Chemin;
                List<KeyValuePair<object, long>> r = new List<KeyValuePair<object, long>>();
                long compte = 0;
                if (courant.Enfants != null)
                    foreach (Noeud e in courant.Enfants) { r.Add(new KeyValuePair<object, long>(e, e.Taille)); compte += e.Taille; }
                // Les fichiers du dossier affiché sont lus à la demande au lieu d'être gardés en mémoire.
                Natif.Lister(ici, delegate(ref Natif.Trouve t)
                {
                    if (t.EstDossier || t.EstLien) return;
                    long x = Natif.TailleReelle(ici, ref t);
                    if (x < 1024 * 1024) return;
                    r.Add(new KeyValuePair<object, long>(Path.Combine(ici, t.Nom), x)); compte += x;
                });
                r.Sort(delegate(KeyValuePair<object, long> a, KeyValuePair<object, long> b) { return b.Value.CompareTo(a.Value); });
                List<Ligne> lignes = new List<Ligne>();
                double total = Math.Max(1, courant.Taille);
                foreach (KeyValuePair<object, long> x in r)
                {
                    Noeud n = x.Key as Noeud;
                    string plein = n != null ? n.Chemin : (string)x.Key;
                    string nom = Explication.Nom(plein), quoi = Explication.Detail(plein, n != null);
                    Ligne li = new Ligne(x.Key, new IComparable[] { nom, quoi, x.Value, x.Value }, nom, quoi, "", Format.Taille(x.Value));
                    li.ToolTipText = plein;
                    li.Part = x.Value / total;
                    lignes.Add(li);
                }
                long reste = courant.Taille - compte;
                if (reste > 0)
                {
                    Ligne li = new Ligne(null, new IComparable[] { "", "", reste, reste }, "Le reste", "Beaucoup de tout petits fichiers", "", Format.Taille(reste));
                    li.Part = reste / total; li.ForeColor = Theme.Discret; lignes.Add(li);
                }
                l.Remplir(lignes);
                chemin.Text = position = "Vous êtes ici : " + ici + "   (" + Format.Taille(courant.Taille) + ")";
                ouvrir.Enabled = jeter.Enabled = false;
            };
            Func<string> choisi = delegate
            {
                if (l.SelectedItems.Count == 0) return null;
                Noeud n = l.SelectedItems[0].Tag as Noeud;
                return n != null ? n.Chemin : l.SelectedItems[0].Tag as string;
            };
            AnalyseChangee += afficher;
            l.SelectedIndexChanged += delegate
            {
                string c = choisi(), raison = c == null ? null : Protection.Raison(c);
                ouvrir.Enabled = c != null; jeter.Enabled = c != null && raison == null;
                chemin.Text = raison ?? position;
            };
            l.ItemActivate += delegate
            {
                if (l.SelectedItems.Count == 0) return;
                Noeud n = l.SelectedItems[0].Tag as Noeud;
                if (n != null) { Memoriser(); courant = n; afficher(); }
            };
            ouvrir.Click += delegate { string c = choisi(); if (c != null) Montrer(c); };
            jeter.Click += delegate
            {
                string c = choisi(); if (c == null) return;
                Ligne li = (Ligne)l.SelectedItems[0];
                long t = (long)li.Cles[3];
                if (Jeter(new List<string> { c }, t).Count == 0) return;
                Noeud n = li.Tag as Noeud;
                if (n != null) courant.Enfants.Remove(n);
                for (Noeud x = courant; x != null; x = x.Parent) x.Taille -= t;
                Oublier(new List<string> { c });
                afficher();
            };
            Control[] o = OutilsDisque();
            p.Controls.Add(l); p.Controls.Add(chemin); p.Controls.Add(Outils(o[0], jeter, ouvrir, o[1]));
            ouvertures[Place] = delegate { if (analyse != null) afficher(); else if (enCours == null) AnalyserDisque(disque); };
        }

        /// <summary>Retire des listes de fichiers ce qui vient d'être jeté (fichier ou dossier entier).</summary>
        void Oublier(List<string> partis)
        {
            if (analyse == null) return;
            Predicate<Fichier> p = delegate(Fichier f)
            {
                foreach (string c in partis) if (Protection.Dans(f.Chemin, c)) return true;
                return false;
            };
            analyse.Gros.RemoveAll(p); analyse.Oublies.RemoveAll(p);
        }

        void PageFichiers(Panel p, int page)
        {
            bool vieux = page == Anciens;
            Liste l = new Liste("Fichier|230", "C'est quoi ?|140", "Où ?|0", "Dernière utilisation|140", "Taille|85>");
            Button ouvrir = Bouton("Voir où il est", false), jeter = Bouton("Mettre à la Corbeille", true);
            ComboBox age = new ComboBox(); age.DropDownStyle = ComboBoxStyle.DropDownList; age.Width = Theme.S(130);
            int[] mois = { 3, 6, 12, 24 };
            age.Items.AddRange(new object[] { "Plus de 3 mois", "Plus de 6 mois", "Plus de 1 an", "Plus de 2 ans" }); age.SelectedIndex = 1;
            Label note = new Label(); note.Dock = DockStyle.Top; note.Height = Theme.S(26); note.ForeColor = Theme.Discret;
            note.Text = Patience; note.AutoEllipsis = true;
            ouvrir.Enabled = jeter.Enabled = false;

            Action afficher = delegate
            {
                if (analyse == null) return;
                DateTime limite = DateTime.Now.AddMonths(-mois[age.SelectedIndex]);
                List<Ligne> r = new List<Ligne>(); long t = 0;
                foreach (Fichier f in vieux ? analyse.Oublies : analyse.Gros)
                {
                    if (vieux && f.Usage > limite) continue;
                    string nom = Path.GetFileName(f.Chemin), d = Path.GetDirectoryName(f.Chemin);
                    Ligne x = new Ligne(f, new IComparable[] { nom, Explication.Type(nom), d, f.Usage, f.Taille }, nom, Explication.Type(nom),
                        Protection.Dans(d, Lieux.Profil) && d.Length > Lieux.Profil.Length ? d.Substring(Lieux.Profil.Length + 1) : d, Format.Anciennete(f.Usage), Format.Taille(f.Taille));
                    x.ToolTipText = f.Chemin;
                    r.Add(x); t += f.Taille;
                }
                l.Columns[3].Text = analyse.AccesFiable ? "Dernière utilisation" : "Dernière modification";
                l.Remplir(r);
                note.Text = r.Count == 0 ? "Rien trouvé ici : tout va bien." : r.Count.ToString("N0") + " fichiers, " + Format.Taille(t) + " en tout." +
                    (!vieux ? " Pour les jeux et les programmes, allez dans « Programmes »."
                        : analyse.AccesFiable ? "" : " La date est celle du dernier changement, pas de la dernière ouverture.");
                ouvrir.Enabled = jeter.Enabled = false;
            };
            AnalyseChangee += afficher;
            ouvertures[page] = delegate { if (analyse != null) afficher(); else if (enCours == null) AnalyserDisque(disque); };
            age.SelectedIndexChanged += delegate { afficher(); };
            l.SelectedIndexChanged += delegate { jeter.Enabled = l.SelectedItems.Count > 0; ouvrir.Enabled = l.SelectedItems.Count == 1; };
            Action montrer = delegate { if (l.SelectedItems.Count == 1) Montrer(((Fichier)l.SelectedItems[0].Tag).Chemin); };
            ouvrir.Click += delegate { montrer(); };
            l.DoubleClick += delegate { montrer(); };
            jeter.Click += delegate
            {
                List<string> c = new List<string>(); long t = 0;
                foreach (ListViewItem i in l.SelectedItems) { Fichier f = (Fichier)i.Tag; c.Add(f.Chemin); t += f.Taille; }
                List<string> partis = Jeter(c, t);
                if (partis.Count == 0) return;
                Dictionary<string, bool> set = new Dictionary<string, bool>();
                foreach (string x in partis) set[x] = true;
                foreach (ListViewItem i in l.SelectedItems)
                {
                    Fichier f = (Fichier)i.Tag;
                    if (set.ContainsKey(f.Chemin)) Retrancher(f);
                }
                Oublier(partis);
                if (AnalyseChangee != null) AnalyseChangee();
            };
            Control[] o = OutilsDisque();
            List<Control> outils = new List<Control>();
            outils.Add(o[0]);
            if (vieux) outils.Add(age);
            outils.Add(jeter); outils.Add(ouvrir); outils.Add(o[1]);
            p.Controls.Add(l); p.Controls.Add(note); p.Controls.Add(Outils(outils.ToArray()));
        }

        /// <summary>Déduit un fichier jeté de la taille de tous ses dossiers parents.</summary>
        void Retrancher(Fichier f)
        {
            Noeud n = analyse.Racine;
            string reste = Path.GetDirectoryName(f.Chemin).Substring(Math.Min(n.Nom.Length, Path.GetDirectoryName(f.Chemin).Length));
            n.Taille -= f.Taille;
            foreach (string nom in reste.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                n = n.Enfants == null ? null : n.Enfants.Find(delegate(Noeud e) { return e.Nom == nom; });
                if (n == null) return;
                n.Taille -= f.Taille;
            }
        }

        // ---------------------------------------------------------------- Programmes

        void PageProgrammes(Panel p)
        {
            Liste l = new Liste("Programme|0", "Éditeur|180", "Dernière utilisation|140", "Taille|85>");
            l.MultiSelect = false;
            Button actualiser = Bouton("Chercher à nouveau", false), des = Bouton("Désinstaller…", true);
            Label note = Texte("Attention : désinstaller Steam enlève aussi ses jeux.");
            note.ForeColor = Theme.Discret;
            des.Enabled = false; bool charge = false;
            Action charger = delegate
            {
                List<Programme> r = null;
                Travailler(delegate(Suivi s) { r = Programmes.Lister(s); }, delegate(bool annule)
                {
                    if (annule) return;
                    charge = true;
                    r.Sort(delegate(Programme a, Programme b) { return b.Taille.CompareTo(a.Taille); });
                    List<Ligne> x = new List<Ligne>();
                    foreach (Programme g in r)
                        x.Add(new Ligne(g, new IComparable[] { g.Nom, g.Editeur, g.Usage ?? DateTime.MinValue, g.Taille }, g.Nom, g.Editeur,
                            g.Usage == null ? "On ne sait pas" : Format.Anciennete(g.Usage.Value), g.Taille == 0 ? "?" : Format.Taille(g.Taille)));
                    l.Remplir(x); des.Enabled = false;
                });
            };
            l.SelectedIndexChanged += delegate { des.Enabled = l.SelectedItems.Count == 1; };
            actualiser.Click += delegate { charger(); };
            des.Click += delegate
            {
                if (l.SelectedItems.Count == 0) return;
                Programme g = (Programme)l.SelectedItems[0].Tag;
                if (!Demander("Ouvrir le désinstallateur de « " + g.Nom + " » ?")) return;
                try { Programmes.Desinstaller(g); }
                catch (Exception e)
                {
                    if (!(e is Win32Exception) && !(e is IOException) && !(e is InvalidOperationException)) throw;
                    Dire("Impossible de lancer la désinstallation : " + e.Message);
                }
            };
            p.Controls.Add(l); p.Controls.Add(Outils(des, actualiser, note));
            ouvertures[Progs] = delegate { if (!charge && enCours == null) charger(); };
        }

        // ---------------------------------------------------------------- Démarrage

        void PageDemarrage(Panel p)
        {
            Liste l = new Liste("Programme|270", "Notre conseil|0", "À l'allumage|130");
            l.CheckBoxes = true;
            Button param = Bouton("Autres applications (réglages de Windows)", false);
            Label note = Texte("Changement pris en compte au prochain allumage."); note.ForeColor = Theme.Discret;
            bool remplissage = false;
            Action charger = delegate
            {
                List<Ligne> r = new List<Ligne>();
                foreach (Demarrage d in Demarrage.Lister())
                {
                    string etatD = d.Actif ? "S'ouvre seul" : "Désactivé";
                    Ligne x = new Ligne(d, new IComparable[] { d.Titre, d.Conseil, etatD }, d.Titre, d.Conseil, etatD);
                    x.Checked = d.Actif; x.ToolTipText = d.Commande;
                    r.Add(x);
                }
                remplissage = true; l.Remplir(r); remplissage = false;
            };
            l.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                if (remplissage || !l.Focused) return;   // seul un vrai geste de l'utilisateur modifie Windows
                Demarrage d = (Demarrage)l.Items[e.Index].Tag;
                bool veut = e.NewValue == CheckState.Checked;
                if (veut == d.Actif) return;
                if (d.Admin && !admin)
                {
                    e.NewValue = e.CurrentValue;
                    BeginInvoke((MethodInvoker)delegate { Dire("Ce programme concerne tous les utilisateurs du PC. Cliquez d'abord sur « Tout débloquer » en bas à gauche."); });
                    return;
                }
                try { d.Regler(veut); l.Items[e.Index].SubItems[2].Text = veut ? "S'ouvre seul" : "Désactivé"; }
                catch (Exception x)
                {
                    if (!(x is UnauthorizedAccessException) && !(x is System.Security.SecurityException) && !(x is IOException)) throw;
                    e.NewValue = e.CurrentValue;
                    string m = x.Message;
                    BeginInvoke((MethodInvoker)delegate { Dire("Modification impossible : " + m); });
                }
            };
            param.Click += delegate { using (Process.Start("ms-settings:startupapps")) { } };
            p.Controls.Add(l); p.Controls.Add(Outils(param, note));
            ouvertures[Demarre] = charger;
        }
    }
}
