using System.Collections.Generic;

namespace LyricsSync.Application.Models
{
    public sealed class MultiDeckLyricsDisplayState
    {
        public MultiDeckLyricsDisplayState()
        {
            Decks = new List<LyricsDisplayState>();
            Status = string.Empty;
        }

        public int DeckCount { get; set; }

        public int ActiveDeck { get; set; }

        public int DefaultDeck { get; set; }

        public List<LyricsDisplayState> Decks { get; set; }

        public string Status { get; set; }
    }
}
