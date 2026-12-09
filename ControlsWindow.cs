// Settings > Edit controls: a popup with two tabs. Keyboard & mouse writes controls.ini (next to options.ini, read
// by larp when the game starts: sensitivity, inverting, driving and every key); Controller keeps its choices in
// launcher.ini and hands them to larp as LARP_* switches at launch (input mode, button prompts, DualSense).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Ignition
{
    sealed class ControlsWindow : Form
    {
        /// <summary>controls.ini's keys: the key, what it does in GTA VI, and larp's built-in default (Modern PC).
        /// controls.ini names larp's keys after the Xbox buttons they press, as GTA V used them (sprint is A, jump is
        /// X, reload is B, crouch is the left stick); GTA VI's Default control scheme gives those buttons other jobs (A
        /// jumps, X reloads and hits, B crouches, the left stick runs), so the labels say what the game does with the
        /// button, and the button.</summary>
        public static readonly (string Key, string Label, string Default)[] Bindings =
        {
            ("move_up", "Move forward / Gas", "W"),
            ("move_down", "Move back / Brake", "S"),
            ("move_left", "Move left / Steer left", "A"),
            ("move_right", "Move right / Steer right", "D"),
            ("sprint", "Jump / climb (A)", "SHIFT"),
            ("crouch", "Sprint (left stick click)", "CTRL"),
            ("reload", "Crouch (B)", "R"),
            ("jump", "Reload / melee (X)", "SPACE"),
            ("melee", "Reload / melee, more keys (X)", ""),
            ("enter_vehicle", "Interact / enter vehicle (Y)", "F"),
            ("handbrake", "Handbrake at the wheel (A)", "SPACE"),
            ("weapon_wheel", "Weapon wheel / loadout (LB)", "TAB"),
            ("cover", "Cover (RB)", "Q"),
            ("look_behind", "Look behind (right stick click)", "C"),
            ("focus", "Focus / special (both sticks)", "CAPSLOCK"),
            ("aim_key", "Aim (LT), besides the right mouse button", "Z"),
            ("shoot_key", "Shoot (RT), besides the left mouse button", "X"),
            ("view", "Map (View)", "V"),
            ("menu", "Pause menu (Menu)", "ESC"),
            ("pause", "Pause menu, another key", "P"),
            ("map", "Pause menu, a third key", "M"),
            ("confirm", "Confirm in menus (A)", "ENTER"),
            ("cancel", "Back in menus (B)", "BACKSPACE"),
            ("dpad_up", "Phone (D-pad up)", "UP"),
            ("dpad_down", "D-pad down", "DOWN"),
            ("dpad_left", "D-pad left", "LEFT"),
            ("dpad_right", "D-pad right", "RIGHT"),
            ("interact", "D-pad right, another key", "E"),
        };

        /// <summary>The PC layout: larp's own Classic PC preset, key for key (larp's mouse.rs, CLASSIC_PRESET: PC keys on
        /// the buttons that do those things in GTA VI's Default scheme, so Space jumps, Shift runs and Ctrl crouches).
        /// It is written as "profile = classic", so larp itself adds the keys a newer build brings (it did not while
        /// Ignition wrote its own variant as a custom profile, and those actions had no keys).</summary>
        public static readonly (string Key, string Value)[] PcLayout =
        {
            ("move_up", "W"), ("move_down", "S"), ("move_left", "A"), ("move_right", "D"),
            ("walk", "G"),
            ("sprint", "SPACE"),
            ("jump", "B"),
            ("crouch", "SHIFT"),
            ("reload", "CTRL"),
            ("enter_vehicle", "F, E"),
            ("interact", "none"),
            ("weapon_wheel", "TAB"),
            ("cover", "Q, MOUSE3"),
            ("look_behind", "C"),
            ("focus", "CAPSLOCK"),
            ("confirm", "ENTER"),
            ("cancel", "BACKSPACE"),
            ("view", "V, M"),
            ("menu", "ESC"),
            ("pause", "P"),
            ("map", "none"),
            ("dpad_up", "UP, T"),
            ("dpad_down", "DOWN"),
            ("dpad_left", "LEFT"),
            ("dpad_right", "RIGHT"),
            ("aim_key", "Z"),
            ("shoot_key", "X"),
            ("handbrake", "SPACE"),
            ("right_stick_mouse", "ALT"),
            ("horn", "G"),
            ("radio_wheel", "Q"),
            ("headlights", "H"),
            ("left_stick_drag", "MOUSE4"),
            ("right_stick_drag", "R, MOUSE5"),
            ("flight_throttle_up", "NUMADD"),
            ("flight_throttle_down", "NUMSUBTRACT"),
            ("flight_yaw_left", "Q, NUM7"),
            ("flight_yaw_right", "E, NUM9"),
            ("flight_pitch_down", "W, NUM8"),
            ("flight_pitch_up", "S, NUM5"),
            ("flight_roll_left", "A, NUM4"),
            ("flight_roll_right", "D, NUM6"),
            ("flight_fire", "SPACE, NUM0"),
            ("flight_gear", "G"),
        };

        /// <summary>Every controls.ini key that binds a key or mouse button (larp's binding_key_names, with the old
        /// names): what a layout replaces.</summary>
        static IEnumerable<string> BindingNames =>
            Bindings.Select(b => b.Key).Concat(PcLayout.Select(p => p.Key)).Concat(OldNames)
                .Concat(new[] { "rightstickmouse", "flightthrottleup", "flightthrottledown", "flightyawleft", "flightyawright",
                                "flightpitchdown", "flightpitchup", "flightrollleft", "flightrollright", "flightfire", "flightgear" })
                .Distinct(StringComparer.OrdinalIgnoreCase);

        public enum Layout { Pc, Modern, Custom }

        static string Norm(string v) => string.Join(",", (v ?? "").Split(',').Select(p => p.Trim().ToUpperInvariant()).Where(p => p.Length > 0));

        /// <summary>Which layout a controls.ini holds, as larp reads it: no bindings is larp's default, Classic PC (Pc),
        /// unless the profile says modern; "profile = classic" or exactly its keys is Pc (an older Ignition's PC
        /// layout, "layout = pc", too); only larp's built-in keys is Modern; anything else is Custom.</summary>
        public static Layout LayoutOf(Dictionary<string, string> ini)
        {
            string prof = ini.TryGetValue("profile", out string p0) ? p0.Trim().ToLowerInvariant() : "";
            if (ini.TryGetValue("layout", out string lay) && lay.Trim().Equals("pc", StringComparison.OrdinalIgnoreCase)) return Layout.Pc;
            var bound = BindingNames.Where(ini.ContainsKey).ToList();
            if (bound.Count == 0) return prof == "modern" || prof == "default" ? Layout.Modern : Layout.Pc;
            if (prof == "custom") return Layout.Custom;
            bool pcKeys = PcLayout.All(p => !ini.TryGetValue(p.Key, out string v) || Norm(v) == Norm(p.Value))
                          && bound.All(k => PcLayout.Any(p => p.Key.Equals(k, StringComparison.OrdinalIgnoreCase)));
            if (pcKeys && (prof == "classic" || prof == "")) return Layout.Pc;
            bool modern = bound.All(k =>
            {
                var b = Bindings.FirstOrDefault(x => x.Key.Equals(k, StringComparison.OrdinalIgnoreCase));
                if (b.Key == null) return false; // an old name, or a key only a preset binds
                string v = Norm(ini[k]);
                return v == Norm(b.Default) || (b.Default.Length == 0 && v == "NONE");
            });
            return modern ? Layout.Modern : Layout.Custom;
        }

        /// <summary>Writes a layout's bindings into controls.ini (the other settings stay): Pc every key of it, Modern
        /// none (larp's defaults).</summary>
        public static void WriteLayout(string controlsIni, Layout layout, Dictionary<string, string> more = null)
        {
            EnsureFile(controlsIni);
            RemoveIniKeys(controlsIni, BindingNames.Append("profile").Append("layout"));
            var values = more != null ? new Dictionary<string, string>(more) : new Dictionary<string, string>();
            if (layout == Layout.Pc) foreach (var (k, v) in PcLayout) values[k] = v;
            // larp's F10 shows the profile: Classic PC for the PC layout (larp's own preset), Modern for its built-in keys
            values["profile"] = layout == Layout.Modern ? "modern" : "classic";
            Package.WriteIni(controlsIni, values);
        }

        static void EnsureFile(string controlsIni)
        {
            if (File.Exists(controlsIni)) return;
            File.WriteAllText(controlsIni, "; Keyboard and mouse controls for larp, written by Ignition (Settings > Edit controls).\r\n; Read when the game starts; larp's F10 > Controls edits it too.\r\n");
        }

        /// <summary>Whether the installed larp is larp-dilih, whose controls.ini is its own keymap: sections of actions
        /// ([foot] run = Shift, …) for the game's Classic control scheme, where larp's names are pad buttons. larp's
        /// layout written into it means other actions there (larp's crouch = Shift is dilih's crouch), so Ignition
        /// leaves its keys alone.</summary>
        public static bool OwnKeymap(Package pkg)
        {
            try
            {
                string ini = Path.Combine(pkg.Root, "controls.ini");
                if (File.Exists(ini) && File.ReadLines(ini).Any(l => System.Text.RegularExpressions.Regex.IsMatch(l,
                        @"^\s*\[\s*(general|foot|vehicle|aim|menu)\s*\]", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
                    return true;
                if (Package.ReadIni(pkg.LauncherIni).TryGetValue("larp_repo_installed", out string repo)
                    && repo.Trim().Equals(GitHub.DilihRepo, StringComparison.OrdinalIgnoreCase))
                    return true;
                return File.Exists(pkg.BuildFile) && File.ReadAllText(pkg.BuildFile).IndexOf("dilih", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        /// <summary>A dilih controls.ini that an older Ignition wrote larp's layout into (its "profile" line, which dilih
        /// doesn't have): moved aside as controls.ini.ignition-backup, so dilih plays with its own keys again. Returns
        /// the backup's name, or null when nothing was moved.</summary>
        public static string RepairOwnKeymap(Package pkg)
        {
            string ini = Path.Combine(pkg.Root, "controls.ini");
            if (!File.Exists(ini)) return null;
            bool ours = File.ReadLines(ini).Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s*(profile|layout)\s*=",
                            System.Text.RegularExpressions.RegexOptions.IgnoreCase) || l.Contains("written by Ignition"));
            if (!ours) return null;
            string backup = ini + ".ignition-backup";
            if (File.Exists(backup)) backup = ini + ".ignition-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Move(ini, backup);
            return Path.GetFileName(backup);
        }

        /// <summary>Once: a controls.ini with larp's built-in layout (or none) gets the PC layout, whose keys do in GTA VI
        /// what their names say. Returns true when it was changed.</summary>
        public static bool MoveToPcLayoutOnce(Package pkg)
        {
            if (OwnKeymap(pkg)) return false;
            var mine = Package.ReadIni(pkg.LauncherIni);
            string controlsIni = Path.Combine(pkg.Root, "controls.ini");
            var ini = File.Exists(controlsIni) ? Package.ReadIni(controlsIni) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            mine.TryGetValue("controls_layout_checked", out string done);
            if (done == "2") return false;
            if (done == "1")
            {
                // an older Ignition's PC layout (its own variant, saved as a custom profile, so newer larp builds added
                // none of their keys to it): larp's Classic PC from now on, the other settings kept
                bool old = ini.TryGetValue("layout", out string lay) && lay.Trim().Equals("pc", StringComparison.OrdinalIgnoreCase);
                if (old) WriteLayout(controlsIni, Layout.Pc);
                Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["controls_layout_checked"] = "2" });
                return old;
            }
            // larp's defaults, unless picked in larp's F10 (which writes "profile = modern"): that one is a choice
            bool picked = ini.TryGetValue("profile", out string prof) && prof.Trim().Equals("modern", StringComparison.OrdinalIgnoreCase);
            bool change = LayoutOf(ini) == Layout.Modern && !picked;
            if (change) WriteLayout(controlsIni, Layout.Pc);
            Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["controls_layout_checked"] = "2" });
            return change;
        }

        /// <summary>The other names larp takes for a binding (Darner's bindings.ini names, as larp's mouse.rs lists them).
        /// larp reads the old name first, so one left in the file would win over Ignition's.</summary>
        static readonly Dictionary<string, string[]> Aliases = new Dictionary<string, string[]>
        {
            ["move_up"] = new[] { "moveup" }, ["move_down"] = new[] { "movedown" }, ["move_left"] = new[] { "moveleft" }, ["move_right"] = new[] { "moveright" },
            ["sprint"] = new[] { "a" }, ["jump"] = new[] { "x" }, ["reload"] = new[] { "b" }, ["enter_vehicle"] = new[] { "y" },
            ["weapon_wheel"] = new[] { "lb" }, ["cover"] = new[] { "rb" }, ["crouch"] = new[] { "ls" }, ["look_behind"] = new[] { "rs" },
            ["menu"] = new[] { "start" }, ["view"] = new[] { "back", "select" },
            ["dpad_up"] = new[] { "dpadup" }, ["dpad_down"] = new[] { "dpaddown" }, ["dpad_left"] = new[] { "dpadleft" }, ["dpad_right"] = new[] { "dpadright" },
            ["shoot_key"] = new[] { "rt" }, ["aim_key"] = new[] { "lt" },
        };
        static IEnumerable<string> OldNamesOf(string key) => Aliases.TryGetValue(key, out var a) ? a : Enumerable.Empty<string>();
        static IEnumerable<string> OldNames => Aliases.Values.SelectMany(a => a);

        /// <summary>Takes the lines that set any of <paramref name="names"/> out of an ini file (comments stay).</summary>
        static void RemoveIniKeys(string path, IEnumerable<string> names)
        {
            if (!File.Exists(path)) return;
            var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            var lines = File.ReadAllLines(path).ToList();
            int before = lines.Count;
            lines.RemoveAll(l =>
            {
                string code = l.Split(';', '#')[0];
                int eq = code.IndexOf('=');
                return eq > 0 && set.Contains(code.Substring(0, eq).Trim());
            });
            if (lines.Count != before) File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", new System.Text.UTF8Encoding(false));
        }

        readonly Package pkg;
        readonly string controlsIni;
        /// <summary>larp-dilih (<see cref="OwnKeymap"/>): its keys are its own file's, and Ignition doesn't write them.</summary>
        readonly bool ownKeymap;
        Label ownKeymapStatus;
        readonly Dictionary<string, PillButton> keyButtons = new Dictionary<string, PillButton>();
        readonly Dictionary<string, string> keys = new Dictionary<string, string>();
        PillButton capturing;
        NumericUpDown sensitivity;
        BoxCheck invertY, invertWheel, keyboardDriving, autoCenter, dsTriggers, dsRumble, viseMnk;
        PillRadio layoutPc, layoutModern, layoutCustom;
        bool applyingLayout;
        PillRadio modeAuto, modeMnk, modePad, promptAuto, promptKeys, promptXbox, promptPs, camDirect, camStick;
        PillRadio[] lightPills, strengthPills;
        static readonly string[] StrengthNames = { "strong", "medium", "weak" };
        string customLight;
        Panel kbmPage, padPage;
        Point dragFrom;

        int S(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);

        public ControlsWindow(Package pkg)
        {
            this.pkg = pkg;
            controlsIni = Path.Combine(pkg.Root, "controls.ini");
            ownKeymap = OwnKeymap(pkg);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Dialog;
            ForeColor = Theme.Text;
            Font = Theme.Z(Theme.Body);
            KeyPreview = true;
            DoubleBuffered = true;
            Text = L.T("Controls");

            int right = S(44);
            int H = Math.Min(S(780), Screen.PrimaryScreen.WorkingArea.Height - S(40));
            // buttons, bottom right, the main one white (as in the popups); the window widens when their words need it
            var save = Button(L.T("Save"), true);
            var cancel = Button(L.T("Cancel"), false);
            var reset = Button(L.T("Reset to defaults"), false);
            var header = new DialogHeader(L.T("Controls")) { Dock = DockStyle.Top };
            header.Height = header.PreferredHeight;
            int W = Math.Min(Math.Max(S(900), save.Width + cancel.Width + reset.Width + 2 * S(16) + header.TextLeft + right),
                             Screen.PrimaryScreen.WorkingArea.Width - S(40));
            ClientSize = new Size(W, H);
            // closing the window keeps what was changed (only Cancel throws it away): a change that waits for Save was
            // easily lost, and the game then started with the old controls
            header.CloseClicked += (s, e) => { if (Save()) CloseWith(true); };
            Drag(header);
            int left = header.TextLeft;

            // the two tabs
            var tabKbm = new PillRadio(L.T("KEYBOARD & MOUSE")) { Checked = true };
            var tabPad = new PillRadio(L.T("CONTROLLER"));
            int tabW = Math.Max(S(460), 2 * (Math.Max(TextRenderer.MeasureText(tabKbm.Text, tabKbm.Font).Width, TextRenderer.MeasureText(tabPad.Text, tabPad.Font).Width) + S(56)) + S(12));
            var tabs = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Location = new Point(left, header.Height + S(18)), Size = new Size(Math.Min(tabW, W - left - right), S(46)) };
            tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            tabKbm.Dock = DockStyle.Fill; tabKbm.Margin = new Padding(0, 0, S(12), 0);
            tabPad.Dock = DockStyle.Fill; tabPad.Margin = new Padding(0);
            tabs.Controls.Add(tabKbm, 0, 0); tabs.Controls.Add(tabPad, 1, 0);

            int bh = S(54), by = H - bh - S(30);
            int x = W - right;
            foreach (var b in new[] { save, cancel, reset }) { x -= b.Width; b.Location = new Point(x, by); x -= S(16); }
            save.Click += (s, e) => { if (Save()) CloseWith(true); };
            cancel.Click += (s, e) => CloseWith(false);
            reset.Click += (s, e) => ResetDefaults(kbmPage.Visible);

            int top = tabs.Bottom + S(18), pageH = by - S(18) - top;
            kbmPage = Page(left, top, W - left - S(24), pageH);
            padPage = Page(left, top, W - left - S(24), pageH);
            padPage.Visible = false;
            BuildKeyboardPage(kbmPage);
            BuildControllerPage(padPage);
            tabKbm.CheckedChanged += (s, e) => { if (tabKbm.Checked) { padPage.Visible = false; kbmPage.Visible = true; } };
            tabPad.CheckedChanged += (s, e) => { if (tabPad.Checked) { kbmPage.Visible = false; padPage.Visible = true; EndCapture(); } };

            Controls.AddRange(new Control[] { kbmPage, padPage, tabs, save, cancel, reset });
            Controls.Add(header);
            Drag(this);
            Paint += (s, e) => { using (var pen = new Pen(Theme.DialogLine)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };
            LoadValues();
        }

        PillButton Button(string text, bool primary)
        {
            var b = new PillButton(text, primary, 11f);
            b.Size = new Size(Math.Max(S(170), b.TextWidth + S(64)), S(54)); // as Dialog's buttons
            return b;
        }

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

        /// <summary>A row of pills of equal width; when their words don't fit side by side (long translations, a
        /// small window), they go on as many rows as needed.</summary>
        Control Segments(params PillRadio[] buttons) => new SegmentRow(buttons, S(46), S(12)) { Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, S(6)) };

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
                int need = buttons.Max(b => TextRenderer.MeasureText(b.Text, b.Font).Width) + 2 * rowH / 2 + gap;
                int perRow = buttons.Length;
                while (perRow > 1 && (w - (perRow - 1) * gap) / perRow < need) perRow--;
                int rows = (buttons.Length + perRow - 1) / perRow;
                for (int i = 0; i < buttons.Length; i++)
                {
                    int r = i / perRow, c = i % perRow;
                    int inRow = Math.Min(perRow, buttons.Length - r * perRow);
                    int bw = (w - (inRow - 1) * gap) / inRow;
                    buttons[i].Bounds = new Rectangle(c * (bw + gap), r * (rowH + gap / 2), bw, rowH);
                }
                int h = rows * rowH + (rows - 1) * (gap / 2);
                if (Height != h) Height = h;
            }
        }

        // ---------------------------------------------------------------- keyboard & mouse

        /// <summary>The keyboard page for larp-dilih: its own keymap, by situation, edited in place in its controls.ini
        /// (larp's key list and layouts mean other actions there). Its keys need the game's Classic control scheme.</summary>
        void BuildOwnKeymapPage(Panel page)
        {
            // the larp-only controls the rest of the window reads and resets, not shown here
            invertWheel = Check(""); keyboardDriving = Check(""); autoCenter = Check("");
            camDirect = new PillRadio(""); camStick = new PillRadio("");
            layoutPc = new PillRadio(""); layoutModern = new PillRadio(""); layoutCustom = new PillRadio("");

            var t = Table(page);
            Add(t, Section(L.T("Keys")));
            var scheme = Note(L.T("larp-dilih's keys only do what their names say with the game's Classic control scheme. In the game, open Settings > Controls and set Control scheme to Classic. With the Default scheme, Shift jumps, Space hits and V crouches."));
            scheme.ForeColor = Theme.Accent;
            Add(t, scheme);
            Add(t, Note(L.T("Click a key, then press the new key or mouse button. Right-click a key to clear it. Ignition saves them to dilih's controls.ini, by situation, and dilih reads it when the game starts.") + " " + L.T("Esc keeps the old key.")));
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, S(6), 0, 0), Dock = DockStyle.Top };
            var open = new PillButton(L.T("Open controls.ini"), false, 9.75f);
            var putBack = new PillButton(L.T("Put back dilih's keys"), false, 9.75f);
            foreach (var b in new[] { open, putBack })
            {
                b.Size = new Size(b.TextWidth + S(56), S(46));
                b.Margin = new Padding(0, 0, S(12), S(6));
                row.Controls.Add(b);
            }
            Add(t, row);
            ownKeymapStatus = Note("");
            Add(t, ownKeymapStatus);
            open.Click += (s, e) =>
            {
                try
                {
                    if (File.Exists(controlsIni)) SaveOwnKeymap(); // what is changed here is in the file it opens
                    string what = File.Exists(controlsIni) ? controlsIni : pkg.Root;
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(what) { UseShellExecute = true });
                }
                catch (Exception ex) { ownKeymapStatus.Text = ex.Message; }
            };
            putBack.Click += (s, e) => PutBackDilihKeys();

            Add(t, Section(L.T("Mouse")));
            var sensRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Dock = DockStyle.Top };
            sensRow.Controls.Add(new Label { Text = L.T("Sensitivity"), AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, S(8), S(16), 0) });
            sensitivity = new NumericUpDown
            {
                Minimum = 0.05m, Maximum = 10m, Increment = 0.05m, DecimalPlaces = 2, Value = 1m, Width = S(100),
                BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Right,
                Margin = new Padding(0, S(5), 0, 0),
            };
            sensRow.Controls.Add(sensitivity);
            Add(t, sensRow);
            invertY = Check(L.T("Invert up and down")); Add(t, invertY);
            viseMnk = Check(L.T("Also VISE's own mouse and keyboard (vise-mnk)")); Add(t, viseMnk);
            Add(t, Note(L.T("VISE, the mod loader, has its own mouse and keyboard that acts as a second controller. Together with larp's, it makes the camera jitter, flips the prompts between keys and pad buttons, and counts presses twice. That's why Ignition keeps it off. Only turn it on if larp's mouse and keyboard don't work for you.")));

            dilihRows = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0) };
            dilihRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Add(t, dilihRows);
            if (File.Exists(controlsIni)) FillDilihRows();
            else FetchDilihKeys(L.T("Getting dilih's keys from GitHub…"));
        }

        TableLayoutPanel dilihRows;
        /// <summary>dilih's keys as the file had them when read (what Save compares with).</summary>
        readonly Dictionary<string, string> dilihRead = new Dictionary<string, string>();
        string dilihSensRead, dilihInvertRead;

        /// <summary>Lists dilih's keys from its controls.ini, a heading for each situation.</summary>
        void FillDilihRows()
        {
            dilihRows.SuspendLayout();
            try
            {
                foreach (Control c in dilihRows.Controls.Cast<Control>().ToList()) c.Dispose();
                dilihRows.Controls.Clear(); dilihRows.RowStyles.Clear();
                foreach (var id in dilihRead.Keys) { keyButtons.Remove(id); keys.Remove(id); }
                dilihRead.Clear();
                var all = DilihKeymap.Read(controlsIni);
                // the situations dilih names, in its order, then any others the file has
                var order = DilihKeymap.Situations.Select(x => x.Section).Concat(all.Select(b => b.Section)).Distinct().ToList();
                foreach (string section in order)
                {
                    var here = all.Where(b => b.Section == section).ToList();
                    if (here.Count == 0) continue;
                    string label = DilihKeymap.Situations.FirstOrDefault(x => x.Section == section).Label;
                    dilihRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    dilihRows.Controls.Add(Section(label != null ? L.T(label) : section));
                    var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0) };
                    grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(220)));
                    foreach (var b in here)
                    {
                        if (dilihRead.ContainsKey(b.Id)) continue; // a line set twice: dilih reads the first
                        dilihRead[b.Id] = b.Keys;
                        keys[b.Id] = b.Keys;
                        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(42)));
                        grid.Controls.Add(new Label { Text = DilihKeymap.ActionLabel(b.Action), AutoSize = false, Dock = DockStyle.Fill, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0), UseMnemonic = false });
                        var button = new PillButton("", false, 9.75f) { Dock = DockStyle.Fill, Margin = new Padding(0, S(3), 0, S(3)) };
                        string id = b.Id;
                        button.MouseDown += (s, e) => KeyButtonMouse(id, button, e);
                        keyButtons[id] = button;
                        grid.Controls.Add(button);
                        ShowKey(id);
                    }
                    dilihRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    dilihRows.Controls.Add(grid);
                }
                dilihSensRead = DilihKeymap.MouseSetting(controlsIni, "sensitivity");
                dilihInvertRead = DilihKeymap.MouseSetting(controlsIni, "invert_y");
                if (decimal.TryParse(dilihSensRead, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal sv))
                    sensitivity.Value = Math.Max(sensitivity.Minimum, Math.Min(sensitivity.Maximum, sv));
                invertY.Checked = dilihInvertRead == "1";
                ownKeymapStatus.Text = "";
            }
            catch (Exception ex) { ownKeymapStatus.Text = ex.Message; }
            finally { dilihRows.ResumeLayout(true); }
        }

        /// <summary>dilih's own controls.ini from GitHub (in the background), then its keys listed.</summary>
        void FetchDilihKeys(string status)
        {
            ownKeymapStatus.Text = status;
            System.Threading.Tasks.Task.Run(() => DilihKeymap.Download(pkg, controlsIni)).ContinueWith(task =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    if (task.IsFaulted)
                        ownKeymapStatus.Text = L.F("Couldn't get dilih's keys from GitHub ({0}). Until then dilih plays with its built-in keys.",
                            task.Exception?.GetBaseException().Message);
                    else FillDilihRows();
                }));
            });
        }

        /// <summary>The current controls.ini kept as a backup, and dilih's own downloaded again.</summary>
        void PutBackDilihKeys()
        {
            EndCapture();
            try
            {
                if (File.Exists(controlsIni))
                {
                    string backup = controlsIni + ".ignition-backup";
                    if (File.Exists(backup)) backup = controlsIni + ".ignition-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Move(controlsIni, backup);
                    FetchDilihKeys(L.F("Your keys are in {0} now. Getting dilih's keys from GitHub…", Path.GetFileName(backup)));
                }
                else FetchDilihKeys(L.T("Getting dilih's keys from GitHub…"));
            }
            catch (Exception ex) { ownKeymapStatus.Text = ex.Message; }
        }

        /// <summary>The keys and mouse settings changed here, written into dilih's controls.ini in place.</summary>
        void SaveOwnKeymap()
        {
            if (!File.Exists(controlsIni) || dilihRead.Count == 0) return;
            var changed = dilihRead.Where(kv => keys.TryGetValue(kv.Key, out string now) && now != kv.Value)
                                   .ToDictionary(kv => kv.Key, kv => keys[kv.Key]);
            var mouse = new Dictionary<string, string>();
            string sens = sensitivity.Value.ToString("0.0#", CultureInfo.InvariantCulture);
            if (dilihSensRead == null || !decimal.TryParse(dilihSensRead, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal was) || was != sensitivity.Value)
                mouse["sensitivity"] = sens;
            if ((dilihInvertRead == "1") != invertY.Checked) mouse["invert_y"] = invertY.Checked ? "1" : "0";
            if (changed.Count == 0 && mouse.Count == 0) return;
            DilihKeymap.Write(controlsIni, changed, mouse);
            foreach (var kv in changed) dilihRead[kv.Key] = kv.Value;
            if (mouse.TryGetValue("sensitivity", out string ns)) dilihSensRead = ns;
            if (mouse.TryGetValue("invert_y", out string ni)) dilihInvertRead = ni;
        }

        void BuildKeyboardPage(Panel page)
        {
            if (ownKeymap) { BuildOwnKeymapPage(page); return; }
            var t = Table(page);
            Add(t, Section(L.T("Mouse")));
            var sensRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Dock = DockStyle.Top };
            sensRow.Controls.Add(new Label { Text = L.T("Sensitivity"), AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, S(8), S(16), 0) });
            sensitivity = new NumericUpDown
            {
                Minimum = 0.05m, Maximum = 10m, Increment = 0.05m, DecimalPlaces = 2, Value = 1m, Width = S(100),
                BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Right,
                Margin = new Padding(0, S(5), 0, 0),
            };
            sensRow.Controls.Add(sensitivity);
            Add(t, sensRow);
            invertY = Check(L.T("Invert up and down")); Add(t, invertY);
            invertWheel = Check(L.T("Invert the mouse wheel")); Add(t, invertWheel);
            Add(t, Section(L.T("Mouse camera")));
            camDirect = new PillRadio(L.T("DIRECT")); camStick = new PillRadio(L.T("AS A STICK"));
            Add(t, Segments(camDirect, camStick));
            Add(t, Note(L.T("Direct moves the camera exactly as far as the mouse moves, with no smoothing or dead zone. Pick it if the mouse feels jittery or slow to start. As a stick treats the mouse like a controller's right stick, the way older larp builds did.")));
            viseMnk = Check(L.T("Also VISE's own mouse and keyboard (vise-mnk)")); Add(t, viseMnk);
            Add(t, Note(L.T("VISE, the mod loader, has its own mouse and keyboard that acts as a second controller. Together with larp's, it makes the camera jitter, flips the prompts between keys and pad buttons, and counts presses twice. That's why Ignition keeps it off. Only turn it on if larp's mouse and keyboard don't work for you.")));

            Add(t, Section(L.T("Driving")));
            keyboardDriving = Check(L.T("Keyboard driving: move forward and back are gas and brake at the wheel")); Add(t, keyboardDriving);
            autoCenter = Check(L.T("The vehicle camera turns back behind the vehicle by itself")); Add(t, autoCenter);

            Add(t, Section(L.T("Keys")));
            layoutPc = new PillRadio(L.T("PC")); layoutModern = new PillRadio(L.T("MODERN")); layoutCustom = new PillRadio(L.T("CUSTOM"));
            Add(t, Segments(layoutPc, layoutModern, layoutCustom));
            layoutPc.Click += (s, e) => ApplyLayout(Layout.Pc);
            layoutModern.Click += (s, e) => ApplyLayout(Layout.Modern);
            Add(t, Note(L.T("PC is larp's own Classic PC layout and matches the game's Default control scheme. Space jumps, Shift runs, Ctrl crouches, B is melee, and F and E interact. larp adds the keys of newer builds to it automatically. Modern is larp's older layout, which puts jump on Shift. Only pick it if the game's control scheme is set to Classic. If you change a key, the layout becomes Custom.")));
            Add(t, Note(L.T("Click a key, then press the new key or mouse button. Right-click a key to put the PC layout's key back.") + " " + L.T("Esc keeps the old key.")));
            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(190)));
            foreach (var (key, label, _) in Bindings)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));
                grid.Controls.Add(new Label { Text = L.T(label), AutoSize = false, Dock = DockStyle.Fill, ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0) });
                var b = new PillButton("", false, 9.75f) { Dock = DockStyle.Fill, Margin = new Padding(0, S(4), 0, S(4)) };
                string k = key;
                b.MouseDown += (s, e) => KeyButtonMouse(k, b, e);
                keyButtons[key] = b;
                grid.Controls.Add(b);
            }
            Add(t, grid);
            Add(t, Note(L.T("Ignition saves these to controls.ini next to options.ini, and larp reads it when the game starts. Older larp builds don't read it. Newer builds also let you edit it in the game under F10 > Controls.")));
        }

        void KeyButtonMouse(string key, PillButton b, MouseEventArgs e)
        {
            if (capturing == b)
            {
                // a mouse button binds while waiting for a key
                string m = e.Button == MouseButtons.Left ? "MOUSE1" : e.Button == MouseButtons.Right ? "MOUSE2" : e.Button == MouseButtons.Middle ? "MOUSE3"
                         : e.Button == MouseButtons.XButton1 ? "MOUSE4" : e.Button == MouseButtons.XButton2 ? "MOUSE5" : null;
                if (m != null) SetKey(key, m);
                EndCapture();
                return;
            }
            EndCapture();
            if (e.Button == MouseButtons.Right) { SetKey(key, PcKey(key)); return; }
            if (e.Button != MouseButtons.Left) return;
            capturing = b;
            b.Text = L.T("PRESS A KEY…");
            b.Invalidate();
        }

        void EndCapture()
        {
            if (capturing == null) return;
            var b = capturing;
            capturing = null;
            string key = keyButtons.First(kv => kv.Value == b).Key;
            ShowKey(key);
        }

        /// <summary>The PC layout's key for a row ("" when it has none).</summary>
        static string PcKey(string key)
        {
            var p = PcLayout.FirstOrDefault(x => x.Key == key);
            return p.Key == null || p.Value.Equals("none", StringComparison.OrdinalIgnoreCase) ? "" : p.Value;
        }

        void SetKey(string key, string value)
        {
            keys[key] = value;
            ShowKey(key);
            if (!applyingLayout && layoutCustom != null) layoutCustom.Checked = true;
        }

        /// <summary>Puts a layout's keys in the rows (saved with Save).</summary>
        void ApplyLayout(Layout layout)
        {
            applyingLayout = true;
            try
            {
                foreach (var (key, _, def) in Bindings)
                {
                    string v = def;
                    if (layout == Layout.Pc) v = PcKey(key);
                    SetKey(key, v);
                }
            }
            finally { applyingLayout = false; }
            (layout == Layout.Pc ? layoutPc : layoutModern).Checked = true;
        }

        void ShowKey(string key)
        {
            var b = keyButtons[key];
            b.Text = keys.TryGetValue(key, out string v) && v.Length > 0 ? v.ToUpperInvariant() : L.T("NOT SET");
            b.Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capturing != null)
            {
                // Esc cancels: the old key stays (it opens the game's own menu, so it can't be an action's key)
                if ((keyData & Keys.KeyCode) == Keys.Escape) { EndCapture(); return true; }
                string name = KeyName(keyData & Keys.KeyCode);
                if (name != null && ownKeymap) name = DilihKeymap.KeyName(name);
                if (name != null)
                {
                    string key = keyButtons.First(kv => kv.Value == capturing).Key;
                    capturing = null;
                    SetKey(key, name);
                }
                return true; // the key is taken, not used by the window
            }
            if (keyData == Keys.Escape) { if (Save()) CloseWith(true); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>A Windows key as controls.ini names it (larp's own names), or null for one larp doesn't read.</summary>
        static string KeyName(Keys k)
        {
            if (k >= Keys.A && k <= Keys.Z) return k.ToString();
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return "NUM" + (k - Keys.NumPad0);
            if (k >= Keys.F1 && k <= Keys.F12) return "F" + (k - Keys.F1 + 1);
            switch (k)
            {
                case Keys.ShiftKey: return (GetKeyState(0xA1) & 0x8000) != 0 ? "RSHIFT" : "SHIFT";
                case Keys.ControlKey: return (GetKeyState(0xA3) & 0x8000) != 0 ? "RCTRL" : "CTRL";
                case Keys.Menu: return (GetKeyState(0xA5) & 0x8000) != 0 ? "RALT" : "ALT";
                case Keys.Space: return "SPACE";
                case Keys.Return: return "ENTER";
                case Keys.Escape: return "ESC";
                case Keys.Back: return "BACKSPACE";
                case Keys.Tab: return "TAB";
                case Keys.Up: return "UP";
                case Keys.Down: return "DOWN";
                case Keys.Left: return "LEFT";
                case Keys.Right: return "RIGHT";
                case Keys.Capital: return "CAPSLOCK";
                case Keys.Insert: return "INSERT";
                case Keys.Delete: return "DELETE";
                case Keys.Home: return "HOME";
                case Keys.End: return "END";
                case Keys.PageUp: return "PAGEUP";
                case Keys.PageDown: return "PAGEDOWN";
                case Keys.OemMinus: return "MINUS";
                case Keys.Oemplus: return "EQUALS";
                case Keys.Oemcomma: return "COMMA";
                case Keys.OemPeriod: return "PERIOD";
                case Keys.OemQuestion: return "SLASH";
                case Keys.OemSemicolon: return "SEMICOLON";
                case Keys.OemOpenBrackets: return "LBRACKET";
                case Keys.OemCloseBrackets: return "RBRACKET";
                case Keys.OemPipe: case Keys.OemBackslash: return "BACKSLASH";
                case Keys.Oemtilde: return "GRAVE";
                case Keys.OemQuotes: return "QUOTE";
            }
            return null;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetKeyState(int vk);

        // ---------------------------------------------------------------- controller

        void BuildControllerPage(Panel page)
        {
            var t = Table(page);
            Add(t, Section(L.T("Input")));
            modeAuto = new PillRadio(L.T("AUTO")); modeMnk = new PillRadio(L.T("KEYBOARD & MOUSE")); modePad = new PillRadio(L.T("CONTROLLER ONLY"));
            Add(t, Segments(modeAuto, modeMnk, modePad));
            Add(t, Note(L.T("Auto uses whatever you touched last. A controller wins while you use it, and the keyboard and mouse take over once it has been idle for a moment. Keyboard & mouse keeps your keys working with a pad plugged in. Controller ignores the keyboard and mouse.")));

            Add(t, Section(L.T("Button prompts")));
            promptAuto = new PillRadio(L.T("AUTO")); promptKeys = new PillRadio(L.T("KEYBOARD")); promptXbox = new PillRadio(L.T("XBOX")); promptPs = new PillRadio(L.T("PLAYSTATION"));
            Add(t, Segments(promptAuto, promptKeys, promptXbox, promptPs));
            Add(t, Note(L.T("This picks which buttons the game shows, and the game checks it when it starts. Auto only shows keys when no controller is connected, so a pad left plugged in, Steam Input, DS4Windows or vJoy all make it show controller buttons. To always see your keys, pick Keyboard here or Keyboard & mouse above.")));

            Add(t, Section(L.T("DualSense")));
            // SDL3.dll in bin\ makes larp read pads through SDL, and then its own DualSense reader (the triggers, the
            // light bar) isn't started: said here, with a way to turn it off
            string sdl = Path.Combine(pkg.Bin, "SDL3.dll");
            if (File.Exists(sdl))
            {
                var sdlNote = Note(L.T("SDL3.dll is in larp's bin folder. While it's there, larp reads controllers through SDL, and the adaptive triggers and light bar don't get anything from the game."));
                sdlNote.ForeColor = Theme.PictureWarn;
                Add(t, sdlNote);
                var sdlOff = new PillButton(L.T("Turn SDL3.dll off"), false, 9.75f) { Margin = new Padding(0, S(2), 0, S(8)) };
                sdlOff.Size = new Size(Math.Max(S(200), sdlOff.TextWidth + S(48)), S(44));
                sdlOff.Click += (s, e) =>
                {
                    try
                    {
                        string off = sdl + ".off";
                        if (File.Exists(off)) File.Delete(off);
                        File.Move(sdl, off);
                        sdlNote.Text = L.T("Ignition renamed SDL3.dll to SDL3.dll.off. The adaptive triggers and light bar will work the next time you start the game.");
                        sdlNote.ForeColor = Theme.Good;
                        sdlOff.Visible = false;
                    }
                    catch (Exception ex) { sdlNote.Text = L.T("Couldn't rename SDL3.dll:") + " " + ex.Message; }
                };
                Add(t, sdlOff);
            }
            dsTriggers = Check(L.T("Adaptive triggers")); Add(t, dsTriggers);
            dsRumble = Check(L.T("Haptics over USB (the game's vibration through the DualSense's own motors)")); Add(t, dsRumble);
            Add(t, Section(L.T("Trigger strength")));
            strengthPills = new[] { new PillRadio(L.T("STRONG")), new PillRadio(L.T("MEDIUM")), new PillRadio(L.T("WEAK")) };
            Add(t, Segments(strengthPills));
            Add(t, Section(L.T("Light bar")));
            lightPills = new[] { new PillRadio(L.T("GAME"), 8.5f), new PillRadio(L.T("RED"), 8.5f), new PillRadio(L.T("AMBER"), 8.5f),
                                 new PillRadio(L.T("PINK"), 8.5f), new PillRadio(L.T("WHITE"), 8.5f), new PillRadio(L.T("CUSTOM…"), 8.5f) };
            lightPills[5].Click += (s, e) => PickLightColour();
            Add(t, Segments(lightPills));

            Add(t, Section(L.T("Gamepads")));
            Add(t, Note(L.T("Xbox pads, plus DualShock 4 and DualSense pads over USB or Bluetooth, work without any setup. Close Steam and DS4Windows before you play, because they hide the pad from larp.")));
            Add(t, Note(L.T("Ignition only passes a setting to larp if you changed it from the default. A setting passed this way overrides larp's own F10 > Controls. If you leave everything at the defaults, F10 decides. Builds that don't have these settings ignore them.")));
        }

        void PickLightColour()
        {
            using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true })
            {
                if (customLight != null && customLight.Length == 6 && int.TryParse(customLight, NumberStyles.HexNumber, null, out int rgb))
                    dlg.Color = Color.FromArgb(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    customLight = dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2");
            }
            lightPills[5].Text = customLight != null ? "#" + customLight : L.T("CUSTOM…");
            lightPills[5].Invalidate();
        }

        static readonly string[] LightNames = { "", "red", "amber", "magenta", "white" };

        // ---------------------------------------------------------------- values

        void LoadValues()
        {
            if (!ownKeymap) LoadKeys();
            LoadLauncherValues();
        }

        /// <summary>larp's keys and mouse options from controls.ini (not for dilih, whose file is its own).</summary>
        void LoadKeys()
        {
            var ini = File.Exists(controlsIni) ? Package.ReadIni(controlsIni) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string Get(string k, string d) => ini.TryGetValue(k, out string v) ? v : d;
            sensitivity.Value = decimal.TryParse(Get("sensitivity", "1.0"), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal sv)
                ? Math.Max(sensitivity.Minimum, Math.Min(sensitivity.Maximum, sv)) : 1m;
            invertY.Checked = Get("invert_y", "0") == "1";
            invertWheel.Checked = Get("wheel_invert", "0") == "1";
            keyboardDriving.Checked = Get("keyboard_driving", "0") == "1";
            autoCenter.Checked = Get("vehicle_auto_center", "1") != "0";
            var layout = LayoutOf(ini);
            foreach (var (key, _, def) in Bindings)
            {
                // an old-style name (a, x, lt, …) is what larp reads first, so it is what the game uses; a key the file
                // doesn't name is the layout's (larp fills the Classic PC keys in itself)
                string v = Get(key, layout == Layout.Pc ? PcKey(key) : def);
                foreach (string old in OldNamesOf(key)) if (ini.TryGetValue(old, out string ov)) { v = ov; break; }
                keys[key] = v.Trim().Equals("none", StringComparison.OrdinalIgnoreCase) ? "" : v.Trim();
            }
            (layout == Layout.Pc ? layoutPc : layout == Layout.Modern ? layoutModern : layoutCustom).Checked = true;
            // "jump = SPACE, G" written by an older Ignition: the first key on jump's line, the second on melee's (both
            // press the X button). The PC layout's list stays whole.
            if (layout == Layout.Custom && !ini.ContainsKey("melee") && keys["jump"].Contains(","))
            {
                var parts = keys["jump"].Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
                keys["jump"] = parts.FirstOrDefault() ?? "";
                keys["melee"] = parts.Length > 1 ? parts[1] : "";
            }
            foreach (var (key, _, _) in Bindings) ShowKey(key);
        }

        /// <summary>The controller and mouse options Ignition keeps in launcher.ini.</summary>
        void LoadLauncherValues()
        {
            var mine = Package.ReadIni(pkg.LauncherIni);
            string M(string k, string d) => mine.TryGetValue(k, out string v) ? v.ToLowerInvariant() : d;
            string mode = M("controls_mode", "auto");
            (mode == "mnk" ? modeMnk : mode == "pad" ? modePad : modeAuto).Checked = true;
            string prompts = M("prompts", "auto");
            (prompts == "keys" ? promptKeys : prompts == "xbox" ? promptXbox : prompts == "playstation" ? promptPs : promptAuto).Checked = true;
            (M("mouse_camera", "direct") == "stick" ? camStick : camDirect).Checked = true;
            viseMnk.Checked = M("vise_mnk", "0") == "1";
            dsTriggers.Checked = M("ds_triggers", "1") != "0";
            dsRumble.Checked = M("ds_haptics", "1") != "0";
            strengthPills[Math.Max(0, Array.IndexOf(StrengthNames, M("ds_trigger_strength", "strong")))].Checked = true;
            string light = M("ds_lightbar", "");
            int li = Array.IndexOf(LightNames, light);
            if (li < 0 && light.Length == 6) { customLight = light.ToUpperInvariant(); li = 5; lightPills[5].Text = "#" + customLight; }
            lightPills[Math.Max(0, li)].Checked = true;
        }

        void ResetDefaults(bool keyboard)
        {
            if (keyboard && ownKeymap) { viseMnk.Checked = false; PutBackDilihKeys(); }
            else if (keyboard)
            {
                sensitivity.Value = 1m; invertY.Checked = false; invertWheel.Checked = false; keyboardDriving.Checked = false; autoCenter.Checked = true;
                camDirect.Checked = true; viseMnk.Checked = false;
                ApplyLayout(Layout.Pc);
            }
            else
            {
                modeAuto.Checked = true; promptAuto.Checked = true; dsTriggers.Checked = true; dsRumble.Checked = true; lightPills[0].Checked = true;
                strengthPills[0].Checked = true;
            }
        }

        bool Save()
        {
            EndCapture();
            try
            {
                if (!ownKeymap) EnsureFile(controlsIni);
                var values = new Dictionary<string, string>
                {
                    ["sensitivity"] = sensitivity.Value.ToString("0.0#", CultureInfo.InvariantCulture),
                    ["invert_y"] = invertY.Checked ? "1" : "0",
                    ["wheel_invert"] = invertWheel.Checked ? "1" : "0",
                    ["vehicle_auto_center"] = autoCenter.Checked ? "1" : "0",
                    ["keyboard_driving"] = keyboardDriving.Checked ? "1" : "0",
                };
                if (ownKeymap) SaveOwnKeymap(); // dilih's own controls.ini: only the lines changed here, in place
                else if (layoutPc.Checked) WriteLayout(controlsIni, Layout.Pc, values);
                else if (layoutModern.Checked) WriteLayout(controlsIni, Layout.Modern, values);
                else
                {
                    foreach (var (key, _, _) in Bindings)
                        if (key != "melee" && key != "jump") values[key] = keys.TryGetValue(key, out string v) && v.Length > 0 ? v : "none";
                    // older larp builds have one key list for the X button: jump, then melee, read only when jump isn't
                    // set. So melee goes on jump's line, after jump's keys ("jump = R, G"), and its own line goes
                    string jump = keys.TryGetValue("jump", out string jv) ? jv : "", melee = keys.TryGetValue("melee", out string mv) ? mv : "";
                    var x = jump.Split(',').Concat(melee.Split(',')).Select(k => k.Trim()).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    values["jump"] = x.Count > 0 ? string.Join(", ", x) : "none";
                    values["profile"] = "custom";
                    RemoveIniKeys(controlsIni, OldNames.Append("melee").Append("layout"));
                    Package.WriteIni(controlsIni, values);
                }

                int li = Array.FindIndex(lightPills, p => p.Checked);
                Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string>
                {
                    ["controls_mode"] = modeMnk.Checked ? "mnk" : modePad.Checked ? "pad" : "auto",
                    ["prompts"] = promptKeys.Checked ? "keys" : promptXbox.Checked ? "xbox" : promptPs.Checked ? "playstation" : "auto",
                    ["mouse_camera"] = camStick.Checked ? "stick" : "direct",
                    ["vise_mnk"] = viseMnk.Checked ? "1" : "0",
                    ["ds_triggers"] = dsTriggers.Checked ? "1" : "0",
                    ["ds_haptics"] = dsRumble.Checked ? "1" : "0",
                    ["ds_trigger_strength"] = StrengthNames[Math.Max(0, Array.FindIndex(strengthPills, p => p.Checked))],
                    ["ds_lightbar"] = li == 5 ? customLight ?? "" : li > 0 ? LightNames[li] : "",
                });
                return true;
            }
            catch (Exception ex)
            {
                Dialog.Show(this, L.T("Controls"), L.T("Couldn't save the controls.") + "\n\n" + ex.Message);
                return false;
            }
        }

        /// <summary>The LARP_* switches for the Controller tab's choices, as launcher.ini keeps them: only those changed
        /// from larp's own default. larp takes a switch over its F10 > Controls setting, so one sent always (the
        /// triggers, the mouse camera, as Ignition did) froze that setting in F10, and the player's change there did
        /// nothing.</summary>
        public static Dictionary<string, string> Environment(Dictionary<string, string> launcherIni)
        {
            string M(string k, string d) => launcherIni.TryGetValue(k, out string v) && v.Length > 0 ? v.ToLowerInvariant() : d;
            var env = new Dictionary<string, string>();
            string mode = M("controls_mode", "auto");
            if (mode != "auto") env["LARP_CONTROLS"] = mode;
            string prompts = M("prompts", "auto");
            if (prompts != "auto") env["LARP_PROMPTS"] = prompts;
            if (M("mouse_camera", "direct") == "stick") env["LARP_MOUSE_CAMERA"] = "stick";
            if (M("ds_triggers", "1") == "0") env["LARP_DS_TRIGGERS"] = "0";
            string strength = M("ds_trigger_strength", "strong");
            if (strength == "medium" || strength == "weak") env["LARP_DS_TRIGGER_STRENGTH"] = strength;
            if (M("ds_haptics", "1") == "0") env["LARP_DS_HAPTICS"] = "0";
            string light = M("ds_lightbar", "");
            if (light.Length > 0) env["LARP_DS_LIGHTBAR"] = light;
            return env;
        }

        // ---------------------------------------------------------------- the frame (as Dialog's)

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
                dragFrom = p;
            };
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } // CS_DROPSHADOW
        }

        protected override void OnLoad(EventArgs e) { Opacity = 0; base.OnLoad(e); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Anim.FadeForm(this, 1, 160); }
    }
}
