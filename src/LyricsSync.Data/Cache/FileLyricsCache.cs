using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;

namespace LyricsSync.Data.Cache
{
    public sealed class FileLyricsCache : ILyricsCache
    {
        private const string LyricsMarker = "---SYNCED-LYRICS---";
        private readonly string cacheDirectory;
        private readonly object gate;

        public FileLyricsCache(string cacheDirectory)
        {
            if (string.IsNullOrWhiteSpace(cacheDirectory)) throw new ArgumentException("Cache directory is required.", "cacheDirectory");
            this.cacheDirectory = cacheDirectory;
            gate = new object();
        }

        public Task<LyricsDocument> GetAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (track == null || track.IsEmpty)
            {
                return Task.FromResult<LyricsDocument>(null);
            }

            try
            {
                lock (gate)
                {
                    var path = GetPath(track);
                    if (!File.Exists(path))
                    {
                        return Task.FromResult<LyricsDocument>(null);
                    }

                    var content = File.ReadAllText(path, Encoding.UTF8);
                    return Task.FromResult(ReadDocument(content));
                }
            }
            catch (IOException)
            {
                return Task.FromResult<LyricsDocument>(null);
            }
            catch (UnauthorizedAccessException)
            {
                return Task.FromResult<LyricsDocument>(null);
            }
            catch (FormatException)
            {
                // A partially written or manually edited cache entry is a miss, not a
                // fatal lyrics error. The next successful lookup will replace it.
                return Task.FromResult<LyricsDocument>(null);
            }
        }

        public Task SaveAsync(LyricsDocument document, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (document == null || document.Track == null || document.Track.IsEmpty || !document.HasSyncedLyrics)
            {
                return Task.FromResult(0);
            }

            lock (gate)
            {
                Directory.CreateDirectory(cacheDirectory);
                File.WriteAllText(GetPath(document.Track), WriteDocument(document), Encoding.UTF8);
            }

            return Task.FromResult(0);
        }

        private string GetPath(TrackIdentity track)
        {
            return Path.Combine(cacheDirectory, GetHash(track.StableKey) + ".lrcache");
        }

        private static LyricsDocument ReadDocument(string content)
        {
            var markerIndex = content.IndexOf(LyricsMarker, StringComparison.Ordinal);
            var header = markerIndex >= 0 ? content.Substring(0, markerIndex) : content;
            var lyrics = markerIndex >= 0 ? content.Substring(markerIndex + LyricsMarker.Length).TrimStart('\r', '\n') : string.Empty;

            var document = new LyricsDocument
            {
                Source = "Local Cache",
                SyncedLyrics = lyrics
            };

            foreach (var line in header.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var separator = line.IndexOf('=');
                if (!line.StartsWith("# ", StringComparison.Ordinal) || separator < 0)
                {
                    continue;
                }

                var key = line.Substring(2, separator - 2);
                var value = Decode(line.Substring(separator + 1));

                if (key == "Artist") document.Track.Artist = value;
                if (key == "Title") document.Track.Title = value;
                if (key == "Album") document.Track.Album = value;
                if (key == "ReleaseYear" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)) document.Track.ReleaseYear = year;
                if (key == "DurationSeconds" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var duration)) document.Track.DurationSeconds = duration;
                if (key == "PlainLyrics") document.PlainLyrics = value;
                if (key == "SourceId") document.SourceId = value;
                if (key == "Source") document.Source = value;
            }

            return document;
        }

        private static string WriteDocument(LyricsDocument document)
        {
            var builder = new StringBuilder();
            builder.AppendLine("# LyricsSync cache v1");
            builder.AppendLine("# Artist=" + Encode(document.Track.Artist));
            builder.AppendLine("# Title=" + Encode(document.Track.Title));
            builder.AppendLine("# Album=" + Encode(document.Track.Album));
            builder.AppendLine("# ReleaseYear=" + Encode(document.Track.ReleaseYear.HasValue ? document.Track.ReleaseYear.Value.ToString("0", CultureInfo.InvariantCulture) : string.Empty));
            builder.AppendLine("# DurationSeconds=" + Encode(document.Track.DurationSeconds.HasValue ? document.Track.DurationSeconds.Value.ToString("0.###", CultureInfo.InvariantCulture) : string.Empty));
            builder.AppendLine("# PlainLyrics=" + Encode(document.PlainLyrics));
            builder.AppendLine("# Source=" + Encode(document.Source));
            builder.AppendLine("# SourceId=" + Encode(document.SourceId));
            builder.AppendLine(LyricsMarker);
            builder.Append(document.SyncedLyrics ?? string.Empty);
            return builder.ToString();
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value ?? string.Empty));
        }

        private static string Decode(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }

        private static string GetHash(string value)
        {
            using (var sha1 = SHA1.Create())
            {
                var hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
                var builder = new StringBuilder(hash.Length * 2);
                foreach (var item in hash)
                {
                    builder.Append(item.ToString("x2"));
                }

                return builder.ToString();
            }
        }
    }
}
