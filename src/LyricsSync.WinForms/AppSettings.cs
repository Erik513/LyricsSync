using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LyricsSync.Application.Services;

namespace LyricsSync.WinForms
{
    internal sealed class AppSettings
    {
        public AppSettings()
        {
            TopMost = false;
            ShowLyricsView = true;
            DjMode = DjDisplayMode.AllDecks;
        }

        public bool TopMost { get; set; }

        public bool ShowLyricsView { get; set; }

        public DjDisplayMode DjMode { get; set; }

        public static AppSettings Load()
        {
            var settings = new AppSettings();
            var path = GetSettingsPath();
            if (!File.Exists(path))
            {
                return settings;
            }

            try
            {
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }

                    var key = line.Substring(0, separator).Trim();
                    var value = line.Substring(separator + 1).Trim();
                    ApplyValue(settings, key, value);
                }
            }
            catch (IOException)
            {
                return settings;
            }
            catch (UnauthorizedAccessException)
            {
                return settings;
            }

            return settings;
        }

        public void Save()
        {
            var path = GetSettingsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            var lines = new List<string>
            {
                "TopMost=" + TopMost.ToString(CultureInfo.InvariantCulture),
                "ShowLyricsView=" + ShowLyricsView.ToString(CultureInfo.InvariantCulture),
                "DjMode=" + DjMode
            };

            File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
        }

        public static string GetSettingsDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LyricsSync");
        }

        public static string GetSettingsPath()
        {
            return Path.Combine(GetSettingsDirectory(), "settings.ini");
        }

        public static string GetLyricsCachePath()
        {
            return Path.Combine(GetSettingsDirectory(), "LyricsCache");
        }

        private static void ApplyValue(AppSettings settings, string key, string value)
        {
            bool booleanValue;
            if (string.Equals(key, "TopMost", StringComparison.OrdinalIgnoreCase) &&
                bool.TryParse(value, out booleanValue))
            {
                settings.TopMost = booleanValue;
                return;
            }

            if (string.Equals(key, "ShowLyricsView", StringComparison.OrdinalIgnoreCase) &&
                bool.TryParse(value, out booleanValue))
            {
                settings.ShowLyricsView = booleanValue;
                return;
            }

            if (string.Equals(key, "DjMode", StringComparison.OrdinalIgnoreCase) &&
                TryParseDjMode(value, out var mode))
            {
                settings.DjMode = mode;
            }
        }

        private static bool TryParseDjMode(string value, out DjDisplayMode mode)
        {
            if (Enum.TryParse(value, true, out mode))
            {
                return true;
            }

            if (string.Equals(value, "ShowAllPlayingSongs", StringComparison.OrdinalIgnoreCase))
            {
                mode = DjDisplayMode.AllDecks;
                return true;
            }

            if (string.Equals(value, "HoldSongUntilNextPlaysAlone", StringComparison.OrdinalIgnoreCase))
            {
                mode = DjDisplayMode.ActiveDecks;
                return true;
            }

            if (string.Equals(value, "SwitchAfterTime", StringComparison.OrdinalIgnoreCase))
            {
                mode = DjDisplayMode.SingleDeck;
                return true;
            }

            mode = DjDisplayMode.AllDecks;
            return false;
        }
    }
}
