using System;
using System.Collections.Generic;
using System.Linq;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public sealed class DeckPlaybackDisplayStabilizer
    {
        private readonly Dictionary<int, PlaybackDisplaySlot> slots;
        private readonly Func<DateTimeOffset> utcNow;

        public DeckPlaybackDisplayStabilizer()
            : this(() => DateTimeOffset.UtcNow)
        {
        }

        public DeckPlaybackDisplayStabilizer(Func<DateTimeOffset> utcNow)
        {
            if (utcNow == null) throw new ArgumentNullException("utcNow");

            this.utcNow = utcNow;
            slots = new Dictionary<int, PlaybackDisplaySlot>();
            PlayingGracePeriod = TimeSpan.FromMilliseconds(1100);
        }

        public TimeSpan PlayingGracePeriod { get; set; }

        public MultiDeckLyricsDisplayState Apply(MultiDeckLyricsDisplayState state)
        {
            if (state == null || state.Decks == null)
            {
                return state;
            }

            var now = utcNow();
            var seenDecks = new HashSet<int>();
            foreach (var deckState in state.Decks)
            {
                if (deckState == null || deckState.Deck <= 0)
                {
                    continue;
                }

                seenDecks.Add(deckState.Deck);
                Apply(deckState, now);
            }

            foreach (var deck in slots.Keys.Where(deck => !seenDecks.Contains(deck)).ToList())
            {
                slots.Remove(deck);
            }

            return state;
        }

        private void Apply(LyricsDisplayState state, DateTimeOffset now)
        {
            var trackKey = GetTrackKey(state.Track);
            PlaybackDisplaySlot slot;
            if (!slots.TryGetValue(state.Deck, out slot))
            {
                slot = new PlaybackDisplaySlot();
                slots[state.Deck] = slot;
            }

            if (!string.Equals(slot.TrackKey, trackKey, StringComparison.Ordinal))
            {
                slot.TrackKey = trackKey;
                slot.LastPlayingAt = null;
            }

            if (state.IsPlaying)
            {
                if (!string.IsNullOrEmpty(trackKey))
                {
                    slot.LastPlayingAt = now;
                }

                return;
            }

            // The bridge can briefly report IsPlaying=false while VirtualDJ updates a deck.
            // Holding the last true state prevents border flicker and false Single Deck switches.
            if (!string.IsNullOrEmpty(trackKey) &&
                slot.LastPlayingAt.HasValue &&
                now - slot.LastPlayingAt.Value <= PlayingGracePeriod)
            {
                state.IsPlaying = true;
            }
        }

        private static string GetTrackKey(TrackIdentity track)
        {
            if (track == null || track.IsEmpty)
            {
                return string.Empty;
            }

            return !string.IsNullOrWhiteSpace(track.SourcePath)
                ? track.SourcePath.Trim().ToLowerInvariant()
                : track.StableKey;
        }

        private sealed class PlaybackDisplaySlot
        {
            public string TrackKey { get; set; }

            public DateTimeOffset? LastPlayingAt { get; set; }
        }
    }
}
