using System;
using System.IO;
using System.Text;
using LyricsSync.Application.Models;

namespace LyricsSync.VirtualDJ
{
    internal static class AudioTagReader
    {
        public static void Enrich(TrackIdentity track)
        {
            if (track == null)
            {
                return;
            }

            var path = NormalizePath(track.SourcePath);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return;
            }

            var tags = MergeTags(ReadId3v2(path), ReadId3v1(path));
            if (tags == null)
            {
                return;
            }

            if (ShouldUseTagTitle(track.Title, tags.Title))
            {
                track.Title = tags.Title;
            }

            if (string.IsNullOrWhiteSpace(track.Artist) && !string.IsNullOrWhiteSpace(tags.Artist))
            {
                track.Artist = tags.Artist;
            }

            if (string.IsNullOrWhiteSpace(track.Album) && !string.IsNullOrWhiteSpace(tags.Album))
            {
                track.Album = tags.Album;
            }

            if (!track.ReleaseYear.HasValue && tags.ReleaseYear.HasValue)
            {
                track.ReleaseYear = tags.ReleaseYear;
            }
        }

        private static TagMetadata MergeTags(TagMetadata primary, TagMetadata fallback)
        {
            if (primary == null)
            {
                return fallback;
            }

            if (fallback == null)
            {
                return primary;
            }

            if (string.IsNullOrWhiteSpace(primary.Title))
            {
                primary.Title = fallback.Title;
            }

            if (string.IsNullOrWhiteSpace(primary.Artist))
            {
                primary.Artist = fallback.Artist;
            }

            if (string.IsNullOrWhiteSpace(primary.Album))
            {
                primary.Album = fallback.Album;
            }

            if (!primary.ReleaseYear.HasValue)
            {
                primary.ReleaseYear = fallback.ReleaseYear;
            }

            return primary;
        }

        private static TagMetadata ReadId3v2(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (stream.Length < 10)
                    {
                        return null;
                    }

                    var header = ReadBytes(stream, 10);
                    if (header == null || header[0] != 'I' || header[1] != 'D' || header[2] != '3')
                    {
                        return null;
                    }

                    var version = header[3];
                    if (version < 3 || version > 4)
                    {
                        return null;
                    }

                    var tagSize = ReadSynchsafeInt(header, 6);
                    if (tagSize <= 0 || tagSize > 16 * 1024 * 1024)
                    {
                        return null;
                    }

                    var data = ReadBytes(stream, tagSize);
                    if (data == null)
                    {
                        return null;
                    }

                    return ReadFrames(data, version);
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
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static TagMetadata ReadId3v1(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (stream.Length < 128)
                    {
                        return null;
                    }

                    stream.Seek(-128, SeekOrigin.End);
                    var data = ReadBytes(stream, 128);
                    if (data == null || data[0] != 'T' || data[1] != 'A' || data[2] != 'G')
                    {
                        return null;
                    }

                    var tags = new TagMetadata
                    {
                        Title = DecodeLatin1(data, 3, 30),
                        Artist = DecodeLatin1(data, 33, 30),
                        Album = DecodeLatin1(data, 63, 30),
                        ReleaseYear = ParseYear(DecodeLatin1(data, 93, 4))
                    };

                    return string.IsNullOrWhiteSpace(tags.Title) &&
                           string.IsNullOrWhiteSpace(tags.Artist) &&
                           string.IsNullOrWhiteSpace(tags.Album) &&
                           !tags.ReleaseYear.HasValue
                        ? null
                        : tags;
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
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static TagMetadata ReadFrames(byte[] data, int version)
        {
            var tags = new TagMetadata();
            var offset = 0;

            while (offset + 10 <= data.Length)
            {
                var frameId = Encoding.ASCII.GetString(data, offset, 4);
                if (string.IsNullOrWhiteSpace(frameId) || frameId[0] == '\0')
                {
                    break;
                }

                var frameSize = version == 4
                    ? ReadSynchsafeInt(data, offset + 4)
                    : ReadBigEndianInt(data, offset + 4);

                if (frameSize <= 0 || offset + 10 + frameSize > data.Length)
                {
                    break;
                }

                var frameData = new byte[frameSize];
                Buffer.BlockCopy(data, offset + 10, frameData, 0, frameSize);

                if (frameId == "TIT2")
                {
                    tags.Title = DecodeTextFrame(frameData);
                }
                else if (frameId == "TPE1")
                {
                    tags.Artist = DecodeTextFrame(frameData);
                }
                else if (frameId == "TALB")
                {
                    tags.Album = DecodeTextFrame(frameData);
                }
                else if (frameId == "TDRC" || frameId == "TYER" || frameId == "TDOR")
                {
                    var year = ParseYear(DecodeTextFrame(frameData));
                    if (year.HasValue)
                    {
                        tags.ReleaseYear = year;
                    }
                }

                offset += 10 + frameSize;
            }

            return string.IsNullOrWhiteSpace(tags.Title) &&
                   string.IsNullOrWhiteSpace(tags.Artist) &&
                   string.IsNullOrWhiteSpace(tags.Album) &&
                   !tags.ReleaseYear.HasValue
                ? null
                : tags;
        }

        private static string DecodeTextFrame(byte[] data)
        {
            if (data == null || data.Length < 2)
            {
                return string.Empty;
            }

            var encoding = data[0];
            var payload = new byte[data.Length - 1];
            Buffer.BlockCopy(data, 1, payload, 0, payload.Length);

            string result;
            if (encoding == 1)
            {
                result = Encoding.Unicode.GetString(payload);
            }
            else if (encoding == 2)
            {
                result = Encoding.BigEndianUnicode.GetString(payload);
            }
            else if (encoding == 3)
            {
                result = Encoding.UTF8.GetString(payload);
            }
            else
            {
                result = Encoding.GetEncoding(28591).GetString(payload);
            }

            return (result ?? string.Empty).Trim('\0', ' ', '\r', '\n', '\t');
        }

        private static string DecodeLatin1(byte[] data, int offset, int count)
        {
            return Encoding.GetEncoding(28591)
                .GetString(data, offset, count)
                .Trim('\0', ' ', '\r', '\n', '\t');
        }

        private static bool ShouldUseTagTitle(string currentTitle, string tagTitle)
        {
            if (string.IsNullOrWhiteSpace(tagTitle))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(currentTitle))
            {
                return true;
            }

            if (string.Equals(currentTitle.Trim(), tagTitle.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (ContainsVersionDescriptor(tagTitle) && !ContainsVersionDescriptor(currentTitle))
            {
                return true;
            }

            return tagTitle.Length > currentTitle.Length &&
                   tagTitle.IndexOf(currentTitle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsVersionDescriptor(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var lower = value.ToLowerInvariant();
            return lower.Contains("extended") ||
                   lower.Contains("remix") ||
                   lower.Contains(" mix") ||
                   lower.Contains("edit") ||
                   lower.Contains("version") ||
                   lower.Contains("bootleg") ||
                   lower.Contains("mashup") ||
                   lower.Contains("intro") ||
                   lower.Contains("outro");
        }

        private static int? ParseYear(string value)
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

        private static byte[] ReadBytes(Stream stream, int count)
        {
            var data = new byte[count];
            var total = 0;
            while (total < count)
            {
                var read = stream.Read(data, total, count - total);
                if (read <= 0)
                {
                    return null;
                }

                total += read;
            }

            return data;
        }

        private static int ReadSynchsafeInt(byte[] data, int offset)
        {
            return (data[offset] << 21) |
                   (data[offset + 1] << 14) |
                   (data[offset + 2] << 7) |
                   data[offset + 3];
        }

        private static int ReadBigEndianInt(byte[] data, int offset)
        {
            return (data[offset] << 24) |
                   (data[offset + 1] << 16) |
                   (data[offset + 2] << 8) |
                   data[offset + 3];
        }

        private sealed class TagMetadata
        {
            public string Title { get; set; }

            public string Artist { get; set; }

            public string Album { get; set; }

            public int? ReleaseYear { get; set; }
        }
    }
}
