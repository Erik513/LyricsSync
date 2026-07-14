using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;
using Xunit;

namespace LyricsSync.Tests
{
    public sealed class MultiDeckSyncEngineTests
    {
        [Fact]
        public async Task Engine_SearchesAndSynchronizesDecksIndependently()
        {
            var firstTrack = LyricsCoreTests.Track("Artist A", "Song A", 180);
            var secondTrack = LyricsCoreTests.Track("Artist B", "Song B", 200);
            var snapshotProvider = new StaticSnapshotProvider
            {
                Snapshot = Snapshot(
                    LyricsCoreTests.Playback(1, firstTrack, TimeSpan.FromSeconds(11), true),
                    LyricsCoreTests.Playback(2, secondTrack, TimeSpan.FromSeconds(21), true))
            };
            var calls = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
            var lyricsProvider = new DelegateLyricsProvider((track, token) =>
            {
                calls.AddOrUpdate(track.Title, 1, (_, value) => value + 1);
                var lyrics = track.Title == "Song A"
                    ? "[00:00]A intro\n[00:10]A current"
                    : "[00:00]B intro\n[00:20]B current";
                return Task.FromResult(new LyricsDocument
                {
                    Track = track.Clone(),
                    SyncedLyrics = lyrics,
                    Source = "Test"
                });
            });

            using (var engine = CreateEngine(snapshotProvider, lyricsProvider))
            {
                var completed = new TaskCompletionSource<MultiDeckLyricsDisplayState>();
                engine.StateChanged += (sender, state) =>
                {
                    if (state.Decks.Count == 2 && state.Decks.All(deck => deck.HasLyrics))
                    {
                        completed.TrySetResult(state);
                    }
                };

                await engine.StartAsync();
                MultiDeckLyricsDisplayState result;
                try
                {
                    result = await AsyncTest.WithTimeout(completed.Task);
                }
                finally
                {
                    await engine.StopAsync();
                }

                Assert.Equal("A current", result.Decks.Single(deck => deck.Deck == 1).CurrentLine);
                Assert.Equal("B current", result.Decks.Single(deck => deck.Deck == 2).CurrentLine);
                Assert.Equal(LyricsStatusKind.Synced, result.Decks[0].StatusKind);
                Assert.Equal(1, calls["Song A"]);
                Assert.Equal(1, calls["Song B"]);
            }
        }

        [Fact]
        public async Task Engine_StopsHungSearchAtHardLimit()
        {
            var track = LyricsCoreTests.Track("Artist", "Song", 180);
            var snapshotProvider = new StaticSnapshotProvider
            {
                Snapshot = Snapshot(LyricsCoreTests.Playback(1, track, TimeSpan.Zero, false))
            };
            var lyricsProvider = new DelegateLyricsProvider(async (requestedTrack, token) =>
            {
                await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
                return null;
            });

            using (var engine = CreateEngine(snapshotProvider, lyricsProvider))
            {
                engine.SlowLyricsSearchNoticeDelay = TimeSpan.FromMilliseconds(30);
                engine.LyricsSearchHardLimit = TimeSpan.FromMilliseconds(100);
                var completed = new TaskCompletionSource<LyricsDisplayState>();
                engine.StateChanged += (sender, state) =>
                {
                    var deck = state.Decks.FirstOrDefault();
                    if (deck != null && deck.StatusKind == LyricsStatusKind.NotFound && !deck.IsSearching)
                    {
                        completed.TrySetResult(deck);
                    }
                };

                await engine.StartAsync();
                try
                {
                    var result = await AsyncTest.WithTimeout(completed.Task);
                    Assert.Equal("No lyrics found", result.Status);
                }
                finally
                {
                    await engine.StopAsync();
                }
            }
        }

        [Fact]
        public async Task Engine_ExposesVersionMismatchAsTypedState()
        {
            var track = LyricsCoreTests.Track("Artist", "Song - Remix", 180);
            var snapshotProvider = new StaticSnapshotProvider
            {
                Snapshot = Snapshot(LyricsCoreTests.Playback(1, track, TimeSpan.Zero, false))
            };
            var lyricsProvider = new DelegateLyricsProvider((requestedTrack, token) =>
                Task.FromResult(new LyricsDocument
                {
                    Track = requestedTrack.Clone(),
                    Source = "Lyrics version mismatch",
                    LookupStatus = LyricsLookupStatus.VersionMismatch
                }));

            using (var engine = CreateEngine(snapshotProvider, lyricsProvider))
            {
                var completed = new TaskCompletionSource<LyricsDisplayState>();
                engine.StateChanged += (sender, state) =>
                {
                    var deck = state.Decks.FirstOrDefault();
                    if (deck != null && deck.StatusKind == LyricsStatusKind.VersionMismatch)
                    {
                        completed.TrySetResult(deck);
                    }
                };

                await engine.StartAsync();
                try
                {
                    var result = await AsyncTest.WithTimeout(completed.Task);
                    Assert.False(result.HasLyrics);
                    Assert.Equal("Lyrics version mismatch", result.Status);
                }
                finally
                {
                    await engine.StopAsync();
                }
            }
        }

        private static MultiDeckSyncEngine CreateEngine(
            StaticSnapshotProvider snapshotProvider,
            DelegateLyricsProvider lyricsProvider)
        {
            return new MultiDeckSyncEngine(
                snapshotProvider,
                lyricsProvider,
                new LrcParser(),
                new LyricsMatcher())
            {
                PollInterval = TimeSpan.FromMilliseconds(10),
                EmptyDeckGrace = TimeSpan.Zero,
                LyricsRetryDelay = TimeSpan.Zero,
                MaxLyricsRetryAttempts = 1,
                SlowLyricsSearchNoticeDelay = TimeSpan.FromSeconds(1),
                LyricsSearchHardLimit = TimeSpan.FromSeconds(2),
                LyricsOffset = TimeSpan.Zero
            };
        }

        private static PlaybackSnapshot Snapshot(params PlaybackState[] decks)
        {
            return new PlaybackSnapshot
            {
                DeckCount = decks.Length,
                ActiveDeck = decks.Length > 0 ? decks[0].Deck.GetValueOrDefault() : 0,
                DefaultDeck = decks.Length > 0 ? decks[0].Deck.GetValueOrDefault() : 0,
                Decks = new List<PlaybackState>(decks),
                SourceName = "Test bridge",
                ObservedAt = DateTimeOffset.UtcNow
            };
        }
    }
}
