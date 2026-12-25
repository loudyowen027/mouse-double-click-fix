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
        readonly CheckBox simpleAuto = new Tick { Text = "Start with Windows" };
        readonly TableLayoutPanel root;
        readonly Panel simple = new Panel { Dock = DockStyle.Fill };
        readonly Label title = new Label(), hint = new Label();
        readonly MousePicture picture = new MousePicture();
        readonly ButtonRow[] rows = new ButtonRow[Engine.Count];
        readonly Button undo = new FlatButton { Text = "Turn off all" }, more = new FlatButton { Text = "More options" };
        readonly State[] states = new State[Engine.Count];
        // The names people use; "Middle" and so on stay in the settings file.
        static readonly string[] Short = { "Left", "Right", "Wheel", "Back", "Forward" };
        static readonly string[] Long = { "Left button", "Right button", "Wheel button", "Back button (side)", "Forward button (side)" };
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
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(720, 540); MinimumSize = new Size(660, 500);
            StartPosition = FormStartPosition.CenterScreen; Icon = MakeIcon(Brushes.SteelBlue);

            root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
            status.AutoSize = true; status.Font = new Font(Font, FontStyle.Bold); status.Margin = new Padding(3, 0, 3, 8);
            root.Controls.Add(status);

            TableLayoutPanel grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, Dock = DockStyle.Top };
            for (int c = 0; c < 3; c++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.Controls.Add(Text2("Fix this button")); grid.Controls.Add(Text2("Ignore repeats within (ms)"));
            grid.Controls.Add(Text2("")); grid.Controls.Add(Text2("Test result"));
            for (int i = 0; i < Engine.Count; i++)
            {
                int b = i; lastUp[b] = double.NaN;
                on[b] = new Tick { Text = Long[b], AutoSize = true, Checked = s.On[b], Margin = new Padding(3, 6, 12, 3) };
                ms[b] = new NumericUpDown { Minimum = 10, Maximum = 200, Value = s.Ms[b], Width = 70 };
                Button go = new FlatButton { Text = "Test 20 clicks", AutoSize = true };
                result[b] = Text2("Not tested");
                on[b].CheckedChanged += delegate { Changed(); };
                ms[b].ValueChanged += delegate { Changed(); };
                go.Click += delegate { StartCalibration(b); };
                grid.Controls.Add(on[b]); grid.Controls.Add(ms[b]); grid.Controls.Add(go); grid.Controls.Add(result[b]);
            }
            root.Controls.Add(grid);

            FlowLayoutPanel options = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(3, 8, 3, 8) };
            auto = new Tick { Text = "Start with Windows", AutoSize = true, Checked = Settings.AutoStart, Margin = new Padding(3, 6, 12, 3) };
            auto.CheckedChanged += delegate { SetAutoStart(auto.Checked); simpleAuto.Checked = auto.Checked; };
            simpleAuto.Checked = auto.Checked; simpleAuto.CheckedChanged += delegate { auto.Checked = simpleAuto.Checked; };
            CheckBox pause = new Tick { Text = "Pause while I play a game", AutoSize = true, Checked = s.PauseForGames, Margin = new Padding(3, 6, 12, 3) };
            pause.CheckedChanged += delegate { settings.PauseForGames = pause.Checked; Changed(); };
            Button edit = new FlatButton { Text = "Edit game list", AutoSize = true };
            edit.Click += delegate { Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + settings.GamesPath + "\""); };
            options.Controls.AddRange(new Control[] { auto, pause, edit });
            root.Controls.Add(options);

            pad.Dock = DockStyle.Fill; pad.BorderStyle = BorderStyle.FixedSingle; pad.TextAlign = ContentAlignment.MiddleCenter; pad.Font = new Font("Segoe UI", 11f);
            pad.MouseDown += PadDown; pad.MouseUp += PadUp;
            log.Dock = DockStyle.Fill; log.Font = new Font("Consolas", 9f); log.IntegralHeight = false; log.BorderStyle = BorderStyle.None;
            root.Controls.Add(pad); root.Controls.Add(log);
            for (int r = 0; r < 3; r++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 45)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            Button toSimple = new FlatButton { Text = "Back", AutoSize = true, Margin = new Padding(3, 8, 3, 0) };
            toSimple.Click += delegate { ShowSimple(); };
            root.Controls.Add(toSimple); root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Visible = false;
            BuildSimple();
            Controls.Add(root); Controls.Add(simple);

            finish.Interval = 400; finish.Tick += delegate { finish.Stop(); EndCalibration(); };
            simpleTick.Interval = 100; simpleTick.Tick += delegate { FinishSimple(); SimpleText(); };
            VisibleChanged += delegate { if (Visible) ShowSimple(); else StopTests(); };
            IdleText(); loading = false;
        }

        // ---- simple mode --------------------------------------------------

        void BuildSimple()
        {
            foreach (Label l in new[] { title, hint }) { l.UseMnemonic = false; l.AutoEllipsis = true; simple.Controls.Add(l); }
            picture.MouseDown += delegate(object o, MouseEventArgs e) { picture.Hold(IndexOf(e.Button)); SimpleEvent(IndexOf(e.Button), true, clock.Elapsed.TotalMilliseconds); };
            picture.MouseUp += delegate(object o, MouseEventArgs e) { picture.Hold(-1); SimpleEvent(IndexOf(e.Button), false, clock.Elapsed.TotalMilliseconds); };
            simple.Controls.Add(picture);
            for (int i = 0; i < Engine.Count; i++)
            {
                int b = i; rows[b] = new ButtonRow(Long[b]); rows[b].Off.Click += delegate { RemoveFix(b); };
                simple.Controls.Add(rows[b]);
            }
            undo.Click += delegate { RemoveFix(-1); };
            more.Click += delegate { StopTests(); simple.Visible = false; root.Visible = true; };
            simple.Controls.AddRange(new Control[] { simpleAuto, undo, more });
            simple.Resize += delegate { ArrangeSimple(); };
            title.Font = Look.Font(24 * Dpi, true); hint.Font = Look.Font(14.5f * Dpi, false);
        }
        float Dpi { get { return DeviceDpi / 96f; } }
        void ArrangeSimple()
        {
            float s = Dpi; int m = (int)(24 * s), w = simple.Width, h = simple.Height, side = (int)(282 * s), top = (int)(92 * s), foot = h - (int)(48 * s), bh = (int)(30 * s);
            title.SetBounds(m - 4, (int)(16 * s), w - 2 * m, (int)(34 * s)); hint.SetBounds(m - 2, (int)(52 * s), w - 2 * m, (int)(24 * s));
            picture.SetBounds(m, top, w - side - 3 * m, foot - top - (int)(14 * s));
            int rh = picture.Height / Engine.Count;
            for (int b = 0; b < Engine.Count; b++) rows[b].SetBounds(w - side - m, top + b * rh, side, rh);
            simpleAuto.SetBounds(m, foot, (int)(200 * s), bh);
            more.SetBounds(w - m - (int)(112 * s), foot, (int)(112 * s), bh); undo.SetBounds(more.Left - (int)(112 * s), foot, (int)(104 * s), bh);
        }

        void ApplyColours(bool? dark = null)
        {
            Look.Load(dark); Look.TitleBar(Handle); BackColor = Look.Back; ForeColor = Look.Text;
            simple.BackColor = root.BackColor = Look.Back; title.ForeColor = Look.Text; hint.ForeColor = Look.Muted;
            pad.BackColor = log.BackColor = Look.Panel; pad.ForeColor = log.ForeColor = Look.Text;
            foreach (NumericUpDown n in ms) { n.BackColor = Look.Panel; n.ForeColor = Look.Text; }
            Invalidate(true);
        }

        // Stops whatever test is running and puts the filter back to work.
        void StopTests()
        {
            finish.Stop(); simpleTick.Stop();
            cal = null; engine.Bypass = false; IdleText();
        }

        void ShowSimple()
        {
            StopTests(); ApplyColours(); root.Visible = false; simple.Visible = true; ArrangeSimple();
            tests = new ButtonTests(SimplePresses); current = -1;
            Array.Clear(states, 0, states.Length); Array.Clear(engine.Blocked, 0, Engine.Count);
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
                    ms[b].Value = limit; on[b].Checked = true; states[b] = State.Untested;
                    result[b].Text = "Faulty, " + c.Bounces + " extra clicks. Fixed.";
                }
                else if (!wasFixed) states[b] = c.Result == Verdict.Healthy ? State.Fine : State.Unclear;
            }
        }

        void SimpleText()
        {
            System.Collections.Generic.List<string> names = new System.Collections.Generic.List<string>();
            State[] show = new State[Engine.Count];
            for (int b = 0; b < Engine.Count; b++)
            {
                int n = tests.Presses(b);
                show[b] = settings.On[b] ? State.Fixed : n > 0 ? State.Testing : states[b];
                string text = "Not tested yet";
                switch (show[b])
                {
                    case State.Fixed:
                        names.Add(Short[b]); int k = engine.Blocked[b];
                        text = k == 0 ? "Fixed" : "Fixed, stopped " + k + (k == 1 ? " time" : " times"); break;
                    case State.Testing: text = "Testing: " + n + " of " + SimplePresses + " clicks"; break;
                    case State.Fine: text = "Works fine"; break;
                    case State.Unclear: text = "Not sure, test it again"; break;
                }
                rows[b].Show(show[b], text, (float)n / SimplePresses);
            }
            bool any = names.Count > 0;
            undo.Visible = names.Count > 1;
            title.ForeColor = FilterFailed ? Look.Bad : any ? Look.Good : Look.Text;
            Set(title, FilterFailed ? "The fix is not working" : any ? Names.Join(names) + (names.Count == 1 ? " is fixed" : " are fixed") : "Which button double clicks by itself?");
            Set(hint, FilterFailed ? "Windows refused to let the app watch the mouse. Restart the app, or allow it in your antivirus."
                : any ? "You can close this window. The fix keeps working in the background."
                : "Click it " + SimplePresses + " times on the picture. If it is faulty, it is fixed automatically.");

            State now = current < 0 ? State.Untested : show[current]; string name = current < 0 ? "" : Short[current];
            switch (now)
            {
                case State.Testing:
                    int left = SimplePresses - tests.Presses(current);
                    picture.Show(show, current, left.ToString(), left == 0 ? "Checking..." : name + ": " + left + (left == 1 ? " more click" : " more clicks"), "Click at a normal, relaxed speed"); break;
                case State.Fine: picture.Show(show, current, "ok", name + " works fine", "Test another button, or close this window"); break;
                case State.Unclear: picture.Show(show, current, "?", "Not sure about " + name, "Click it " + SimplePresses + " more times, a little slower"); break;
                case State.Fixed: picture.Show(show, current, "ok", name + " is fixed", names.Count == Engine.Count ? "Click it here to try it" : "Click it to try it, or test another button"); break;
                default: picture.Show(show, current, "", any ? "Does another button do it too?" : "Click here " + SimplePresses + " times", any ? "Click it " + SimplePresses + " times here" : "with the button that double clicks"); break;
            }
        }
        static void Set(Label l, string text) { if (l.Text != text) l.Text = text; }

        // Removes the fix from one button, or from all of them (-1).
        void RemoveFix(int button)
        {
            for (int b = 0; b < Engine.Count; b++)
            {
                if (button >= 0 && b != button) continue;
                on[b].Checked = false; states[b] = State.Untested; tests.Restart(b); engine.Blocked[b] = 0;
            }
            if (!engine.AnyOn) auto.Checked = false;
            current = -1; SimpleText();
        }

        static Label Text2(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(3, 8, 12, 3) }; }
        void IdleText() { pad.Text = "Click here with any button to see the time between clicks.\nA fixed button should show no doubles."; }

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
                status.Text = FilterFailed ? "The fix is not working: Windows refused it" : "On: stopping extra clicks";
            }
            else
            {
                hook.Remove(); FilterFailed = false;
                status.Text = !engine.AnyOn ? "No button is fixed yet" : "Paused for a game: " + Path.GetFileName(game);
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
            pad.Text = "Testing: " + Long[calButton] + "\nClick it here at a relaxed speed.\n" +
                       Math.Min(cal.Presses, cal.Target) + " / " + cal.Target;
        }
        void EndCalibration()
        {
            if (cal == null) return;
            Calibration c = cal; cal = null; engine.Bypass = false;
            string text;
            if (c.Result == Verdict.Unclear) text = "Not sure, test again more slowly";
            else if (c.Result == Verdict.Healthy) text = "Works fine";
            else
            {
                text = "Faulty, " + c.Bounces + " extra clicks. Fixed.";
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
