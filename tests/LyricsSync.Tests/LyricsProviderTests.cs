using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Models;
using LyricsSync.Data;
using LyricsSync.Data.Cache;
using Xunit;

namespace LyricsSync.Tests
{
    public sealed class LyricsProviderTests
    {
        [Fact]
        public async Task CompositeProvider_StartsSourcesTogetherButKeepsPriority()
        {
            var highStarted = new TaskCompletionSource<bool>();
            var lowStarted = new TaskCompletionSource<bool>();
            var releaseHigh = new TaskCompletionSource<bool>();
            var track = LyricsCoreTests.Track("Artist", "Song", 200);

            var high = new DelegateLyricsProvider(async (requestedTrack, token) =>
            {
                highStarted.TrySetResult(true);
                await releaseHigh.Task.ConfigureAwait(false);
                return Document(requestedTrack, "High priority");
            });
            var low = new DelegateLyricsProvider((requestedTrack, token) =>
            {
                lowStarted.TrySetResult(true);
                return Task.FromResult(Document(requestedTrack, "Low priority"));
            });

            var search = new CompositeLyricsProvider(high, low)
                .FindLyricsAsync(track, CancellationToken.None);

            await AsyncTest.WithTimeout(highStarted.Task);
            await AsyncTest.WithTimeout(lowStarted.Task);
            Assert.False(search.IsCompleted);

            releaseHigh.TrySetResult(true);
            var result = await AsyncTest.WithTimeout(search);
            Assert.Equal("High priority", result.Source);
        }

        [Fact]
        public async Task CompositeProvider_ReportsDurationMismatchWithTypedStatus()
        {
            var track = LyricsCoreTests.Track("Artist", "Short Edit", 60);
            var provider = new DelegateLyricsProvider((requestedTrack, token) =>
                Task.FromResult(Document(requestedTrack, "Provider", "[02:00.00]Too long")));

            var result = await new CompositeLyricsProvider(provider)
                .FindLyricsAsync(track, CancellationToken.None);

            Assert.Equal(LyricsLookupStatus.VersionMismatch, result.LookupStatus);
            Assert.False(result.HasSyncedLyrics);
        }

        [Fact]
        public async Task CachedProvider_UsesExactCachedTrackAndManualRetryBypassesIt()
        {
            var track = LyricsCoreTests.Track("Artist", "Song", 200, @"C:\Music\Song.mp3");
            var cached = Document(track, "Cache");
            var fresh = Document(track, "Fresh");
            var cache = new MemoryLyricsCache { Document = cached };
            var inner = new DelegateLyricsProvider((requestedTrack, token) => Task.FromResult(fresh));
            var provider = new CachedLyricsProvider(cache, inner);

            Assert.Same(cached, await provider.FindLyricsAsync(track, CancellationToken.None));
            Assert.Equal(0, inner.CallCount);

            Assert.Same(fresh, await provider.FindLyricsIgnoringCacheAsync(track, CancellationToken.None));
            Assert.Equal(1, inner.CallCount);
        }

        [Fact]
        public async Task CachedProvider_BypassesCacheWhenVersionExistsOnlyInFilename()
        {
            var track = LyricsCoreTests.Track(
                "Artist",
                "Song",
                200,
                @"C:\Music\Song Extended Mix.mp3");
            var cache = new MemoryLyricsCache { Document = Document(track, "Unsafe cache") };
            var inner = new DelegateLyricsProvider((requestedTrack, token) =>
                Task.FromResult(Document(requestedTrack, "Fresh")));

            var result = await new CachedLyricsProvider(cache, inner)
                .FindLyricsAsync(track, CancellationToken.None);

            Assert.Equal("Fresh", result.Source);
            Assert.Equal(1, inner.CallCount);
        }

        [Fact]
        public async Task CachedProvider_UsesCacheWhenVersionIsPartOfTitleKey()
        {
            var track = LyricsCoreTests.Track(
                "Fatboy Slim",
                "The Rockafeller Skank - Short Edit",
                165,
                @"C:\Music\Rockafeller Short Edit.mp3");
            var cached = Document(track, "Exact version cache");
            var cache = new MemoryLyricsCache { Document = cached };
            var inner = new DelegateLyricsProvider((requestedTrack, token) =>
                Task.FromResult(Document(requestedTrack, "Fresh")));

            var result = await new CachedLyricsProvider(cache, inner)
                .FindLyricsAsync(track, CancellationToken.None);

            Assert.Same(cached, result);
            Assert.Equal(0, inner.CallCount);
        }

        [Fact]
        public async Task FileLyricsCache_RoundTripsInvariantDataAndIgnoresCorruption()
        {
            var directory = Path.Combine(Path.GetTempPath(), "LyricsSync.Tests", Guid.NewGuid().ToString("N"));
            try
            {
                var cache = new FileLyricsCache(directory);
                var track = LyricsCoreTests.Track("Artist", "Song", 123.45, @"C:\Music\Song.mp3");
                track.Album = "Album";
                track.ReleaseYear = 2024;
                var document = Document(track, "Test cache");

                await cache.SaveAsync(document, CancellationToken.None);
                var loaded = await cache.GetAsync(track, CancellationToken.None);

                Assert.NotNull(loaded);
                Assert.Equal(123.45, loaded.Track.DurationSeconds.GetValueOrDefault(), 2);
                Assert.Equal(2024, loaded.Track.ReleaseYear);
                Assert.Equal(document.SyncedLyrics, loaded.SyncedLyrics);

                var cacheFile = Assert.Single(Directory.GetFiles(directory, "*.lrcache"));
                File.WriteAllText(
                    cacheFile,
                    "# Artist=not-base64\r\n---SYNCED-LYRICS---\r\n[00:01]Broken",
                    Encoding.UTF8);

                Assert.Null(await cache.GetAsync(track, CancellationToken.None));
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static LyricsDocument Document(
            TrackIdentity track,
            string source,
            string lyrics = "[00:01.00]Line")
        {
            return new LyricsDocument
            {
                Track = track.Clone(),
                SyncedLyrics = lyrics,
                Source = source,
                SourceId = source
            };
        }
    }
}
