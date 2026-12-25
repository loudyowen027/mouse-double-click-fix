using System;
using System.IO;
using MouseDoubleClickFix;

static class Tests
{
    static int failed;
    static void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name); if (!ok) failed++; }

    // Each press is held 25 ms; gaps are release-to-press times.
    static Calibration Calibrate(params double[] gaps)
    {
        Calibration c = new Calibration(20); double t = 0;
        c.Down(t); t += 25; c.Up(t);
        foreach (double g in gaps) { t += g; c.Down(t); t += 25; c.Up(t); }
        return c;
    }
    static double[] Repeat(int times, params double[] gaps)
    {
        double[] r = new double[times * gaps.Length];
        for (int i = 0; i < r.Length; i++) r[i] = gaps[i % gaps.Length];
        return r;
    }

    static int Main()
    {
        Engine e = new Engine(); e.Set(3, true, 60);
        Check("real press passes", !e.Handle(3, true, 0) && !e.Handle(3, false, 22));
        Check("bounce is blocked", e.Handle(3, true, 43) && e.Handle(3, false, 65));
        Check("second bounce is blocked", e.Handle(3, true, 86) && e.Handle(3, false, 108));
        Check("next press passes", !e.Handle(3, true, 500) && !e.Handle(3, false, 530));
        Check("fast real press passes", !e.Handle(3, true, 600) && !e.Handle(3, false, 630));
        Check("other buttons are untouched", !e.Handle(0, true, 0) && !e.Handle(0, false, 5) && !e.Handle(0, true, 10));
        Check("blocked counter", e.Blocked[3] == 2 && e.Blocked[0] == 0);
        e.Bypass = true;
        Check("bypass lets everything through", !e.Handle(3, true, 640) && !e.Handle(3, false, 650));

        // Left and Right both bounce and overlap; Middle is not fixed.
        e = new Engine(); e.Set(0, true, 50); e.Set(1, true, 80);
        Check("two fixed buttons: real presses pass", !e.Handle(0, true, 0) && !e.Handle(1, true, 5) && !e.Handle(0, false, 20) && !e.Handle(1, false, 25));
        Check("two fixed buttons: both bounces are blocked", e.Handle(0, true, 40) && e.Handle(1, true, 90) && e.Handle(0, false, 95) && e.Handle(1, false, 100));
        Check("each button keeps its own limit", !e.Handle(0, true, 155) && e.Handle(1, true, 160));
        Check("each button has its own counter", e.Blocked[0] == 1 && e.Blocked[1] == 2 && e.Blocked[2] == 0);
        e.Set(0, false, 50);
        Check("removing one fix keeps the other", !e.Handle(0, false, 170) && !e.Handle(0, true, 180) && e.Handle(1, false, 190) && e.Handle(1, true, 200) && e.AnyOn);

        // Left bounces, Right is healthy, Forward bounces longer; all pressed in turn.
        ButtonTests m = new ButtonTests(10); double now = 0;
        for (int i = 0; i < 10; i++, now += 900)
        {
            m.Down(0, now); m.Up(0, now + 25); m.Down(0, now + 46); m.Up(0, now + 60);
            m.Down(1, now + 300); m.Up(1, now + 330);
            m.Down(4, now + 600); m.Up(4, now + 625); m.Down(4, now + 665); m.Up(4, now + 680);
        }
        double end = now - 900;
        Check("no verdict before a late bounce could arrive", m.Finished(4, end + 700) == null && m.Presses(4) == 10);
        Calibration left = m.Finished(0, end + 1100), right = m.Finished(1, end + 1100), forward = m.Finished(4, end + 1100);
        Check("several buttons tested in one session", left.Result == Verdict.Faulty && left.RecommendedMs == 50 && right.Result == Verdict.Healthy && forward.Result == Verdict.Faulty && forward.RecommendedMs == 55);
        Check("an untouched button has no verdict", m.Finished(2, end + 1100) == null);
        Check("a finished button can be tested again", m.Finished(0, end + 9999) == null && m.Presses(0) == 0);
        Check("button names", Names.Join(new[] { "Left" }) == "Left" && Names.Join(new[] { "Left", "Right" }) == "Left and Right" && Names.Join(new[] { "Left", "Right", "Back" }) == "Left, Right and Back");

        Calibration c = Calibrate(Repeat(19, 500));
        Check("healthy button", c.Done && c.Result == Verdict.Healthy);
        c = Calibrate(Repeat(19, 21, 450));
        Check("faulty button", c.Done && c.Result == Verdict.Faulty && c.Bounces == 19 && c.RecommendedMs == 50);
        Check("longer bounce raises the limit", Calibrate(Repeat(19, 45, 450)).RecommendedMs == 60);
        Check("limit always exceeds the bounce", Calibrate(Repeat(19, 99, 450)).RecommendedMs == 100);
        c = Calibrate(Repeat(19, 21, 150));
        Check("faulty button is found at normal speed", c.Result == Verdict.Faulty && c.RecommendedMs == 50);
        Check("healthy button pressed at normal speed", Calibrate(Repeat(19, 150)).Result == Verdict.Healthy);
        Check("very fast real presses are unclear", Calibrate(Repeat(19, 80, 150)).Result == Verdict.Unclear);
        c = Calibrate(332, 322, 278, 21, 498, 21, 434, 26, 460, 21, 409, 21, 615, 21, 21, 400, 21, 392, 21, 21, 391, 21, 417, 381, 21, 399, 21, 350, 21, 396, 21, 21, 368, 21, 384, 24, 395, 22, 509);
        Check("gaps recorded from a worn mouse", c.Result == Verdict.Faulty && c.Bounces == 19 && c.RecommendedMs == 50);

        Check("tray text fits", TrayText.Fit("Filter is ON") == "Filter is ON" && TrayText.Fit(new string('x', 63)).Length == 63 && TrayText.Fit(new string('x', 200)).Length == 63);

        GameList g = new GameList(GameList.Default.Split('\n'));
        Check("game path matches", g.IsGame(@"\Device\HarddiskVolume3\games\Foo\Foo.exe"));
        Check("engine folder does not match", !g.IsGame(@"\Device\HarddiskVolume3\Epic Games\UE_5.3\Editor.exe"));
        Check("exception wins", !g.IsGame(@"\X\steamapps\common\wallpaper_engine\wallpaper64.exe"));

        string dir = Path.Combine(Path.GetTempPath(), "mdcf-test-" + Guid.NewGuid().ToString("N"));
        Settings s = new Settings(dir); s.Load(); s.On[3] = s.On[0] = true; s.Ms[3] = 65; s.Ms[0] = 80; s.PauseForGames = false; s.Save();
        Settings r = new Settings(dir); r.Load();
        Check("settings round trip", r.On[3] && r.Ms[3] == 65 && r.On[0] && r.Ms[0] == 80 && !r.On[1] && !r.PauseForGames && File.Exists(r.GamesPath));
        Directory.Delete(dir, true);

        Console.WriteLine(failed == 0 ? "All tests passed." : failed + " failed.");
        return failed == 0 ? 0 : 1;
    }
}
