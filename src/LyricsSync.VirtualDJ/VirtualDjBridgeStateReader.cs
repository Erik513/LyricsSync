using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using LyricsSync.Application.Models;

namespace LyricsSync.VirtualDJ
{
    internal sealed class VirtualDjBridgeStateReader
    {
        private static readonly DateTimeOffset UnixEpoch = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private readonly VirtualDjDatabaseTagReader databaseTagReader;

        public VirtualDjBridgeStateReader()
            : this(GetDefaultStatePath())
        {
        }

        public VirtualDjBridgeStateReader(string statePath)
        {
            StatePath = statePath ?? string.Empty;
            FreshAfter = TimeSpan.FromSeconds(3);
            databaseTagReader = new VirtualDjDatabaseTagReader();
        }

        public string StatePath { get; private set; }

        public TimeSpan FreshAfter { get; set; }

        public bool HasStateFile
        {
            get { return !string.IsNullOrWhiteSpace(StatePath) && File.Exists(StatePath); }
        }

        public PlaybackSnapshot TryReadSnapshot()
        {
            var state = ReadState();
            if (state == null || state.Version <= 0 || state.Decks == null || state.Decks.Count == 0)
            {
                return null;
            }

            var observedAt = FromUnixMilliseconds(state.GeneratedAtUnixMs);
            if (DateTimeOffset.UtcNow - observedAt > FreshAfter)
            {
                return null;
            }

            var snapshot = new PlaybackSnapshot
            {
                ActiveDeck = state.ActiveDeck,
                DefaultDeck = state.DefaultDeck,
                DeckCount = state.DeckCount > 0 ? state.DeckCount : Math.Max(1, state.Decks.Count),
                SourceName = "VirtualDJ Live Bridge",
                ObservedAt = observedAt
            };

            foreach (var deck in state.Decks.Where(deck => deck != null))
            {
                snapshot.Decks.Add(ConvertDeck(deck, observedAt));
            }

            return snapshot;
        }

        private PlaybackState ConvertDeck(VirtualDjBridgeDeckState deck, DateTimeOffset observedAt)
        {
            if (IsPlaceholderDeck(deck))
            {
                var empty = PlaybackState.Empty();
                empty.Deck = deck.Deck;
                empty.SourceName = "VirtualDJ Live Bridge";
                empty.ObservedAt = observedAt;
                return empty;
            }

            var durationSeconds = deck.DurationSeconds > 0.0 ? deck.DurationSeconds : (double?)null;
            var positionMs = CalculatePositionMilliseconds(deck, durationSeconds);

            if (positionMs < 0.0)
            {
                positionMs = 0.0;
            }

            if (durationSeconds.HasValue && positionMs > durationSeconds.Value * 1000.0)
            {
                positionMs = durationSeconds.Value * 1000.0;
            }

            var track = new TrackIdentity
            {
                Artist = deck.Artist ?? string.Empty,
                Title = deck.Title ?? string.Empty,
                Album = deck.Album ?? string.Empty,
                SourcePath = deck.Filepath ?? string.Empty,
                DurationSeconds = durationSeconds
            };

            AudioTagReader.Enrich(track);
            databaseTagReader.Enrich(track);

            return new PlaybackState
            {
                Track = track,
                Position = TimeSpan.FromMilliseconds(positionMs),
                IsPlaying = deck.IsPlaying,
                Deck = deck.Deck,
                SourceName = deck.IsLooping ? "VirtualDJ Live Bridge (Loop)" : "VirtualDJ Live Bridge",
                ObservedAt = observedAt
            };
        }

        private static double CalculatePositionMilliseconds(VirtualDjBridgeDeckState deck, double? durationSeconds)
        {
            var positionMs = deck.PositionMs;
            if (!durationSeconds.HasValue)
            {
                return positionMs;
            }

            var ratio = NormalizePositionRatio(deck.PositionRatio);
            if (ratio.HasValue)
            {
                // VirtualDJ's normalized position follows loops and seeks more reliably
                // than the millisecond field on several bridge/plugin versions.
                return ratio.Value * durationSeconds.Value * 1000.0;
            }

            return positionMs;
        }

        private static double? NormalizePositionRatio(double positionRatio)
        {
            if (positionRatio <= 0.0)
            {
                return null;
            }

            var ratio = positionRatio > 1.0 && positionRatio <= 100.0
                ? positionRatio / 100.0
                : positionRatio;

            if (ratio < 0.0 || ratio > 1.0)
            {
                return null;
            }

            return ratio;
        }

        private static bool IsPlaceholderDeck(VirtualDjBridgeDeckState deck)
        {
            if (deck == null)
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(deck.Filepath) ||
                deck.DurationSeconds > 0.0 ||
                deck.PositionMs > 0.0 ||
                deck.PositionRatio > 0.0)
            {
                return false;
            }

            var title = (deck.Title ?? string.Empty).Trim();
            if (title.Length == 0)
            {
                return true;
            }

            return title.IndexOf("Ziehen Sie einen Track", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   title.IndexOf("Drag", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   title.IndexOf("deck", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private VirtualDjBridgeState ReadState()
        {
            if (!HasStateFile)
            {
                return null;
            }

            try
            {
                using (var stream = new FileStream(StatePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    var json = reader.ReadToEnd();
                    var payload = Encoding.UTF8.GetBytes(json);
                    var serializer = new DataContractJsonSerializer(typeof(VirtualDjBridgeState));
                    using (var payloadStream = new MemoryStream(payload))
                    {
                        return serializer.ReadObject(payloadStream) as VirtualDjBridgeState;
                    }
                }
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
            catch (SerializationException)
            {
                return null;
            }
        }

        private static DateTimeOffset FromUnixMilliseconds(long unixMilliseconds)
        {
            if (unixMilliseconds <= 0)
            {
                return DateTimeOffset.MinValue;
            }

            try
            {
                return UnixEpoch.AddMilliseconds(unixMilliseconds);
            }
            catch (ArgumentOutOfRangeException)
            {
                return DateTimeOffset.MinValue;
            }
        }

        private static string GetDefaultStatePath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LyricsSync",
                "VirtualDjBridge",
                "state.json");
        }
    }
}
