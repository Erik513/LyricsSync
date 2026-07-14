using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using CustomWFUI.Styles;
using LyricsSync.Application.Models;

namespace LyricsSync.WinForms
{
    internal static class CoverArtProvider
    {
        private static readonly string[] SidecarNames =
        {
            "cover.jpg",
            "cover.jpeg",
            "cover.png",
            "folder.jpg",
            "folder.jpeg",
            "folder.png",
            "front.jpg",
            "front.jpeg",
            "front.png",
            "album.jpg",
            "album.jpeg",
            "album.png"
        };

        public static Image LoadForTrack(TrackIdentity track, Size size)
        {
            var requestedSize = new Size(Math.Max(24, size.Width), Math.Max(24, size.Height));
            var sourcePath = NormalizePath(track == null ? string.Empty : track.SourcePath);

            Image cover = null;
            if (!string.IsNullOrWhiteSpace(sourcePath) && File.Exists(sourcePath))
            {
                cover = TryLoadEmbeddedArtwork(sourcePath) ??
                        TryLoadSidecarArtwork(sourcePath);
            }

            return cover ?? CreatePlaceholder(track, requestedSize);
        }

        private static Image TryLoadEmbeddedArtwork(string sourcePath)
        {
            if (!string.Equals(Path.GetExtension(sourcePath), ".mp3", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            try
            {
                using (var stream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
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
                    return data == null ? null : TryReadApicFrame(data, version);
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

        private static Image TryReadApicFrame(byte[] data, int version)
        {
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

                if (frameId == "APIC")
                {
                    var frameData = new byte[frameSize];
                    Buffer.BlockCopy(data, offset + 10, frameData, 0, frameSize);
                    var image = TryCreateImageFromFrame(frameData);
                    if (image != null)
                    {
                        return image;
                    }
                }

                offset += 10 + frameSize;
            }

            return null;
        }

        private static Image TryCreateImageFromFrame(byte[] frameData)
        {
            var imageOffset = FindImageOffset(frameData);
            if (imageOffset < 0)
            {
                return null;
            }

            try
            {
                using (var stream = new MemoryStream(frameData, imageOffset, frameData.Length - imageOffset))
                using (var image = Image.FromStream(stream))
                {
                    return new Bitmap(image);
                }
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static int FindImageOffset(byte[] data)
        {
            if (data == null)
            {
                return -1;
            }

            for (var index = 0; index < data.Length - 8; index++)
            {
                if (data[index] == 0xff && data[index + 1] == 0xd8 && data[index + 2] == 0xff)
                {
                    return index;
                }

                if (data[index] == 0x89 &&
                    data[index + 1] == 0x50 &&
                    data[index + 2] == 0x4e &&
                    data[index + 3] == 0x47 &&
                    data[index + 4] == 0x0d &&
                    data[index + 5] == 0x0a &&
                    data[index + 6] == 0x1a &&
                    data[index + 7] == 0x0a)
                {
                    return index;
                }
            }

            return -1;
        }

        private static Image TryLoadSidecarArtwork(string sourcePath)
        {
            var directory = Path.GetDirectoryName(sourcePath);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return null;
            }

            foreach (var name in SidecarNames)
            {
                var path = Path.Combine(directory, name);
                var image = TryLoadImageFile(path);
                if (image != null)
                {
                    return image;
                }
            }

            var baseName = Path.GetFileNameWithoutExtension(sourcePath);
            foreach (var extension in new[] { ".jpg", ".jpeg", ".png" })
            {
                var image = TryLoadImageFile(Path.Combine(directory, baseName + extension));
                if (image != null)
                {
                    return image;
                }
            }

            return null;
        }

        private static Image TryLoadImageFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var image = Image.FromStream(stream))
                {
                    return new Bitmap(image);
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

        private static Image CreatePlaceholder(TrackIdentity track, Size size)
        {
            var bitmap = new Bitmap(size.Width, size.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            using (var background = new LinearGradientBrush(
                new Rectangle(Point.Empty, size),
                Color.FromArgb(38, 42, 52),
                Color.FromArgb(25, 28, 36),
                45f))
            using (var ringPen = new Pen(Color.FromArgb(78, 84, 98), Math.Max(2f, size.Width * 0.035f)))
            using (var centerBrush = new SolidBrush(UIColors.TextMuted))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillRectangle(background, new Rectangle(Point.Empty, size));

                var diameter = size.Width * 0.58f;
                var disc = new RectangleF((size.Width - diameter) / 2f, (size.Height - diameter) / 2f, diameter, diameter);
                graphics.DrawEllipse(ringPen, disc);
                graphics.FillEllipse(centerBrush, new RectangleF(
                    disc.X + (diameter * 0.39f),
                    disc.Y + (diameter * 0.39f),
                    diameter * 0.22f,
                    diameter * 0.22f));
            }

            return bitmap;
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
