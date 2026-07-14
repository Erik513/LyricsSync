using System;
using System.Collections.Generic;
using System.Linq;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public enum DjDisplayMode
    {
        AllDecks,
        ActiveDecks,
        SingleDeck
    }

    public sealed class DjDeckDisplayController
    {
        private DjDisplayMode previousMode;
        private bool hasPreviousMode;
        private int focusedDeck;

        public IReadOnlyList<int> SelectVisibleDecks(MultiDeckLyricsDisplayState state, DjDisplayMode mode)
        {
            if (!hasPreviousMode || previousMode != mode)
            {
                focusedDeck = 0;
                previousMode = mode;
                hasPreviousMode = true;
            }

            var deckCount = Math.Max(1, state == null ? 1 : state.DeckCount);
            switch (mode)
            {
                case DjDisplayMode.ActiveDecks:
                    return SelectActiveDecks(state, deckCount);

                case DjDisplayMode.SingleDeck:
                    return SelectSingleDeck(state, deckCount);

                default:
                    return AllDecks(deckCount);
            }
        }

        public static IReadOnlyList<int> AllDecks(int deckCount)
        {
            return Enumerable.Range(1, Math.Max(1, deckCount)).ToList();
        }

        private static IReadOnlyList<int> SelectActiveDecks(MultiDeckLyricsDisplayState state, int deckCount)
        {
            var playingDecks = GetPlayingDecks(state)
                .Select(deck => deck.Deck)
                .Where(deck => deck >= 1 && deck <= deckCount)
                .Distinct()
                .OrderBy(deck => deck)
                .ToList();

            return playingDecks.Count > 0 ? playingDecks : AllDecks(deckCount);
        }

        private IReadOnlyList<int> SelectSingleDeck(MultiDeckLyricsDisplayState state, int deckCount)
        {
            var focusedDeckIsValid = focusedDeck >= 1 && focusedDeck <= deckCount;

            // Keep the current deck visible while it is playing. A second deck may start
            // during a transition, but it only takes focus after the current deck stops.
            if (focusedDeckIsValid && IsDeckPlaying(state, focusedDeck))
            {
                return new[] { focusedDeck };
            }

            var nextPlayingDeck = ChooseBestPlayingDeck(state, deckCount);
            if (nextPlayingDeck > 0)
            {
                focusedDeck = nextPlayingDeck;
                return new[] { focusedDeck };
            }

            if (!focusedDeckIsValid)
            {
                focusedDeck = ChooseFallbackDeck(state, deckCount);
            }

            return new[] { focusedDeck };
        }

        private static int ChooseBestPlayingDeck(MultiDeckLyricsDisplayState state, int deckCount)
        {
            var playingDecks = GetPlayingDecks(state).ToList();
            if (playingDecks.Count == 0)
            {
                return 0;
            }

            var activeDeck = state == null ? 0 : state.ActiveDeck;
            if (IsDeckPlaying(playingDecks, activeDeck, deckCount))
            {
                return activeDeck;
            }

            var defaultDeck = state == null ? 0 : state.DefaultDeck;
            if (IsDeckPlaying(playingDecks, defaultDeck, deckCount))
            {
                return defaultDeck;
            }

            return playingDecks
                .Where(deck => deck.Deck >= 1 && deck.Deck <= deckCount)
                .OrderByDescending(deck => deck.IsActiveDeck)
                .ThenByDescending(deck => deck.IsDefaultDeck)
                .ThenBy(deck => deck.Deck)
                .Select(deck => deck.Deck)
                .FirstOrDefault();
        }

        private static int ChooseFallbackDeck(MultiDeckLyricsDisplayState state, int deckCount)
        {
            if (state != null && state.ActiveDeck >= 1 && state.ActiveDeck <= deckCount)
            {
                return state.ActiveDeck;
            }

            if (state != null && state.DefaultDeck >= 1 && state.DefaultDeck <= deckCount)
            {
                return state.DefaultDeck;
            }

            return 1;
        }

        private static IEnumerable<LyricsDisplayState> GetPlayingDecks(MultiDeckLyricsDisplayState state)
        {
            return state == null || state.Decks == null
                ? Enumerable.Empty<LyricsDisplayState>()
                : state.Decks.Where(deck => deck != null && deck.IsPlaying);
        }

        private static bool IsDeckPlaying(MultiDeckLyricsDisplayState state, int deck)
        {
            return state != null &&
                   state.Decks != null &&
                   state.Decks.Any(item => item != null && item.Deck == deck && item.IsPlaying);
        }

        private static bool IsDeckPlaying(IEnumerable<LyricsDisplayState> playingDecks, int deck, int deckCount)
        {
            return deck >= 1 &&
                   deck <= deckCount &&
                   playingDecks.Any(item => item != null && item.Deck == deck && item.IsPlaying);
        }
    }
}
