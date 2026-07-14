using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LyricsSync.WinForms
{
    internal sealed class MarqueeLabel : Control
    {
        private readonly Timer timer;
        private float offset;
        private int direction;
        private DateTime pauseUntilUtc;

        public MarqueeLabel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            AutoScrollWhenNeeded = true;
            ScrollSpeed = 0.75f;
            EdgePause = TimeSpan.FromMilliseconds(2200);
            TextAlign = ContentAlignment.MiddleLeft;
            direction = 1;

            timer = new Timer { Interval = 16 };
            timer.Tick += TimerOnTick;
        }

        public bool AutoScrollWhenNeeded { get; set; }

        public float ScrollSpeed { get; set; }

        public TimeSpan EdgePause { get; set; }

        public ContentAlignment TextAlign { get; set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            ResetScroll();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ResetScroll();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ResetScroll();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(BackColor);
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var text = Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text) || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }

            var textSize = MeasureText(e.Graphics, text);
            var overflow = AutoScrollWhenNeeded && textSize.Width > ClientSize.Width;
            if (overflow && !timer.Enabled)
            {
                timer.Start();
            }
            else if (!overflow && timer.Enabled)
            {
                timer.Stop();
                offset = 0f;
            }

            var x = overflow ? -offset : GetAlignedX(textSize.Width);
            var y = GetAlignedY(textSize.Height);
            using (var brush = new SolidBrush(ForeColor))
            using (var format = new StringFormat
            {
                FormatFlags = StringFormatFlags.NoWrap,
                Trimming = overflow ? StringTrimming.None : StringTrimming.EllipsisCharacter,
                Alignment = StringAlignment.Near,
                LineAlignment = StringAlignment.Near
            })
            {
                e.Graphics.DrawString(text, Font, brush, new RectangleF(x, y, Math.Max(textSize.Width + 4f, ClientSize.Width), textSize.Height + 2f), format);
            }
        }

        private void TimerOnTick(object sender, EventArgs e)
        {
            if (DateTime.UtcNow < pauseUntilUtc)
            {
                return;
            }

            using (var graphics = CreateGraphics())
            {
                var textSize = MeasureText(graphics, Text ?? string.Empty);
                var maxOffset = Math.Max(0f, textSize.Width - ClientSize.Width + 8f);
                if (maxOffset <= 0f)
                {
                    timer.Stop();
                    offset = 0f;
                    Invalidate();
                    return;
                }

                offset += direction * Math.Max(0.1f, ScrollSpeed);
                if (offset >= maxOffset)
                {
                    offset = maxOffset;
                    direction = -1;
                    pauseUntilUtc = DateTime.UtcNow + EdgePause;
                }
                else if (offset <= 0f)
                {
                    offset = 0f;
                    direction = 1;
                    pauseUntilUtc = DateTime.UtcNow + EdgePause;
                }
            }

            Invalidate();
        }

        private void ResetScroll()
        {
            offset = 0f;
            direction = 1;
            pauseUntilUtc = DateTime.UtcNow + EdgePause;
            Invalidate();
        }

        private SizeF MeasureText(Graphics graphics, string text)
        {
            using (var format = new StringFormat { FormatFlags = StringFormatFlags.NoWrap })
            {
                return graphics.MeasureString(text ?? string.Empty, Font, int.MaxValue, format);
            }
        }

        private float GetAlignedX(float textWidth)
        {
            if (TextAlign == ContentAlignment.TopCenter ||
                TextAlign == ContentAlignment.MiddleCenter ||
                TextAlign == ContentAlignment.BottomCenter)
            {
                return Math.Max(0f, (ClientSize.Width - textWidth) / 2f);
            }

            if (TextAlign == ContentAlignment.TopRight ||
                TextAlign == ContentAlignment.MiddleRight ||
                TextAlign == ContentAlignment.BottomRight)
            {
                return Math.Max(0f, ClientSize.Width - textWidth);
            }

            return 0f;
        }

        private float GetAlignedY(float textHeight)
        {
            if (TextAlign == ContentAlignment.MiddleLeft ||
                TextAlign == ContentAlignment.MiddleCenter ||
                TextAlign == ContentAlignment.MiddleRight)
            {
                return Math.Max(0f, (ClientSize.Height - textHeight) / 2f);
            }

            if (TextAlign == ContentAlignment.BottomLeft ||
                TextAlign == ContentAlignment.BottomCenter ||
                TextAlign == ContentAlignment.BottomRight)
            {
                return Math.Max(0f, ClientSize.Height - textHeight);
            }

            return 0f;
        }
    }
}
