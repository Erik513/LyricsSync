using System;
using System.Collections.Generic;

namespace LyricsSync.Application.Models
{
    public sealed class PlaybackSnapshot
    {
        public PlaybackSnapshot()
        {
            Decks = new List<PlaybackState>();
            SourceName = string.Empty;
            ObservedAt = DateTimeOffset.UtcNow;
        }

        public int DeckCount { get; set; }

        public int ActiveDeck { get; set; }

        public int DefaultDeck { get; set; }

        public List<PlaybackState> Decks { get; set; }

        public string SourceName { get; set; }

        public DateTimeOffset ObservedAt { get; set; }

    }
}
