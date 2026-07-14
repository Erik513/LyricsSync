using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;

namespace LyricsSync.Tests
{
    internal sealed class DelegateLyricsProvider : ILyricsProvider
    {
        private readonly Func<TrackIdentity, CancellationToken, Task<LyricsDocument>> find;
        private int callCount;

        public DelegateLyricsProvider(Func<TrackIdentity, CancellationToken, Task<LyricsDocument>> find)
        {
            this.find = find;
        }

        public int CallCount
        {
            get { return Volatile.Read(ref callCount); }
        }

        public Task<LyricsDocument> FindLyricsAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref callCount);
            return find(track, cancellationToken);
        }
    }

    internal sealed class MemoryLyricsCache : ILyricsCache
    {
        public LyricsDocument Document { get; set; }

        public List<LyricsDocument> SavedDocuments { get; } = new List<LyricsDocument>();

        public Task<LyricsDocument> GetAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Document);
        }

        public Task SaveAsync(LyricsDocument document, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SavedDocuments.Add(document);
            return Task.FromResult(0);
        }
    }

    internal sealed class StaticSnapshotProvider : IPlaybackSnapshotProvider
    {
        public PlaybackSnapshot Snapshot { get; set; }

        public Task<PlaybackSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Snapshot);
        }
    }

    internal static class AsyncTest
    {
        public static async Task<T> WithTimeout<T>(Task<T> task, int milliseconds = 3000)
        {
            var completed = await Task.WhenAny(task, Task.Delay(milliseconds)).ConfigureAwait(false);
            if (!ReferenceEquals(completed, task))
            {
                throw new TimeoutException("The asynchronous test condition was not reached in time.");
            }

            return await task.ConfigureAwait(false);
        }
    }
}
