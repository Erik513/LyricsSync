using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;

namespace LyricsSync.Data
{
    public sealed class CompositeLyricsProvider : ILyricsProvider
    {
        private readonly IReadOnlyList<ILyricsProvider> providers;

        public CompositeLyricsProvider(params ILyricsProvider[] providers)
        {
            if (providers == null) throw new ArgumentNullException("providers");
            this.providers = providers;
        }

        public async Task<LyricsDocument> FindLyricsAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            LyricsDocument lastStatusDocument = null;
            var searchSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var searches = providers
                .Where(provider => provider != null)
                .Select(provider => provider.FindLyricsAsync(track, searchSource.Token))
                .ToList();

            try
            {
                // Start every source immediately, then consume results in configured
                // priority order: embedded tags, local LRC, and finally online lookup.
                foreach (var search in searches)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var document = await search.ConfigureAwait(false);
                    if (document != null && document.HasSyncedLyrics)
                    {
                        if (SyncedLyricsValidator.HasPlausibleDuration(track, document.SyncedLyrics))
                        {
                            return document;
                        }

                        lastStatusDocument = new LyricsDocument
                        {
                            Track = track == null ? new TrackIdentity() : track.Clone(),
                            Source = "Lyrics version mismatch",
                            LookupStatus = LyricsLookupStatus.VersionMismatch
                        };
                        continue;
                    }

                    if (document != null && !string.IsNullOrWhiteSpace(document.Source))
                    {
                        lastStatusDocument = document;
                    }
                }

                return lastStatusDocument;
            }
            finally
            {
                searchSource.Cancel();
                var cleanupTask = Task.WhenAll(searches).ContinueWith(
                    completedTask =>
                    {
                        var ignored = completedTask.Exception;
                        searchSource.Dispose();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
    }
}
