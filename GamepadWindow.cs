// Settings > Gamepad: one page for everything a pad can be told to do. Taken from launcher.ini and handed to larp as
// LARP_* switches at launch (as Controls handles them): the input mode, the button prompts, and the DualSense's
// triggers, haptics, light bar, speed limiter and the PS5 patch. Where larp (or its fork) doesn't have one of these, the
// switch is ignored. The box at the bottom reads the last run's log and says what the pad actually got.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Ignition
{
    sealed class GamepadWindow : Form
    {
        readonly Package pkg;

        PillRadio modeAuto, modeMnk, modePad;
        PillRadio promptAuto, promptKeys, promptXbox, promptPs;
        BoxCheck dsTriggers, dsHaptics, dsLimiter, dsDualSense, ps5Saves, dsLog, dsRecord;
        PillRadio[] strengthPills, lightPills;
        static readonly string[] StrengthNames = { "strong", "medium", "weak" };
        static readonly string[] LightNames = { "", "red", "amber", "magenta", "white" };
        string customLight;
        Label statusLabel;
        Point dragFrom;

        /// <summary>The PS5 patch's switch: larp loads PS5 saves when this is set.</summary>
        const string Ps5Patch = "0x28d0d60=31c0c3:ffc9f7c1";

        int S(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);

        public GamepadWindow(Package pkg)
        {
            this.pkg = pkg;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Dialog;
            ForeColor = Theme.Text;
            Font = Theme.Z(Theme.Body);
            KeyPreview = true;
            DoubleBuffered = true;
            Text = L.T("Gamepad");

            int right = S(44);
            int H = Math.Min(S(780), Screen.PrimaryScreen.WorkingArea.Height - S(40));
            var save = Button(L.T("Save"), true);
            var cancel = Button(L.T("Cancel"), false);
            var reset = Button(L.T("Reset to defaults"), false);
            var header = new DialogHeader(L.T("Gamepad")) { Dock = DockStyle.Top };
            header.Height = header.PreferredHeight;
            int W = Math.Min(Math.Max(S(900), save.Width + cancel.Width + reset.Width + 2 * S(16) + header.TextLeft + right),
                             Screen.PrimaryScreen.WorkingArea.Width - S(40));
            ClientSize = new Size(W, H);
            header.CloseClicked += (s, e) => { if (Save()) CloseWith(true); };
            Drag(header);
            Drag(this);
            Paint += (s, e) => { using (var pen = new Pen(Theme.DialogLine)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };

            int left = header.TextLeft;
            int bh = S(54), by = H - bh - S(30);
            int x = W - right;
            foreach (var b in new[] { save, cancel, reset }) { x -= b.Width; b.Location = new Point(x, by); x -= S(16); }
            save.Click += (s, e) => { if (Save()) CloseWith(true); };
            cancel.Click += (s, e) => CloseWith(false);
            reset.Click += (s, e) => ResetDefaults();

            var page = Page(left, header.Height + S(18), W - left - S(24), by - S(18) - (header.Height + S(18)));
            BuildPage(page);
            Controls.AddRange(new Control[] { page, save, cancel, reset });
            Controls.Add(header);
            LoadValues();
            RefreshStatus();
        }

        void BuildPage(Panel page)
        {
            var t = Table(page);

            Add(t, Section(L.T("Input")));
            modeAuto = new PillRadio(L.T("AUTO")); modeMnk = new PillRadio(L.T("KEYBOARD & MOUSE")); modePad = new PillRadio(L.T("CONTROLLER ONLY"));
            Add(t, Segments(modeAuto, modeMnk, modePad));
            Add(t, Note(L.T("Auto uses whatever you touched last. Controller only ignores the keyboard and mouse. A pad is read through larp itself, so Steam Input and DS4Windows must be closed: they hide the pad.")));

            Add(t, Section(L.T("Button prompts")));
            promptAuto = new PillRadio(L.T("AUTO")); promptKeys = new PillRadio(L.T("KEYBOARD")); promptXbox = new PillRadio(L.T("XBOX")); promptPs = new PillRadio(L.T("PLAYSTATION"));
            Add(t, Segments(promptAuto, promptKeys, promptXbox, promptPs));
            Add(t, Note(L.T("Which buttons the game shows. PlayStation replaces the Xbox letters with the pad's symbols; it needs a larp build that has them.")));

            Add(t, Section(L.T("DualSense")));
            // SDL3.dll in bin\ makes larp read pads through SDL, and its own DualSense reader (triggers, light bar) then
            // isn't started: the same warning Controls shows
            string sdl = Path.Combine(pkg.Bin, "SDL3.dll");
            if (File.Exists(sdl))
            {
                var sdlNote = Note(L.T("SDL3.dll is in larp's bin folder. While it's there, larp reads controllers through SDL, and the adaptive triggers and light bar don't get anything from the game."));
                sdlNote.ForeColor = Theme.PictureWarn;
                Add(t, sdlNote);
            }
            dsTriggers = Check(L.T("Adaptive triggers")); Add(t, dsTriggers);
            Add(t, Section(L.T("Trigger strength")));
            strengthPills = new[] { new PillRadio(L.T("STRONG")), new PillRadio(L.T("MEDIUM")), new PillRadio(L.T("WEAK")) };
            Add(t, Segments(strengthPills));
            dsHaptics = Check(L.T("Haptics over USB (the game's vibration through the DualSense's own motors)")); Add(t, dsHaptics);
            Add(t, Section(L.T("Light bar")));
            lightPills = new[] { new PillRadio(L.T("GAME"), 8.5f), new PillRadio(L.T("RED"), 8.5f), new PillRadio(L.T("AMBER"), 8.5f),
                                 new PillRadio(L.T("PINK"), 8.5f), new PillRadio(L.T("WHITE"), 8.5f), new PillRadio(L.T("CUSTOM…"), 8.5f) };
            lightPills[5].Click += (s, e) => PickLightColour();
            Add(t, Segments(lightPills));
            dsLimiter = Check(L.T("Adaptive speed limiter (the R2 notch in cars, as on a PS5)")); Add(t, dsLimiter);
            dsDualSense = Check(L.T("DualSense support (the PS5 patch's own triggers, haptics, rumble and light bar)")); Add(t, dsDualSense);
            Add(t, Note(L.T("The last two are the PS5 patch's: a larp built from the CNF source with the DualSense patch. Other builds ignore them, and nothing breaks.")));

            Add(t, Section(L.T("PS5 patch")));
            ps5Saves = Check(L.T("Load PS5 saves (the patch's save support)")); Add(t, ps5Saves);
            Add(t, Note(L.T("Lets the game list decrypted PS5 saves under Load Game. Converting them is not done here: the patch's own tool does that. Games saved by the Xbox build still load with or without this.")));

            Add(t, Section(L.T("Diagnostics")));
            dsLog = Check(L.T("Write what is sent to the pad into the game's log, four times a second")); Add(t, dsLog);
            dsRecord = Check(L.T("Record the haptics into dualsense_haptics.wav in the game folder")); Add(t, dsRecord);
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0, S(6), 0, S(4)) };
            var again = Pill(L.T("CHECK NOW"));
            again.Click += (s, e) => RefreshStatus();
            var openLog = Pill(L.T("OPEN LOG"));
            openLog.Margin = new Padding(S(12), 0, 0, 0);
            openLog.Click += (s, e) => { try { if (File.Exists(pkg.LogFile)) System.Diagnostics.Process.Start("notepad.exe", "\"" + pkg.LogFile + "\""); } catch (Exception ex) { statusLabel.Text = ex.Message; } };
            buttons.Controls.Add(again);
            buttons.Controls.Add(openLog);
            Add(t, buttons);
            statusLabel = Note(L.T("Reading the last run's log…"));
            Add(t, statusLabel);

            Add(t, Section(L.T("Gamepads")));
            Add(t, Note(L.T("Xbox pads, plus DualShock 4 and DualSense pads over USB or Bluetooth, work without any setup. The haptics go through the pad's own USB audio, so a DualSense needs a cable for them.")));
            Add(t, Note(L.T("Ignition only passes a setting to larp if you changed it from the default. A switch passed this way wins over larp's own F10 > Controls. Builds without these settings ignore them.")));
        }

        void PickLightColour()
        {
            using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true })
            {
                if (customLight != null && customLight.Length == 6 && int.TryParse(customLight, System.Globalization.NumberStyles.HexNumber, null, out int rgb))
                    dlg.Color = Color.FromArgb(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    customLight = dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2");
            }
            lightPills[5].Text = customLight != null ? "#" + customLight : L.T("CUSTOM…");
            lightPills[5].Invalidate();
        }

        // ---------------------------------------------------------------- values

        void LoadValues()
        {
            var ini = Package.ReadIni(pkg.LauncherIni);
            string M(string k, string d) => ini.TryGetValue(k, out string v) && v.Length > 0 ? v.ToLowerInvariant() : d;
            string mode = M("controls_mode", "auto");
            (mode == "mnk" ? modeMnk : mode == "pad" ? modePad : modeAuto).Checked = true;
            string prompts = M("prompts", "auto");
            (prompts == "keys" ? promptKeys : prompts == "xbox" ? promptXbox : prompts == "playstation" ? promptPs : promptAuto).Checked = true;
            dsTriggers.Checked = M("ds_triggers", "1") != "0";
            dsHaptics.Checked = M("ds_haptics", "1") != "0";
            dsLimiter.Checked = M("ds_limiter", "1") != "0";
            dsDualSense.Checked = M("ds_dualsense", "1") != "0";
            ps5Saves.Checked = M("ps5_saves", "0") == "1";
            dsLog.Checked = M("ds_log", "0") == "1";
            dsRecord.Checked = M("ds_record", "0") == "1";
            strengthPills[Math.Max(0, Array.IndexOf(StrengthNames, M("ds_trigger_strength", "strong")))].Checked = true;
            string light = M("ds_lightbar", "");
            int li = Array.IndexOf(LightNames, light);
            if (li < 0 && light.Length == 6) { customLight = light.ToUpperInvariant(); li = 5; lightPills[5].Text = "#" + customLight; }
            lightPills[Math.Max(0, li)].Checked = true;
        }

        void ResetDefaults()
        {
            modeAuto.Checked = true; promptAuto.Checked = true;
            dsTriggers.Checked = true; dsHaptics.Checked = true; dsLimiter.Checked = true; dsDualSense.Checked = true;
            ps5Saves.Checked = false; dsLog.Checked = false; dsRecord.Checked = false;
            lightPills[0].Checked = true;
            strengthPills[0].Checked = true;
        }

        bool Save()
        {
            try
            {
                int li = Array.FindIndex(lightPills, p => p.Checked);
                Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string>
                {
                    ["controls_mode"] = modeMnk.Checked ? "mnk" : modePad.Checked ? "pad" : "auto",
                    ["prompts"] = promptKeys.Checked ? "keys" : promptXbox.Checked ? "xbox" : promptPs.Checked ? "playstation" : "auto",
                    ["ds_triggers"] = dsTriggers.Checked ? "1" : "0",
                    ["ds_haptics"] = dsHaptics.Checked ? "1" : "0",
                    ["ds_limiter"] = dsLimiter.Checked ? "1" : "0",
                    ["ds_dualsense"] = dsDualSense.Checked ? "1" : "0",
                    ["ps5_saves"] = ps5Saves.Checked ? "1" : "0",
                    ["ds_log"] = dsLog.Checked ? "1" : "0",
                    ["ds_record"] = dsRecord.Checked ? "1" : "0",
                    ["ds_trigger_strength"] = StrengthNames[Math.Max(0, Array.FindIndex(strengthPills, p => p.Checked))],
                    ["ds_lightbar"] = li == 5 ? customLight ?? "" : li > 0 ? LightNames[li] : "",
                });
                return true;
            }
            catch (Exception ex)
            {
                Dialog.Show(this, L.T("Gamepad"), L.T("Couldn't save the gamepad settings.") + "\n\n" + ex.Message);
                return false;
            }
        }

        /// <summary>The LARP_* switches for this page's choices, as launcher.ini keeps them: only those changed from the
        /// default, since a switch wins over larp's own F10 > Controls.</summary>
        public static Dictionary<string, string> Environment(Dictionary<string, string> launcherIni)
        {
            string M(string k, string d) => launcherIni.TryGetValue(k, out string v) && v.Length > 0 ? v.ToLowerInvariant() : d;
            var env = new Dictionary<string, string>();
            string mode = M("controls_mode", "auto");
            if (mode != "auto") env["LARP_CONTROLS"] = mode;
            string prompts = M("prompts", "auto");
            if (prompts != "auto") env["LARP_PROMPTS"] = prompts;
            if (M("ds_triggers", "1") == "0") env["LARP_DS_TRIGGERS"] = "0";
            string strength = M("ds_trigger_strength", "strong");
            if (strength == "medium" || strength == "weak") env["LARP_DS_TRIGGER_STRENGTH"] = strength;
            if (M("ds_haptics", "1") == "0") env["LARP_DS_HAPTICS"] = "0";
            string light = M("ds_lightbar", "");
            if (light.Length > 0) env["LARP_DS_LIGHTBAR"] = light;
            if (M("ds_limiter", "1") == "0") env["LARP_DS_SPEED_LIMITER"] = "0";
            if (M("ds_dualsense", "1") == "0") env["LARP_DUALSENSE"] = "0";
            if (M("ps5_saves", "0") == "1") env["LARP_PATCH"] = Ps5Patch;
            if (M("ds_log", "0") == "1") env["LARP_DS_LOG"] = "1";
            if (M("ds_record", "0") == "1") env["LARP_DS_RECORD"] = "1";
            return env;
        }

        // ---------------------------------------------------------------- what the last run said

        string Tail(int count)
        {
            try
            {
                if (!File.Exists(pkg.LogFile)) return "";
                var q = new Queue<string>();
                foreach (string l in File.ReadLines(pkg.LogFile)) { q.Enqueue(l); if (q.Count > count) q.Dequeue(); }
                return string.Join("\n", q);
            }
            catch { return ""; }
        }

        void RefreshStatus()
        {
            if (statusLabel == null) return;
            string text = Tail(1200);
            if (text.Length == 0)
            {
                statusLabel.Text = L.T("No log yet: start the game once, then check again.");
                statusLabel.ForeColor = Theme.DialogText;
                return;
            }
            var ds = text.Split('\n').Where(l => l.IndexOf("DualSense:", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            bool unknownBuild = text.IndexOf("unknown build", StringComparison.OrdinalIgnoreCase) >= 0;
            bool psPrompts = text.IndexOf("PlayStation symbols: hook placed", StringComparison.OrdinalIgnoreCase) >= 0;
            var lines = new List<string>();
            if (unknownBuild) lines.Add(L.T("The prompts hook found another build of the game than the patch was made for."));
            if (psPrompts) lines.Add(L.T("PlayStation button symbols: hook placed."));
            if (ds.Count > 0)
            {
                lines.Add(L.T("The last run's log has the pad:"));
                lines.AddRange(ds.Take(4));
                statusLabel.ForeColor = Theme.Good;
            }
            else
            {
                lines.Add(L.T("The log has no DualSense lines: this larp build doesn't carry the PS5 patch, or the pad isn't plugged in by USB."));
                statusLabel.ForeColor = Theme.PictureWarn;
            }
            statusLabel.Text = string.Join("\n", lines);
        }

        // ---------------------------------------------------------------- the frame (as Controls')

        public bool Saved { get; private set; }
        bool closing;

        void CloseWith(bool saved)
        {
            if (closing) return;
            closing = true;
            Saved = saved;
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
            };
        }

        PillButton Button(string text, bool primary)
        {
            var b = new PillButton(text, primary, 11f);
            b.Size = new Size(Math.Max(S(170), b.TextWidth + S(64)), S(54));
            return b;
        }

        PillButton Pill(string text) => Button(text, false);

        Panel Page(int x, int y, int w, int h)
        {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), AutoScroll = true, BackColor = Theme.Dialog };
            p.HandleCreated += (s, e) => { try { SetWindowTheme(p.Handle, Theme.Light ? "Explorer" : "DarkMode_Explorer", null); } catch { } };
            return p;
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        TableLayoutPanel Table(Panel page)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Theme.Dialog, Padding = new Padding(0, 0, S(20), S(10)) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.Controls.Add(t);
            return t;
        }

        static void Add(TableLayoutPanel t, Control c) { t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.Controls.Add(c); }

        Label Section(string text) => new Label
        {
            Text = Theme.Case(text), Font = Theme.Z(Theme.Section), ForeColor = Theme.Label, AutoSize = true, UseMnemonic = false,
            Margin = new Padding(S(1), S(14), 0, S(8)),
        };

        Label Note(string text) => new Label
        {
            Text = text, Font = Theme.Z(Theme.Body), ForeColor = Theme.DialogText, AutoSize = true, UseMnemonic = false,
            MaximumSize = new Size(S(660), 0), Margin = new Padding(S(1), S(8), 0, S(8)),
        };

        BoxCheck Check(string text) => new BoxCheck(text) { Font = Theme.Z(Theme.Body), Margin = new Padding(0, S(6), 0, S(4)) };

        Control Segments(params PillRadio[] buttons) => new SegmentRow(buttons, S(46), S(12)) { Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, S(6)) };

        /// <summary>A row of pills of equal width; when their words don't fit side by side, they go on as many rows as
        /// needed (as Controls' own).</summary>
        sealed class SegmentRow : Panel
        {
            readonly PillRadio[] buttons;
            readonly int rowH, gap;

            public SegmentRow(PillRadio[] buttons, int rowH, int gap)
            {
                this.buttons = buttons; this.rowH = rowH; this.gap = gap;
                Controls.AddRange(buttons);
                Height = rowH;
            }

            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                int w = ClientSize.Width;
                if (w <= 0) return;
                int need = buttons.Max(b => TextRenderer.MeasureText(b.Text, b.Font).Width) + rowH + gap;
                int perRow = buttons.Length;
                while (perRow > 1 && (w - (perRow - 1) * gap) / perRow < need) perRow--;
                perRow = Math.Max(1, perRow);
                int rows = (int)Math.Ceiling(buttons.Length / (double)perRow);
                int height = rows * rowH + (rows - 1) * gap;
                if (Height != height) Height = height;
                for (int i = 0; i < buttons.Length; i++)
                {
                    int r = i / perRow, c = i % perRow;
                    int count = Math.Min(perRow, buttons.Length - r * perRow);
                    int bw = (w - (count - 1) * gap) / Math.Max(1, count);
                    buttons[i].Bounds = new Rectangle(c * (bw + gap), r * (rowH + gap), bw, rowH);
                }
            }
        }
    }
}