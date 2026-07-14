using System.Runtime.Serialization;

namespace LyricsSync.Data.Lrclib
{
    [DataContract]
    internal sealed class LrclibTrackDto
    {
        [DataMember(Name = "id")]
        public int Id { get; set; }

        [DataMember(Name = "trackName")]
        public string TrackName { get; set; }

        [DataMember(Name = "artistName")]
        public string ArtistName { get; set; }

        [DataMember(Name = "albumName")]
        public string AlbumName { get; set; }

        [DataMember(Name = "duration")]
        public double? Duration { get; set; }

        [DataMember(Name = "plainLyrics")]
        public string PlainLyrics { get; set; }

        [DataMember(Name = "syncedLyrics")]
        public string SyncedLyrics { get; set; }

    }
}
