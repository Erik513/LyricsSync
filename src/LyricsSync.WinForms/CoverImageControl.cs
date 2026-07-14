using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LyricsSync.WinForms
{
    internal sealed class CoverImageControl : Control
    {
        private Image image;

        public CoverImageControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            BackColor = Color.FromArgb(24, 27, 34);
            MinimumSize = new Size(48, 48);
        }

        public Image Image
        {
            get { return image; }
            set
            {
                if (ReferenceEquals(image, value))
                {
                    return;
                }

                image = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            e.Graphics.Clear(BackColor);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (image == null)
            {
                return;
            }

            e.Graphics.DrawImage(image, GetImageBounds());
        }

        private Rectangle GetImageBounds()
        {
            if (image == null || image.Width <= 0 || image.Height <= 0 || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return Rectangle.Empty;
            }

            var scale = Math.Min(
                ClientSize.Width / (float)image.Width,
                ClientSize.Height / (float)image.Height);

            var width = Math.Max(1, (int)Math.Round(image.Width * scale));
            var height = Math.Max(1, (int)Math.Round(image.Height * scale));
            var x = (ClientSize.Width - width) / 2;
            var y = (ClientSize.Height - height) / 2;

            return new Rectangle(x, y, width, height);
        }
    }
}
