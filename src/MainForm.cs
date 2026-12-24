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

        // Simple mode: detect the button, then fix it, with nothing to configure.
        const int SimplePresses = 10, AdvancedPresses = 20;
        public Action<bool> SetAutoStart = delegate(bool v) { Settings.AutoStart = v; };
        readonly CheckBox auto;
        readonly TableLayoutPanel simple, root;
        readonly Label title = new Label(), simplePad = new Label();
        readonly Button another = new Button(), undo = new Button();
        readonly Calibration[] tests = new Calibration[Engine.Count];
        readonly System.Windows.Forms.Timer simpleFinish = new System.Windows.Forms.Timer(), refresh = new System.Windows.Forms.Timer();
        int testButton = -1, fixedButton = -1; bool detecting;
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
            simpleFinish.Interval = 400; simpleFinish.Tick += delegate { FinishSimple(); };
            refresh.Interval = 250; refresh.Tick += delegate { if (!detecting && fixedButton >= 0) FixedText(); };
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
            FlowLayoutPanel row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 10, 0, 0) };
            another.Text = "Check another button"; another.AutoSize = true; another.Click += delegate { Detect(null); };
            undo.Text = "Undo"; undo.AutoSize = true; undo.Click += delegate { UndoFix(); };
            LinkLabel adv = new LinkLabel { Text = "Advanced settings", AutoSize = true, Margin = new Padding(3, 9, 3, 3) };
            adv.LinkClicked += delegate { StopTests(); simple.Visible = false; root.Visible = true; };
            row.Controls.AddRange(new Control[] { another, undo, adv });
            p.Controls.Add(title); p.Controls.Add(simplePad); p.Controls.Add(row);
            p.RowStyles.Add(new RowStyle(SizeType.AutoSize)); p.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); p.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return p;
        }

        // Stops whatever test is running and puts the filter back to work.
        void StopTests()
        {
            finish.Stop(); simpleFinish.Stop(); refresh.Stop();
            cal = null; detecting = false; engine.Bypass = false; IdleText();
        }

        void ShowSimple()
        {
            StopTests(); root.Visible = false; simple.Visible = true;
            fixedButton = Array.IndexOf(settings.On, true);
            if (fixedButton >= 0) ShowFixed(); else Detect(null);
        }

        void Detect(string note)
        {
            StopTests(); detecting = true; engine.Bypass = true; testButton = -1;
            for (int b = 0; b < tests.Length; b++) tests[b] = new Calibration(SimplePresses);
            title.Text = "Which mouse button double clicks?";
            simplePad.BackColor = Color.White;
            simplePad.Text = (note == null ? "" : note + "\n\n") + "Press that button here " + SimplePresses + " times.\nThe rest is automatic.";
            another.Visible = undo.Visible = false;
        }

        void SimpleEvent(int b, bool down, double t)
        {
            if (b < 0 || !detecting) return;
            if (!down) { tests[b].Up(t); return; }
            tests[b].Down(t);
            if (simpleFinish.Enabled) return;
            simplePad.Text = (Btn)b + " button\n\n" + Math.Min(tests[b].Presses, SimplePresses) + " / " + SimplePresses + "\n\nKeep pressing it";
            if (tests[b].Done) { testButton = b; simpleFinish.Start(); }   // wait for a late bounce
        }

        void FinishSimple()
        {
            simpleFinish.Stop();
            if (!detecting || testButton < 0) return;
            int b = testButton; Calibration c = tests[b];
            if (c.Result == Verdict.Unclear) { Detect("Could not tell. Please press a little slower."); return; }
            if (c.Result == Verdict.Healthy) { Detect("The " + (Btn)b + " button looks fine: no double clicks."); return; }
            StopTests();
            ms[b].Value = c.RecommendedMs; on[b].Checked = true; auto.Checked = true;
            result[b].Text = "FAULTY: " + c.Bounces + " extra clicks, filter set to " + c.RecommendedMs + " ms";
            fixedButton = b; ShowFixed();
        }

        void ShowFixed()
        {
            title.Text = "Your mouse is fixed";
            simplePad.BackColor = Color.FromArgb(226, 244, 229);
            another.Visible = undo.Visible = true;
            engine.Blocked = 0; FixedText(); refresh.Start();
        }
        void FixedText()
        {
            string names = "";
            for (int b = 0; b < Engine.Count; b++) if (settings.On[b]) names += (names == "" ? "" : ", ") + (Btn)b;
            string state = hook.Installed ? "Extra clicks blocked: " + engine.Blocked : status.Text;
            string text = "Fixed: " + names + "\n\nPress it here to try it.\n" + state +
                "\n\nYou can close this window. The fix keeps running" + (auto.Checked ? "\nand starts with Windows." : ".");
            if (simplePad.Text != text) simplePad.Text = text;
        }

        void UndoFix()
        {
            for (int b = 0; b < Engine.Count; b++) on[b].Checked = false;
            auto.Checked = false; fixedButton = -1;
            Detect("The fix was removed.");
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
