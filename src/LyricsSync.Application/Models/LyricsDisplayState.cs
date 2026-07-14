using System;
using System.Collections.Generic;

namespace LyricsSync.Application.Models
{
    public sealed class LyricsDisplayState
    {
        public LyricsDisplayState()
        {
            Track = new TrackIdentity();
            PreviousLine = string.Empty;
            CurrentLine = string.Empty;
            PreviousLines = new List<string>();
            UpcomingLines = new List<string>();
            Status = string.Empty;
            Source = string.Empty;
            CurrentLineIndex = -1;
        }

        public int Deck { get; set; }

        public bool IsActiveDeck { get; set; }

        public bool IsDefaultDeck { get; set; }

        public TrackIdentity Track { get; set; }

        public TimeSpan Position { get; set; }

        public bool IsPlaying { get; set; }

        public bool IsSearching { get; set; }

        public LyricsStatusKind StatusKind { get; set; }

        public string PreviousLine { get; set; }

        public string CurrentLine { get; set; }

        public List<string> PreviousLines { get; set; }

        public List<string> UpcomingLines { get; set; }

        public int CurrentLineIndex { get; set; }

        public bool IsAfterLastLine { get; set; }

        public bool HasLyrics { get; set; }

        public string Status { get; set; }

        public string Source { get; set; }
    }
}
