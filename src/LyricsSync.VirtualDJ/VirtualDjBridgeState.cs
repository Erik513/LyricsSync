using System.Collections.Generic;
using System.Runtime.Serialization;

namespace LyricsSync.VirtualDJ
{
    [DataContract]
    internal sealed class VirtualDjBridgeState
    {
        public VirtualDjBridgeState()
        {
            Decks = new List<VirtualDjBridgeDeckState>();
        }

        [DataMember(Name = "version")]
        public int Version { get; set; }

        [DataMember(Name = "generatedAtUnixMs")]
        public long GeneratedAtUnixMs { get; set; }

        [DataMember(Name = "activeDeck")]
        public int ActiveDeck { get; set; }

        [DataMember(Name = "defaultDeck")]
        public int DefaultDeck { get; set; }

        [DataMember(Name = "deckCount")]
        public int DeckCount { get; set; }

        [DataMember(Name = "decks")]
        public List<VirtualDjBridgeDeckState> Decks { get; set; }
    }
}
