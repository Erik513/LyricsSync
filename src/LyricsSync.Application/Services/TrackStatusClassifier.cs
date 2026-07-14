using System;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public static class TrackStatusClassifier
    {
        public static bool IsFileNotFound(TrackIdentity track)
        {
            return track != null &&
                   (IsFileNotFoundText(track.Title) ||
                    IsFileNotFoundText(track.Artist) ||
                    IsFileNotFoundText(track.DisplayName));
        }

        public static bool IsFileNotFoundText(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var normalized = value.Trim().ToLowerInvariant();
            return normalized.IndexOf("file not found", StringComparison.Ordinal) >= 0 ||
                   normalized.IndexOf("datei nicht gefunden", StringComparison.Ordinal) >= 0 ||
                   normalized.IndexOf("datei", StringComparison.Ordinal) >= 0 &&
                   normalized.IndexOf("nicht gefunden", StringComparison.Ordinal) >= 0;
        }
    }
}
