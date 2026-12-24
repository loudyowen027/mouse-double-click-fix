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
        public int Blocked;

        public void Set(int b, bool on, int ms) { filters[b] = on ? new Debounce(ms) : null; }
        public bool AnyOn { get { foreach (Debounce d in filters) if (d != null) return true; return false; } }

        // Returns true when the event should be hidden from other programs.
        public bool Handle(int b, bool down, double t)
        {
            Debounce d = filters[b];
            if (d == null || Bypass) return false;
            if (!down) return d.Up(t);
            bool block = d.Down(t);
            if (block) Blocked++;
            return block;
        }
    }

    enum Verdict { Healthy, Faulty, Unclear }

    // Fed with slow, deliberate presses. A short release-to-press gap is contact
    // bounce, a long one is a real press, and anything between is ambiguous.
    class Calibration
    {
        public const int Target = 20, MinMs = 50, MaxMs = 100;
        const double BounceBelow = 100, RealAbove = 250;
        double lastUp = double.NaN;
        public int Presses, Bounces, Ambiguous;
        public double LongestBounce;

        public void Down(double t)
        {
            double gap = double.IsNaN(lastUp) ? double.MaxValue : t - lastUp;
            if (gap < BounceBelow) { Bounces++; LongestBounce = Math.Max(LongestBounce, gap); }
            else { Presses++; if (gap < RealAbove) Ambiguous++; }
        }
        public void Up(double t) { lastUp = t; }
        public bool Done { get { return Presses >= Target; } }

        public Verdict Result
        {
            get { return Ambiguous > 0 ? Verdict.Unclear : Bounces > 0 ? Verdict.Faulty : Verdict.Healthy; }
        }
        public int RecommendedMs
        {
            get
            {
                int ms = (int)Math.Ceiling((LongestBounce * 1.5 + 10) / 5) * 5;
                return Math.Max(MinMs, Math.Min(MaxMs, ms));
            }
        }
    }

    class GameList
    {
        public const string Default =
            "# The filter is off while a program whose path contains one of these lines is running.\r\n" +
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
