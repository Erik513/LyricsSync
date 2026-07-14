using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace LyricsSync.WinForms
{
    internal static class UiIconFactory
    {
        public static Bitmap CreateAppLogo(int size)
        {
            var bitmap = new Bitmap(size, size);
            using (var graphics = Graphics.FromImage(bitmap))
            using (var tileBrush = new SolidBrush(Color.FromArgb(55, 224, 139)))
            using (var noteBrush = new SolidBrush(Color.FromArgb(17, 22, 25)))
            using (var tilePath = CreateRoundedRectanglePath(
                new RectangleF(size * 0.055f, size * 0.055f, size * 0.89f, size * 0.89f),
                size * 0.20f))
            using (var flagPath = new GraphicsPath())
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);
                graphics.FillPath(tileBrush, tilePath);

                graphics.FillRectangle(
                    noteBrush,
                    size * 0.58f,
                    size * 0.20f,
                    size * 0.13f,
                    size * 0.48f);
                graphics.FillEllipse(
                    noteBrush,
                    size * 0.32f,
                    size * 0.57f,
                    size * 0.39f,
                    size * 0.27f);

                flagPath.AddBezier(
                    size * 0.66f, size * 0.20f,
                    size * 0.82f, size * 0.23f,
                    size * 0.85f, size * 0.36f,
                    size * 0.84f, size * 0.45f);
                flagPath.AddBezier(
                    size * 0.84f, size * 0.45f,
                    size * 0.81f, size * 0.36f,
                    size * 0.74f, size * 0.34f,
                    size * 0.66f, size * 0.33f);
                flagPath.CloseFigure();
                graphics.FillPath(noteBrush, flagPath);
            }

            return bitmap;
        }

        public static Bitmap CreateSettingsIcon(int size, Color color)
        {
            var bitmap = new Bitmap(size, size);
            using (var graphics = Graphics.FromImage(bitmap))
            using (var pen = new Pen(color, Math.Max(1.45f, size * 0.11f)))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);

                var center = new PointF(size / 2f, size / 2f);
                var toothInnerRadius = size * 0.34f;
                var toothOuterRadius = size * 0.47f;
                for (var index = 0; index < 8; index++)
                {
                    var angle = (-Math.PI / 2.0) + (index * Math.PI / 4.0);
                    var cos = (float)Math.Cos(angle);
                    var sin = (float)Math.Sin(angle);
                    graphics.DrawLine(
                        pen,
                        center.X + (cos * toothInnerRadius),
                        center.Y + (sin * toothInnerRadius),
                        center.X + (cos * toothOuterRadius),
                        center.Y + (sin * toothOuterRadius));
                }

                var outerRadius = size * 0.34f;
                var innerRadius = size * 0.15f;
                graphics.DrawEllipse(
                    pen,
                    center.X - outerRadius,
                    center.Y - outerRadius,
                    outerRadius * 2f,
                    outerRadius * 2f);
                graphics.DrawEllipse(
                    pen,
                    center.X - innerRadius,
                    center.Y - innerRadius,
                    innerRadius * 2f,
                    innerRadius * 2f);
            }

            return bitmap;
        }

        private static GraphicsPath CreateRoundedRectanglePath(RectangleF rectangle, float radius)
        {
            var path = new GraphicsPath();
            var diameter = radius * 2f;
            path.AddArc(rectangle.X, rectangle.Y, diameter, diameter, 180f, 90f);
            path.AddArc(rectangle.Right - diameter, rectangle.Y, diameter, diameter, 270f, 90f);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0f, 90f);
            path.AddArc(rectangle.X, rectangle.Bottom - diameter, diameter, diameter, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
