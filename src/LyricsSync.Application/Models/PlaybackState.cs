using System;

namespace LyricsSync.Application.Models
{
    public sealed class PlaybackState
    {
        public PlaybackState()
        {
            Track = new TrackIdentity();
            SourceName = string.Empty;
            ObservedAt = DateTimeOffset.UtcNow;
        }

        public TrackIdentity Track { get; set; }

        public TimeSpan Position { get; set; }

        public bool IsPlaying { get; set; }

        public int? Deck { get; set; }

        public string SourceName { get; set; }

        public DateTimeOffset ObservedAt { get; set; }

        public static PlaybackState Empty()
        {
            return new PlaybackState
            {
                Track = new TrackIdentity(),
                Position = TimeSpan.Zero,
                IsPlaying = false,
                SourceName = "None",
                ObservedAt = DateTimeOffset.UtcNow
            };
        }
    }
}
