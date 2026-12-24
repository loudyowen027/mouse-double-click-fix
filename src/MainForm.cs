using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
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
        volatile string game; volatile bool scanning;
        bool loading = true;

        public MainForm(Settings s)
        {
            settings = s; hook = new MouseHook(engine);
            Text = "Mouse Double Click Fix"; Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(640, 560); MinimumSize = new Size(600, 520);
            StartPosition = FormStartPosition.CenterScreen; Icon = MakeIcon();

            TableLayoutPanel root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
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
            CheckBox auto = new CheckBox { Text = "Start with Windows", AutoSize = true, Checked = Settings.AutoStart, Margin = new Padding(3, 6, 12, 3) };
            auto.CheckedChanged += delegate { Settings.AutoStart = auto.Checked; };
            CheckBox pause = new CheckBox { Text = "Turn off while a game is running", AutoSize = true, Checked = s.PauseForGames, Margin = new Padding(3, 6, 12, 3) };
            pause.CheckedChanged += delegate { settings.PauseForGames = pause.Checked; Changed(); };
            Button edit = new Button { Text = "Edit game list", AutoSize = true };
            edit.Click += delegate { Process.Start("notepad.exe", "\"" + settings.GamesPath + "\""); };
            options.Controls.AddRange(new Control[] { auto, pause, edit });
            root.Controls.Add(options);

            pad.Dock = DockStyle.Fill; pad.BorderStyle = BorderStyle.FixedSingle; pad.BackColor = Color.White;
            pad.ForeColor = Color.Black; pad.TextAlign = ContentAlignment.MiddleCenter; pad.Font = new Font("Segoe UI", 11f);
            pad.MouseDown += PadDown; pad.MouseUp += PadUp;
            log.Dock = DockStyle.Fill; log.Font = new Font("Consolas", 9f); log.IntegralHeight = false;
            root.Controls.Add(pad); root.Controls.Add(log);
            for (int r = 0; r < 3; r++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 45)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            Controls.Add(root);

            finish.Interval = 400; finish.Tick += delegate { finish.Stop(); EndCalibration(); };
            IdleText(); loading = false;
        }

        static Label Text2(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(3, 8, 12, 3) }; }
        void IdleText() { pad.Text = "Test area: press any mouse button here.\nThe filter is applied, so a fixed button shows no doubles."; }

        // ---- filter -------------------------------------------------------

        public void Start()
        {
            IntPtr force = Handle;   // needed for BeginInvoke while the window is hidden
            GameScanner scanner = new GameScanner(new GameList(File.ReadAllLines(settings.GamesPath)));
            game = scanner.Find();
            Changed();
            Thread t = new Thread(delegate()
            {
                while (true)
                {
                    Thread.Sleep(2000);
                    string g = scanning ? scanner.Find() : null;
                    if (g == game) continue;
                    game = g;
                    try { BeginInvoke((MethodInvoker)Apply); } catch (InvalidOperationException) { return; }
                }
            });
            t.IsBackground = true; t.Start();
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
            scanning = settings.PauseForGames && engine.AnyOn;
            bool paused = settings.PauseForGames && game != null;
            if (engine.AnyOn && !paused)
                status.Text = hook.Install() ? "Filter is ON" : "ERROR: Windows refused the mouse hook";
            else
            {
                hook.Remove();
                status.Text = !engine.AnyOn ? "Filter is OFF (no button selected)" : "Filter is OFF while a game is running: " + Path.GetFileName(game);
            }
        }

        public void Shutdown() { hook.Remove(); }

        // ---- test and calibration -----------------------------------------

        void StartCalibration(int b)
        {
            finish.Stop(); cal = new Calibration(); calButton = b; engine.Bypass = true; log.Items.Clear();
            CalibrationText();
        }
        void CalibrationText()
        {
            pad.Text = "Calibrating the " + (Btn)calButton + " button (filter off)\nPress it here slowly, about once per second.\n" +
                       Math.Min(cal.Presses, Calibration.Target) + " / " + Calibration.Target;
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
                e.Cancel = true; finish.Stop(); cal = null; engine.Bypass = false; IdleText(); Hide();
            }
            base.OnFormClosing(e);
        }

        static Icon MakeIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(Brushes.SteelBlue, 6, 1, 20, 30);
                    g.FillRectangle(Brushes.White, 15, 5, 2, 9);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
