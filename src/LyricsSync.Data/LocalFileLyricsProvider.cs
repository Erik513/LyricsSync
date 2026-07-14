using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;

namespace LyricsSync.Data
{
    public sealed class LocalFileLyricsProvider : ILyricsProvider
    {
        private static readonly Regex TimestampRegex = new Regex(
            @"\[\d{1,3}:\d{2}(?:[\.:]\d{1,3})?\]",
            RegexOptions.Compiled);

        public Task<LyricsDocument> FindLyricsAsync(TrackIdentity track, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (track == null || (track.IsEmpty && string.IsNullOrWhiteSpace(track.SourcePath)))
            {
                return Task.FromResult<LyricsDocument>(null);
            }

            foreach (var path in GetCandidatePaths(track))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var lyrics = TryReadLyrics(path);
                if (lyrics == null)
                {
                    continue;
                }

                return Task.FromResult(new LyricsDocument
                {
                    Track = track.Clone(),
                    SyncedLyrics = lyrics,
                    Source = "Local LRC",
                    SourceId = path
                });
            }

            return Task.FromResult<LyricsDocument>(null);
        }

        private static IEnumerable<string> GetCandidatePaths(TrackIdentity track)
        {
            var sourcePath = NormalizePath(track.SourcePath);
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                yield break;
            }

            string directory;
            string baseName;
            try
            {
                directory = Path.GetDirectoryName(sourcePath);
                baseName = Path.GetFileNameWithoutExtension(sourcePath);
            }
            catch (ArgumentException)
            {
                yield break;
            }

            if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(baseName))
            {
                yield break;
            }

            foreach (var name in GetCandidateNames(track, baseName))
            {
                yield return Path.Combine(directory, name);
                yield return Path.Combine(directory, "Lyrics", name);
                yield return Path.Combine(directory, "lyrics", name);
            }
        }

        private static IEnumerable<string> GetCandidateNames(TrackIdentity track, string baseName)
        {
            yield return baseName + ".lrc";
            yield return baseName + ".synced.lrc";

            var title = SafeFileName(track.Title);
            if (!string.IsNullOrWhiteSpace(title))
            {
                yield return title + ".lrc";
            }

            var artist = SafeFileName(track.Artist);
            if (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(title))
            {
                yield return artist + " - " + title + ".lrc";
            }
        }

        private static string TryReadLyrics(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                string lyrics;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    lyrics = reader.ReadToEnd();
                }

                return HasSyncedTimestamps(lyrics) ? lyrics : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static bool HasSyncedTimestamps(string lyrics)
        {
            return !string.IsNullOrWhiteSpace(lyrics) && TimestampRegex.IsMatch(lyrics);
        }

        private static string SafeFileName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(value.Trim().Length);
            foreach (var character in value.Trim())
            {
                builder.Append(Array.IndexOf(invalid, character) >= 0 ? ' ' : character);
            }

            return builder.ToString().Trim();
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
    }
}
