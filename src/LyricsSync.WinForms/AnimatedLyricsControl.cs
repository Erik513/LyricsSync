using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using CustomWFUI.Styles;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;

namespace LyricsSync.WinForms
{
    internal sealed class AnimatedLyricsControl : Control
    {
        private const int LineCount = 5;
        private const int TopHiddenSlot = -1;
        private const int CurrentLineSlot = 2;
        private const int BottomHiddenSlot = 5;
        private const double AnimationDurationMilliseconds = 560.0;
        private const string RestSymbol = "{rest}";
        private readonly Timer animationTimer;
        private readonly string[] currentLines;
        private string[] previousLines;
        private VisualLine[] currentVisualLines;
        private VisualLine[] previousVisualLines;
        private RenderedLine[] animationStartLines;
        private RenderedLine[] animationTargetLines;
        private LyricsVisualMode currentMode;
        private LyricsVisualMode previousMode;
        private LyricsAnimationKind animationKind;
        private DateTime animationStartedAt;
        private int currentLineIndex;
        private double animationProgress;

        public AnimatedLyricsControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            currentLines = EmptyLines();
            previousLines = EmptyLines();
            currentVisualLines = new VisualLine[0];
            previousVisualLines = new VisualLine[0];
            animationStartLines = new RenderedLine[0];
            animationTargetLines = new RenderedLine[0];
            currentMode = LyricsVisualMode.Placeholder;
            previousMode = LyricsVisualMode.Placeholder;
            animationKind = LyricsAnimationKind.Fade;
            currentLineIndex = int.MinValue;
            animationProgress = 1.0;
            BackColor = UIColors.BackgroundMedium;

            animationTimer = new Timer { Interval = 15 };
            animationTimer.Tick += AnimationTimerOnTick;
        }

        public void SetState(LyricsDisplayState state)
        {
            LyricsVisualMode nextMode;
            var nextLines = BuildLines(state, out nextMode);
            var nextVisualLines = BuildVisualLines(state, nextLines, nextMode);
            var nextIndex = state == null ? int.MinValue : state.CurrentLineIndex;

            if (nextIndex == currentLineIndex &&
                nextMode == currentMode &&
                LinesEqual(currentLines, nextLines) &&
                VisualLinesEqual(currentVisualLines, nextVisualLines))
            {
                if (currentMode == LyricsVisualMode.Loading && !animationTimer.Enabled)
                {
                    animationTimer.Start();
                }

                return;
            }

            var nextAnimationKind = GetAnimationKind(nextMode, nextIndex);
            if (nextAnimationKind == LyricsAnimationKind.ScrollForward ||
                nextAnimationKind == LyricsAnimationKind.ScrollBackward)
            {
                BuildAnimationFrames(GetCurrentRenderedLines(), nextVisualLines, nextAnimationKind);
            }
            else
            {
                animationStartLines = new RenderedLine[0];
                animationTargetLines = new RenderedLine[0];
            }

            previousLines = (string[])currentLines.Clone();
            previousVisualLines = currentVisualLines;
            previousMode = currentMode;
            animationKind = nextAnimationKind;
            Array.Copy(nextLines, currentLines, LineCount);
            currentVisualLines = nextVisualLines;
            currentMode = nextMode;
            currentLineIndex = nextIndex;
            animationStartedAt = DateTime.UtcNow;
            animationProgress = 0.0;
            animationTimer.Start();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animationTimer.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(BackColor);
            e.Graphics.TextRenderingHint = animationProgress < 1.0
                ? TextRenderingHint.AntiAliasGridFit
                : TextRenderingHint.ClearTypeGridFit;

            if (animationProgress < 1.0)
            {
                var easedProgress = Ease(animationProgress);
                if (animationKind == LyricsAnimationKind.ScrollForward ||
                    animationKind == LyricsAnimationKind.ScrollBackward)
                {
                    DrawAnimatedVisualLines(e.Graphics, easedProgress);
                    return;
                }

                DrawVisualState(e.Graphics, previousLines, previousVisualLines, previousMode, 1.0 - easedProgress, -8f * (float)easedProgress);
                DrawVisualState(e.Graphics, currentLines, currentVisualLines, currentMode, easedProgress, 8f * (float)(1.0 - easedProgress));
                return;
            }

            DrawVisualState(e.Graphics, currentLines, currentVisualLines, currentMode, 1.0, 0f);
        }

        private void AnimationTimerOnTick(object sender, EventArgs e)
        {
            var elapsed = DateTime.UtcNow - animationStartedAt;
            animationProgress = Math.Min(1.0, elapsed.TotalMilliseconds / AnimationDurationMilliseconds);
            if (animationProgress >= 1.0)
            {
                if (currentMode != LyricsVisualMode.Loading)
                {
                    animationTimer.Stop();
                }
            }

            Invalidate();
        }

        private LyricsAnimationKind GetAnimationKind(LyricsVisualMode nextMode, int nextIndex)
        {
            if (currentMode != LyricsVisualMode.Normal ||
                nextMode != LyricsVisualMode.Normal ||
                currentLineIndex < -1 ||
                nextIndex < -1 ||
                nextIndex == currentLineIndex)
            {
                return LyricsAnimationKind.Fade;
            }

            return nextIndex > currentLineIndex
                ? LyricsAnimationKind.ScrollForward
                : LyricsAnimationKind.ScrollBackward;
        }

        private void DrawVisualState(
            Graphics graphics,
            string[] lines,
            VisualLine[] visualLines,
            LyricsVisualMode mode,
            double alpha,
            float offsetY)
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            var layout = CreateLayout();
            if (mode != LyricsVisualMode.Normal)
            {
                DrawPlaceholder(graphics, lines[CurrentLineSlot], mode, alpha, offsetY, layout.Padding, layout.InnerWidth);
                return;
            }

            DrawVisualLines(graphics, visualLines, layout, alpha, offsetY);
        }

        private void DrawVisualLines(
            Graphics graphics,
            IEnumerable<VisualLine> lines,
            LayoutMetrics layout,
            double alpha,
            float offsetY)
        {
            foreach (var line in lines.OrderBy(item => item.Slot))
            {
                var style = GetSlotStyle(line.Slot, layout);
                style.Alpha *= alpha;
                style.Top += offsetY;
                DrawVisualLine(graphics, line.Text, layout, style);
            }
        }

        private void DrawAnimatedVisualLines(Graphics graphics, double progress)
        {
            var layout = CreateLayout();
            foreach (var line in GetInterpolatedRenderedLines(progress).OrderBy(item => item.Style.Top))
            {
                DrawVisualLine(graphics, line.Text, layout, line.Style);
            }
        }

        private RenderedLine[] GetCurrentRenderedLines()
        {
            var layout = CreateLayout();
            if (currentMode != LyricsVisualMode.Normal)
            {
                return new RenderedLine[0];
            }

            if (animationProgress < 1.0 &&
                (animationKind == LyricsAnimationKind.ScrollForward ||
                 animationKind == LyricsAnimationKind.ScrollBackward) &&
                animationStartLines.Length > 0 &&
                animationTargetLines.Length > 0)
            {
                return GetInterpolatedRenderedLines(Ease(animationProgress));
            }

            return CreateRenderedLines(currentVisualLines, layout);
        }

        private void BuildAnimationFrames(
            RenderedLine[] startLines,
            VisualLine[] targetVisualLines,
            LyricsAnimationKind kind)
        {
            // Match lines by their lyric index, not their current slot. This lets a line
            // keep its exact on-screen position when a faster update arrives mid-animation.
            var layout = CreateLayout();
            var startList = startLines.ToList();
            var targetList = CreateRenderedLines(targetVisualLines, layout).ToList();
            var startByKey = BuildRenderedLineMap(startList);
            var targetByKey = BuildRenderedLineMap(targetList);
            var enteringSlot = kind == LyricsAnimationKind.ScrollForward ? BottomHiddenSlot : TopHiddenSlot;
            var leavingSlot = kind == LyricsAnimationKind.ScrollForward ? TopHiddenSlot : BottomHiddenSlot;

            foreach (var target in targetList.ToList())
            {
                if (!startByKey.ContainsKey(target.Key))
                {
                    startList.Add(new RenderedLine(target.Key, target.Text, GetSlotStyle(enteringSlot, layout)));
                }
            }

            foreach (var start in startList.ToList())
            {
                if (!targetByKey.ContainsKey(start.Key))
                {
                    targetList.Add(new RenderedLine(start.Key, start.Text, GetSlotStyle(leavingSlot, layout)));
                }
            }

            animationStartLines = startList.ToArray();
            animationTargetLines = targetList.ToArray();
        }

        private RenderedLine[] GetInterpolatedRenderedLines(double progress)
        {
            var startByKey = BuildRenderedLineMap(animationStartLines);
            var targetByKey = BuildRenderedLineMap(animationTargetLines);
            var result = new List<RenderedLine>();

            foreach (var pair in targetByKey)
            {
                RenderedLine start;
                if (!startByKey.TryGetValue(pair.Key, out start))
                {
                    start = pair.Value;
                }

                result.Add(new RenderedLine(
                    pair.Key,
                    pair.Value.Text,
                    BlendStyles(start.Style, pair.Value.Style, progress)));
            }

            foreach (var pair in startByKey)
            {
                if (!targetByKey.ContainsKey(pair.Key))
                {
                    result.Add(pair.Value);
                }
            }

            return result.ToArray();
        }

        private static RenderedLine[] CreateRenderedLines(IEnumerable<VisualLine> lines, LayoutMetrics layout)
        {
            return lines
                .Where(line => !string.IsNullOrWhiteSpace(line.Text))
                .Select(line => new RenderedLine(line.Key, line.Text, GetSlotStyle(line.Slot, layout)))
                .ToArray();
        }

        private void DrawVisualLine(Graphics graphics, string text, LayoutMetrics layout, LineStyle style)
        {
            if (string.IsNullOrWhiteSpace(text) || style.Alpha <= 0.01)
            {
                return;
            }

            var rect = new RectangleF(layout.Padding, style.Top, layout.InnerWidth, Math.Max(1f, style.Height));
            if (rect.Bottom < -2f || rect.Top > Height + 2f)
            {
                return;
            }

            if (IsRestSymbol(text))
            {
                DrawMusicSymbol(graphics, rect, style.Color, style.Alpha);
                return;
            }

            var fontStyle = style.BoldWeight >= 0.5f ? FontStyle.Bold : FontStyle.Regular;
            var wraps = style.WrapWeight >= 0.45f && rect.Height >= 30f;
            using (var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = wraps ? StringTrimming.None : StringTrimming.EllipsisWord,
                FormatFlags = wraps ? 0 : StringFormatFlags.NoWrap
            })
            {
                var minimumSize = Math.Min(style.FontSize, wraps ? 8f : 7f);
                var fittedSize = GetFittedFontSize(graphics, text, style.FontSize, minimumSize, fontStyle, rect, format);
                using (var font = new Font("Segoe UI", fittedSize, fontStyle))
                using (var brush = new SolidBrush(WithAlpha(style.Color, style.Alpha)))
                {
                    graphics.DrawString(text, font, brush, rect, format);
                }
            }
        }

        private void DrawPlaceholder(
            Graphics graphics,
            string text,
            LyricsVisualMode mode,
            double alpha,
            float offsetY,
            float padding,
            float innerWidth)
        {
            var rect = new RectangleF(padding, (Height * 0.25f) + offsetY, innerWidth, Height * 0.42f);
            if (mode == LyricsVisualMode.Loading)
            {
                DrawLoadingSpinner(graphics, rect, UIColors.TextMuted, alpha * 0.82);
                return;
            }

            if (IsRestSymbol(text))
            {
                DrawMusicSymbol(graphics, rect, UIColors.TextMuted, alpha * 0.72);
                return;
            }

            var fontSize = mode == LyricsVisualMode.Missing
                ? Math.Max(8f, Math.Min(16f, Height * 0.06f))
                : Math.Max(10f, Math.Min(28f, Height * 0.12f));
            var color = mode == LyricsVisualMode.Missing
                ? UIColors.TextMuted
                : Color.FromArgb(130, UIColors.TextMuted);

            using (var font = new Font("Segoe UI", fontSize, mode == LyricsVisualMode.Missing ? FontStyle.Regular : FontStyle.Bold))
            using (var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisWord
            })
            {
                DrawSingleLine(graphics, text, font, rect, format, color, mode == LyricsVisualMode.Missing ? alpha * 0.82 : alpha * 0.72);
            }
        }

        private static void DrawLoadingSpinner(Graphics graphics, RectangleF rect, Color color, double alpha)
        {
            if (alpha <= 0.01)
            {
                return;
            }

            var size = Math.Max(12f, Math.Min(28f, Math.Min(rect.Width, rect.Height) * 0.42f));
            var spinnerRect = new RectangleF(
                rect.Left + ((rect.Width - size) / 2f),
                rect.Top + ((rect.Height - size) / 2f),
                size,
                size);
            var angle = (float)((DateTime.UtcNow.TimeOfDay.TotalMilliseconds / 900.0 * 360.0) % 360.0);

            var previousSmoothing = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(WithAlpha(color, alpha), Math.Max(2f, size * 0.09f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                graphics.DrawArc(pen, spinnerRect, angle, 280f);
            }

            graphics.SmoothingMode = previousSmoothing;
        }

        private static void DrawMusicSymbol(Graphics graphics, RectangleF rect, Color color, double alpha)
        {
            if (alpha <= 0.01)
            {
                return;
            }

            var size = Math.Max(12f, Math.Min(26f, Math.Min(rect.Width, rect.Height) * 0.42f));
            var x = rect.Left + ((rect.Width - size) / 2f);
            var y = rect.Top + ((rect.Height - size) / 2f);
            var noteHead = new RectangleF(x + (size * 0.18f), y + (size * 0.62f), size * 0.34f, size * 0.22f);
            var stemX = x + (size * 0.48f);
            var stemTop = y + (size * 0.18f);
            var stemBottom = y + (size * 0.68f);

            var previousSmoothing = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(WithAlpha(color, alpha)))
            using (var pen = new Pen(WithAlpha(color, alpha), Math.Max(1.6f, size * 0.08f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                graphics.FillEllipse(brush, noteHead);
                graphics.DrawLine(pen, stemX, stemBottom, stemX, stemTop);
                graphics.DrawBezier(
                    pen,
                    stemX,
                    stemTop,
                    stemX + (size * 0.23f),
                    stemTop + (size * 0.03f),
                    stemX + (size * 0.26f),
                    stemTop + (size * 0.25f),
                    stemX + (size * 0.1f),
                    stemTop + (size * 0.3f));
            }

            graphics.SmoothingMode = previousSmoothing;
        }

        private LayoutMetrics CreateLayout()
        {
            var padding = Height < 110 ? 6f : Width < 360 ? 8f : 12f;
            var verticalPadding = Height < 110 ? 2f : 4f;
            var top = verticalPadding;
            var visibleHeight = Math.Max(1f, Height - (verticalPadding * 2f));
            var rowHeight = visibleHeight / LineCount;
            var lyricFontSize = Math.Max(8f, Math.Min(24f, rowHeight * 0.48f));
            return new LayoutMetrics
            {
                Padding = padding,
                InnerWidth = Math.Max(1f, Width - (padding * 2f)),
                PreviousTop = top,
                PreviousHeight = rowHeight,
                CurrentTop = top + (rowHeight * CurrentLineSlot),
                CurrentHeight = rowHeight,
                NextTop = top + (rowHeight * 3f),
                NextHeight = rowHeight,
                UpcomingTop = top + (rowHeight * 4f),
                UpcomingRowHeight = rowHeight,
                MainFontSize = lyricFontSize,
                SecondaryFontSize = lyricFontSize,
                DistantFontSize = lyricFontSize
            };
        }

        private static LineStyle GetSlotStyle(int slot, LayoutMetrics layout)
        {
            var rowHeight = layout.PreviousHeight;
            switch (slot)
            {
                case TopHiddenSlot:
                    return new LineStyle
                    {
                        Top = layout.PreviousTop - rowHeight - 12f,
                        Height = rowHeight,
                        FontSize = layout.MainFontSize,
                        Color = UIColors.TextMuted,
                        Alpha = 0.0,
                        BoldWeight = 1f,
                        WrapWeight = 1f
                    };
                case 0:
                    return new LineStyle
                    {
                        Top = layout.PreviousTop,
                        Height = rowHeight,
                        FontSize = layout.MainFontSize,
                        Color = UIColors.TextMuted,
                        Alpha = 0.34,
                        BoldWeight = 1f,
                        WrapWeight = 1f
                    };
                case 1:
                    return new LineStyle
                    {
                        Top = layout.PreviousTop + rowHeight,
                        Height = rowHeight,
                        FontSize = layout.MainFontSize,
                        Color = UIColors.TextSecondary,
                        Alpha = 0.68,
                        BoldWeight = 1f,
                        WrapWeight = 1f
                    };
                case 2:
                    return new LineStyle
                    {
                        Top = layout.CurrentTop,
                        Height = rowHeight,
                        FontSize = layout.MainFontSize,
                        Color = UIColors.TextPrimary,
                        Alpha = 1.0,
                        BoldWeight = 1f,
                        WrapWeight = 1f
                    };
                case 3:
                    return new LineStyle
                    {
                        Top = layout.NextTop,
                        Height = rowHeight,
                        FontSize = layout.MainFontSize,
                        Color = UIColors.TextSecondary,
                        Alpha = 0.82,
                        BoldWeight = 1f,
                        WrapWeight = 1f
                    };
                case 4:
                    return new LineStyle
                    {
                        Top = layout.UpcomingTop,
                        Height = rowHeight,
                        FontSize = layout.MainFontSize,
                        Color = UIColors.TextMuted,
                        Alpha = 0.48,
                        BoldWeight = 1f,
                        WrapWeight = 1f
                    };
                default:
                    return new LineStyle
                    {
                        Top = layout.UpcomingTop + rowHeight + 12f,
                        Height = rowHeight,
                        FontSize = layout.MainFontSize,
                        Color = UIColors.TextMuted,
                        Alpha = 0.0,
                        BoldWeight = 1f,
                        WrapWeight = 1f
                    };
            }
        }

        private static string[] BuildLines(LyricsDisplayState state, out LyricsVisualMode mode)
        {
            var lines = EmptyLines();
            mode = LyricsVisualMode.Normal;

            if (state == null || state.Track == null || state.Track.IsEmpty)
            {
                mode = LyricsVisualMode.Placeholder;
                lines[CurrentLineSlot] = RestSymbol;
                return lines;
            }

            if (!state.HasLyrics)
            {
                if (state.StatusKind == LyricsStatusKind.Offline)
                {
                    mode = LyricsVisualMode.Missing;
                    lines[CurrentLineSlot] = "Currently offline";
                    return lines;
                }

                if (state.StatusKind == LyricsStatusKind.SearchTakingLong)
                {
                    mode = LyricsVisualMode.Missing;
                    lines[CurrentLineSlot] = "Lyrics probably not found";
                    return lines;
                }

                if (state.StatusKind == LyricsStatusKind.VersionMismatch)
                {
                    mode = LyricsVisualMode.Missing;
                    lines[CurrentLineSlot] = "Lyrics version mismatch";
                    return lines;
                }

                mode = state.StatusKind == LyricsStatusKind.Searching
                    ? LyricsVisualMode.Loading
                    : LyricsVisualMode.Missing;
                lines[CurrentLineSlot] = mode == LyricsVisualMode.Loading ? string.Empty : "No lyrics found";
                return lines;
            }

            var previous = state.PreviousLines ?? new List<string>();
            if (previous.Count >= 2)
            {
                lines[0] = FormatLyricLine(previous[previous.Count - 2]);
                lines[1] = FormatLyricLine(previous[previous.Count - 1]);
            }
            else if (previous.Count == 1)
            {
                lines[1] = FormatLyricLine(previous[0]);
            }
            else if (state.CurrentLineIndex > 0)
            {
                lines[1] = FormatLyricLine(state.PreviousLine);
            }

            lines[CurrentLineSlot] = FormatLyricLine(state.CurrentLine);

            if (state.IsAfterLastLine)
            {
                return lines;
            }

            var upcoming = state.UpcomingLines ?? Enumerable.Empty<string>().ToList();
            for (var index = 0; index < 2; index++)
            {
                if (index < upcoming.Count)
                {
                    lines[index + 3] = FormatLyricLine(upcoming[index]);
                }
            }

            return lines;
        }

        private static VisualLine[] BuildVisualLines(LyricsDisplayState state, string[] lines, LyricsVisualMode mode)
        {
            if (mode != LyricsVisualMode.Normal || state == null || !state.HasLyrics)
            {
                return new VisualLine[0];
            }

            var result = new List<VisualLine>();
            var currentIndex = state.CurrentLineIndex;
            if (!string.IsNullOrWhiteSpace(lines[0]))
            {
                result.Add(new VisualLine("line:" + (currentIndex - 2), lines[0], 0));
            }

            if (!string.IsNullOrWhiteSpace(lines[1]))
            {
                var key = currentIndex >= 0 ? "line:" + (currentIndex - 1) : "rest:previous";
                result.Add(new VisualLine(key, lines[1], 1));
            }

            if (!string.IsNullOrWhiteSpace(lines[CurrentLineSlot]))
            {
                var key = currentIndex >= 0 ? "line:" + currentIndex : "line:-1";
                result.Add(new VisualLine(key, lines[CurrentLineSlot], CurrentLineSlot));
            }

            var firstUpcomingIndex = currentIndex >= 0 ? currentIndex + 1 : 0;
            for (var slot = 3; slot < LineCount; slot++)
            {
                if (string.IsNullOrWhiteSpace(lines[slot]))
                {
                    continue;
                }

                var key = "line:" + (firstUpcomingIndex + slot - 3);
                result.Add(new VisualLine(key, lines[slot], slot));
            }

            return result.ToArray();
        }

        private static Dictionary<string, VisualLine> BuildLineMap(IEnumerable<VisualLine> lines)
        {
            var result = new Dictionary<string, VisualLine>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line.Text) && !result.ContainsKey(line.Key))
                {
                    result.Add(line.Key, line);
                }
            }

            return result;
        }

        private static Dictionary<string, RenderedLine> BuildRenderedLineMap(IEnumerable<RenderedLine> lines)
        {
            var result = new Dictionary<string, RenderedLine>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line.Text) && !result.ContainsKey(line.Key))
                {
                    result.Add(line.Key, line);
                }
            }

            return result;
        }

        private static void DrawSingleLine(
            Graphics graphics,
            string text,
            Font font,
            RectangleF rect,
            StringFormat format,
            Color color,
            double alpha)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            using (var brush = new SolidBrush(WithAlpha(color, alpha)))
            {
                graphics.DrawString(text, font, brush, rect, format);
            }
        }

        private static float GetFittedFontSize(
            Graphics graphics,
            string text,
            float desiredSize,
            float minimumSize,
            FontStyle style,
            RectangleF rect,
            StringFormat format)
        {
            var size = desiredSize;
            while (size > minimumSize)
            {
                using (var testFont = new Font("Segoe UI", size, style))
                {
                    var measured = graphics.MeasureString(text, testFont, rect.Size, format);
                    if (measured.Height <= rect.Height && measured.Width <= rect.Width + 2f)
                    {
                        return size;
                    }
                }

                size -= 1f;
            }

            return minimumSize;
        }

        private static LineStyle BlendStyles(LineStyle from, LineStyle to, double progress)
        {
            return new LineStyle
            {
                Top = Lerp(from.Top, to.Top, progress),
                Height = Lerp(from.Height, to.Height, progress),
                FontSize = Lerp(from.FontSize, to.FontSize, progress),
                Color = BlendColor(from.Color, to.Color, progress),
                Alpha = Lerp(from.Alpha, to.Alpha, progress),
                BoldWeight = Lerp(from.BoldWeight, to.BoldWeight, progress),
                WrapWeight = Lerp(from.WrapWeight, to.WrapWeight, progress)
            };
        }

        private static double Ease(double progress)
        {
            progress = Math.Max(0.0, Math.Min(1.0, progress));
            return progress < 0.5
                ? 4.0 * progress * progress * progress
                : 1.0 - Math.Pow(-2.0 * progress + 2.0, 3.0) / 2.0;
        }

        private static float Lerp(float from, float to, double progress)
        {
            return (float)(from + ((to - from) * progress));
        }

        private static double Lerp(double from, double to, double progress)
        {
            return from + ((to - from) * progress);
        }

        private static Color BlendColor(Color from, Color to, double progress)
        {
            return Color.FromArgb(
                (int)Math.Round(Lerp(from.R, to.R, progress)),
                (int)Math.Round(Lerp(from.G, to.G, progress)),
                (int)Math.Round(Lerp(from.B, to.B, progress)));
        }

        private static string FormatLyricLine(string line)
        {
            var sanitized = LyricTextSanitizer.Sanitize(line);
            return string.IsNullOrWhiteSpace(sanitized) ? RestSymbol : sanitized;
        }

        private static bool IsRestSymbol(string text)
        {
            return string.Equals(text, RestSymbol, StringComparison.Ordinal);
        }

        private static string[] EmptyLines()
        {
            return new string[LineCount];
        }

        private static bool LinesEqual(string[] left, string[] right)
        {
            for (var index = 0; index < LineCount; index++)
            {
                if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool VisualLinesEqual(VisualLine[] left, VisualLine[] right)
        {
            if (left.Length != right.Length)
            {
                return false;
            }

            for (var index = 0; index < left.Length; index++)
            {
                if (!string.Equals(left[index].Key, right[index].Key, StringComparison.Ordinal) ||
                    !string.Equals(left[index].Text, right[index].Text, StringComparison.Ordinal) ||
                    left[index].Slot != right[index].Slot)
                {
                    return false;
                }
            }

            return true;
        }

        private static Color WithAlpha(Color color, double alpha)
        {
            return Color.FromArgb((int)(Math.Max(0.0, Math.Min(1.0, alpha)) * 255), color);
        }

        private enum LyricsVisualMode
        {
            Normal,
            Loading,
            Placeholder,
            Missing
        }

        private enum LyricsAnimationKind
        {
            Fade,
            ScrollForward,
            ScrollBackward
        }

        private sealed class VisualLine
        {
            public VisualLine(string key, string text, int slot)
            {
                Key = key ?? string.Empty;
                Text = text ?? string.Empty;
                Slot = slot;
            }

            public string Key { get; private set; }

            public string Text { get; private set; }

            public int Slot { get; private set; }
        }

        private sealed class RenderedLine
        {
            public RenderedLine(string key, string text, LineStyle style)
            {
                Key = key ?? string.Empty;
                Text = text ?? string.Empty;
                Style = style;
            }

            public string Key { get; private set; }

            public string Text { get; private set; }

            public LineStyle Style { get; private set; }
        }

        private struct LayoutMetrics
        {
            public float Padding;
            public float InnerWidth;
            public float PreviousTop;
            public float PreviousHeight;
            public float CurrentTop;
            public float CurrentHeight;
            public float NextTop;
            public float NextHeight;
            public float UpcomingTop;
            public float UpcomingRowHeight;
            public float MainFontSize;
            public float SecondaryFontSize;
            public float DistantFontSize;
        }

        private struct LineStyle
        {
            public float Top;
            public float Height;
            public float FontSize;
            public Color Color;
            public double Alpha;
            public float BoldWeight;
            public float WrapWeight;
        }
    }
}
