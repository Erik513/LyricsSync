using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LyricsSync.Application.Models;

namespace LyricsSync.Application.Services
{
    public static class TrackVersionClassifier
    {
        private static readonly string[] VersionDescriptors =
        {
            "bootleg",
            "club",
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
            "remix",
            "rework",
            "short",
            "version",
            "vip"
        };

        public static bool RequiresSpecificVersion(TrackIdentity track)
        {
            return track != null &&
                   (ContainsVersionDescriptor(track.Title) ||
                    ContainsVersionDescriptor(GetFileSearchText(track.SourcePath)));
        }

        public static bool ContainsVersionDescriptor(string value)
        {
            var tokens = GetTokens(value);
            return VersionDescriptors.Any(tokens.Contains);
        }

        public static IReadOnlyList<string> GetVersionDescriptors(string value)
        {
            var tokens = GetTokens(value);
            return VersionDescriptors
                .Where(tokens.Contains)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        public static string GetFileSearchText(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetFileNameWithoutExtension(sourcePath) ?? string.Empty;
            }
            catch (ArgumentException)
            {
                return string.Empty;
            }
        }

        public static string[] GetTokens(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return new string[0];
            }

            var builder = new StringBuilder(value.Length);
            foreach (var character in value.ToLowerInvariant())
            {
                builder.Append(char.IsLetterOrDigit(character) ? character : ' ');
            }

            return builder
                .ToString()
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
