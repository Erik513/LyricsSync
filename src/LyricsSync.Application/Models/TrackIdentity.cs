using System;
using System.IO;

namespace LyricsSync.Application.Models
{
    public sealed class TrackIdentity
    {
        public TrackIdentity()
        {
            Artist = string.Empty;
            Title = string.Empty;
            Album = string.Empty;
            SourcePath = string.Empty;
        }

        public string Artist { get; set; }

        public string Title { get; set; }

        public string Album { get; set; }

        public string SourcePath { get; set; }

        public int? ReleaseYear { get; set; }

        public double? DurationSeconds { get; set; }

        public bool IsEmpty
        {
            get { return string.IsNullOrWhiteSpace(Artist) && string.IsNullOrWhiteSpace(Title); }
        }

        public string DisplayName
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Artist))
                {
                    return Title ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(Title))
                {
                    return Artist ?? string.Empty;
                }

                return Artist + " - " + Title;
            }
        }

        public string StableKey
        {
            get
            {
                return Normalize(Artist) + "|" + Normalize(Title) + "|" + Normalize(Album) + "|" +
                       (DurationSeconds.HasValue ? Math.Round(DurationSeconds.Value).ToString("0") : string.Empty) + "|" +
                       NormalizeSourceName(SourcePath);
            }
        }

        public bool SameTrackAs(TrackIdentity other)
        {
            if (other == null)
            {
                return false;
            }

            return string.Equals(StableKey, other.StableKey, StringComparison.Ordinal);
        }

        public bool HasSameCoreIdentityAs(TrackIdentity other)
        {
            return other != null &&
                   string.Equals(Normalize(Artist), Normalize(other.Artist), StringComparison.Ordinal) &&
                   string.Equals(Normalize(Title), Normalize(other.Title), StringComparison.Ordinal);
        }

        public TrackIdentity Clone()
        {
            return new TrackIdentity
            {
                Artist = Artist,
                Title = Title,
                Album = Album,
                SourcePath = SourcePath,
                ReleaseYear = ReleaseYear,
                DurationSeconds = DurationSeconds
            };
        }

        private static string Normalize(string value)
        {
            return (value ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static string NormalizeSourceName(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                return string.Empty;
            }

            try
            {
                var value = sourcePath.Trim();
                if (value.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
                {
                    value = new Uri(value).LocalPath;
                }

                return Normalize(Path.GetFileName(value));
            }
            catch (ArgumentException)
            {
                return Normalize(sourcePath);
            }
            catch (UriFormatException)
            {
                return Normalize(sourcePath);
            }
        }
    }
}
