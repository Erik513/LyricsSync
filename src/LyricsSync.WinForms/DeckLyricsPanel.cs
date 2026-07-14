using System;
using System.Drawing;
using System.Windows.Forms;
using CustomWFUI.Factories;
using CustomWFUI.Styles;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;

namespace LyricsSync.WinForms
{
    internal sealed class DeckLyricsPanel : UserControl
    {
        private const int MaxStatusDisplayLength = 70;

        private readonly int deck;
        private readonly Panel headerPanel;
        private readonly Panel footerPanel;
        private readonly CoverImageControl coverBox;
        private readonly Panel coverFrame;
        private readonly Label deckLabel;
        private readonly MarqueeLabel titleLabel;
        private readonly MarqueeLabel artistLabel;
        private readonly Label yearLabel;
        private readonly Label timeLabel;
        private readonly Label statusLabel;
        private readonly Button retryButton;
        private readonly Image retryEnabledImage;
        private readonly Image retryDisabledImage;
        private readonly AnimatedLyricsControl lyricsControl;
        private readonly Panel songViewPanel;
        private readonly Panel songCoverFrame;
        private readonly CoverImageControl songCoverBox;
        private readonly Label songDeckLabel;
        private readonly Label songYearLabel;
        private readonly MarqueeLabel songTitleLabel;
        private readonly MarqueeLabel songArtistLabel;
        private Color borderColor;
        private string currentCoverKey;
        private string currentSongCoverKey;
        private LyricsDisplayState currentState;
        private bool preferLyricsView;

        public event EventHandler RetryLyricsRequested;

        public int Deck
        {
            get { return deck; }
        }

        public DeckLyricsPanel(int deck)
        {
            this.deck = deck;
            borderColor = Color.FromArgb(54, 58, 70);
            currentCoverKey = null;
            currentSongCoverKey = null;
            preferLyricsView = true;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Fill;
            Margin = new Padding(5);
            Padding = new Padding(9, 7, 9, 7);
            BackColor = UIColors.BackgroundMedium;
            MinimumSize = new Size(180, 150);

            headerPanel = new Panel
            {
                BackColor = UIColors.BackgroundMedium
            };

            footerPanel = new Panel
            {
                BackColor = UIColors.BackgroundMedium
            };

            coverFrame = new Panel
            {
                BackColor = Color.FromArgb(24, 27, 34),
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            coverBox = new CoverImageControl
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(24, 27, 34),
                Margin = new Padding(0),
                MinimumSize = Size.Empty
            };
            coverFrame.Controls.Add(coverBox);

            deckLabel = new Label
            {
                AutoSize = false,
                Text = "Deck " + deck,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = UIColors.TextMuted,
                BackColor = UIColors.BackgroundMedium,
                Padding = new Padding(0),
                UseMnemonic = false
            };

            titleLabel = new MarqueeLabel
            {
                Text = "No track loaded",
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UIColors.TextPrimary,
                BackColor = UIColors.BackgroundMedium,
                ScrollSpeed = 0.68f,
                EdgePause = TimeSpan.FromMilliseconds(2400)
            };

            artistLabel = new MarqueeLabel
            {
                Text = "VirtualDJ",
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UIColors.TextSecondary,
                BackColor = UIColors.BackgroundMedium,
                ScrollSpeed = 0.56f,
                EdgePause = TimeSpan.FromMilliseconds(2200)
            };

            yearLabel = new Label
            {
                AutoSize = false,
                Text = string.Empty,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UIColors.TextSecondary,
                BackColor = UIColors.BackgroundMedium,
                UseMnemonic = false
            };

            lyricsControl = new AnimatedLyricsControl
            {
                BackColor = UIColors.BackgroundMedium
            };

            songViewPanel = new Panel
            {
                BackColor = UIColors.BackgroundMedium,
                Visible = false
            };

            songCoverFrame = new Panel
            {
                BackColor = Color.FromArgb(24, 27, 34),
                Padding = new Padding(0),
                Margin = new Padding(0)
            };

            songCoverBox = new CoverImageControl
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(24, 27, 34),
                Margin = new Padding(0),
                MinimumSize = Size.Empty
            };
            songCoverFrame.Controls.Add(songCoverBox);

            songDeckLabel = new Label
            {
                AutoSize = false,
                Text = "Deck " + deck,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UIColors.TextMuted,
                BackColor = UIColors.BackgroundMedium,
                UseMnemonic = false
            };

            songYearLabel = new Label
            {
                AutoSize = false,
                Text = string.Empty,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = UIColors.TextSecondary,
                BackColor = UIColors.BackgroundMedium,
                UseMnemonic = false
            };

            songTitleLabel = new MarqueeLabel
            {
                Text = "No track loaded",
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = UIColors.TextPrimary,
                BackColor = UIColors.BackgroundMedium,
                ScrollSpeed = 0.62f,
                EdgePause = TimeSpan.FromMilliseconds(2400)
            };

            songArtistLabel = new MarqueeLabel
            {
                Text = "VirtualDJ",
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = UIColors.TextSecondary,
                BackColor = UIColors.BackgroundMedium,
                ScrollSpeed = 0.52f,
                EdgePause = TimeSpan.FromMilliseconds(2200)
            };

            songViewPanel.Controls.Add(songCoverFrame);
            songViewPanel.Controls.Add(songDeckLabel);
            songViewPanel.Controls.Add(songYearLabel);
            songViewPanel.Controls.Add(songTitleLabel);
            songViewPanel.Controls.Add(songArtistLabel);

            retryEnabledImage = CreateRetryIcon(18, UIColors.TextPrimary);
            retryDisabledImage = CreateRetryIcon(18, Color.FromArgb(72, 76, 86));

            retryButton = UIButtonFactory.CreateStandard(string.Empty, "Search lyrics again", new Size(26, 26), true);
            retryButton.AutoSize = false;
            retryButton.Text = string.Empty;
            retryButton.TextAlign = ContentAlignment.MiddleCenter;
            retryButton.Image = retryDisabledImage;
            retryButton.ImageAlign = ContentAlignment.MiddleCenter;
            retryButton.Margin = new Padding(0);
            retryButton.Padding = new Padding(0);
            retryButton.UseMnemonic = false;
            retryButton.Enabled = false;
            retryButton.Cursor = Cursors.Default;
            retryButton.Click += RetryButtonOnClick;

            statusLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Text = "Ready",
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = UIColors.TextMuted,
                BackColor = UIColors.BackgroundMedium,
                UseMnemonic = false
            };

            timeLabel = new Label
            {
                AutoSize = false,
                Text = "00:00",
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = UIColors.TextSecondary,
                BackColor = UIColors.BackgroundMedium,
                UseMnemonic = false
            };

            headerPanel.Controls.Add(coverFrame);
            headerPanel.Controls.Add(deckLabel);
            headerPanel.Controls.Add(titleLabel);
            headerPanel.Controls.Add(artistLabel);
            headerPanel.Controls.Add(yearLabel);
            footerPanel.Controls.Add(retryButton);
            footerPanel.Controls.Add(statusLabel);
            footerPanel.Controls.Add(timeLabel);

            Controls.Add(songViewPanel);
            Controls.Add(lyricsControl);
            Controls.Add(headerPanel);
            Controls.Add(footerPanel);

            ApplyResponsiveLayout();
        }

        public void UpdateState(LyricsDisplayState state)
        {
            if (state == null)
            {
                return;
            }

            currentState = state;
            var isFileNotFound = IsFileNotFoundState(state);

            titleLabel.Text = GetDisplayTitle(state, isFileNotFound);
            artistLabel.Text = GetDisplayArtist(state);
            yearLabel.Text = GetDisplayYear(state);
            deckLabel.Text = "Deck " + deck;
            timeLabel.Text = FormatPosition(state);
            statusLabel.Text = LimitSingleLine(TranslateVirtualDjText(FormatFooterStatus(state, isFileNotFound)), MaxStatusDisplayLength);
            statusLabel.ForeColor = GetFooterStatusColor(state, isFileNotFound);
            var canRetry = state.Track != null && !state.Track.IsEmpty && !state.IsSearching && !isFileNotFound;
            retryButton.Enabled = canRetry;
            retryButton.Cursor = canRetry ? Cursors.Hand : Cursors.Default;
            retryButton.Image = canRetry ? retryEnabledImage : retryDisabledImage;
            lyricsControl.SetState(state);
            UpdateCover(state.Track);
            UpdateSongView(state, isFileNotFound);
            UpdateContentView();

            var nextBorderColor = state.IsPlaying
                ? Color.FromArgb(58, 214, 136)
                : Color.FromArgb(54, 58, 70);

            if (nextBorderColor != borderColor)
            {
                borderColor = nextBorderColor;
                Invalidate();
            }
        }

        public void SetLyricsViewEnabled(bool enabled)
        {
            preferLyricsView = enabled;
            UpdateContentView();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                var image = coverBox.Image;
                coverBox.Image = null;
                if (image != null)
                {
                    image.Dispose();
                }

                var songImage = songCoverBox.Image;
                songCoverBox.Image = null;
                if (songImage != null)
                {
                    songImage.Dispose();
                }

                if (retryEnabledImage != null)
                {
                    retryEnabledImage.Dispose();
                }

                if (retryDisabledImage != null)
                {
                    retryDisabledImage.Dispose();
                }
            }

            base.Dispose(disposing);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            ApplyResponsiveLayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(borderColor, borderColor.G > 120 ? 3f : 1f))
            {
                var rect = ClientRectangle;
                rect.Width -= 1;
                rect.Height -= 1;
                e.Graphics.DrawRectangle(pen, rect);
            }
        }

        private void ApplyResponsiveLayout()
        {
            if (headerPanel == null || footerPanel == null || lyricsControl == null)
            {
                return;
            }

            var bounds = new Rectangle(
                Padding.Left,
                Padding.Top,
                Math.Max(1, ClientSize.Width - Padding.Horizontal),
                Math.Max(1, ClientSize.Height - Padding.Vertical));

            var compact = bounds.Height < 250;
            var tiny = bounds.Height < 180;
            var showSongView = ShouldShowSongView(currentState);
            var footerHeight = tiny ? 26 : compact ? 28 : 32;
            var headerHeight = showSongView ? 0 : tiny ? 56 : compact ? 76 : 96;
            var minLyricsHeight = tiny ? 34 : compact ? 54 : 82;

            if (!showSongView && headerHeight + footerHeight + minLyricsHeight > bounds.Height)
            {
                headerHeight = Math.Max(42, bounds.Height - footerHeight - minLyricsHeight);
            }

            if (!showSongView && headerHeight + footerHeight > bounds.Height - 18)
            {
                footerHeight = Math.Max(22, Math.Min(footerHeight, bounds.Height / 5));
                headerHeight = Math.Max(38, bounds.Height - footerHeight - 18);
            }

            var headerBounds = new Rectangle(bounds.Left, bounds.Top, bounds.Width, Math.Max(1, headerHeight));
            var footerBounds = new Rectangle(bounds.Left, bounds.Bottom - footerHeight, bounds.Width, Math.Max(1, footerHeight));
            var lyricsTop = showSongView ? bounds.Top : headerBounds.Bottom + 2;
            var lyricsBottom = footerBounds.Top - 2;
            var lyricsBounds = new Rectangle(
                bounds.Left,
                lyricsTop,
                bounds.Width,
                Math.Max(1, lyricsBottom - lyricsTop));

            headerPanel.Bounds = headerBounds;
            footerPanel.Bounds = footerBounds;
            lyricsControl.Bounds = lyricsBounds;
            songViewPanel.Bounds = lyricsBounds;

            LayoutHeader(headerBounds.Size, tiny, compact);
            LayoutSongView(lyricsBounds.Size, tiny, compact);
            LayoutFooter(footerBounds.Size, tiny);
        }

        private void LayoutHeader(Size size, bool tiny, bool compact)
        {
            var labelHeight = tiny ? 14 : compact ? 17 : 20;
            var coverSize = Clamp(
                size.Height - labelHeight - 2,
                tiny ? 34 : 44,
                Math.Min(78, Math.Max(34, size.Width / 4)));

            coverFrame.Bounds = new Rectangle(0, 0, coverSize, coverSize);
            deckLabel.Bounds = new Rectangle(0, coverSize + 1, coverSize, labelHeight);

            var textLeft = coverSize + (tiny ? 7 : 11);
            var textWidth = Math.Max(1, size.Width - textLeft);
            var titleHeight = tiny ? 24 : compact ? 30 : 36;
            var artistHeight = tiny ? 15 : compact ? 18 : 21;
            var yearHeight = tiny ? 15 : compact ? 18 : 20;

            titleLabel.Bounds = new Rectangle(textLeft, 0, textWidth, titleHeight);
            artistLabel.Bounds = new Rectangle(textLeft, titleHeight, textWidth, artistHeight);
            yearLabel.Bounds = new Rectangle(textLeft, titleHeight + artistHeight, textWidth, yearHeight);

            SetLabelFont(titleLabel, tiny ? 10.25f : compact ? 12f : 13.5f, FontStyle.Bold);
            SetLabelFont(artistLabel, tiny ? 8f : compact ? 9f : 10f, FontStyle.Regular);
            SetLabelFont(yearLabel, tiny ? 8.1f : compact ? 9f : 9.75f, FontStyle.Bold);
            SetLabelFont(deckLabel, tiny ? 6.75f : compact ? 7.1f : 7.5f, FontStyle.Bold);
        }

        private void LayoutFooter(Size size, bool tiny)
        {
            var buttonSize = Clamp(size.Height - 4, 20, 26);
            retryButton.Bounds = new Rectangle(0, Math.Max(0, (size.Height - buttonSize) / 2), buttonSize, buttonSize);

            var timeWidth = Math.Min(112, Math.Max(tiny ? 76 : 92, size.Width / 3));
            var timeLeft = Math.Max(0, size.Width - timeWidth);
            var statusLeft = buttonSize + 8;
            var statusRight = Math.Max(statusLeft + 1, timeLeft - 6);
            statusLabel.Bounds = new Rectangle(statusLeft, 0, Math.Max(1, statusRight - statusLeft), size.Height);
            timeLabel.Bounds = new Rectangle(timeLeft, 0, timeWidth, size.Height);

            SetLabelFont(statusLabel, tiny ? 7.5f : 8.25f, FontStyle.Regular);
            SetLabelFont(timeLabel, tiny ? 8.75f : 10f, FontStyle.Bold);
        }

        private void LayoutSongView(Size size, bool tiny, bool compact)
        {
            if (songViewPanel == null)
            {
                return;
            }

            const float songInfoTargetRatio = 0.66f;

            var padding = tiny ? 5 : compact ? 8 : 12;
            var deckHeight = tiny ? 14 : compact ? 16 : 18;
            var availableHeight = Math.Max(1, size.Height - (padding * 2));
            var targetBlockHeight = Clamp(
                (int)Math.Round(size.Height * songInfoTargetRatio),
                tiny ? 78 : compact ? 116 : 154,
                availableHeight);

            var gap = Clamp(
                (int)Math.Round(targetBlockHeight * 0.027f),
                tiny ? 3 : compact ? 5 : 6,
                tiny ? 6 : compact ? 9 : 12);
            var yearHeight = Clamp(
                (int)Math.Round(targetBlockHeight * 0.075f),
                tiny ? 15 : compact ? 18 : 21,
                tiny ? 19 : compact ? 27 : 34);
            var titleHeight = Clamp(
                (int)Math.Round(targetBlockHeight * 0.11f),
                tiny ? 21 : compact ? 25 : 30,
                tiny ? 28 : compact ? 39 : 50);
            var artistHeight = Clamp(
                (int)Math.Round(targetBlockHeight * 0.085f),
                tiny ? 17 : compact ? 20 : 23,
                tiny ? 23 : compact ? 32 : 40);

            songDeckLabel.Bounds = new Rectangle(
                padding,
                padding,
                Math.Min(110, Math.Max(1, size.Width / 3)),
                deckHeight);

            var maxCoverWidth = Math.Max(1, size.Width - (padding * 2));
            var coverSpaceInTarget = targetBlockHeight - yearHeight - titleHeight - artistHeight - (gap * 2);
            var minimumCoverSize = Math.Min(tiny ? 36 : compact ? 56 : 72, maxCoverWidth);
            var coverSize = Clamp(Math.Min(maxCoverWidth, Math.Max(1, coverSpaceInTarget)), minimumCoverSize, maxCoverWidth);

            var blockHeight = yearHeight + gap + coverSize + gap + titleHeight + artistHeight;
            if (blockHeight > availableHeight)
            {
                coverSize = Math.Max(1, availableHeight - yearHeight - titleHeight - artistHeight - (gap * 2));
                blockHeight = yearHeight + gap + coverSize + gap + titleHeight + artistHeight;
            }

            var blockTop = Math.Max(padding, (size.Height - blockHeight) / 2);

            var coverLeft = Math.Max(padding, (size.Width - coverSize) / 2);
            songYearLabel.Bounds = new Rectangle(
                padding,
                blockTop,
                Math.Max(1, size.Width - (padding * 2)),
                yearHeight);

            var coverTop = blockTop + yearHeight + gap;
            songCoverFrame.Bounds = new Rectangle(coverLeft, coverTop, coverSize, coverSize);

            var textTop = songCoverFrame.Bottom + gap;
            songTitleLabel.Bounds = new Rectangle(padding, textTop, Math.Max(1, size.Width - (padding * 2)), titleHeight);
            songArtistLabel.Bounds = new Rectangle(padding, textTop + titleHeight, Math.Max(1, size.Width - (padding * 2)), artistHeight);

            SetLabelFont(songDeckLabel, tiny ? 7.1f : compact ? 7.6f : 8.2f, FontStyle.Bold);
            SetLabelFont(songYearLabel, Clamp(yearHeight * 0.53f, tiny ? 8.5f : 9.4f, compact ? 13.5f : 17f), FontStyle.Bold);
            SetLabelFont(songTitleLabel, Clamp(titleHeight * 0.56f, tiny ? 10.25f : 11.5f, compact ? 17.5f : 24f), FontStyle.Bold);
            SetLabelFont(songArtistLabel, Clamp(artistHeight * 0.52f, tiny ? 8f : 9f, compact ? 13.5f : 18f), FontStyle.Regular);
        }

        private void RetryButtonOnClick(object sender, EventArgs e)
        {
            var handler = RetryLyricsRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void UpdateCover(TrackIdentity track)
        {
            var coverKey = GetCoverKey(track);
            if (coverBox.Image != null && string.Equals(currentCoverKey, coverKey, StringComparison.Ordinal))
            {
                return;
            }

            currentCoverKey = coverKey;
            var oldImage = coverBox.Image;
            coverBox.Image = CoverArtProvider.LoadForTrack(track, new Size(160, 160));
            if (oldImage != null)
            {
                oldImage.Dispose();
            }
        }

        private void UpdateSongView(LyricsDisplayState state, bool isFileNotFound)
        {
            if (state == null)
            {
                return;
            }

            songDeckLabel.Text = "Deck " + deck;
            songTitleLabel.Text = GetDisplayTitle(state, isFileNotFound);
            songArtistLabel.Text = GetDisplayArtist(state);
            songYearLabel.Text = GetDisplayYear(state);
            UpdateSongCover(state.Track);
        }

        private void UpdateSongCover(TrackIdentity track)
        {
            var coverKey = GetCoverKey(track);
            if (songCoverBox.Image != null && string.Equals(currentSongCoverKey, coverKey, StringComparison.Ordinal))
            {
                return;
            }

            currentSongCoverKey = coverKey;
            var oldImage = songCoverBox.Image;
            songCoverBox.Image = CoverArtProvider.LoadForTrack(track, new Size(420, 420));
            if (oldImage != null)
            {
                oldImage.Dispose();
            }
        }

        private void UpdateContentView()
        {
            var showSongView = ShouldShowSongView(currentState);
            var changed = songViewPanel.Visible != showSongView || headerPanel.Visible == showSongView;
            if (songViewPanel.Visible != showSongView)
            {
                songViewPanel.Visible = showSongView;
                lyricsControl.Visible = !showSongView;
            }

            headerPanel.Visible = !showSongView;

            if (showSongView)
            {
                songViewPanel.BringToFront();
                footerPanel.BringToFront();
            }
            else
            {
                lyricsControl.BringToFront();
                headerPanel.BringToFront();
                footerPanel.BringToFront();
            }

            if (changed)
            {
                ApplyResponsiveLayout();
            }
        }

        private bool ShouldShowSongView(LyricsDisplayState state)
        {
            if (state == null || state.Track == null || state.Track.IsEmpty)
            {
                return false;
            }

            if (!preferLyricsView)
            {
                return true;
            }

            if (state.HasLyrics)
            {
                return false;
            }

            return !state.IsSearching;
        }

        private static string GetCoverKey(TrackIdentity track)
        {
            if (track == null)
            {
                return string.Empty;
            }

            return (track.SourcePath ?? string.Empty) + "|" +
                   (track.Artist ?? string.Empty) + "|" +
                   (track.Title ?? string.Empty);
        }

        private static string EmptyToFallback(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }

        private static string GetDisplayTitle(LyricsDisplayState state, bool isFileNotFound)
        {
            if (state.Track == null || state.Track.IsEmpty)
            {
                return isFileNotFound ? "File not found" : "No track loaded";
            }

            return NormalizeSingleLine(TranslateVirtualDjText(EmptyToFallback(state.Track.Title, state.Track.DisplayName)));
        }

        private static string GetDisplayArtist(LyricsDisplayState state)
        {
            if (state.Track == null || state.Track.IsEmpty)
            {
                return "VirtualDJ";
            }

            return NormalizeSingleLine(TranslateVirtualDjText(EmptyToFallback(state.Track.Artist, "Unknown artist")));
        }

        private static string GetDisplayYear(LyricsDisplayState state)
        {
            if (state.Track == null || state.Track.IsEmpty)
            {
                return string.Empty;
            }

            if (state.Track.ReleaseYear.HasValue)
            {
                return state.Track.ReleaseYear.Value.ToString("0");
            }

            return string.Empty;
        }

        private static string LimitSingleLine(string value, int maxLength)
        {
            var normalized = NormalizeSingleLine(value);
            if (normalized.Length <= maxLength)
            {
                return normalized;
            }

            return normalized.Substring(0, Math.Max(0, maxLength - 1)).TrimEnd() + "...";
        }

        private static string NormalizeSingleLine(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var normalized = value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            while (normalized.IndexOf("  ", StringComparison.Ordinal) >= 0)
            {
                normalized = normalized.Replace("  ", " ");
            }

            return normalized;
        }

        private static string TranslateVirtualDjText(string value)
        {
            return TrackStatusClassifier.IsFileNotFoundText(value) ? "File not found" : value;
        }

        private static bool IsFileNotFoundState(LyricsDisplayState state)
        {
            if (state == null || state.Track == null)
            {
                return false;
            }

            return state.StatusKind == LyricsStatusKind.FileNotFound ||
                   TrackStatusClassifier.IsFileNotFound(state.Track) ||
                   TrackStatusClassifier.IsFileNotFoundText(state.Status);
        }

        private static string FormatPosition(LyricsDisplayState state)
        {
            if (state == null)
            {
                return "00:00 / --:--";
            }

            var position = FormatTimeValue(state.Position);
            var duration = state.Track != null && state.Track.DurationSeconds.HasValue && state.Track.DurationSeconds.Value > 0
                ? FormatTimeValue(TimeSpan.FromSeconds(state.Track.DurationSeconds.Value))
                : "--:--";

            return position + " / " + duration;
        }

        private static string FormatTimeValue(TimeSpan position)
        {
            return string.Format("{0:00}:{1:00}", (int)position.TotalMinutes, position.Seconds);
        }

        private static Bitmap CreateRetryIcon(int size, Color color)
        {
            var bitmap = new Bitmap(size, size);
            using (var graphics = Graphics.FromImage(bitmap))
            using (var brush = new SolidBrush(color))
            using (var font = new Font("Segoe MDL2 Assets", Math.Max(10f, size - 3f), FontStyle.Regular, GraphicsUnit.Pixel))
            using (var format = new StringFormat())
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.Clear(Color.Transparent);
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                graphics.DrawString("\uE72C", font, brush, new RectangleF(0, 0, size, size), format);
            }

            return bitmap;
        }

        private static string FormatFooterStatus(LyricsDisplayState state, bool isFileNotFound)
        {
            if (state == null || state.Track == null || state.Track.IsEmpty)
            {
                return isFileNotFound ? "File not found" : "No track";
            }

            if (isFileNotFound)
            {
                return "File not found";
            }

            if (state.IsSearching)
            {
                return "Searching";
            }

            if (state.StatusKind == LyricsStatusKind.Offline)
            {
                return "Offline";
            }

            if (state.StatusKind == LyricsStatusKind.Error ||
                state.StatusKind == LyricsStatusKind.ParseError)
            {
                return "Lyrics error";
            }

            if (state.StatusKind == LyricsStatusKind.VersionMismatch)
            {
                return "Version mismatch";
            }

            if (state.HasLyrics)
            {
                return "Synced";
            }

            if (state.StatusKind == LyricsStatusKind.SearchTakingLong ||
                state.StatusKind == LyricsStatusKind.NotFound)
            {
                return "No lyrics";
            }

            var status = state.Status ?? string.Empty;
            return string.IsNullOrWhiteSpace(status) ? "Ready" : status;
        }

        private static Color GetFooterStatusColor(LyricsDisplayState state, bool isFileNotFound)
        {
            if (isFileNotFound ||
                state != null &&
                (state.StatusKind == LyricsStatusKind.Error ||
                 state.StatusKind == LyricsStatusKind.ParseError))
            {
                return Color.FromArgb(232, 114, 103);
            }

            if (state != null && state.IsSearching)
            {
                return Color.FromArgb(214, 184, 98);
            }

            if (state != null &&
                state.StatusKind == LyricsStatusKind.VersionMismatch)
            {
                return Color.FromArgb(226, 153, 96);
            }

            if (state != null && state.HasLyrics)
            {
                return Color.FromArgb(102, 214, 153);
            }

            if (state != null &&
                state.StatusKind == LyricsStatusKind.Offline)
            {
                return Color.FromArgb(226, 153, 96);
            }

            return UIColors.TextMuted;
        }

        private static int Clamp(int value, int min, int max)
        {
            if (max < min)
            {
                max = min;
            }

            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (max < min)
            {
                max = min;
            }

            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }

        private static void SetLabelFont(Control label, float size, FontStyle style)
        {
            if (label == null ||
                label.Font != null &&
                Math.Abs(label.Font.Size - size) < 0.05f &&
                label.Font.Style == style)
            {
                return;
            }

            label.Font = new Font("Segoe UI", size, style);
        }
    }
}
