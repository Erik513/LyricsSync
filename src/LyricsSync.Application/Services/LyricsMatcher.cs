using System;
using System.Collections.Generic;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public sealed class LyricsMatcher
    {
        private static readonly TimeSpan FinalLineHoldDuration = TimeSpan.FromSeconds(4);

        public LyricsDisplayState CreateDisplayState(
            PlaybackState playback,
            SyncedLyrics lyrics,
            TimeSpan offset,
            string status,
            string source)
        {
            playback = playback ?? PlaybackState.Empty();

            var state = new LyricsDisplayState
            {
                Deck = playback.Deck.GetValueOrDefault(),
                Track = playback.Track == null ? new TrackIdentity() : playback.Track.Clone(),
                Position = playback.Position,
                IsPlaying = playback.IsPlaying,
                Status = status ?? string.Empty,
                Source = source ?? string.Empty,
                HasLyrics = lyrics != null && lyrics.HasLines
            };

            if (lyrics == null || lyrics.Lines == null || lyrics.Lines.Count == 0)
            {
                state.CurrentLineIndex = -1;
                return state;
            }

            var effectivePosition = playback.Position + offset;
            if (effectivePosition < TimeSpan.Zero)
            {
                effectivePosition = TimeSpan.Zero;
            }

            var displayLines = BuildDisplayLines(lyrics);
            var currentIndex = FindCurrentDisplayLineIndex(displayLines, effectivePosition);
            state.CurrentLineIndex = currentIndex;
            state.IsAfterLastLine = currentIndex >= 0 && currentIndex == displayLines.Count - 1 && displayLines[currentIndex].IsRest;
            state.CurrentLine = currentIndex >= 0 ? displayLines[currentIndex].Text : string.Empty;
            state.PreviousLine = currentIndex > 0 ? displayLines[currentIndex - 1].Text : string.Empty;

            state.PreviousLines.Clear();
            var firstPreviousIndex = Math.Max(0, currentIndex - 2);
            for (var index = firstPreviousIndex; index < currentIndex; index++)
            {
                state.PreviousLines.Add(displayLines[index].Text);
            }

            state.UpcomingLines.Clear();
            var firstUpcomingIndex = currentIndex >= 0 ? currentIndex + 1 : 0;
            for (var index = firstUpcomingIndex; index < displayLines.Count && state.UpcomingLines.Count < 3; index++)
            {
                state.UpcomingLines.Add(displayLines[index].Text);
            }

            return state;
        }

        private static List<DisplayLyricLine> BuildDisplayLines(SyncedLyrics lyrics)
        {
            var lines = new List<DisplayLyricLine>();
            if (lyrics == null || lyrics.Lines == null || lyrics.Lines.Count == 0)
            {
                return lines;
            }

            lines.Add(new DisplayLyricLine(TimeSpan.Zero, string.Empty));

            var hasRestAfterLastText = false;
            var lastTextStart = TimeSpan.Zero;
            var hasText = false;

            foreach (var line in lyrics.Lines)
            {
                if (line == null)
                {
                    continue;
                }

                var isRest = string.IsNullOrWhiteSpace(line.Text);
                if (isRest && lines.Count > 0 && lines[lines.Count - 1].IsRest)
                {
                    continue;
                }

                lines.Add(new DisplayLyricLine(line.Start, line.Text));
                if (isRest)
                {
                    if (hasText)
                    {
                        hasRestAfterLastText = true;
                    }
                }
                else
                {
                    hasText = true;
                    hasRestAfterLastText = false;
                    lastTextStart = line.Start;
                }
            }

            if (hasText && !hasRestAfterLastText)
            {
                lines.Add(new DisplayLyricLine(lastTextStart + FinalLineHoldDuration, string.Empty));
            }

            return lines;
        }

        private static int FindCurrentDisplayLineIndex(IReadOnlyList<DisplayLyricLine> lines, TimeSpan effectivePosition)
        {
            if (lines == null || lines.Count == 0)
            {
                return -1;
            }

            var low = 0;
            var high = lines.Count - 1;
            var best = 0;

            while (low <= high)
            {
                var mid = low + ((high - low) / 2);
                if (lines[mid].Start <= effectivePosition)
                {
                    best = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return best;
        }

        private sealed class DisplayLyricLine
        {
            public DisplayLyricLine(TimeSpan start, string text)
            {
                Start = start;
                Text = text ?? string.Empty;
            }

            public TimeSpan Start { get; private set; }

            public string Text { get; private set; }

            public bool IsRest
            {
                get { return string.IsNullOrWhiteSpace(Text); }
            }
        }
    }
}
