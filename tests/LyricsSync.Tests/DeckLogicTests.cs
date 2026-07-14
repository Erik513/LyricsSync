using System;
using System.Collections.Generic;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;
using Xunit;

namespace LyricsSync.Tests
{
    public sealed class DeckLogicTests
    {
        [Fact]
        public void ActiveDeckMode_ShowsOnlyPlayingDecksAndFallsBackToAll()
        {
            var controller = new DjDeckDisplayController();
            var state = State(3, 2, Deck(1, false), Deck(2, true), Deck(3, false));

            Assert.Equal(new[] { 2 }, controller.SelectVisibleDecks(state, DjDisplayMode.ActiveDecks));

            state = State(3, 0, Deck(1, false), Deck(2, false), Deck(3, false));
            Assert.Equal(new[] { 1, 2, 3 }, controller.SelectVisibleDecks(state, DjDisplayMode.ActiveDecks));
        }

        [Fact]
        public void SingleDeckMode_ChangesOnlyAfterFocusedDeckStops()
        {
            var controller = new DjDeckDisplayController();
            var state = State(2, 1, Deck(1, true), Deck(2, false));
            Assert.Equal(new[] { 1 }, controller.SelectVisibleDecks(state, DjDisplayMode.SingleDeck));

            state = State(2, 2, Deck(1, true), Deck(2, true));
            Assert.Equal(new[] { 1 }, controller.SelectVisibleDecks(state, DjDisplayMode.SingleDeck));

            state = State(2, 2, Deck(1, false), Deck(2, true));
            Assert.Equal(new[] { 2 }, controller.SelectVisibleDecks(state, DjDisplayMode.SingleDeck));
        }

        [Fact]
        public void DisplayStabilizer_HoldsBriefFalsePlayingSignalOnlyForSameTrack()
        {
            var now = new DateTimeOffset(2026, 7, 14, 12, 0, 0, TimeSpan.Zero);
            var stabilizer = new DeckPlaybackDisplayStabilizer(() => now)
            {
                PlayingGracePeriod = TimeSpan.FromSeconds(1)
            };

            stabilizer.Apply(State(1, 1, Deck(1, true, "Song")));

            now += TimeSpan.FromMilliseconds(500);
            var briefFalse = State(1, 1, Deck(1, false, "Song"));
            stabilizer.Apply(briefFalse);
            Assert.True(briefFalse.Decks[0].IsPlaying);

            now += TimeSpan.FromMilliseconds(600);
            var expired = State(1, 1, Deck(1, false, "Song"));
            stabilizer.Apply(expired);
            Assert.False(expired.Decks[0].IsPlaying);

            var changedTrack = State(1, 1, Deck(1, false, "Other Song"));
            stabilizer.Apply(changedTrack);
            Assert.False(changedTrack.Decks[0].IsPlaying);
        }

        [Fact]
        public void PlaybackActivityTracker_FreezesFinishedResetUntilPositionMoves()
        {
            var tracker = new PlaybackActivityTracker();
            var observedAt = new DateTimeOffset(2026, 7, 14, 12, 0, 0, TimeSpan.Zero);
            var track = LyricsCoreTests.Track("Artist", "Song", 100);

            tracker.Apply(
                new[] { LyricsCoreTests.Playback(1, track, TimeSpan.FromSeconds(99), true) },
                observedAt);

            var reset = LyricsCoreTests.Playback(1, track, TimeSpan.Zero, false);
            tracker.Apply(new[] { reset }, observedAt + TimeSpan.FromMilliseconds(100));
            Assert.Equal(TimeSpan.FromSeconds(99), reset.Position);
            Assert.False(reset.IsPlaying);

            var moved = LyricsCoreTests.Playback(1, track, TimeSpan.FromSeconds(2), false);
            tracker.Apply(new[] { moved }, observedAt + TimeSpan.FromSeconds(1));
            Assert.Equal(TimeSpan.FromSeconds(2), moved.Position);
            Assert.True(moved.IsPlaying);
        }

        private static MultiDeckLyricsDisplayState State(
            int deckCount,
            int activeDeck,
            params LyricsDisplayState[] decks)
        {
            return new MultiDeckLyricsDisplayState
            {
                DeckCount = deckCount,
                ActiveDeck = activeDeck,
                DefaultDeck = activeDeck,
                Decks = new List<LyricsDisplayState>(decks)
            };
        }

        private static LyricsDisplayState Deck(int deck, bool playing, string title = "Song")
        {
            return new LyricsDisplayState
            {
                Deck = deck,
                IsPlaying = playing,
                IsActiveDeck = false,
                Track = LyricsCoreTests.Track("Artist", title, 200, "C:\\Music\\" + title + ".mp3")
            };
        }
    }
}
