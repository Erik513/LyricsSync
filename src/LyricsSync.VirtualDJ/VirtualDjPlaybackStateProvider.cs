using System;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;

namespace LyricsSync.VirtualDJ
{
    public sealed class VirtualDjPlaybackStateProvider : IPlaybackSnapshotProvider
    {
        private readonly VirtualDjBridgeStateReader bridgeStateReader;
        private readonly VirtualDjDeckCountResolver deckCountResolver;
        private readonly string virtualDjRoot;

        public VirtualDjPlaybackStateProvider()
            : this(VirtualDjPathResolver.FindDefaultVirtualDjRoot())
        {
        }

        public VirtualDjPlaybackStateProvider(string virtualDjRoot)
        {
            this.virtualDjRoot = virtualDjRoot ?? string.Empty;
            bridgeStateReader = new VirtualDjBridgeStateReader();
            deckCountResolver = new VirtualDjDeckCountResolver();
            DefaultDeckCount = Math.Max(1, deckCountResolver.Resolve(this.virtualDjRoot));
        }

        public int DefaultDeckCount { get; private set; }

        public bool IsAvailable
        {
            get { return !string.IsNullOrWhiteSpace(virtualDjRoot) || bridgeStateReader.HasStateFile; }
        }

        public Task<PlaybackSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var liveSnapshot = bridgeStateReader.TryReadSnapshot();
            if (liveSnapshot != null)
            {
                return Task.FromResult(liveSnapshot);
            }

            if (!IsAvailable)
            {
                return Task.FromResult(CreateEmptySnapshot("VirtualDJ not found"));
            }

            return Task.FromResult(CreateEmptySnapshot("VirtualDJ Live Bridge inactive - restart VirtualDJ or enable the 'LyricsSync Bridge' effect"));
        }

        private PlaybackSnapshot CreateEmptySnapshot(string sourceName)
        {
            var deckCount = Math.Max(1, DefaultDeckCount);
            var observedAt = DateTimeOffset.UtcNow;
            var snapshot = new PlaybackSnapshot
            {
                ActiveDeck = 0,
                DefaultDeck = 0,
                DeckCount = deckCount,
                SourceName = sourceName ?? string.Empty,
                ObservedAt = observedAt
            };

            for (var deck = 1; deck <= deckCount; deck++)
            {
                var empty = PlaybackState.Empty();
                empty.Deck = deck;
                empty.SourceName = snapshot.SourceName;
                empty.ObservedAt = observedAt;
                snapshot.Decks.Add(empty);
            }

            return snapshot;
        }
    }
}
