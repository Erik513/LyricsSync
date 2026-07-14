using System;
using System.Collections.Generic;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    internal sealed class PlaybackActivityTracker
    {
        private readonly Dictionary<int, PlaybackActivitySlot> slots =
            new Dictionary<int, PlaybackActivitySlot>();

        public void Apply(IEnumerable<PlaybackState> playbacks, DateTimeOffset observedAt)
        {
            var now = observedAt == DateTimeOffset.MinValue ? DateTimeOffset.UtcNow : observedAt;
            foreach (var playback in playbacks)
            {
                if (playback == null || playback.Deck.GetValueOrDefault() <= 0)
                {
                    continue;
                }

                Apply(playback, now);
            }
        }

        private void Apply(PlaybackState playback, DateTimeOffset now)
        {
            var deck = playback.Deck.GetValueOrDefault();
            PlaybackActivitySlot slot;
            if (playback.Track == null || playback.Track.IsEmpty)
            {
                if (slots.TryGetValue(deck, out slot) && slot.FrozenEndPosition.HasValue)
                {
                    ApplyFrozenEndPlayback(playback, slot);
                    return;
                }

                slots.Remove(deck);
                return;
            }

            if (!slots.TryGetValue(deck, out slot) ||
                slot.Track == null ||
                !slot.Track.HasSameCoreIdentityAs(playback.Track))
            {
                slots[deck] = new PlaybackActivitySlot
                {
                    Track = playback.Track.Clone(),
                    LastPosition = playback.Position
                };
                return;
            }

            // VirtualDJ resets a finished deck to 00:00 immediately. Keep the final
            // position until the deck actually moves again, otherwise the lyrics jump
            // back to their intro while the finished song is still visible.
            if (ShouldFreezeEndReset(playback, slot))
            {
                slot.FrozenEndPosition = slot.LastPosition;
                slot.FrozenResetPosition = playback.Position;
            }

            if (slot.FrozenEndPosition.HasValue)
            {
                if (ShouldKeepFrozenEndPlayback(playback, slot))
                {
                    ApplyFrozenEndPlayback(playback, slot);
                    return;
                }

                slot.FrozenEndPosition = null;
            }

            var delta = playback.Position - slot.LastPosition;
            if (Math.Abs(delta.TotalMilliseconds) >= 25.0)
            {
                slot.LastMovementAt = now;
            }

            slot.LastPosition = playback.Position;

            // Position movement is a stronger signal than a single false bridge flag.
            // This also keeps loops and manual seeking visually active.
            if (!playback.IsPlaying &&
                slot.LastMovementAt.HasValue &&
                now - slot.LastMovementAt.Value <= TimeSpan.FromMilliseconds(450))
            {
                playback.IsPlaying = true;
            }
        }

        private static bool ShouldFreezeEndReset(PlaybackState playback, PlaybackActivitySlot slot)
        {
            if (playback.IsPlaying ||
                playback.Position > TimeSpan.FromMilliseconds(900) ||
                slot.LastPosition <= TimeSpan.FromSeconds(3))
            {
                return false;
            }

            var duration = playback.Track == null ? null : playback.Track.DurationSeconds;
            if (!duration.HasValue || duration.Value <= 0)
            {
                duration = slot.Track == null ? null : slot.Track.DurationSeconds;
            }

            if (!duration.HasValue || duration.Value <= 0)
            {
                return false;
            }

            var remaining = TimeSpan.FromSeconds(duration.Value) - slot.LastPosition;
            var progress = slot.LastPosition.TotalSeconds / Math.Max(1.0, duration.Value);
            return remaining <= TimeSpan.FromSeconds(2.5) || progress >= 0.97;
        }

        private static bool ShouldKeepFrozenEndPlayback(PlaybackState playback, PlaybackActivitySlot slot)
        {
            if (!slot.FrozenEndPosition.HasValue || playback.IsPlaying)
            {
                return false;
            }

            var resetPosition = slot.FrozenResetPosition.GetValueOrDefault(TimeSpan.Zero);
            var distanceFromReset = playback.Position - resetPosition;
            return Math.Abs(distanceFromReset.TotalMilliseconds) <= 650.0 ||
                   playback.Position <= TimeSpan.FromMilliseconds(900);
        }

        private static void ApplyFrozenEndPlayback(PlaybackState playback, PlaybackActivitySlot slot)
        {
            playback.Track = slot.Track == null ? new TrackIdentity() : slot.Track.Clone();
            playback.Position = slot.FrozenEndPosition.GetValueOrDefault(slot.LastPosition);
            playback.IsPlaying = false;
        }

        private sealed class PlaybackActivitySlot
        {
            public TrackIdentity Track { get; set; }

            public TimeSpan LastPosition { get; set; }

            public DateTimeOffset? LastMovementAt { get; set; }

            public TimeSpan? FrozenEndPosition { get; set; }

            public TimeSpan? FrozenResetPosition { get; set; }
        }
    }
}
