using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Ignition
{
    /// <summary>What changed in each version of Ignition: its GitHub releases' notes (Added, Changed, Fixed), newest first.
    /// Opened from the sidebar (classic) or the Changelog tile.</summary>
    sealed class ChangelogWindow : Form
    {
        readonly Panel page;
        readonly ChangelogView view;
        Point dragFrom;
        bool closing;

        int S(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);

        public ChangelogWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Dialog;
            ForeColor = Theme.Text;
            Font = Theme.Z(Theme.Body);
            KeyPreview = true;
            DoubleBuffered = true;
            Text = L.T("Changelog");

            int right = S(44);
            int H = Math.Min(S(760), Screen.PrimaryScreen.WorkingArea.Height - S(40));
            var close = Button(L.T("Close"), true);
            var github = Button(L.T("Open on GitHub"), false);
            var header = new DialogHeader(L.T("Changelog")) { Dock = DockStyle.Top };
            header.Height = header.PreferredHeight;
            int W = Math.Min(Math.Max(S(820), close.Width + github.Width + S(16) + header.TextLeft + right),
                             Screen.PrimaryScreen.WorkingArea.Width - S(40));
            ClientSize = new Size(W, H);
            header.CloseClicked += (s, e) => CloseNow();
            Drag(header);
            int left = header.TextLeft;

            int bh = S(54), by = H - bh - S(30);
            int x = W - right;
            foreach (var b in new[] { close, github }) { x -= b.Width; b.Location = new Point(x, by); x -= S(16); }
            close.Click += (s, e) => CloseNow();
            github.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start("https://github.com/" + GitHub.IgnitionRepo + "/releases"); } catch { }
            };
            CancelButton = close;

            int top = header.Height + S(8);
            page = new Panel { Location = new Point(left, top), Size = new Size(W - left - S(24), by - S(18) - top), AutoScroll = true, BackColor = Theme.Dialog };
            page.HandleCreated += (s, e) => { try { SetWindowTheme(page.Handle, Theme.Light ? "Explorer" : "DarkMode_Explorer", null); } catch { } };
            view = new ChangelogView { Location = Point.Empty };
            page.Controls.Add(view);
            page.Resize += (s, e) => FitView();
            view.Say(L.T("Loading the changelog from GitHub…"));
            FitView();

            Controls.AddRange(new Control[] { page, github, close });
            Controls.Add(header);
            Drag(this);
            Paint += (s, e) => { using (var pen = new Pen(Theme.DialogLine)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };
            Shown += (s, e) => LoadReleases();
        }

        void FitView()
        {
            int w = Math.Max(S(200), page.ClientSize.Width - S(24));
            view.Width = w;
            view.Height = view.Measure(w);
        }

        void LoadReleases()
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                List<GitHub.Release> releases = null; string error = null;
                try { releases = GitHub.Releases(GitHub.IgnitionRepo, fresh: false); }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return;
                        if (releases == null) view.Say(L.T("Couldn't load the changelog from GitHub:") + " " + error);
                        else if (releases.Count == 0) view.Say(L.T("GitHub lists no releases of Ignition yet."));
                        else view.Show(releases.Where(r => !r.Prerelease).Take(10).ToList()); // the last 10; Open on GitHub has the rest
                        FitView();
                    }));
                }
                catch { } // the window has closed
            });
        }

        PillButton Button(string text, bool primary)
        {
            var b = new PillButton(text, primary, 11f);
            b.Size = new Size(Math.Max(S(170), b.TextWidth + S(64)), S(54)); // as Dialog's buttons
            return b;
        }

        void CloseNow()
        {
            if (closing) return;
            closing = true;
            Anim.FadeForm(this, 0, 110, Close);
        }

        void Drag(Control c)
        {
            c.MouseDown += (s, e) => dragFrom = Cursor.Position;
            c.MouseMove += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var p = Cursor.Position;
                Location = new Point(Location.X + p.X - dragFrom.X, Location.Y + p.Y - dragFrom.Y);
                dragFrom = p;
            };
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } // CS_DROPSHADOW
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);
    }

    /// <summary>The releases' notes, drawn as one tall control in the window's scrolling page: each version's title and
    /// date, then its sections with their points (a point's bold name stays bold). The Install and Notes sections, the
    /// same in every release, are left out.</summary>
    sealed class ChangelogView : Control
    {
        enum Kind { Title, Date, Section, Point, Text, Gap }
        sealed class Block { public Kind Kind; public int Level; public List<(string Text, bool Bold)> Runs = new List<(string, bool)>(); public bool Mine; }
        sealed class Word { public string Text; public Font Font; public Color Ink; public Rectangle R; }

        static readonly Font TitleFont = Theme.Pick("Display Bold", 13f);
        static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*");
        /// <summary>A markdown link, of which only its text shows.</summary>
        static readonly Regex Link = new Regex(@"\[([^\]]+)\]\([^)\s]+\)");

        readonly List<Block> blocks = new List<Block>();
        readonly List<Word> words = new List<Word>();
        readonly List<(Rectangle R, Color C, bool Dot)> marks = new List<(Rectangle, Color, bool)>();

        public ChangelogView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dialog;
        }

        float K => DeviceDpi / 96f * Theme.Zoom;
        int S(float v) => (int)Math.Round(v * K);

        public void Say(string text)
        {
            blocks.Clear();
            var b = new Block { Kind = Kind.Text };
            b.Runs.Add((text, false));
            blocks.Add(b);
        }

        public void Show(List<GitHub.Release> releases)
        {
            blocks.Clear();
            var mine = GitHub.IgnitionVersion;
            foreach (var r in releases)
            {
                bool current = Version.TryParse(r.Tag.TrimStart('v', 'V'), out var v) && v.Major == mine.Major && v.Minor == mine.Minor && Math.Max(0, v.Build) == Math.Max(0, mine.Build) && Math.Max(0, v.Revision) == Math.Max(0, mine.Revision);
                var title = new Block { Kind = Kind.Title, Mine = current };
                title.Runs.Add((r.Name.Length > 0 ? r.Name : r.Tag, true));
                blocks.Add(title);
                var date = new Block { Kind = Kind.Date, Mine = current };
                string when = r.Published == default ? "" : r.Published.ToLocalTime().ToString("D", L.Culture);
                date.Runs.Add((current ? (when.Length > 0 ? when + "  ·  " : "") + L.T("The version you have") : when, false));
                blocks.Add(date);
                bool skip = false;
                foreach (string raw in (r.Body ?? "").Replace("\r", "").Split('\n'))
                {
                    string line = raw.TrimEnd();
                    if (line.Trim().Length == 0) continue;
                    if (line.StartsWith("#"))
                    {
                        string head = line.TrimStart('#').Trim();
                        skip = head.Equals("Install", StringComparison.OrdinalIgnoreCase) || head.Equals("Notes", StringComparison.OrdinalIgnoreCase);
                        if (!skip) { var s = new Block { Kind = Kind.Section }; s.Runs.Add((Theme.Case(head), true)); blocks.Add(s); }
                        continue;
                    }
                    if (skip) continue;
                    var m = Regex.Match(line, @"^(\s*)[-*]\s+(.*)$");
                    if (m.Success)
                    {
                        var p = new Block { Kind = Kind.Point, Level = m.Groups[1].Value.Length >= 2 ? 1 : 0 };
                        AddRuns(p, m.Groups[2].Value);
                        blocks.Add(p);
                    }
                    else if (!line.StartsWith("Needs Windows")) // the closing line, the same in every release
                    {
                        var t = new Block { Kind = Kind.Text };
                        AddRuns(t, line.Trim());
                        blocks.Add(t);
                    }
                }
                blocks.Add(new Block { Kind = Kind.Gap });
            }
            Invalidate();
        }

        static void AddRuns(Block b, string text)
        {
            text = Link.Replace(text.Replace("`", ""), "$1");
            int at = 0;
            foreach (Match m in Bold.Matches(text))
            {
                if (m.Index > at) b.Runs.Add((text.Substring(at, m.Index - at), false));
                b.Runs.Add((m.Groups[1].Value, true));
                at = m.Index + m.Length;
            }
            if (at < text.Length) b.Runs.Add((text.Substring(at), false));
        }

        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        /// <summary>Lays the words out for this width; returns the height they need.</summary>
        public int Measure(int width)
        {
            words.Clear(); marks.Clear();
            int y = S(8);
            var body = Theme.Z(Theme.Body); var bold = Theme.Z(Theme.BodyBold);
            using (var g = CreateGraphics())
                foreach (var b in blocks)
                {
                    Font plain = body, strong = bold; Color ink = Theme.DialogText, strongInk = Theme.Heading;
                    int x0 = 0, before = 0, after = S(6);
                    switch (b.Kind)
                    {
                        case Kind.Title: plain = strong = Theme.Z(TitleFont); strongInk = Theme.Heading; before = S(10); after = S(2); break;
                        case Kind.Date: plain = Theme.Z(Theme.Small); ink = b.Mine ? Theme.Accent : Theme.Muted; after = S(4); break;
                        case Kind.Section: plain = strong = Theme.Z(Theme.Section); strongInk = Theme.Label; before = S(12); after = S(8); break;
                        case Kind.Point: x0 = S(18) + b.Level * S(20); after = S(7); break;
                        case Kind.Text: before = S(2); after = S(8); break;
                        case Kind.Gap: y += S(22); marks.Add((new Rectangle(0, y - S(12), width, Math.Max(1, S(1))), Theme.DialogLine, false)); continue;
                    }
                    y += before;
                    int lineH = Math.Max(TextRenderer.MeasureText(g, "Ag", plain, Size.Empty, Flags).Height,
                                         TextRenderer.MeasureText(g, "Ag", strong, Size.Empty, Flags).Height) + S(3);
                    if (b.Kind == Kind.Point)
                    {
                        int d = Math.Max(3, S(5));
                        marks.Add((new Rectangle(x0 - S(13), y + (lineH - S(3)) / 2 - d / 2, d, d), b.Level == 0 ? Theme.Accent : Theme.Muted, true));
                    }
                    int x = x0, lines = 1;
                    int space = TextRenderer.MeasureText(g, "a a", plain, Size.Empty, Flags).Width - TextRenderer.MeasureText(g, "aa", plain, Size.Empty, Flags).Width;
                    bool lineStart = true;
                    foreach (var (text, isBold) in b.Runs)
                    {
                        var f = isBold ? strong : plain; var c = isBold ? strongInk : ink;
                        // a run that starts with a space keeps it; words split on spaces
                        var parts = Regex.Split(text, @"(\s+)");
                        foreach (var part in parts)
                        {
                            if (part.Length == 0) continue;
                            if (char.IsWhiteSpace(part[0])) { if (!lineStart) x += space; continue; }
                            int w = TextRenderer.MeasureText(g, part, f, Size.Empty, Flags).Width;
                            if (!lineStart && x + w > width) { x = x0; y += lineH; lines++; lineStart = true; }
                            words.Add(new Word { Text = part, Font = f, Ink = c, R = new Rectangle(x, y, w + S(2), lineH) });
                            x += w; lineStart = false;
                        }
                    }
                    y += lineH + after;
                }
            Invalidate();
            return y + S(12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            foreach (var (r, c, dot) in marks)
                using (var br = new SolidBrush(c)) { if (dot) g.FillEllipse(br, r); else g.FillRectangle(br, r); }
            foreach (var w in words)
                if (w.R.IntersectsWith(e.ClipRectangle))
                    TextRenderer.DrawText(g, w.Text, w.Font, w.R.Location, w.Ink, Flags);
        }
    }
}
