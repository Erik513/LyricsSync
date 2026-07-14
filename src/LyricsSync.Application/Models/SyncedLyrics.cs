using System.Collections.Generic;

namespace LyricsSync.Application.Models
{
    public sealed class SyncedLyrics
    {
        public SyncedLyrics()
        {
            Track = new TrackIdentity();
            Lines = new List<LyricsLine>();
            RawLyrics = string.Empty;
        }

        public TrackIdentity Track { get; set; }

        public IReadOnlyList<LyricsLine> Lines { get; set; }

        public string RawLyrics { get; set; }

        public bool HasLines
        {
            get { return Lines != null && Lines.Count > 0; }
        }
    }
}
