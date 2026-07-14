using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public sealed class LrcParser
    {
        private static readonly Regex TimestampRegex = new Regex(
            @"\[(?<minutes>\d{1,3}):(?<seconds>\d{2})(?:[\.:](?<fraction>\d{1,3}))?\]",
            RegexOptions.Compiled);

        public SyncedLyrics Parse(TrackIdentity track, string rawLyrics)
        {
            var parsedLines = new List<LyricsLine>();

            if (string.IsNullOrWhiteSpace(rawLyrics))
            {
                return new SyncedLyrics
                {
                    Track = track == null ? new TrackIdentity() : track.Clone(),
                    Lines = parsedLines,
                    RawLyrics = rawLyrics ?? string.Empty
                };
            }

            var sourceLines = rawLyrics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var sourceLine in sourceLines)
            {
                var matches = TimestampRegex.Matches(sourceLine);
                if (matches.Count == 0)
                {
                    continue;
                }

                var lastMatch = matches[matches.Count - 1];
                var textStart = lastMatch.Index + lastMatch.Length;
                var text = textStart >= sourceLine.Length
                    ? string.Empty
                    : LyricTextSanitizer.Sanitize(sourceLine.Substring(textStart));

                foreach (Match match in matches)
                {
                    parsedLines.Add(new LyricsLine
                    {
                        Start = ReadTimestamp(match),
                        Text = text
                    });
                }
            }

            var ordered = parsedLines
                .OrderBy(line => line.Start)
                .ThenBy(line => line.Text)
                .ToList();

            for (var index = 0; index < ordered.Count; index++)
            {
                ordered[index].Index = index;
            }

            return new SyncedLyrics
            {
                Track = track == null ? new TrackIdentity() : track.Clone(),
                Lines = ordered,
                RawLyrics = rawLyrics
            };
        }

        private static TimeSpan ReadTimestamp(Match match)
        {
            var minutes = int.Parse(match.Groups["minutes"].Value);
            var seconds = int.Parse(match.Groups["seconds"].Value);
            var milliseconds = ReadMilliseconds(match.Groups["fraction"].Value);

            return TimeSpan.FromMilliseconds((minutes * 60 * 1000) + (seconds * 1000) + milliseconds);
        }

        private static int ReadMilliseconds(string fraction)
        {
            if (string.IsNullOrEmpty(fraction))
            {
                return 0;
            }

            if (fraction.Length == 1)
            {
                return int.Parse(fraction) * 100;
            }

            if (fraction.Length == 2)
            {
                return int.Parse(fraction) * 10;
            }

            return int.Parse(fraction.Substring(0, 3));
        }

    }
}
