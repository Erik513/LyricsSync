using System;
using System.Text.RegularExpressions;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public static class SyncedLyricsValidator
    {
        private static readonly Regex TimestampRegex = new Regex(
            @"\[(?<minutes>\d{1,3}):(?<seconds>\d{2})(?:[\.:](?<fraction>\d{1,3}))?\]",
            RegexOptions.Compiled);

        public static bool HasPlausibleDuration(TrackIdentity track, string syncedLyrics)
        {
            if (track == null || !track.DurationSeconds.HasValue || track.DurationSeconds.Value <= 0)
            {
                return true;
            }

            var lastTimestamp = GetLastTimestamp(syncedLyrics);
            if (!lastTimestamp.HasValue)
            {
                return true;
            }

            var tolerance = Math.Max(10.0, track.DurationSeconds.Value * 0.08);
            return lastTimestamp.Value.TotalSeconds <= track.DurationSeconds.Value + tolerance;
        }

        public static TimeSpan? GetLastTimestamp(string syncedLyrics)
        {
            if (string.IsNullOrWhiteSpace(syncedLyrics))
            {
                return null;
            }

            TimeSpan? maximum = null;
            foreach (Match match in TimestampRegex.Matches(syncedLyrics))
            {
                var value = ReadTimestamp(match);
                if (!maximum.HasValue || value > maximum.Value)
                {
                    maximum = value;
                }
            }

            return maximum;
        }

        private static TimeSpan ReadTimestamp(Match match)
        {
            var minutes = int.Parse(match.Groups["minutes"].Value);
            var seconds = int.Parse(match.Groups["seconds"].Value);
            var fraction = match.Groups["fraction"].Value;
            var milliseconds = string.IsNullOrEmpty(fraction)
                ? 0
                : fraction.Length == 1
                    ? int.Parse(fraction) * 100
                    : fraction.Length == 2
                        ? int.Parse(fraction) * 10
                        : int.Parse(fraction.Substring(0, 3));

            return TimeSpan.FromMilliseconds((minutes * 60000L) + (seconds * 1000L) + milliseconds);
        }
    }
}
