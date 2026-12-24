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
        Calibration c = new Calibration(); double t = 0;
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
        Check("blocked counter", e.Blocked == 2);
        e.Bypass = true;
        Check("bypass lets everything through", !e.Handle(3, true, 640) && !e.Handle(3, false, 650));

        Calibration c = Calibrate(Repeat(19, 500));
        Check("healthy button", c.Done && c.Result == Verdict.Healthy);
        c = Calibrate(Repeat(19, 21, 450));
        Check("faulty button", c.Done && c.Result == Verdict.Faulty && c.Bounces == 19 && c.RecommendedMs == 50);
        Check("longer bounce raises the limit", Calibrate(Repeat(19, 45, 450)).RecommendedMs == 80);
        Check("limit always exceeds the bounce", Calibrate(Repeat(19, 99, 450)).RecommendedMs == 100);
        Check("pressing too fast is unclear", Calibrate(Repeat(19, 21, 150)).Result == Verdict.Unclear);

        GameList g = new GameList(GameList.Default.Split('\n'));
        Check("game path matches", g.IsGame(@"\Device\HarddiskVolume3\games\Foo\Foo.exe"));
        Check("engine folder does not match", !g.IsGame(@"\Device\HarddiskVolume3\Epic Games\UE_5.3\Editor.exe"));
        Check("exception wins", !g.IsGame(@"\X\steamapps\common\wallpaper_engine\wallpaper64.exe"));

        string dir = Path.Combine(Path.GetTempPath(), "mdcf-test-" + Guid.NewGuid().ToString("N"));
        Settings s = new Settings(dir); s.Load(); s.On[3] = true; s.Ms[3] = 65; s.PauseForGames = false; s.Save();
        Settings r = new Settings(dir); r.Load();
        Check("settings round trip", r.On[3] && r.Ms[3] == 65 && !r.On[0] && !r.PauseForGames && File.Exists(r.GamesPath));
        Directory.Delete(dir, true);

        Console.WriteLine(failed == 0 ? "All tests passed." : failed + " failed.");
        return failed == 0 ? 0 : 1;
    }
}
