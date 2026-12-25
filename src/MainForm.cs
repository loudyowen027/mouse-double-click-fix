using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MouseDoubleClickFix
{
    class MainForm : Form
    {
        readonly Settings settings;
        readonly Engine engine = new Engine();
        readonly MouseHook hook;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly CheckBox[] on = new CheckBox[Engine.Count];
        readonly NumericUpDown[] ms = new NumericUpDown[Engine.Count];
        readonly Label[] result = new Label[Engine.Count];
        readonly double[] lastUp = new double[Engine.Count];
        readonly Label status = new Label(), pad = new Label();
        readonly ListBox log = new ListBox();
        readonly System.Windows.Forms.Timer finish = new System.Windows.Forms.Timer();
        Calibration cal; int calButton;

        // Simple mode: detect the bad buttons and fix them, with nothing to configure.
        const int SimplePresses = 10, AdvancedPresses = 20;
        public Action<bool> SetAutoStart = delegate(bool v) { Settings.AutoStart = v; };
        readonly CheckBox auto;
        readonly TableLayoutPanel simple, root;
        readonly Label title = new Label(), simplePad = new Label();
        readonly Button undo = new Button();
        readonly Label[] state = new Label[Engine.Count];
        readonly LinkLabel[] remove = new LinkLabel[Engine.Count];
        readonly string[] verdict = new string[Engine.Count];
        readonly System.Windows.Forms.Timer simpleTick = new System.Windows.Forms.Timer();
        ButtonTests tests = new ButtonTests(SimplePresses);
        int current = -1;   // the button pressed last, or -1
        GameWatcher watcher;
        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();
        bool loading = true;

        public MainForm(Settings s)
        {
            settings = s; hook = new MouseHook(engine);
            Text = "Mouse Double Click Fix"; Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(640, 560); MinimumSize = new Size(600, 520);
            StartPosition = FormStartPosition.CenterScreen; Icon = MakeIcon(Brushes.SteelBlue);

            root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
            status.AutoSize = true; status.Font = new Font(Font, FontStyle.Bold); status.Margin = new Padding(3, 0, 3, 8);
            root.Controls.Add(status);

            TableLayoutPanel grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, Dock = DockStyle.Top };
            for (int c = 0; c < 3; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.Controls.Add(Text2("Filter")); grid.Controls.Add(Text2("Ignore within (ms)"));
            grid.Controls.Add(Text2("")); grid.Controls.Add(Text2("Calibration result"));
            for (int i = 0; i < Engine.Count; i++)
            {
                int b = i; lastUp[b] = double.NaN;
                on[b] = new CheckBox { Text = (Btn)b + " button", AutoSize = true, Checked = s.On[b], Margin = new Padding(3, 6, 12, 3) };
                ms[b] = new NumericUpDown { Minimum = 10, Maximum = 200, Value = s.Ms[b], Width = 70 };
                Button go = new Button { Text = "Calibrate", AutoSize = true };
                result[b] = Text2("Not tested");
                on[b].CheckedChanged += delegate { Changed(); };
                ms[b].ValueChanged += delegate { Changed(); };
                go.Click += delegate { StartCalibration(b); };
                grid.Controls.Add(on[b]); grid.Controls.Add(ms[b]); grid.Controls.Add(go); grid.Controls.Add(result[b]);
            }
            root.Controls.Add(grid);

            FlowLayoutPanel options = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(3, 8, 3, 8) };
            auto = new CheckBox { Text = "Start with Windows", AutoSize = true, Checked = Settings.AutoStart, Margin = new Padding(3, 6, 12, 3) };
            auto.CheckedChanged += delegate { SetAutoStart(auto.Checked); };
            CheckBox pause = new CheckBox { Text = "Turn off while a game is active", AutoSize = true, Checked = s.PauseForGames, Margin = new Padding(3, 6, 12, 3) };
            pause.CheckedChanged += delegate { settings.PauseForGames = pause.Checked; Changed(); };
            Button edit = new Button { Text = "Edit game list", AutoSize = true };
            edit.Click += delegate { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + settings.GamesPath + "\""); };
            options.Controls.AddRange(new Control[] { auto, pause, edit });
            root.Controls.Add(options);

            pad.Dock = DockStyle.Fill; pad.BorderStyle = BorderStyle.FixedSingle; pad.BackColor = Color.White;
            pad.ForeColor = Color.Black; pad.TextAlign = ContentAlignment.MiddleCenter; pad.Font = new Font("Segoe UI", 11f);
            pad.MouseDown += PadDown; pad.MouseUp += PadUp;
            log.Dock = DockStyle.Fill; log.Font = new Font("Consolas", 9f); log.IntegralHeight = false;
            root.Controls.Add(pad); root.Controls.Add(log);
            for (int r = 0; r < 3; r++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 45)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            LinkLabel toSimple = new LinkLabel { Text = "Back to simple mode", AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
            toSimple.LinkClicked += delegate { ShowSimple(); };
            root.Controls.Add(toSimple); root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Visible = false;
            simple = BuildSimple();
            Controls.Add(root); Controls.Add(simple);

            finish.Interval = 400; finish.Tick += delegate { finish.Stop(); EndCalibration(); };
            simpleTick.Interval = 100; simpleTick.Tick += delegate { FinishSimple(); SimpleText(); };
            VisibleChanged += delegate { if (Visible) ShowSimple(); else StopTests(); };
            IdleText(); loading = false;
        }

        // ---- simple mode --------------------------------------------------

        TableLayoutPanel BuildSimple()
        {
            TableLayoutPanel p = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(20) };
            title.AutoSize = true; title.Font = new Font("Segoe UI", 16f, FontStyle.Bold); title.Margin = new Padding(3, 0, 3, 12);
            simplePad.Dock = DockStyle.Fill; simplePad.BorderStyle = BorderStyle.FixedSingle; simplePad.ForeColor = Color.Black;
            simplePad.TextAlign = ContentAlignment.MiddleCenter; simplePad.Font = new Font("Segoe UI", 14f);
            simplePad.MouseDown += delegate(object o, MouseEventArgs e) { SimpleEvent(IndexOf(e.Button), true, clock.Elapsed.TotalMilliseconds); };
            simplePad.MouseUp += delegate(object o, MouseEventArgs e) { SimpleEvent(IndexOf(e.Button), false, clock.Elapsed.TotalMilliseconds); };
            TableLayoutPanel list = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Top, Margin = new Padding(0, 10, 0, 0) };
            list.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); list.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < Engine.Count; i++)
            {
                int b = i; Padding space = new Padding(3, 4, 16, 4);
                state[b] = new Label { AutoSize = true, Margin = space };
                remove[b] = new LinkLabel { Text = "Remove fix", AutoSize = true, Margin = space, AccessibleName = "Remove fix from the " + (Btn)b + " button" };
                remove[b].LinkClicked += delegate { RemoveFix(b); };
                list.Controls.Add(new Label { Text = (Btn)b + " button", AutoSize = true, Margin = space }, 0, b);
                list.Controls.Add(state[b], 1, b); list.Controls.Add(remove[b], 2, b);   // fixed cells: hidden links must not shift the rest
            }
            FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 10, 0, 0) };
            undo.Text = "Remove all fixes"; undo.AutoSize = true; undo.Click += delegate { RemoveFix(-1); };
            LinkLabel adv = new LinkLabel { Text = "Advanced settings", AutoSize = true, Margin = new Padding(3, 9, 3, 3) };
            adv.LinkClicked += delegate { StopTests(); simple.Visible = false; root.Visible = true; };
            row.Controls.AddRange(new Control[] { undo, adv });
            p.Controls.Add(title); p.Controls.Add(simplePad); p.Controls.Add(list); p.Controls.Add(row);
            p.RowStyles.Add(new RowStyle(SizeType.AutoSize)); p.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); p.RowStyles.Add(new RowStyle(SizeType.AutoSize)); p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return p;
        }

        // Stops whatever test is running and puts the filter back to work.
        void StopTests()
        {
            finish.Stop(); simpleTick.Stop();
            cal = null; engine.Bypass = false; IdleText();
        }

        void ShowSimple()
        {
            StopTests(); root.Visible = false; simple.Visible = true;
            tests = new ButtonTests(SimplePresses); current = -1;
            Array.Clear(verdict, 0, verdict.Length); Array.Clear(engine.Blocked, 0, Engine.Count);
            SimpleText(); simpleTick.Start();
        }

        // The filter stays on here. A button without a fix is not filtered, so its bounces
        // are seen; on a fixed button only bounces longer than its limit get through.
        void SimpleEvent(int b, bool down, double t)
        {
            if (b < 0) return;
            if (!down) { tests.Up(b, t); return; }
            tests.Down(b, t); current = b; SimpleText();
        }

        void FinishSimple()
        {
            for (int b = 0; b < Engine.Count; b++)
            {
                Calibration c = tests.Finished(b, clock.Elapsed.TotalMilliseconds);
                if (c == null) continue;
                bool wasFixed = settings.On[b];
                if (c.Result == Verdict.Faulty)
                {
                    int limit = wasFixed ? Math.Max(settings.Ms[b], c.RecommendedMs) : c.RecommendedMs;
                    if (!engine.AnyOn) auto.Checked = true;   // only for the first fix, so turning it off later is respected
                    ms[b].Value = limit; on[b].Checked = true; verdict[b] = null;
                    result[b].Text = "FAULTY: " + c.Bounces + " extra clicks, filter set to " + limit + " ms";
                }
                else if (!wasFixed) verdict[b] = c.Result == Verdict.Healthy ? "Fine, no double clicks" : "Could not tell, press it a little slower";
            }
        }

        void SimpleText()
        {
            System.Collections.Generic.List<string> names = new System.Collections.Generic.List<string>();
            for (int b = 0; b < Engine.Count; b++)
            {
                bool isFixed = settings.On[b]; int n = tests.Presses(b);
                if (isFixed) names.Add(((Btn)b).ToString());
                Set(state[b], isFixed ? "Fixed, extra clicks blocked: " + engine.Blocked[b] : n > 0 ? n + " / " + SimplePresses : verdict[b] ?? "Not tested");
                state[b].ForeColor = isFixed ? Color.FromArgb(20, 110, 45) : n > 0 || verdict[b] != null ? SystemColors.ControlText : SystemColors.GrayText;
                remove[b].Visible = isFixed;
            }
            bool any = names.Count > 0;
            undo.Visible = names.Count > 1;
            Set(title, any ? Names.Join(names) + (names.Count == 1 ? " button fixed" : " buttons fixed") : "Which mouse buttons double click?");
            simplePad.BackColor = any ? Color.FromArgb(226, 244, 229) : Color.White;

            string text; int presses = current < 0 ? 0 : tests.Presses(current);
            if (any && !hook.Installed) text = status.Text;
            else if (current >= 0 && !settings.On[current] && presses > 0) text = (Btn)current + " button\n\n" + presses + " / " + SimplePresses + "\n\nKeep pressing it";
            else if (current >= 0 && !settings.On[current] && verdict[current] != null) text = (Btn)current + " button: " + verdict[current] + ".\n\nPress another button " + SimplePresses + " times to test it.";
            else if (any) text = (names.Count == Engine.Count ? "Every button is fixed.\n\nYou" : "Does another button double click too?\nPress it here " + SimplePresses + " times as well.\n\nIf not, you") + " can close this window.\nThe fix keeps running" + (auto.Checked ? " and starts with Windows." : ".");
            else text = "Press each bad button here " + SimplePresses + " times.\nYou can test more than one. The rest is automatic.";
            Set(simplePad, text);
        }
        static void Set(Label l, string text) { if (l.Text != text) l.Text = text; }

        // Removes the fix from one button, or from all of them (-1).
        void RemoveFix(int button)
        {
            for (int b = 0; b < Engine.Count; b++)
            {
                if (button >= 0 && b != button) continue;
                on[b].Checked = false; verdict[b] = null; tests.Restart(b); engine.Blocked[b] = 0;
            }
            if (!engine.AnyOn) auto.Checked = false;
            current = -1; SimpleText();
        }

        static Label Text2(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(3, 8, 12, 3) }; }
        void IdleText() { pad.Text = "Test area: press any mouse button here.\nThe filter is applied, so a fixed button shows no doubles."; }

        // ---- filter -------------------------------------------------------

        public void Start()
        {
            IntPtr force = Handle;   // needed for BeginInvoke while the window is hidden
            watcher = new GameWatcher(new GameList(File.ReadAllLines(settings.GamesPath)));
            Changed();
            watch.Interval = 250; watch.Tick += delegate { if (settings.PauseForGames && engine.AnyOn) Apply(); }; watch.Start();
        }

        void Changed()
        {
            if (loading) return;
            for (int b = 0; b < Engine.Count; b++)
            {
                settings.On[b] = on[b].Checked; settings.Ms[b] = (int)ms[b].Value;
                engine.Set(b, settings.On[b], settings.Ms[b]);
            }
            settings.Save(); Apply();
        }

        void Apply()
        {
            string game = settings.PauseForGames && engine.AnyOn && watcher != null ? watcher.ActiveGame() : null;
            bool paused = game != null;
            if (engine.AnyOn && !paused)
            {
                FilterFailed = !hook.Install();
                status.Text = FilterFailed ? "ERROR: Windows refused the mouse hook" : "Filter is ON";
            }
            else
            {
                hook.Remove(); FilterFailed = false;
                status.Text = !engine.AnyOn ? "Filter is OFF (no button selected)" : "Filter is OFF while a game is active: " + Path.GetFileName(game);
            }
        }

        // For the tray icon. The status text changes whenever the filter's state does.
        public bool FilterOn { get { return hook.Installed; } }
        public bool FilterFailed { get; private set; }
        public string StatusText { get { return status.Text; } }
        public event EventHandler StateChanged { add { status.TextChanged += value; } remove { status.TextChanged -= value; } }

        public void Shutdown() { watch.Stop(); hook.Remove(); }

        // ---- test and calibration -----------------------------------------

        void StartCalibration(int b)
        {
            finish.Stop(); cal = new Calibration(AdvancedPresses); calButton = b; engine.Bypass = true; log.Items.Clear();
            CalibrationText();
        }
        void CalibrationText()
        {
            pad.Text = "Calibrating the " + (Btn)calButton + " button (filter off)\nPress it here at a relaxed pace.\n" +
                       Math.Min(cal.Presses, cal.Target) + " / " + cal.Target;
        }
        void EndCalibration()
        {
            if (cal == null) return;
            Calibration c = cal; cal = null; engine.Bypass = false;
            string text;
            if (c.Result == Verdict.Unclear) text = "Unclear: press more slowly and retry";
            else if (c.Result == Verdict.Healthy) text = "OK: no double clicks in " + c.Presses + " presses";
            else
            {
                text = "FAULTY: " + c.Bounces + " extra clicks, filter set to " + c.RecommendedMs + " ms";
                ms[calButton].Value = c.RecommendedMs; on[calButton].Checked = true;
            }
            result[calButton].Text = text;
            for (int b = 0; b < Engine.Count; b++) lastUp[b] = double.NaN;
            IdleText();
        }

        static int IndexOf(MouseButtons m)
        {
            switch (m)
            {
                case MouseButtons.Left: return 0;
                case MouseButtons.Right: return 1;
                case MouseButtons.Middle: return 2;
                case MouseButtons.XButton1: return 3;
                case MouseButtons.XButton2: return 4;
                default: return -1;
            }
        }
        void PadDown(object sender, MouseEventArgs e)
        {
            int b = IndexOf(e.Button); if (b < 0) return;
            double t = clock.Elapsed.TotalMilliseconds, gap = t - lastUp[b];
            string line = ((Btn)b).ToString().PadRight(8);
            if (!double.IsNaN(gap)) line += string.Format("{0,7:0} ms after release{1}", gap, gap < Calibration.MinMs ? "   <-- DOUBLE" : "");
            if (log.Items.Count > 500) log.Items.Clear();
            log.Items.Add(line); log.TopIndex = log.Items.Count - 1;
            if (cal != null && b == calButton) { cal.Down(t); CalibrationText(); if (cal.Done && !finish.Enabled) finish.Start(); }
        }
        void PadUp(object sender, MouseEventArgs e)
        {
            int b = IndexOf(e.Button); if (b < 0) return;
            double t = clock.Elapsed.TotalMilliseconds; lastUp[b] = t;
            if (cal != null && b == calButton) cal.Up(t);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
            }
            base.OnFormClosing(e);
        }

        public static Icon MakeIcon(Brush color)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(color, 6, 1, 20, 30);
                    g.FillRectangle(Brushes.White, 15, 5, 2, 9);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
