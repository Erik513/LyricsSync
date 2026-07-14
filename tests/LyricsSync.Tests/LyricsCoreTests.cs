using System;
using System.Linq;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;
using Xunit;

namespace LyricsSync.Tests
{
    public sealed class LyricsCoreTests
    {
        [Fact]
        public void TrackIdentity_StableKeyDistinguishesLocalVersions()
        {
            var original = Track("Artist", "Song", 200, @"C:\Music\Song.mp3");
            var remix = Track("Artist", "Song", 200, @"C:\Music\Song Extended Mix.mp3");

            Assert.NotEqual(original.StableKey, remix.StableKey);
            Assert.True(original.HasSameCoreIdentityAs(remix));
            Assert.False(original.SameTrackAs(remix));
        }

        [Fact]
        public void LrcParser_OrdersMultipleTimestampsAndSanitizesDisplayNoise()
        {
            var parser = new LrcParser();
            var lyrics = parser.Parse(
                Track("Adele", "Skyfall", 280),
                "[00:10.50][00:20.500]\u25A1 This is the end\n[00:05.2]First");

            Assert.Equal(3, lyrics.Lines.Count);
            Assert.Equal(TimeSpan.FromMilliseconds(5200), lyrics.Lines[0].Start);
            Assert.Equal("First", lyrics.Lines[0].Text);
            Assert.Equal("This is the end", lyrics.Lines[1].Text);
            Assert.Equal(TimeSpan.FromMilliseconds(20500), lyrics.Lines[2].Start);
            Assert.Equal(new[] { 0, 1, 2 }, lyrics.Lines.Select(line => line.Index));
        }

        [Fact]
        public void LyricsMatcher_AppliesKaraokeOffsetAndBuildsContext()
        {
            var lyrics = new LrcParser().Parse(
                Track("Artist", "Song", 30),
                "[00:05.00]First line\n[00:10.00]Second line");

            var state = new LyricsMatcher().CreateDisplayState(
                Playback(1, lyrics.Track, TimeSpan.FromMilliseconds(4600), true),
                lyrics,
                TimeSpan.FromMilliseconds(500),
                "Lyrics synchronized",
                "Test");

            Assert.Equal("First line", state.CurrentLine);
            Assert.Equal(1, state.CurrentLineIndex);
            Assert.Equal("Second line", state.UpcomingLines[0]);
            Assert.Equal(string.Empty, state.PreviousLine);
        }

        [Fact]
        public void LyricsMatcher_EndsOnSingleRestState()
        {
            var track = Track("Artist", "Song", 30);
            var lyrics = new LrcParser().Parse(track, "[00:01.00]Only line");

            var state = new LyricsMatcher().CreateDisplayState(
                Playback(1, track, TimeSpan.FromSeconds(6), false),
                lyrics,
                TimeSpan.Zero,
                "Lyrics synchronized",
                "Test");

            Assert.True(state.IsAfterLastLine);
            Assert.Equal(string.Empty, state.CurrentLine);
            Assert.Equal("Only line", state.PreviousLine);
            Assert.Empty(state.UpcomingLines);
        }

        [Theory]
        [InlineData("The Rockafeller Skank - Short Edit", "", true)]
        [InlineData("Song", "C:\\Music\\Song (Mashup).mp3", true)]
        [InlineData("Song", "C:\\Music\\Song.mp3", false)]
        public void TrackVersionClassifier_DetectsSensitiveVersions(string title, string sourcePath, bool expected)
        {
            var track = Track("Artist", title, 200, sourcePath);
            Assert.Equal(expected, TrackVersionClassifier.RequiresSpecificVersion(track));
        }

        [Fact]
        public void SyncedLyricsValidator_RejectsLyricsLongerThanTrackTolerance()
        {
            var track = Track("Artist", "Short Edit", 120);

            Assert.True(SyncedLyricsValidator.HasPlausibleDuration(track, "[01:58.00]Last line"));
            Assert.False(SyncedLyricsValidator.HasPlausibleDuration(track, "[02:40.00]Last line"));
        }

        internal static TrackIdentity Track(
            string artist,
            string title,
            double duration,
            string sourcePath = "")
        {
            return new TrackIdentity
            {
                Artist = artist,
                Title = title,
                DurationSeconds = duration,
                SourcePath = sourcePath
            };
        }

        internal static PlaybackState Playback(
            int deck,
            TrackIdentity track,
            TimeSpan position,
            bool isPlaying)
        {
            return new PlaybackState
            {
                Deck = deck,
                Track = track.Clone(),
                Position = position,
                IsPlaying = isPlaying,
                ObservedAt = DateTimeOffset.UtcNow,
                SourceName = "Test"
            };
        }
    }
}
