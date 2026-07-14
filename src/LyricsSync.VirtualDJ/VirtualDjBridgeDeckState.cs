using System.Runtime.Serialization;

namespace LyricsSync.VirtualDJ
{
    [DataContract]
    internal sealed class VirtualDjBridgeDeckState
    {
        [DataMember(Name = "deck")]
        public int Deck { get; set; }

        [DataMember(Name = "artist")]
        public string Artist { get; set; }

        [DataMember(Name = "title")]
        public string Title { get; set; }

        [DataMember(Name = "album")]
        public string Album { get; set; }

        [DataMember(Name = "filepath")]
        public string Filepath { get; set; }

        [DataMember(Name = "positionMs")]
        public double PositionMs { get; set; }

        [DataMember(Name = "positionRatio")]
        public double PositionRatio { get; set; }

        [DataMember(Name = "durationSeconds")]
        public double DurationSeconds { get; set; }

        [DataMember(Name = "isPlaying")]
        public bool IsPlaying { get; set; }

        [DataMember(Name = "isLooping")]
        public bool IsLooping { get; set; }

    }
}
