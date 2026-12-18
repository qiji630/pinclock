using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace PinClock
{
    /// <summary>Persisted user preferences (stored in %APPDATA%\PinClock\settings.ini).</summary>
    internal sealed class AppSettings
    {
        public static readonly double[] SizePresets = new double[] { 340, 440, 540, 660 };
        public const double DefaultSize = 540;

        public double Left = double.NaN;
        public double Top = double.NaN;
        public double Size = DefaultSize;
        public bool Topmost = true;
        public bool ShowSeconds = true;
        public bool Locked = false;
        public bool HasPosition = false;

        private static string DirPath
        {
            get
            {
                string overrideDir = Environment.GetEnvironmentVariable("PINCLOCK_DATA_DIR");
                if (!string.IsNullOrEmpty(overrideDir)) return overrideDir;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PinClock");
            }
        }

        private static string FilePath
        {
            get { return Path.Combine(DirPath, "settings.ini"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (File.Exists(FilePath))
                {
                    string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string val = line.Substring(eq + 1).Trim();
                        double d;
                        switch (key)
                        {
                            case "Left":
                                if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.Left = d;
                                break;
                            case "Top":
                                if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.Top = d;
                                break;
                            case "Size":
                                if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) s.Size = d;
                                break;
                            case "Topmost":
                                s.Topmost = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                                break;
                            case "ShowSeconds":
                                s.ShowSeconds = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                                break;
                            case "Locked":
                                s.Locked = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                                break;
                        }
                    }
                }
            }
            catch
            {
                // Corrupt or unreadable settings: fall back to defaults.
            }

            s.Size = NormalizeSize(s.Size);
            s.HasPosition = !double.IsNaN(s.Left) && !double.IsNaN(s.Top)
                && !double.IsInfinity(s.Left) && !double.IsInfinity(s.Top);
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(DirPath);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Left=" + (HasPosition ? Left.ToString("R", CultureInfo.InvariantCulture) : ""));
                sb.AppendLine("Top=" + (HasPosition ? Top.ToString("R", CultureInfo.InvariantCulture) : ""));
                sb.AppendLine("Size=" + Size.ToString("R", CultureInfo.InvariantCulture));
                sb.AppendLine("Topmost=" + (Topmost ? "1" : "0"));
                sb.AppendLine("ShowSeconds=" + (ShowSeconds ? "1" : "0"));
                sb.AppendLine("Locked=" + (Locked ? "1" : "0"));
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
                // Saving is best-effort; the clock keeps working even without write access.
            }
        }

        public static double NormalizeSize(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return DefaultSize;
            double best = SizePresets[0];
            double bestDiff = double.MaxValue;
            for (int i = 0; i < SizePresets.Length; i++)
            {
                double diff = Math.Abs(SizePresets[i] - value);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = SizePresets[i];
                }
            }
            return best;
        }

        public static int PresetIndex(double size)
        {
            int best = 0;
            double bestDiff = double.MaxValue;
            for (int i = 0; i < SizePresets.Length; i++)
            {
                double diff = Math.Abs(SizePresets[i] - size);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = i;
                }
            }
            return best;
        }
    }
}
