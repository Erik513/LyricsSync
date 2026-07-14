namespace LyricsSync.Application.Models
{
    public sealed class LyricsDocument
    {
        public LyricsDocument()
        {
            Track = new TrackIdentity();
            PlainLyrics = string.Empty;
            SyncedLyrics = string.Empty;
            Source = string.Empty;
            SourceId = string.Empty;
        }

        public TrackIdentity Track { get; set; }

        public string PlainLyrics { get; set; }

        public string SyncedLyrics { get; set; }

        public string Source { get; set; }

        public string SourceId { get; set; }

        public LyricsLookupStatus LookupStatus { get; set; }

        public bool HasSyncedLyrics
        {
            get { return !string.IsNullOrWhiteSpace(SyncedLyrics); }
        }
    }
}
