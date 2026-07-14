namespace LyricsSync.Application.Models
{
    public enum LyricsStatusKind
    {
        None,
        NoTrack,
        Searching,
        SearchTakingLong,
        Synced,
        NotFound,
        Offline,
        VersionMismatch,
        ParseError,
        Error,
        FileNotFound
    }
}
