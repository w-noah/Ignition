using System;
using System.Drawing;
using System.Windows.Forms;

namespace Ignition
{
    /// <summary>The save browser, opened with Add on the Saves tab: the save files of Ignition's mod list (people's saves,
    /// as 100% or a save at a certain mission), as the mod browser shows mods. Add to my saves puts one in the game's
    /// saves in place of the slots it uses; Remove takes it out and puts the player's own saves back.</summary>
    sealed class SaveBrowserWindow : Form
    {
        readonly ModsPage browser;
        Point dragFrom;
        bool closing;

        /// <summary>A save file was added or removed while the window was open.</summary>
        public bool Changed { get; private set; }

        int S(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);

        public SaveBrowserWindow(Package pkg, Func<string> gameDir, Func<bool> gameRunning, Action<string> log)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Dialog;
            ForeColor = Theme.Text;
            Font = Theme.Z(Theme.Body);
            KeyPreview = true;
            DoubleBuffered = true;
            Text = L.T("Add a save");

            var area = Screen.PrimaryScreen.WorkingArea;
            int W = Math.Min(S(1040), area.Width - S(40)), H = Math.Min(S(780), area.Height - S(40));
            ClientSize = new Size(W, H);
            var header = new DialogHeader(L.T("Add a save")) { Dock = DockStyle.Top };
            header.Height = header.PreferredHeight;
            header.CloseClicked += (s, e) => CloseNow();
            Drag(header);
            int left = header.TextLeft, right = S(44);

            var close = new PillButton(L.T("Close"), true, 11f);
            close.Size = new Size(Math.Max(S(170), close.TextWidth + S(64)), S(54)); // as Dialog's buttons
            int by = H - close.Height - S(30);
            close.Location = new Point(W - right - close.Width, by);
            close.Click += (s, e) => CloseNow();
            CancelButton = close;

            var note = new Label
            {
                AutoSize = true, ForeColor = Theme.DialogText, UseMnemonic = false,
                MaximumSize = new Size(close.Left - left - S(24), 0),
                Text = L.T("Each save goes into the game's save slots it uses. Ignition backs up every save first, and Remove puts your own saves back."),
            };
            note.Location = new Point(left, by + (close.Height - note.PreferredHeight) / 2);

            int top = header.Height + S(8);
            browser = new ModsPage(pkg, gameDir, gameRunning, log, savesOnly: true)
            {
                Location = new Point(left, top), Size = new Size(W - left - right, by - S(18) - top),
            };
            browser.Changed += (s, e) => Changed = true;

            Controls.AddRange(new Control[] { browser, note, close });
            Controls.Add(header);
            Drag(this);
            Paint += (s, e) => { using (var pen = new Pen(Theme.DialogLine)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };
            Shown += (s, e) => browser.Opened();
            // a save going in or out finishes before the window closes
            FormClosing += (s, e) => { if (browser.Busy) { e.Cancel = true; closing = false; } };
        }

        void CloseNow()
        {
            if (closing || browser.Busy) return;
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
    }
}
