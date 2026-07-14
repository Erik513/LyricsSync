using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;

namespace LyricsSync.Data.Lrclib
{
    public sealed class LrclibLyricsProvider : ILyricsProvider, IDisposable
    {
        private static readonly TimeSpan OnlineSearchBudget = TimeSpan.FromSeconds(20);
        private readonly HttpClient httpClient;
        private readonly bool ownsHttpClient;

        public LrclibLyricsProvider()
            : this(CreateDefaultHttpClient(), true)
        {
        }

        public LrclibLyricsProvider(HttpClient httpClient)
            : this(httpClient, false)
        {
        }

        private LrclibLyricsProvider(HttpClient httpClient, bool ownsHttpClient)
        {
            if (httpClient == null) throw new ArgumentNullException("httpClient");

            this.httpClient = httpClient;
            this.ownsHttpClient = ownsHttpClient;
        }

        public async Task<LyricsDocument> FindLyricsAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            if (track == null || track.IsEmpty)
            {
                return null;
            }

            if (!NetworkInterface.GetIsNetworkAvailable())
            {
                return OfflineDocument(track);
            }

            var uris = BuildSearchUris(track).ToList();
            if (uris.Count == 0)
            {
                return null;
            }

            using (var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutSource.CancelAfter(OnlineSearchBudget);

                var tasks = uris
                    .Select(uri => SearchAsync(uri, timeoutSource.Token))
                    .ToList();
                var budgetTask = Task.Delay(OnlineSearchBudget, cancellationToken);
                var candidates = new List<LrclibTrackDto>();

                while (tasks.Count > 0)
                {
                    var completed = await Task.WhenAny(tasks.Cast<Task>().Concat(new[] { budgetTask })).ConfigureAwait(false);
                    if (completed == budgetTask)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        timeoutSource.Cancel();
                        var bestBeforeTimeout = PickBestResult(track, candidates);
                        return bestBeforeTimeout == null ? null : ToDocument(bestBeforeTimeout);
                    }

                    var completedSearch = (Task<List<LrclibTrackDto>>)completed;
                    tasks.Remove(completedSearch);

                    var results = await completedSearch.ConfigureAwait(false);
                    if (results.Count == 0)
                    {
                        continue;
                    }

                    candidates.AddRange(results);
                    var best = PickBestResult(track, candidates);
                    if (best != null && IsStrongResult(track, best))
                    {
                        timeoutSource.Cancel();
                        return ToDocument(best);
                    }
                }

                var finalBest = PickBestResult(track, candidates);
                return finalBest == null ? null : ToDocument(finalBest);
            }
        }

        public void Dispose()
        {
            if (ownsHttpClient)
            {
                httpClient.Dispose();
            }
        }

        private static HttpClient CreateDefaultHttpClient()
        {
            var client = new HttpClient
            {
                BaseAddress = new Uri("https://lrclib.net"),
                Timeout = TimeSpan.FromSeconds(12)
            };

            client.DefaultRequestHeaders.UserAgent.ParseAdd("LyricsSync/0.1 (WinForms)");
            return client;
        }

        private async Task<List<LrclibTrackDto>> SearchAsync(string uri, CancellationToken cancellationToken)
        {
            try
            {
                using (var response = await httpClient.GetAsync(uri, cancellationToken).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        return new List<LrclibTrackDto>();
                    }

                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        return ReadResults(stream);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return new List<LrclibTrackDto>();
            }
            catch (HttpRequestException)
            {
                return new List<LrclibTrackDto>();
            }
        }

        private static bool IsStrongResult(TrackIdentity track, LrclibTrackDto result)
        {
            if (!IsAcceptableResult(track, result))
            {
                return false;
            }

            if (HasExactTitle(track, result) && HasCloseDurationMatch(track, result))
            {
                return true;
            }

            if (HasCompatibleArtist(track, result))
            {
                if (!HasUsefulDuration(track, result) || HasCloseDurationMatch(track, result))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<string> BuildSearchUris(TrackIdentity track)
        {
            var queries = new List<string>();
            var cleanTitle = CleanTitle(track.Title);
            var primaryArtist = GetPrimaryArtist(track.Artist);
            var fileSearchText = TrackVersionClassifier.GetFileSearchText(track.SourcePath);
            var requiresVersionMatch = RequiresVersionSpecificMatch(track);

            AddStructuredQuery(queries, track.Artist, track.Title, track.DurationSeconds);
            AddQuery(queries, Join(track.Artist, track.Title));
            AddQuery(queries, fileSearchText);

            if (!requiresVersionMatch)
            {
                AddStructuredQuery(queries, primaryArtist, cleanTitle, track.DurationSeconds);
                AddQuery(queries, Join(primaryArtist, cleanTitle));
                AddStructuredQuery(queries, string.Empty, cleanTitle, track.DurationSeconds);
                AddQuery(queries, cleanTitle);
            }

            return queries
                .Where(query => !string.IsNullOrWhiteSpace(query))
                .Select(NormalizeSpaces)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void AddQuery(ICollection<string> queries, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                queries.Add("/api/search?q=" + Escape(value));
            }
        }

        private static void AddStructuredQuery(ICollection<string> queries, string artist, string title, double? durationSeconds)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return;
            }

            var parameters = new List<string>
            {
                "track_name=" + Escape(title)
            };

            if (!string.IsNullOrWhiteSpace(artist))
            {
                parameters.Add("artist_name=" + Escape(artist));
            }

            if (durationSeconds.HasValue && durationSeconds.Value > 0)
            {
                parameters.Add("duration=" + Math.Round(durationSeconds.Value).ToString(CultureInfo.InvariantCulture));
            }

            queries.Add("/api/search?" + string.Join("&", parameters));
        }

        private static string Join(string title, string artist)
        {
            return ((title ?? string.Empty) + " " + (artist ?? string.Empty)).Trim();
        }

        private static string Escape(string value)
        {
            return Uri.EscapeDataString(value ?? string.Empty);
        }

        private static List<LrclibTrackDto> ReadResults(Stream stream)
        {
            if (stream == null)
            {
                return new List<LrclibTrackDto>();
            }

            var serializer = new DataContractJsonSerializer(typeof(List<LrclibTrackDto>));
            return serializer.ReadObject(stream) as List<LrclibTrackDto> ?? new List<LrclibTrackDto>();
        }

        private static LrclibTrackDto PickBestResult(TrackIdentity track, IEnumerable<LrclibTrackDto> results)
        {
            return results
                .Where(result => IsAcceptableResult(track, result))
                .OrderByDescending(result => Score(track, result))
                .FirstOrDefault();
        }

        private static bool IsAcceptableResult(TrackIdentity track, LrclibTrackDto result)
        {
            if (track == null || result == null || string.IsNullOrWhiteSpace(result.SyncedLyrics))
            {
                return false;
            }

            if (!HasCompatibleTitle(track, result))
            {
                return false;
            }

            // Version markers are hard requirements. Duration and fuzzy title scoring
            // must never turn an original track into a valid remix/edit candidate.
            if (RequiresVersionSpecificMatch(track) && !HasCompatibleVersion(track, result))
            {
                return false;
            }

            if (HasUnusableDurationMismatch(track, result))
            {
                return false;
            }

            if (HasCompatibleArtist(track, result) || HasCloseDurationMatch(track, result))
            {
                return true;
            }

            return string.IsNullOrWhiteSpace(track.Artist) ||
                   (!HasUsefulDuration(track, result) && HasExactTitle(track, result));
        }

        private static int Score(TrackIdentity track, LrclibTrackDto result)
        {
            var score = 0;

            if (HasExactTitle(track, result))
            {
                score += 300;
            }

            if (Normalize(CleanTitle(track.Title)) == Normalize(CleanTitle(result.TrackName)))
            {
                score += 250;
            }

            if (RequiresVersionSpecificMatch(track) && HasCompatibleVersion(track, result))
            {
                score += 260;
            }

            if (HasCompatibleArtist(track, result))
            {
                score += 160;
            }

            if (!string.IsNullOrWhiteSpace(track.Album) && Normalize(track.Album) == Normalize(result.AlbumName))
            {
                score += 80;
            }

            if (track.DurationSeconds.HasValue && result.Duration.HasValue && result.Duration.Value > 0)
            {
                var difference = Math.Abs(track.DurationSeconds.Value - result.Duration.Value);
                score += Math.Max(0, 160 - (int)Math.Round(difference * 4.0));
            }

            return score;
        }

        private static bool HasCompatibleTitle(TrackIdentity track, LrclibTrackDto result)
        {
            var requestedTitle = Normalize(track.Title);
            var resultTitle = Normalize(result.TrackName);
            if (string.IsNullOrWhiteSpace(requestedTitle) || string.IsNullOrWhiteSpace(resultTitle))
            {
                return false;
            }

            if (requestedTitle == resultTitle)
            {
                return true;
            }

            var requestedBaseTitle = Normalize(CleanTitle(track.Title));
            var resultBaseTitle = Normalize(CleanTitle(result.TrackName));
            if (string.IsNullOrWhiteSpace(requestedBaseTitle) || requestedBaseTitle != resultBaseTitle)
            {
                return false;
            }

            return !RequiresVersionSpecificMatch(track) || HasCompatibleVersion(track, result);
        }

        private static bool HasExactTitle(TrackIdentity track, LrclibTrackDto result)
        {
            return Normalize(track == null ? null : track.Title) == Normalize(result == null ? null : result.TrackName);
        }

        private static bool HasCompatibleArtist(TrackIdentity track, LrclibTrackDto result)
        {
            var requestedArtist = Normalize(track.Artist);
            var resultArtist = Normalize(result.ArtistName);
            if (string.IsNullOrWhiteSpace(requestedArtist) || string.IsNullOrWhiteSpace(resultArtist))
            {
                return true;
            }

            var requestedPrimaryArtist = Normalize(GetPrimaryArtist(track.Artist));
            var resultPrimaryArtist = Normalize(GetPrimaryArtist(result.ArtistName));

            return requestedArtist == resultArtist ||
                   requestedPrimaryArtist == resultPrimaryArtist ||
                   requestedArtist.Contains(resultPrimaryArtist) ||
                   resultArtist.Contains(requestedPrimaryArtist) ||
                   requestedArtist.Contains(resultArtist) ||
                   resultArtist.Contains(requestedArtist);
        }

        private static bool HasUnusableDurationMismatch(TrackIdentity track, LrclibTrackDto result)
        {
            if (!track.DurationSeconds.HasValue || !result.Duration.HasValue ||
                track.DurationSeconds.Value <= 0 || result.Duration.Value <= 0)
            {
                return false;
            }

            var difference = Math.Abs(track.DurationSeconds.Value - result.Duration.Value);
            var reference = Math.Max(track.DurationSeconds.Value, result.Duration.Value);
            return difference > Math.Max(15.0, reference * 0.12);
        }

        private static bool HasCloseDurationMatch(TrackIdentity track, LrclibTrackDto result)
        {
            if (!HasUsefulDuration(track, result))
            {
                return false;
            }

            var difference = Math.Abs(track.DurationSeconds.Value - result.Duration.Value);
            var reference = Math.Max(track.DurationSeconds.Value, result.Duration.Value);
            return difference <= Math.Max(12.0, reference * 0.06);
        }

        private static bool HasUsefulDuration(TrackIdentity track, LrclibTrackDto result)
        {
            return track != null &&
                   result != null &&
                   track.DurationSeconds.HasValue &&
                   result.Duration.HasValue &&
                   track.DurationSeconds.Value > 0 &&
                   result.Duration.Value > 0;
        }

        private static bool RequiresVersionSpecificMatch(TrackIdentity track)
        {
            return TrackVersionClassifier.RequiresSpecificVersion(track);
        }

        private static bool HasCompatibleVersion(TrackIdentity track, LrclibTrackDto result)
        {
            if (track == null || result == null)
            {
                return false;
            }

            var requestedText = Join(track.Title, TrackVersionClassifier.GetFileSearchText(track.SourcePath));
            var requestedMarkers = TrackVersionClassifier.GetVersionDescriptors(requestedText);
            if (requestedMarkers.Count == 0)
            {
                return true;
            }

            if (HasExactTitle(track, result) &&
                TrackVersionClassifier.GetVersionDescriptors(track.Title).Count == requestedMarkers.Count)
            {
                return true;
            }

            var resultMarkers = TrackVersionClassifier.GetVersionDescriptors(result.TrackName);
            if (!requestedMarkers.Any(marker => resultMarkers.Contains(marker)))
            {
                return false;
            }

            var requestedDetails = GetVersionDetailTokens(track.Title)
                .Concat(GetVersionDetailTokens(TrackVersionClassifier.GetFileSearchText(track.SourcePath)))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (requestedDetails.Count == 0)
            {
                return true;
            }

            var resultTokens = TrackVersionClassifier.GetTokens(result.TrackName);
            return requestedDetails.Any(token => resultTokens.Contains(token));
        }

        private static string CleanTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var result = title.Trim();
            result = RemoveBracketedDescriptor(result, '(', ')');
            result = RemoveBracketedDescriptor(result, '[', ']');

            var dashIndex = result.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIndex > 0 && ContainsDescriptor(result.Substring(dashIndex + 3)))
            {
                result = result.Substring(0, dashIndex);
            }

            return NormalizeSpaces(result);
        }

        private static string RemoveBracketedDescriptor(string value, char open, char close)
        {
            while (true)
            {
                var start = value.LastIndexOf(open);
                var end = value.LastIndexOf(close);
                if (start < 0 || end <= start)
                {
                    return value;
                }

                var content = value.Substring(start + 1, end - start - 1);
                if (!ContainsDescriptor(content))
                {
                    return value;
                }

                value = (value.Substring(0, start) + value.Substring(end + 1)).Trim();
            }
        }

        private static bool ContainsDescriptor(string value)
        {
            var tokens = TrackVersionClassifier.GetTokens(value);
            var descriptors = new[]
            {
                "acoustic",
                "bootleg",
                "clean",
                "dirty",
                "dub",
                "edit",
                "extended",
                "instrumental",
                "karaoke",
                "live",
                "mashup",
                "mix",
                "outro",
                "radio",
                "remaster",
                "remastered",
                "remix",
                "rework",
                "short",
                "version",
                "vip"
            };

            return descriptors.Any(descriptor => tokens.Contains(descriptor));
        }

        private static IEnumerable<string> GetVersionDetailTokens(string title)
        {
            return GetVersionPhrases(title)
                .SelectMany(TrackVersionClassifier.GetTokens)
                .Where(token => !TrackVersionClassifier.ContainsVersionDescriptor(token))
                .Where(token => token.Length > 2)
                .Distinct(StringComparer.Ordinal);
        }

        private static IEnumerable<string> GetVersionPhrases(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                yield break;
            }

            var foundSpecificPhrase = false;
            foreach (var phrase in GetBracketedPhrases(title, '(', ')').Concat(GetBracketedPhrases(title, '[', ']')))
            {
                if (TrackVersionClassifier.ContainsVersionDescriptor(phrase))
                {
                    foundSpecificPhrase = true;
                    yield return phrase;
                }
            }

            var dashIndex = title.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIndex > 0)
            {
                var suffix = title.Substring(dashIndex + 3);
                if (TrackVersionClassifier.ContainsVersionDescriptor(suffix))
                {
                    foundSpecificPhrase = true;
                    yield return suffix;
                }
            }

            if (!foundSpecificPhrase && TrackVersionClassifier.ContainsVersionDescriptor(title))
            {
                yield return title;
            }
        }

        private static IEnumerable<string> GetBracketedPhrases(string value, char open, char close)
        {
            var index = 0;
            while (index < value.Length)
            {
                var start = value.IndexOf(open, index);
                if (start < 0)
                {
                    yield break;
                }

                var end = value.IndexOf(close, start + 1);
                if (end < 0)
                {
                    yield break;
                }

                yield return value.Substring(start + 1, end - start - 1);
                index = end + 1;
            }
        }

        private static string GetPrimaryArtist(string artist)
        {
            if (string.IsNullOrWhiteSpace(artist))
            {
                return string.Empty;
            }

            var result = artist;
            var separators = new[] { ",", " feat. ", " ft. ", " featuring ", " x ", " & " };
            foreach (var separator in separators)
            {
                var index = result.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
                if (index > 0)
                {
                    result = result.Substring(0, index);
                }
            }

            return result.Trim();
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            foreach (var character in value.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(character))
                {
                    builder.Append(character);
                }
            }

            return builder.ToString();
        }

        private static string NormalizeSpaces(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            return string.Join(" ", value.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private static LyricsDocument ToDocument(LrclibTrackDto dto)
        {
            return new LyricsDocument
            {
                Track = new TrackIdentity
                {
                    Artist = dto.ArtistName ?? string.Empty,
                    Title = dto.TrackName ?? string.Empty,
                    Album = dto.AlbumName ?? string.Empty,
                    DurationSeconds = dto.Duration.HasValue && dto.Duration.Value > 0 ? dto.Duration : null
                },
                PlainLyrics = dto.PlainLyrics ?? string.Empty,
                SyncedLyrics = dto.SyncedLyrics ?? string.Empty,
                Source = "LRCLIB",
                SourceId = dto.Id.ToString(CultureInfo.InvariantCulture)
            };
        }

        private static LyricsDocument OfflineDocument(TrackIdentity track)
        {
            return new LyricsDocument
            {
                Track = track == null ? new TrackIdentity() : track.Clone(),
                Source = "Currently offline",
                SourceId = "offline",
                LookupStatus = LyricsLookupStatus.Offline
            };
        }
    }
}
