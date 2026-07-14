using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using LyricsSync.Application.Models;

namespace LyricsSync.VirtualDJ
{
    internal sealed class VirtualDjDatabaseTagReader
    {
        private static readonly TimeSpan CacheCheckInterval = TimeSpan.FromSeconds(15);

        private readonly object gate;
        private readonly Dictionary<string, DatabaseCache> caches;

        public VirtualDjDatabaseTagReader()
        {
            gate = new object();
            caches = new Dictionary<string, DatabaseCache>(StringComparer.OrdinalIgnoreCase);
        }

        public void Enrich(TrackIdentity track)
        {
            if (track == null)
            {
                return;
            }

            var sourcePath = NormalizePath(track.SourcePath);
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                return;
            }

            var sourceKey = NormalizeKey(sourcePath);
            foreach (var databasePath in GetCandidateDatabasePaths(sourcePath))
            {
                var cache = GetCache(databasePath);
                if (cache == null)
                {
                    continue;
                }

                TrackMetadata metadata;
                if (cache.TracksByPath.TryGetValue(sourceKey, out metadata))
                {
                    Apply(track, metadata);
                    return;
                }
            }
        }

        private DatabaseCache GetCache(string databasePath)
        {
            if (string.IsNullOrWhiteSpace(databasePath) || !File.Exists(databasePath))
            {
                return null;
            }

            var now = DateTimeOffset.UtcNow;
            DatabaseCache cache;
            lock (gate)
            {
                if (caches.TryGetValue(databasePath, out cache) &&
                    now - cache.LastCheckedUtc < CacheCheckInterval)
                {
                    return cache;
                }
            }

            DateTime lastWriteUtc;
            try
            {
                lastWriteUtc = File.GetLastWriteTimeUtc(databasePath);
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }

            lock (gate)
            {
                if (caches.TryGetValue(databasePath, out cache) &&
                    cache.LastWriteUtc == lastWriteUtc)
                {
                    cache.LastCheckedUtc = now;
                    return cache;
                }
            }

            var loaded = LoadDatabase(databasePath, lastWriteUtc, now);
            lock (gate)
            {
                caches[databasePath] = loaded;
            }

            return loaded;
        }

        private static DatabaseCache LoadDatabase(string databasePath, DateTime lastWriteUtc, DateTimeOffset checkedAt)
        {
            var tracks = new Dictionary<string, TrackMetadata>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };

                using (var reader = XmlReader.Create(databasePath, settings))
                {
                    TrackMetadata current = null;
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element && reader.Name == "Song")
                        {
                            current = new TrackMetadata
                            {
                                FilePath = reader.GetAttribute("FilePath") ?? string.Empty
                            };
                        }
                        else if (current != null && reader.NodeType == XmlNodeType.Element && reader.Name == "Tags")
                        {
                            current.Artist = reader.GetAttribute("Author") ?? current.Artist;
                            current.Title = reader.GetAttribute("Title") ?? current.Title;
                            current.Album = reader.GetAttribute("Album") ?? current.Album;
                            current.Remix = reader.GetAttribute("Remix") ?? current.Remix;
                            current.ReleaseYear = ReadYear(
                                reader.GetAttribute("Year") ??
                                reader.GetAttribute("Date") ??
                                reader.GetAttribute("ReleaseDate"));
                        }
                        else if (current != null && reader.NodeType == XmlNodeType.Element && reader.Name == "Infos")
                        {
                            current.DurationSeconds = ReadDouble(reader.GetAttribute("SongLength"));
                        }
                        else if (current != null && reader.NodeType == XmlNodeType.EndElement && reader.Name == "Song")
                        {
                            if (!string.IsNullOrWhiteSpace(current.FilePath))
                            {
                                tracks[NormalizeKey(current.FilePath)] = current;
                            }

                            current = null;
                        }
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (XmlException)
            {
            }

            return new DatabaseCache(databasePath, lastWriteUtc, checkedAt, tracks);
        }

        private static void Apply(TrackIdentity track, TrackMetadata metadata)
        {
            if (!string.IsNullOrWhiteSpace(metadata.Artist))
            {
                track.Artist = metadata.Artist.Trim();
            }

            var title = BuildTitle(metadata.Title, metadata.Remix);
            if (!string.IsNullOrWhiteSpace(title))
            {
                track.Title = title;
            }

            if (!string.IsNullOrWhiteSpace(metadata.Album))
            {
                track.Album = metadata.Album.Trim();
            }

            if (metadata.DurationSeconds.HasValue && metadata.DurationSeconds.Value > 0)
            {
                track.DurationSeconds = metadata.DurationSeconds;
            }

            if (!track.ReleaseYear.HasValue && metadata.ReleaseYear.HasValue)
            {
                track.ReleaseYear = metadata.ReleaseYear;
            }
        }

        private static string BuildTitle(string title, string remix)
        {
            title = (title ?? string.Empty).Trim();
            remix = (remix ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(remix))
            {
                return title;
            }

            return title.IndexOf(remix, StringComparison.OrdinalIgnoreCase) >= 0
                ? title
                : title + " (" + remix + ")";
        }

        private static IEnumerable<string> GetCandidateDatabasePaths(string sourcePath)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in EnumerateCandidateDatabasePaths(sourcePath))
            {
                if (!string.IsNullOrWhiteSpace(path) && seen.Add(path))
                {
                    yield return path;
                }
            }
        }

        private static IEnumerable<string> EnumerateCandidateDatabasePaths(string sourcePath)
        {
            string root = null;
            try
            {
                root = Path.GetPathRoot(sourcePath);
            }
            catch (ArgumentException)
            {
            }

            if (!string.IsNullOrWhiteSpace(root))
            {
                yield return Path.Combine(root, "VirtualDJ", "database.xml");
            }

            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VirtualDJ",
                "database.xml");

            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "VirtualDJ",
                "database.xml");
        }

        private static double? ReadDouble(string value)
        {
            double result;
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
                ? result
                : (double?)null;
        }

        private static int? ReadYear(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            for (var index = 0; index <= value.Length - 4; index++)
            {
                int year;
                if (int.TryParse(value.Substring(index, 4), out year) &&
                    year >= 1900 &&
                    year <= DateTime.Now.Year + 1)
                {
                    return year;
                }
            }

            return null;
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var value = path.Trim();
            if (value.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    return new Uri(value).LocalPath;
                }
                catch (UriFormatException)
                {
                    return value;
                }
            }

            return value;
        }

        private static string NormalizeKey(string path)
        {
            return NormalizePath(path).Trim().ToLowerInvariant();
        }

        private sealed class DatabaseCache
        {
            public DatabaseCache(
                string path,
                DateTime lastWriteUtc,
                DateTimeOffset lastCheckedUtc,
                Dictionary<string, TrackMetadata> tracksByPath)
            {
                Path = path ?? string.Empty;
                LastWriteUtc = lastWriteUtc;
                LastCheckedUtc = lastCheckedUtc;
                TracksByPath = tracksByPath ?? new Dictionary<string, TrackMetadata>(StringComparer.OrdinalIgnoreCase);
            }

            public string Path { get; private set; }

            public DateTime LastWriteUtc { get; private set; }

            public DateTimeOffset LastCheckedUtc { get; set; }

            public Dictionary<string, TrackMetadata> TracksByPath { get; private set; }
        }

        private sealed class TrackMetadata
        {
            public string FilePath { get; set; }

            public string Artist { get; set; }

            public string Title { get; set; }

            public string Album { get; set; }

            public string Remix { get; set; }

            public int? ReleaseYear { get; set; }

            public double? DurationSeconds { get; set; }
        }
    }
}
