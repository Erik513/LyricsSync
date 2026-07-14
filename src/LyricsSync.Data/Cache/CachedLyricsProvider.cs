using System;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;

namespace LyricsSync.Data.Cache
{
    public sealed class CachedLyricsProvider : ICacheBypassLyricsProvider
    {
        private readonly ILyricsCache cache;
        private readonly ILyricsProvider innerProvider;

        public CachedLyricsProvider(ILyricsCache cache, ILyricsProvider innerProvider)
        {
            if (cache == null) throw new ArgumentNullException("cache");
            if (innerProvider == null) throw new ArgumentNullException("innerProvider");

            this.cache = cache;
            this.innerProvider = innerProvider;
        }

        public async Task<LyricsDocument> FindLyricsAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            var cached = await cache.GetAsync(track, cancellationToken).ConfigureAwait(false);
            if (cached != null &&
                cached.HasSyncedLyrics &&
                !RequiresFreshLookup(track) &&
                SyncedLyricsValidator.HasPlausibleDuration(track, cached.SyncedLyrics))
            {
                return cached;
            }

            return await FindFreshAndCacheAsync(track, cancellationToken).ConfigureAwait(false);
        }

        public Task<LyricsDocument> FindLyricsIgnoringCacheAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            return FindFreshAndCacheAsync(track, cancellationToken);
        }

        private async Task<LyricsDocument> FindFreshAndCacheAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            var fresh = await innerProvider.FindLyricsAsync(track, cancellationToken).ConfigureAwait(false);
            if (fresh == null || !fresh.HasSyncedLyrics)
            {
                return fresh;
            }

            if (!SyncedLyricsValidator.HasPlausibleDuration(track, fresh.SyncedLyrics))
            {
                return new LyricsDocument
                {
                    Track = track == null ? new TrackIdentity() : track.Clone(),
                    Source = "Lyrics version mismatch",
                    LookupStatus = LyricsLookupStatus.VersionMismatch
                };
            }

            await cache.SaveAsync(fresh, cancellationToken).ConfigureAwait(false);

            // Online providers return their own metadata. Store an alias for the exact
            // requested track so subsequent loads do not need another network lookup.
            if (track != null &&
                !track.IsEmpty &&
                !RequiresFreshLookup(track) &&
                (fresh.Track == null || !fresh.Track.SameTrackAs(track)))
            {
                await cache.SaveAsync(CreateAliasDocument(fresh, track), cancellationToken).ConfigureAwait(false);
            }

            return fresh;
        }

        private static LyricsDocument CreateAliasDocument(LyricsDocument source, TrackIdentity requestedTrack)
        {
            return new LyricsDocument
            {
                Track = requestedTrack == null ? new TrackIdentity() : requestedTrack.Clone(),
                PlainLyrics = source.PlainLyrics,
                SyncedLyrics = source.SyncedLyrics,
                Source = source.Source,
                SourceId = source.SourceId,
                LookupStatus = source.LookupStatus
            };
        }

        private static bool RequiresFreshLookup(TrackIdentity track)
        {
            if (track == null)
            {
                return false;
            }

            // A descriptor found only in the filename is not guaranteed to be present
            // in provider metadata. Avoid a cache alias that could map a local remix to
            // the original song. Descriptors already in Title are part of StableKey.
            return !TrackVersionClassifier.ContainsVersionDescriptor(track.Title) &&
                   TrackVersionClassifier.ContainsVersionDescriptor(
                       TrackVersionClassifier.GetFileSearchText(track.SourcePath));
        }
    }
}
