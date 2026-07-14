using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public sealed class MultiDeckSyncEngine : IDisposable
    {
        private readonly IPlaybackSnapshotProvider playbackSnapshotProvider;
        private readonly ILyricsProvider lyricsProvider;
        private readonly LrcParser lrcParser;
        private readonly LyricsMatcher lyricsMatcher;
        private readonly object gate;
        private readonly Dictionary<int, DeckLyricsSlot> slots;
        private readonly PlaybackActivityTracker playbackActivityTracker;
        private readonly Dictionary<int, CancellationTokenSource> searchCancellationTokenSources;

        private CancellationTokenSource cancellationTokenSource;
        private Task loopTask;
        private bool disposed;

        public MultiDeckSyncEngine(
            IPlaybackSnapshotProvider playbackSnapshotProvider,
            ILyricsProvider lyricsProvider,
            LrcParser lrcParser,
            LyricsMatcher lyricsMatcher)
        {
            if (playbackSnapshotProvider == null) throw new ArgumentNullException("playbackSnapshotProvider");
            if (lyricsProvider == null) throw new ArgumentNullException("lyricsProvider");
            if (lrcParser == null) throw new ArgumentNullException("lrcParser");
            if (lyricsMatcher == null) throw new ArgumentNullException("lyricsMatcher");

            this.playbackSnapshotProvider = playbackSnapshotProvider;
            this.lyricsProvider = lyricsProvider;
            this.lrcParser = lrcParser;
            this.lyricsMatcher = lyricsMatcher;
            gate = new object();
            slots = new Dictionary<int, DeckLyricsSlot>();
            playbackActivityTracker = new PlaybackActivityTracker();
            searchCancellationTokenSources = new Dictionary<int, CancellationTokenSource>();
            PollInterval = TimeSpan.FromMilliseconds(80);
            EmptyDeckGrace = TimeSpan.FromSeconds(3);
            LyricsRetryDelay = TimeSpan.FromSeconds(3);
            MaxLyricsRetryAttempts = 1;
            SlowLyricsSearchNoticeDelay = TimeSpan.FromSeconds(15);
            LyricsSearchHardLimit = TimeSpan.FromSeconds(20);
            LyricsOffset = TimeSpan.Zero;
        }

        public event EventHandler<MultiDeckLyricsDisplayState> StateChanged;

        public event EventHandler<Exception> Faulted;

        public TimeSpan PollInterval { get; set; }

        public TimeSpan EmptyDeckGrace { get; set; }

        public TimeSpan LyricsRetryDelay { get; set; }

        public int MaxLyricsRetryAttempts { get; set; }

        public TimeSpan SlowLyricsSearchNoticeDelay { get; set; }

        public TimeSpan LyricsSearchHardLimit { get; set; }

        public TimeSpan LyricsOffset { get; set; }

        public bool IsRunning
        {
            get { return loopTask != null && !loopTask.IsCompleted; }
        }

        public bool RestartLyricsSearch(int deck)
        {
            ThrowIfDisposed();

            if (deck <= 0)
            {
                return false;
            }

            var parentSource = cancellationTokenSource;
            if (parentSource == null || parentSource.IsCancellationRequested)
            {
                return false;
            }

            CancelLyricsSearch(deck);

            TrackIdentity track;
            lock (gate)
            {
                DeckLyricsSlot slot;
                if (!slots.TryGetValue(deck, out slot) ||
                    slot.Track == null ||
                    slot.Track.IsEmpty ||
                    slot.IsLoading ||
                    TrackStatusClassifier.IsFileNotFound(slot.Track) ||
                    TrackStatusClassifier.IsFileNotFoundText(slot.Status))
                {
                    return false;
                }

                slot.Lyrics = null;
                slot.Source = string.Empty;
                slot.SearchAttempts = 0;
                slot.NextRetryAt = null;
                slot.IsLoading = false;
                slot.BeginSearchAttempt(DateTimeOffset.UtcNow, LyricsRetryDelay);

                track = slot.Track.Clone();
            }

            var searchCancellationTokenSource = StartLyricsSearch(deck, parentSource.Token);
            Task.Run(() => LoadLyricsAsync(deck, track, searchCancellationTokenSource, true), searchCancellationTokenSource.Token);
            return true;
        }

        public Task StartAsync()
        {
            ThrowIfDisposed();

            if (IsRunning)
            {
                return Task.FromResult(0);
            }

            cancellationTokenSource = new CancellationTokenSource();
            loopTask = Task.Run(() => RunAsync(cancellationTokenSource.Token));
            return Task.FromResult(0);
        }

        public async Task StopAsync()
        {
            if (cancellationTokenSource == null)
            {
                return;
            }

            cancellationTokenSource.Cancel();
            CancelAllLyricsSearches();

            try
            {
                if (loopTask != null)
                {
                    await loopTask.ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                cancellationTokenSource.Dispose();
                cancellationTokenSource = null;
                loopTask = null;
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            if (cancellationTokenSource != null)
            {
                cancellationTokenSource.Cancel();
                CancelAllLyricsSearches();
                cancellationTokenSource.Dispose();
            }

            disposed = true;
        }

        private async Task RunAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var snapshot = await playbackSnapshotProvider.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
                    snapshot = snapshot ?? new PlaybackSnapshot();

                    var displayState = CreateDisplayState(snapshot, cancellationToken);
                    OnStateChanged(displayState);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    OnFaulted(ex);
                }

                await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        private MultiDeckLyricsDisplayState CreateDisplayState(PlaybackSnapshot snapshot, CancellationToken cancellationToken)
        {
            var deckCount = Math.Max(1, snapshot.DeckCount);
            var playbacks = NormalizeDecks(snapshot, deckCount);
            playbackActivityTracker.Apply(playbacks, snapshot.ObservedAt);
            var displays = new List<LyricsDisplayState>();

            foreach (var playback in playbacks)
            {
                EnsureLyricsLoading(playback, cancellationToken);

                DeckLyricsSlot slot;
                lock (gate)
                {
                    DeckLyricsSlot current;
                    slot = slots.TryGetValue(playback.Deck.GetValueOrDefault(), out current)
                        ? current.CreateSnapshot()
                        : null;
                }

                var effectivePlayback = CreateEffectivePlayback(playback, slot);
                var status = slot == null ? "No track loaded" : slot.Status;
                var source = slot == null ? string.Empty : slot.Source;
                var lyrics = slot == null ? null : slot.Lyrics;
                var display = lyricsMatcher.CreateDisplayState(
                    effectivePlayback,
                    lyrics,
                    LyricsOffset,
                    status,
                    source);

                display.Deck = effectivePlayback.Deck.GetValueOrDefault();
                display.IsActiveDeck = display.Deck == snapshot.ActiveDeck;
                display.IsDefaultDeck = display.Deck == snapshot.DefaultDeck;
                display.IsSearching = slot != null && slot.IsLoading;
                display.StatusKind = slot == null ? LyricsStatusKind.NoTrack : slot.StatusKind;
                displays.Add(display);
            }

            return new MultiDeckLyricsDisplayState
            {
                DeckCount = deckCount,
                ActiveDeck = snapshot.ActiveDeck,
                DefaultDeck = snapshot.DefaultDeck,
                Decks = displays,
                Status = snapshot.SourceName ?? string.Empty
            };
        }

        private static List<PlaybackState> NormalizeDecks(PlaybackSnapshot snapshot, int deckCount)
        {
            var byDeck = snapshot.Decks == null
                ? new Dictionary<int, PlaybackState>()
                : snapshot.Decks
                    .Where(playback => playback != null)
                    .GroupBy(playback => playback.Deck.GetValueOrDefault())
                    .ToDictionary(group => group.Key, group => group.First());

            var result = new List<PlaybackState>();
            for (var deck = 1; deck <= deckCount; deck++)
            {
                PlaybackState playback;
                if (!byDeck.TryGetValue(deck, out playback))
                {
                    playback = PlaybackState.Empty();
                    playback.Deck = deck;
                    playback.SourceName = snapshot.SourceName;
                    playback.ObservedAt = snapshot.ObservedAt;
                }

                result.Add(playback);
            }

            return result;
        }

        private void EnsureLyricsLoading(PlaybackState playback, CancellationToken cancellationToken)
        {
            var deck = playback.Deck.GetValueOrDefault();
            if (deck <= 0)
            {
                return;
            }

            if (TrackStatusClassifier.IsFileNotFound(playback.Track))
            {
                lock (gate)
                {
                    slots[deck] = DeckLyricsSlot.Empty(deck, "File not found", LyricsStatusKind.FileNotFound);
                }

                CancelLyricsSearch(deck);
                return;
            }

            if (playback.Track == null || playback.Track.IsEmpty)
            {
                var cancelDeckSearch = false;
                lock (gate)
                {
                    DeckLyricsSlot existing;
                    if (slots.TryGetValue(deck, out existing) && existing.CanHoldDuringEmptyDeck(DateTimeOffset.UtcNow, EmptyDeckGrace))
                    {
                        existing.MarkMissing(DateTimeOffset.UtcNow);
                        return;
                    }

                    slots[deck] = DeckLyricsSlot.Empty(deck, "No track loaded", LyricsStatusKind.NoTrack);
                    cancelDeckSearch = true;
                }

                if (cancelDeckSearch)
                {
                    CancelLyricsSearch(deck);
                }

                return;
            }

            var shouldLoad = false;
            var track = playback.Track.Clone();
            var now = DateTimeOffset.UtcNow;

            lock (gate)
            {
                DeckLyricsSlot existing;
                if (slots.TryGetValue(deck, out existing) &&
                    existing.Track != null &&
                    existing.Track.SameTrackAs(playback.Track))
                {
                    existing.MarkSeen(playback);
                    shouldLoad = existing.BeginSearchIfDue(now, LyricsRetryDelay, MaxLyricsRetryAttempts);
                    track = existing.Track.Clone();
                }
                else if (existing != null &&
                    existing.Track != null &&
                    existing.Track.HasSameCoreIdentityAs(playback.Track))
                {
                    existing.ResetFailedSearch();
                    existing.MarkSeen(playback);
                    shouldLoad = existing.BeginSearchIfDue(now, LyricsRetryDelay, MaxLyricsRetryAttempts);
                    track = existing.Track.Clone();
                }
                else
                {
                    var slot = DeckLyricsSlot.Loading(deck, playback.Track.Clone(), existing);
                    slot.MarkSeen(playback);
                    slots[deck] = slot;
                    track = slot.Track.Clone();
                    shouldLoad = slot.BeginSearchIfDue(now, LyricsRetryDelay, MaxLyricsRetryAttempts);
                }
            }

            if (shouldLoad)
            {
                var searchCancellationTokenSource = StartLyricsSearch(deck, cancellationToken);
                Task.Run(() => LoadLyricsAsync(deck, track, searchCancellationTokenSource, false), searchCancellationTokenSource.Token);
            }
        }

        private async Task LoadLyricsAsync(int deck, TrackIdentity track, CancellationTokenSource searchCancellationTokenSource, bool ignoreCache)
        {
            var cancellationToken = searchCancellationTokenSource.Token;
            CancellationTokenSource attemptTimeoutSource = null;
            Task<LyricsDocument> searchTask = null;
            var cleanupDeferred = false;

            try
            {
                attemptTimeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                if (LyricsSearchHardLimit > TimeSpan.Zero)
                {
                    attemptTimeoutSource.CancelAfter(LyricsSearchHardLimit);
                }

                var searchToken = attemptTimeoutSource.Token;
                var hardLimitTask = LyricsSearchHardLimit > TimeSpan.Zero
                    ? Task.Delay(LyricsSearchHardLimit, cancellationToken)
                    : null;
                searchTask = FindLyricsAsync(track, searchToken, ignoreCache);
                if (SlowLyricsSearchNoticeDelay > TimeSpan.Zero)
                {
                    var noticeTask = Task.Delay(SlowLyricsSearchNoticeDelay, searchToken);
                    var first = hardLimitTask == null
                        ? await Task.WhenAny(searchTask, noticeTask).ConfigureAwait(false)
                        : await Task.WhenAny(searchTask, noticeTask, hardLimitTask).ConfigureAwait(false);

                    if (first == hardLimitTask)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        attemptTimeoutSource.Cancel();
                        CompleteTimedOutLyricsSearch(deck, track);
                        ReleaseLyricsSearch(deck, searchCancellationTokenSource);
                        DeferSearchCleanup(searchTask, attemptTimeoutSource, searchCancellationTokenSource);
                        cleanupDeferred = true;
                        return;
                    }

                    if (first == noticeTask)
                    {
                        MarkSlowLyricsSearch(deck, track);
                    }
                }

                if (hardLimitTask != null && !searchTask.IsCompleted)
                {
                    if (await Task.WhenAny(searchTask, hardLimitTask).ConfigureAwait(false) == hardLimitTask)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        attemptTimeoutSource.Cancel();
                        CompleteTimedOutLyricsSearch(deck, track);
                        ReleaseLyricsSearch(deck, searchCancellationTokenSource);
                        DeferSearchCleanup(searchTask, attemptTimeoutSource, searchCancellationTokenSource);
                        cleanupDeferred = true;
                        return;
                    }
                }

                var document = await searchTask.ConfigureAwait(false);
                var timedOut = attemptTimeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
                SyncedLyrics lyrics = null;
                var source = document == null ? string.Empty : document.Source;
                var status = timedOut
                    ? "No lyrics found"
                    : document != null && document.LookupStatus == LyricsLookupStatus.Offline
                    ? "Currently offline"
                    : document != null && document.LookupStatus == LyricsLookupStatus.VersionMismatch
                    ? "Lyrics version mismatch"
                    : "No synchronized lyrics found";
                var statusKind = timedOut
                    ? LyricsStatusKind.NotFound
                    : document != null && document.LookupStatus == LyricsLookupStatus.Offline
                    ? LyricsStatusKind.Offline
                    : document != null && document.LookupStatus == LyricsLookupStatus.VersionMismatch
                    ? LyricsStatusKind.VersionMismatch
                    : LyricsStatusKind.NotFound;

                if (document != null && document.HasSyncedLyrics)
                {
                    lyrics = lrcParser.Parse(document.Track ?? track, document.SyncedLyrics);
                    status = lyrics.HasLines ? "Lyrics synchronized" : "Lyrics could not be parsed";
                    statusKind = lyrics.HasLines ? LyricsStatusKind.Synced : LyricsStatusKind.ParseError;
                }

                lock (gate)
                {
                    DeckLyricsSlot current;
                    if (!slots.TryGetValue(deck, out current) || current.Track == null || !current.Track.SameTrackAs(track))
                    {
                        return;
                    }

                    if (lyrics == null)
                    {
                        if (!string.IsNullOrWhiteSpace(source))
                        {
                            current.Source = source;
                        }

                        CompleteFailedLyricsSearch(current, status, statusKind);
                        return;
                    }

                    current.Lyrics = lyrics;
                    current.Source = string.IsNullOrWhiteSpace(source) && current.Lyrics != null ? current.Source : source;
                    current.Status = status;
                    current.StatusKind = statusKind;
                    current.IsLoading = false;
                    current.NextRetryAt = null;
                }
            }
            catch (OperationCanceledException)
            {
                if (attemptTimeoutSource != null &&
                    attemptTimeoutSource.IsCancellationRequested &&
                    !cancellationToken.IsCancellationRequested)
                {
                    CompleteTimedOutLyricsSearch(deck, track);
                }
            }
            catch (Exception ex)
            {
                lock (gate)
                {
                    DeckLyricsSlot current;
                    if (slots.TryGetValue(deck, out current) && current.Track != null && current.Track.SameTrackAs(track))
                    {
                        CompleteFailedLyricsSearch(current, "Lyrics error: " + ex.Message, LyricsStatusKind.Error);
                    }
                }
            }
            finally
            {
                if (!cleanupDeferred && attemptTimeoutSource != null)
                {
                    attemptTimeoutSource.Dispose();
                }

                if (!cleanupDeferred)
                {
                    CompleteLyricsSearch(deck, searchCancellationTokenSource);
                }
            }
        }

        private Task<LyricsDocument> FindLyricsAsync(TrackIdentity track, CancellationToken cancellationToken, bool ignoreCache)
        {
            if (ignoreCache)
            {
                var bypassProvider = lyricsProvider as ICacheBypassLyricsProvider;
                if (bypassProvider != null)
                {
                    return bypassProvider.FindLyricsIgnoringCacheAsync(track, cancellationToken);
                }
            }

            return lyricsProvider.FindLyricsAsync(track, cancellationToken);
        }

        private CancellationTokenSource StartLyricsSearch(int deck, CancellationToken parentCancellationToken)
        {
            CancelLyricsSearch(deck);

            var source = CancellationTokenSource.CreateLinkedTokenSource(parentCancellationToken);
            lock (gate)
            {
                searchCancellationTokenSources[deck] = source;
            }

            return source;
        }

        private void CompleteLyricsSearch(int deck, CancellationTokenSource source)
        {
            var shouldDispose = false;
            lock (gate)
            {
                CancellationTokenSource current;
                if (searchCancellationTokenSources.TryGetValue(deck, out current) &&
                    ReferenceEquals(current, source))
                {
                    searchCancellationTokenSources.Remove(deck);
                    shouldDispose = true;
                }
            }

            if (shouldDispose)
            {
                source.Dispose();
            }
        }

        private void ReleaseLyricsSearch(int deck, CancellationTokenSource source)
        {
            lock (gate)
            {
                CancellationTokenSource current;
                if (searchCancellationTokenSources.TryGetValue(deck, out current) &&
                    ReferenceEquals(current, source))
                {
                    searchCancellationTokenSources.Remove(deck);
                }
            }
        }

        private static void DeferSearchCleanup(
            Task searchTask,
            CancellationTokenSource attemptTimeoutSource,
            CancellationTokenSource searchCancellationTokenSource)
        {
            if (searchTask == null)
            {
                DisposeSearchSources(attemptTimeoutSource, searchCancellationTokenSource);
                return;
            }

            searchTask.ContinueWith(
                completedTask =>
                {
                    // Observe a late provider exception so timed-out searches cannot
                    // surface later as an unobserved Task exception on the finalizer thread.
                    var ignored = completedTask.Exception;
                    DisposeSearchSources(attemptTimeoutSource, searchCancellationTokenSource);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private static void DisposeSearchSources(
            CancellationTokenSource attemptTimeoutSource,
            CancellationTokenSource searchCancellationTokenSource)
        {
            if (attemptTimeoutSource != null)
            {
                attemptTimeoutSource.Dispose();
            }

            if (searchCancellationTokenSource != null)
            {
                searchCancellationTokenSource.Dispose();
            }
        }

        private void CancelLyricsSearch(int deck)
        {
            CancellationTokenSource source = null;
            lock (gate)
            {
                if (searchCancellationTokenSources.TryGetValue(deck, out source))
                {
                    searchCancellationTokenSources.Remove(deck);
                }
            }

            if (source != null)
            {
                source.Cancel();
                source.Dispose();
            }
        }

        private void CancelAllLyricsSearches()
        {
            List<CancellationTokenSource> sources;
            lock (gate)
            {
                sources = searchCancellationTokenSources.Values.ToList();
                searchCancellationTokenSources.Clear();
            }

            foreach (var source in sources)
            {
                source.Cancel();
                source.Dispose();
            }
        }

        private void MarkSlowLyricsSearch(int deck, TrackIdentity track)
        {
            lock (gate)
            {
                DeckLyricsSlot current;
                if (slots.TryGetValue(deck, out current) && current.Track != null && current.Track.SameTrackAs(track))
                {
                    current.Status = "Lyrics probably not found - search still running";
                    current.StatusKind = LyricsStatusKind.SearchTakingLong;
                    current.IsLoading = true;
                }
            }
        }

        private void CompleteTimedOutLyricsSearch(int deck, TrackIdentity track)
        {
            lock (gate)
            {
                DeckLyricsSlot current;
                if (slots.TryGetValue(deck, out current) && current.Track != null && current.Track.SameTrackAs(track))
                {
                    CompleteFailedLyricsSearch(current, "No lyrics found", LyricsStatusKind.NotFound);
                }
            }
        }

        private void CompleteFailedLyricsSearch(
            DeckLyricsSlot slot,
            string finalStatus,
            LyricsStatusKind finalStatusKind)
        {
            if (slot == null)
            {
                return;
            }

            if (slot.Lyrics != null)
            {
                if (string.IsNullOrWhiteSpace(slot.Status) ||
                    slot.Status.StartsWith("Searching lyrics", StringComparison.OrdinalIgnoreCase) ||
                    slot.Status.StartsWith("Retrying lyrics search", StringComparison.OrdinalIgnoreCase))
                {
                    slot.Status = "Lyrics synchronized";
                }

                slot.StatusKind = LyricsStatusKind.Synced;
                slot.IsLoading = false;
                return;
            }

            var maxAttempts = Math.Max(1, MaxLyricsRetryAttempts);
            slot.Status = slot.SearchAttempts < maxAttempts
                ? "No lyrics found - retry will follow"
                : finalStatus;
            slot.StatusKind = slot.SearchAttempts < maxAttempts
                ? LyricsStatusKind.Searching
                : finalStatusKind;
            slot.IsLoading = false;
        }

        private PlaybackState CreateEffectivePlayback(PlaybackState playback, DeckLyricsSlot slot)
        {
            if (playback == null)
            {
                playback = PlaybackState.Empty();
            }

            if (playback.Track != null && !playback.Track.IsEmpty)
            {
                return playback;
            }

            if (slot == null || !slot.CanHoldDuringEmptyDeck(DateTimeOffset.UtcNow, EmptyDeckGrace))
            {
                return playback;
            }

            return slot.CreateHeldPlayback(playback);
        }

        private void OnStateChanged(MultiDeckLyricsDisplayState state)
        {
            var handler = StateChanged;
            if (handler != null)
            {
                handler(this, state);
            }
        }

        private void OnFaulted(Exception exception)
        {
            var handler = Faulted;
            if (handler != null)
            {
                handler(this, exception);
            }
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }
        }

        private sealed class DeckLyricsSlot
        {
            public int Deck { get; set; }

            public TrackIdentity Track { get; set; }

            public SyncedLyrics Lyrics { get; set; }

            public string Source { get; set; }

            public string Status { get; set; }

            public LyricsStatusKind StatusKind { get; set; }

            public bool IsLoading { get; set; }

            public int SearchAttempts { get; set; }

            public DateTimeOffset? NextRetryAt { get; set; }

            public PlaybackState LastPlayback { get; set; }

            public DateTimeOffset? MissingSince { get; set; }

            public static DeckLyricsSlot Empty(int deck, string status, LyricsStatusKind statusKind)
            {
                return new DeckLyricsSlot
                {
                    Deck = deck,
                    Track = new TrackIdentity(),
                    Status = status,
                    StatusKind = statusKind,
                    Source = string.Empty
                };
            }

            public void MarkSeen(PlaybackState playback)
            {
                MissingSince = null;
                LastPlayback = ClonePlayback(playback);
                if (playback != null && playback.Track != null && !playback.Track.IsEmpty)
                {
                    Track = playback.Track.Clone();
                }
            }

            public void MarkMissing(DateTimeOffset now)
            {
                if (!MissingSince.HasValue)
                {
                    MissingSince = now;
                }
            }

            public void ResetFailedSearch()
            {
                if (Lyrics != null || IsLoading)
                {
                    return;
                }

                SearchAttempts = 0;
                NextRetryAt = null;
            }

            public bool CanHoldDuringEmptyDeck(DateTimeOffset now, TimeSpan grace)
            {
                if (Track == null || Track.IsEmpty || LastPlayback == null)
                {
                    return false;
                }

                if (!MissingSince.HasValue)
                {
                    return true;
                }

                return now - MissingSince.Value <= grace;
            }

            public PlaybackState CreateHeldPlayback(PlaybackState fallback)
            {
                var held = ClonePlayback(LastPlayback) ?? PlaybackState.Empty();
                held.Deck = fallback == null ? held.Deck : fallback.Deck;
                if (fallback != null && fallback.IsPlaying)
                {
                    held.IsPlaying = true;
                }
                held.SourceName = fallback == null || string.IsNullOrWhiteSpace(fallback.SourceName)
                    ? held.SourceName
                    : fallback.SourceName;
                held.ObservedAt = fallback == null ? held.ObservedAt : fallback.ObservedAt;
                return held;
            }

            public DeckLyricsSlot CreateSnapshot()
            {
                return new DeckLyricsSlot
                {
                    Deck = Deck,
                    Track = Track == null ? new TrackIdentity() : Track.Clone(),
                    Lyrics = Lyrics,
                    Source = Source,
                    Status = Status,
                    StatusKind = StatusKind,
                    IsLoading = IsLoading,
                    SearchAttempts = SearchAttempts,
                    NextRetryAt = NextRetryAt,
                    LastPlayback = ClonePlayback(LastPlayback),
                    MissingSince = MissingSince
                };
            }

            public bool BeginSearchIfDue(DateTimeOffset now, TimeSpan retryDelay, int maxAttempts)
            {
                if (Lyrics != null || IsLoading)
                {
                    return false;
                }

                if (SearchAttempts >= Math.Max(1, maxAttempts))
                {
                    return false;
                }

                if (NextRetryAt.HasValue && now < NextRetryAt.Value)
                {
                    return false;
                }

                BeginSearchAttempt(now, retryDelay);
                return true;
            }

            public void BeginSearchAttempt(DateTimeOffset now, TimeSpan retryDelay)
            {
                SearchAttempts++;
                NextRetryAt = now + retryDelay;
                IsLoading = true;
                Status = SearchAttempts <= 1 ? "Searching lyrics" : "Retrying lyrics search";
                StatusKind = LyricsStatusKind.Searching;
            }

            public static DeckLyricsSlot Loading(int deck, TrackIdentity track, DeckLyricsSlot previous)
            {
                var slot = new DeckLyricsSlot
                {
                    Deck = deck,
                    Track = track,
                    Status = "Searching lyrics",
                    StatusKind = LyricsStatusKind.Searching,
                    Source = string.Empty,
                    IsLoading = false
                };

                if (previous != null &&
                    previous.Lyrics != null &&
                    previous.Track != null &&
                    previous.Track.HasSameCoreIdentityAs(track))
                {
                    slot.Lyrics = previous.Lyrics;
                    slot.Source = previous.Source;
                    slot.Status = previous.Status;
                    slot.StatusKind = previous.StatusKind;
                }

                return slot;
            }

            private static PlaybackState ClonePlayback(PlaybackState playback)
            {
                if (playback == null)
                {
                    return null;
                }

                return new PlaybackState
                {
                    Track = playback.Track == null ? new TrackIdentity() : playback.Track.Clone(),
                    Position = playback.Position,
                    IsPlaying = playback.IsPlaying,
                    Deck = playback.Deck,
                    SourceName = playback.SourceName,
                    ObservedAt = playback.ObservedAt
                };
            }
        }

    }
}
