using System;
using System.Globalization;
using System.Text;

namespace LyricsSync.Application.Services
{
    public static class LyricTextSanitizer
    {
        public static string Sanitize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length);
            for (var index = 0; index < value.Length; index++)
            {
                var character = value[index];
                if (char.IsHighSurrogate(character))
                {
                    if (index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                    {
                        index++;
                    }

                    continue;
                }

                if (char.IsLowSurrogate(character) ||
                    IsDisplayNoiseCharacter(character) ||
                    char.IsControl(character) && character != '\t')
                {
                    continue;
                }

                builder.Append(character);
            }

            return string.Join(
                " ",
                builder.ToString().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private static bool IsDisplayNoiseCharacter(char character)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(character);
            return category == UnicodeCategory.Format ||
                   category == UnicodeCategory.PrivateUse ||
                   category == UnicodeCategory.Surrogate ||
                   category == UnicodeCategory.OtherNotAssigned ||
                   category == UnicodeCategory.OtherSymbol ||
                   character == '\u00AD' ||
                   character == '\uFEFF' ||
                   character == '\uFFFC' ||
                   character == '\uFFFD' ||
                   character == '\u200B' ||
                   character == '\u200C' ||
                   character == '\u200D' ||
                   character == '\u2060' ||
                   character == '\uFE0E' ||
                   character == '\uFE0F' ||
                   character >= '\u25A0' && character <= '\u25FF' ||
                   character >= '\u2669' && character <= '\u266F';
        }
    }
}
