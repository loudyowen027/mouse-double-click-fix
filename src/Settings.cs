using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseDoubleClickFix
{
    class Settings
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "MouseDoubleClickFix";
        public readonly bool[] On = new bool[Engine.Count];
        public readonly int[] Ms = new int[Engine.Count];
        public bool PauseForGames = true;
        readonly string dir;

        public Settings(string folder)
        {
            dir = folder;
            for (int b = 0; b < Ms.Length; b++) Ms[b] = Calibration.MinMs;
        }
        public static string DefaultFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MouseDoubleClickFix"); }
        }
        string FilePath { get { return Path.Combine(dir, "settings.txt"); } }
        public string GamesPath { get { return Path.Combine(dir, "games.txt"); } }

        public void Load()
        {
            Directory.CreateDirectory(dir);
            if (!File.Exists(GamesPath)) File.WriteAllText(GamesPath, GameList.Default);
            if (!File.Exists(FilePath)) return;
            foreach (string line in File.ReadAllLines(FilePath))
            {
                string[] kv = line.Split('='); if (kv.Length != 2) continue;
                if (kv[0] == "PauseForGames") { PauseForGames = kv[1] == "on"; continue; }
                Btn b; int ms; string[] v = kv[1].Split(',');
                if (v.Length != 2 || !Enum.TryParse(kv[0], out b) || !Enum.IsDefined(typeof(Btn), b) || !int.TryParse(v[1], out ms)) continue;
                On[(int)b] = v[0] == "on";
                Ms[(int)b] = Math.Max(10, Math.Min(200, ms));
            }
        }
        public void Save()
        {
            List<string> l = new List<string>();
            for (int b = 0; b < On.Length; b++) l.Add((Btn)b + "=" + (On[b] ? "on" : "off") + "," + Ms[b]);
            l.Add("PauseForGames=" + (PauseForGames ? "on" : "off"));
            File.WriteAllLines(FilePath, l.ToArray());
        }

        // Per-user startup entry; no administrator rights needed.
        public static bool AutoStart
        {
            get { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --tray");
                    else k.DeleteValue(RunName, false);
            }
        }
    }
}
