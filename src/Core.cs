// Logic with no Windows dependencies, so it can be tested without a mouse.
using System;
using System.Collections.Generic;

namespace MouseDoubleClickFix
{
    enum Btn { Left, Right, Middle, Back, Forward }

    // Swallows a press that arrives less than LimitMs after the same button's release,
    // together with the release that belongs to it.
    class Debounce
    {
        readonly double limit;
        double lastUp = -1e9;
        bool swallowing;
        public Debounce(double limitMs) { limit = limitMs; }
        public bool Down(double t) { swallowing = t - lastUp < limit; return swallowing; }
        public bool Up(double t) { lastUp = t; bool s = swallowing; swallowing = false; return s; }
    }

    class Engine
    {
        public const int Count = 5;
        readonly Debounce[] filters = new Debounce[Count];
        public bool Bypass;
        public readonly int[] Blocked = new int[Count];

        public void Set(int b, bool on, int ms) { filters[b] = on ? new Debounce(ms) : null; }
        public bool AnyOn { get { foreach (Debounce d in filters) if (d != null) return true; return false; } }

        // Returns true when the event should be hidden from other programs.
        public bool Handle(int b, bool down, double t)
        {
            Debounce d = filters[b];
            if (d == null || Bypass) return false;
            if (!down) return d.Up(t);
            bool block = d.Down(t);
            if (block) Blocked[b]++;
            return block;
        }
    }

    static class TrayText
    {
        // Windows Forms throws if a tray tooltip is longer than 63 characters.
        public static string Fit(string s) { return s.Length <= 63 ? s : s.Substring(0, 60) + "..."; }
    }

    enum Verdict { Healthy, Faulty, Unclear }

    // Judges one button from a series of presses, using the gap between a release
    // and the next press. Nobody can press again within 50 ms, so that is always
    // contact bounce. 50 to 100 ms is bounce only if the other presses were slow.
    class Calibration
    {
        public const int MinMs = 50, MaxMs = 100;
        const double SureBelow = 50, MaybeBelow = 100, SlowAbove = 250;
        public readonly int Target;
        double lastUp = double.NaN, longestSure, longestMaybe;
        int sure, maybe, quick;
        public int Presses;

        public Calibration(int target) { Target = target; }
        public void Down(double t)
        {
            double gap = double.IsNaN(lastUp) ? double.MaxValue : t - lastUp;
            if (gap < SureBelow) { sure++; longestSure = Math.Max(longestSure, gap); return; }
            if (gap < MaybeBelow) { maybe++; longestMaybe = Math.Max(longestMaybe, gap); return; }
            Presses++;
            if (gap < SlowAbove) quick++;
        }
        public void Up(double t) { lastUp = t; }
        public bool Done { get { return Presses >= Target; } }
        public int Bounces { get { return quick > 0 ? sure : sure + maybe; } }

        public Verdict Result
        {
            get { return Bounces > 0 ? Verdict.Faulty : maybe > 0 ? Verdict.Unclear : Verdict.Healthy; }
        }
        public int RecommendedMs
        {
            get
            {
                double longest = quick > 0 ? longestSure : Math.Max(longestSure, longestMaybe);
                int ms = (int)Math.Ceiling((longest + 15) / 5) * 5;
                return Math.Max(MinMs, Math.Min(MaxMs, ms));
            }
        }
    }

    // Tests any number of buttons in the same session. Each button has its own count,
    // so they can be pressed one after another or mixed.
    class ButtonTests
    {
        public const double SettleMs = 400;   // wait for a late bounce after the last press
        readonly int presses;
        readonly Calibration[] tests = new Calibration[Engine.Count];
        readonly double[] doneAt = new double[Engine.Count];

        public ButtonTests(int pressesPerButton) { presses = pressesPerButton; for (int b = 0; b < tests.Length; b++) Restart(b); }
        public void Restart(int b) { tests[b] = new Calibration(presses); doneAt[b] = double.NaN; }
        public int Presses(int b) { return Math.Min(tests[b].Presses, presses); }
        public void Up(int b, double t) { tests[b].Up(t); }
        public void Down(int b, double t)
        {
            tests[b].Down(t);
            if (tests[b].Done && double.IsNaN(doneAt[b])) doneAt[b] = t;
        }
        // The test of a button that has just finished, or null. Its next press starts a new test.
        public Calibration Finished(int b, double now)
        {
            if (double.IsNaN(doneAt[b]) || now - doneAt[b] < SettleMs) return null;
            Calibration c = tests[b]; Restart(b);
            return c;
        }
    }

    static class Names
    {
        // "Left", "Left and Right", "Left, Right and Middle"
        public static string Join(IList<string> names)
        {
            string s = "";
            for (int i = 0; i < names.Count; i++) s += (i == 0 ? "" : i == names.Count - 1 ? " and " : ", ") + names[i];
            return s;
        }
    }

    class GameList
    {
        public const string Default =
            "# The filter is off while the active window belongs to a program whose path contains one of these lines.\r\n" +
            "# Lines starting with ! are exceptions. Changes apply after restarting the app.\r\n" +
            "\\Games\\\r\n\\steamapps\\common\\\r\n\\XboxGames\\\r\n\\Riot Games\\\r\n\\.minecraft\\\r\n" +
            "!\\steamapps\\common\\wallpaper_engine\\\r\n";
        readonly List<string> games = new List<string>(), except = new List<string>();

        public GameList(IEnumerable<string> lines)
        {
            foreach (string raw in lines)
            {
                string s = raw.Trim();
                if (s.Length < 2 || s[0] == '#') continue;
                if (s[0] == '!') except.Add(s.Substring(1)); else games.Add(s);
            }
        }
        static bool Any(List<string> list, string path)
        {
            foreach (string s in list) if (path.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
        public bool IsGame(string path) { return Any(games, path) && !Any(except, path); }
    }
}
