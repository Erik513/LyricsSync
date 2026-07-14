using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;

namespace LyricsSync.Data
{
    public sealed class EmbeddedAudioLyricsProvider : ILyricsProvider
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

            var sourcePath = NormalizePath(track.SourcePath);
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                return Task.FromResult<LyricsDocument>(null);
            }

            var result = TryReadId3Lyrics(sourcePath);
            if (result == null || string.IsNullOrWhiteSpace(result.Lyrics))
            {
                return Task.FromResult<LyricsDocument>(null);
            }

            return Task.FromResult(new LyricsDocument
            {
                Track = track.Clone(),
                SyncedLyrics = result.Lyrics,
                Source = "Embedded Audio Tags",
                SourceId = result.SourceId
            });
        }

        private static EmbeddedLyricsResult TryReadId3Lyrics(string path)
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

                    if ((header[5] & 0x80) != 0)
                    {
                        data = RemoveUnsynchronization(data);
                    }

                    return ReadFrames(path, data, version, (header[5] & 0x40) != 0);
                }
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

        private static EmbeddedLyricsResult ReadFrames(string path, byte[] data, int version, bool hasExtendedHeader)
        {
            var offset = hasExtendedHeader ? GetExtendedHeaderLength(data, version) : 0;
            var fallbackCandidates = new List<EmbeddedLyricsResult>();

            while (offset + 10 <= data.Length)
            {
                var frameId = Encoding.ASCII.GetString(data, offset, 4);
                if (!IsValidFrameId(frameId))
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

                if (frameId == "SYLT")
                {
                    var synced = ReadSynchronizedLyrics(frameData);
                    if (!string.IsNullOrWhiteSpace(synced))
                    {
                        return new EmbeddedLyricsResult(path + "#SYLT", synced);
                    }
                }
                else if (frameId == "USLT")
                {
                    AddIfTimestamped(fallbackCandidates, path + "#USLT", ReadUnsynchronizedLyrics(frameData));
                }
                else if (frameId == "TXXX")
                {
                    AddIfTimestamped(fallbackCandidates, path + "#TXXX", ReadUserTextLyrics(frameData));
                }

                offset += 10 + frameSize;
            }

            return fallbackCandidates.FirstOrDefault();
        }

        private static string ReadSynchronizedLyrics(byte[] data)
        {
            if (data == null || data.Length < 7)
            {
                return null;
            }

            var encoding = data[0];
            var timestampFormat = data[4];
            if (timestampFormat != 2)
            {
                return null;
            }

            var offset = 6;
            var terminator = FindTerminator(data, offset, encoding);
            if (terminator < 0)
            {
                return null;
            }

            offset = terminator + GetTerminatorLength(encoding);
            var lines = new List<SynchronizedTextItem>();

            while (offset < data.Length)
            {
                var textEnd = FindTerminator(data, offset, encoding);
                if (textEnd < 0)
                {
                    break;
                }

                var text = DecodeText(data, offset, textEnd - offset, encoding).Trim();
                offset = textEnd + GetTerminatorLength(encoding);

                if (offset + 4 > data.Length)
                {
                    break;
                }

                var timestampMs = ReadBigEndianInt(data, offset);
                offset += 4;

                if (!string.IsNullOrWhiteSpace(text) && timestampMs >= 0)
                {
                    lines.Add(new SynchronizedTextItem(timestampMs, text));
                }
            }

            if (lines.Count == 0)
            {
                return null;
            }

            var builder = new StringBuilder();
            foreach (var item in lines.OrderBy(line => line.TimestampMs))
            {
                builder.AppendLine(FormatLrcTimestamp(item.TimestampMs) + item.Text);
            }

            return builder.ToString();
        }

        private static string ReadUnsynchronizedLyrics(byte[] data)
        {
            if (data == null || data.Length < 5)
            {
                return null;
            }

            var encoding = data[0];
            var offset = 4;
            var terminator = FindTerminator(data, offset, encoding);
            if (terminator < 0)
            {
                return null;
            }

            offset = terminator + GetTerminatorLength(encoding);
            if (offset >= data.Length)
            {
                return null;
            }

            var lyrics = DecodeText(data, offset, data.Length - offset, encoding);
            return HasSyncedTimestamps(lyrics) ? lyrics : null;
        }

        private static string ReadUserTextLyrics(byte[] data)
        {
            if (data == null || data.Length < 3)
            {
                return null;
            }

            var encoding = data[0];
            var descriptionEnd = FindTerminator(data, 1, encoding);
            if (descriptionEnd < 0)
            {
                return null;
            }

            var description = DecodeText(data, 1, descriptionEnd - 1, encoding);
            if (description == null || description.IndexOf("lyric", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return null;
            }

            var valueOffset = descriptionEnd + GetTerminatorLength(encoding);
            if (valueOffset >= data.Length)
            {
                return null;
            }

            var lyrics = DecodeText(data, valueOffset, data.Length - valueOffset, encoding);
            return HasSyncedTimestamps(lyrics) ? lyrics : null;
        }

        private static void AddIfTimestamped(ICollection<EmbeddedLyricsResult> results, string sourceId, string lyrics)
        {
            if (!string.IsNullOrWhiteSpace(lyrics) && HasSyncedTimestamps(lyrics))
            {
                results.Add(new EmbeddedLyricsResult(sourceId, lyrics));
            }
        }

        private static bool HasSyncedTimestamps(string lyrics)
        {
            return !string.IsNullOrWhiteSpace(lyrics) && TimestampRegex.IsMatch(lyrics);
        }

        private static string FormatLrcTimestamp(int milliseconds)
        {
            var totalSeconds = milliseconds / 1000;
            var minutes = totalSeconds / 60;
            var seconds = totalSeconds % 60;
            var centiseconds = (milliseconds % 1000) / 10;

            return string.Format(
                CultureInfo.InvariantCulture,
                "[{0:00}:{1:00}.{2:00}]",
                minutes,
                seconds,
                centiseconds);
        }

        private static int GetExtendedHeaderLength(byte[] data, int version)
        {
            if (data == null || data.Length < 4)
            {
                return 0;
            }

            var size = version == 4
                ? ReadSynchsafeInt(data, 0)
                : ReadBigEndianInt(data, 0) + 4;

            return size > 0 && size < data.Length ? size : 0;
        }

        private static bool IsValidFrameId(string frameId)
        {
            if (string.IsNullOrWhiteSpace(frameId) || frameId.Length != 4 || frameId[0] == '\0')
            {
                return false;
            }

            foreach (var character in frameId)
            {
                if (!char.IsUpper(character) && !char.IsDigit(character))
                {
                    return false;
                }
            }

            return true;
        }

        private static int FindTerminator(byte[] data, int start, byte encoding)
        {
            if (data == null || start >= data.Length)
            {
                return -1;
            }

            if (GetTerminatorLength(encoding) == 1)
            {
                for (var index = start; index < data.Length; index++)
                {
                    if (data[index] == 0)
                    {
                        return index;
                    }
                }

                return -1;
            }

            for (var index = start; index + 1 < data.Length; index += 2)
            {
                if (data[index] == 0 && data[index + 1] == 0)
                {
                    return index;
                }
            }

            return -1;
        }

        private static int GetTerminatorLength(byte encoding)
        {
            return encoding == 1 || encoding == 2 ? 2 : 1;
        }

        private static string DecodeText(byte[] data, int offset, int count, byte encoding)
        {
            if (data == null || offset < 0 || count <= 0 || offset + count > data.Length)
            {
                return string.Empty;
            }

            Encoding textEncoding;
            var bomLength = 0;
            if (encoding == 1)
            {
                if (count >= 2 && data[offset] == 0xfe && data[offset + 1] == 0xff)
                {
                    textEncoding = Encoding.BigEndianUnicode;
                    bomLength = 2;
                }
                else
                {
                    textEncoding = Encoding.Unicode;
                    if (count >= 2 && data[offset] == 0xff && data[offset + 1] == 0xfe)
                    {
                        bomLength = 2;
                    }
                }
            }
            else if (encoding == 2)
            {
                textEncoding = Encoding.BigEndianUnicode;
            }
            else if (encoding == 3)
            {
                textEncoding = Encoding.UTF8;
            }
            else
            {
                textEncoding = Encoding.GetEncoding(28591);
            }

            return textEncoding
                .GetString(data, offset + bomLength, count - bomLength)
                .Trim('\0', '\ufeff', ' ', '\r', '\n', '\t');
        }

        private static byte[] RemoveUnsynchronization(byte[] data)
        {
            var result = new List<byte>(data.Length);
            for (var index = 0; index < data.Length; index++)
            {
                if (index > 0 && data[index - 1] == 0xff && data[index] == 0x00)
                {
                    continue;
                }

                result.Add(data[index]);
            }

            return result.ToArray();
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

        private sealed class EmbeddedLyricsResult
        {
            public EmbeddedLyricsResult(string sourceId, string lyrics)
            {
                SourceId = sourceId ?? string.Empty;
                Lyrics = lyrics ?? string.Empty;
            }

            public string SourceId { get; private set; }

            public string Lyrics { get; private set; }
        }

        private sealed class SynchronizedTextItem
        {
            public SynchronizedTextItem(int timestampMs, string text)
            {
                TimestampMs = timestampMs;
                Text = text ?? string.Empty;
            }

            public int TimestampMs { get; private set; }

            public string Text { get; private set; }
        }
    }
}
