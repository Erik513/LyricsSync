using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using CustomWFUI.Factories;
using CustomWFUI.Forms;
using CustomWFUI.Styles;
using LyricsSync.Application.Abstractions;
using LyricsSync.Application.Models;
using LyricsSync.Application.Services;
using LyricsSync.Data;
using LyricsSync.Data.Cache;
using LyricsSync.Data.Lrclib;
using LyricsSync.VirtualDJ;

namespace LyricsSync.WinForms
{
    internal sealed class MainForm : StyledForm
    {
        private const int MaxOverallStatusDisplayLength = 120;

        private readonly VirtualDjPlaybackStateProvider playbackStateProvider;
        private readonly MultiDeckSyncEngine syncEngine;
        private readonly Dictionary<int, DeckLyricsPanel> deckPanels;
        private readonly DjDeckDisplayController deckDisplayController;
        private readonly DeckPlaybackDisplayStabilizer playbackDisplayStabilizer;
        private readonly AppSettings appSettings;

        private TableLayoutPanel decksLayout;
        private Label statusLabel;
        private Button settingsButton;
        private Image settingsButtonImage;
        private MultiDeckLyricsDisplayState currentDisplayState;
        private List<int> displayedDecks;
        private int knownDeckCount;
        private int displayedColumnCount;

        public MainForm()
            : base(new StyledFormOptions
            {
                Type = StyledFormType.Standard,
                Borderless = true,
                Resizable = true,
                Title = "LyricsSync",
                Icon = UiIconFactory.CreateAppLogo(30),
                WindowIcon = System.Drawing.Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath),
                TitleTextAlign = ContentAlignment.MiddleLeft,
                ShowMinimizeButton = true,
                ShowMaximizeButton = true,
                ShowCloseButton = true,
                AllowWindowSnapAndMaximize = true
            })
        {
            appSettings = AppSettings.Load();
            playbackStateProvider = new VirtualDjPlaybackStateProvider();
            syncEngine = CreateSyncEngine(playbackStateProvider);
            syncEngine.StateChanged += SyncEngineOnStateChanged;
            syncEngine.Faulted += SyncEngineOnFaulted;
            deckPanels = new Dictionary<int, DeckLyricsPanel>();
            deckDisplayController = new DjDeckDisplayController();
            playbackDisplayStabilizer = new DeckPlaybackDisplayStabilizer();
            displayedDecks = new List<int>();

            InitializeComponent();
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            await syncEngine.StartAsync().ConfigureAwait(true);
            CheckForUpdatesOnStartupAsync();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            syncEngine.StopAsync().GetAwaiter().GetResult();
            syncEngine.Dispose();
            if (settingsButton != null)
            {
                settingsButton.Click -= SettingsButtonOnClick;
            }

            if (settingsButtonImage != null)
            {
                if (settingsButton != null)
                {
                    settingsButton.Image = null;
                }

                settingsButtonImage.Dispose();
                settingsButtonImage = null;
            }

            base.OnFormClosing(e);
        }

        private static MultiDeckSyncEngine CreateSyncEngine(IPlaybackSnapshotProvider playbackProvider)
        {
            ILyricsProvider lyricsProvider = new CachedLyricsProvider(
                new FileLyricsCache(AppSettings.GetLyricsCachePath()),
                new CompositeLyricsProvider(
                    new EmbeddedAudioLyricsProvider(),
                    new LocalFileLyricsProvider(),
                    new LrclibLyricsProvider()));

            var engine = new MultiDeckSyncEngine(
                playbackProvider,
                lyricsProvider,
                new LrcParser(),
                new LyricsMatcher());

            engine.LyricsRetryDelay = TimeSpan.FromSeconds(5);
            engine.MaxLyricsRetryAttempts = 1;
            engine.SlowLyricsSearchNoticeDelay = TimeSpan.FromSeconds(15);
            engine.LyricsSearchHardLimit = TimeSpan.FromSeconds(20);
            engine.LyricsOffset = TimeSpan.FromMilliseconds(500);
            return engine;
        }

        private void InitializeComponent()
        {
            Text = "LyricsSync";
            MinimumSize = new Size(760, 440);
            Size = new Size(1220, 740);
            BackColor = UIColors.BackgroundDark;
            ContentPanel.BackColor = UIColors.BackgroundDark;
            TopMost = appSettings.TopMost;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(10),
                BackColor = UIColors.BackgroundDark
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var headerPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = new Padding(0)
            };
            headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            headerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            headerPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Text = playbackStateProvider.IsAvailable
                    ? "VirtualDJ found - waiting for Live Bridge"
                    : "VirtualDJ not found",
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                ForeColor = UIColors.TextSecondary,
                BackColor = Color.Transparent
            };

            settingsButtonImage = UiIconFactory.CreateSettingsIcon(13, UIColors.TextPrimary);
            settingsButton = UIButtonFactory.CreateStandard(string.Empty, "Open settings", new Size(32, 26), true);
            settingsButton.AutoSize = false;
            settingsButton.Image = settingsButtonImage;
            settingsButton.ImageAlign = ContentAlignment.MiddleCenter;
            settingsButton.TextAlign = ContentAlignment.MiddleCenter;
            settingsButton.TextImageRelation = TextImageRelation.Overlay;
            settingsButton.Dock = DockStyle.Right;
            settingsButton.Margin = new Padding(6, 3, 0, 3);
            settingsButton.Padding = new Padding(0);
            settingsButton.UseMnemonic = false;
            settingsButton.Cursor = Cursors.Hand;
            settingsButton.Click += SettingsButtonOnClick;

            decksLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            };

            headerPanel.Controls.Add(statusLabel, 0, 0);
            headerPanel.Controls.Add(settingsButton, 1, 0);

            root.Controls.Add(headerPanel, 0, 0);
            root.Controls.Add(decksLayout, 0, 1);
            ContentPanel.Controls.Add(root);

            knownDeckCount = Math.Max(1, playbackStateProvider.DefaultDeckCount);
            EnsureDeckPanels(knownDeckCount);
            EnsureDeckLayout(DjDeckDisplayController.AllDecks(knownDeckCount), knownDeckCount);
            ApplySettings();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (decksLayout != null && displayedDecks.Count > 0)
            {
                EnsureDeckLayout(displayedDecks, knownDeckCount);
            }
        }

        private void SyncEngineOnStateChanged(object sender, MultiDeckLyricsDisplayState state)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => UpdateDisplay(state)));
                return;
            }

            UpdateDisplay(state);
        }

        private void SyncEngineOnFaulted(object sender, Exception exception)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => statusLabel.Text = LimitSingleLine(TranslateStatusText(exception.Message), MaxOverallStatusDisplayLength)));
                return;
            }

            statusLabel.Text = LimitSingleLine(TranslateStatusText(exception.Message), MaxOverallStatusDisplayLength);
        }

        private async void CheckForUpdatesOnStartupAsync()
        {
            if (!GitHubUpdateChecker.IsConfigured)
            {
                return;
            }

            try
            {
                var result = await GitHubUpdateChecker.CheckAsync().ConfigureAwait(true);
                if (IsDisposed || result == null || !result.IsUpdateAvailable)
                {
                    return;
                }

                var dialogResult = CustomMessageBox.Show(
                    "LyricsSync " + result.LatestVersion + " is available.\r\nOpen the GitHub release page?",
                    "Update available",
                    CustomMessageBoxButtons.YesNo,
                    CustomMessageBoxIcon.Info,
                    this,
                    CustomMessageBoxSize.Small);

                if (dialogResult == DialogResult.Yes)
                {
                    GitHubUpdateChecker.OpenRelease(result);
                }
            }
            catch
            {
                // Update checks must never interrupt the live lyrics display.
            }
        }

        private void UpdateDisplay(MultiDeckLyricsDisplayState state)
        {
            if (state == null)
            {
                return;
            }

            var stableState = playbackDisplayStabilizer.Apply(state);
            currentDisplayState = stableState;
            var deckCount = Math.Max(1, stableState.DeckCount);
            EnsureDeckPanels(deckCount);

            foreach (var deckState in stableState.Decks ?? Enumerable.Empty<LyricsDisplayState>())
            {
                DeckLyricsPanel panel;
                if (deckPanels.TryGetValue(deckState.Deck, out panel))
                {
                    panel.UpdateState(deckState);
                }
            }

            EnsureDeckLayout(deckDisplayController.SelectVisibleDecks(stableState, appSettings.DjMode), deckCount);
            statusLabel.Text = LimitSingleLine(FormatOverallStatus(stableState), MaxOverallStatusDisplayLength);
        }

        private void DeckPanelOnRetryLyricsRequested(object sender, EventArgs e)
        {
            var panel = sender as DeckLyricsPanel;
            if (panel == null)
            {
                return;
            }

            if (!syncEngine.RestartLyricsSearch(panel.Deck))
            {
                statusLabel.Text = "No loaded track to search.";
            }
        }

        private void SettingsButtonOnClick(object sender, EventArgs e)
        {
            using (var form = new SettingsForm(appSettings, SaveAndApplySettings, ClearLyricsCache))
            {
                form.ShowDialog(this);
            }
        }

        private void SaveAndApplySettings()
        {
            try
            {
                appSettings.Save();
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            ApplySettings();
        }

        private void ApplySettings()
        {
            TopMost = appSettings.TopMost;
            foreach (var panel in deckPanels.Values)
            {
                panel.SetLyricsViewEnabled(appSettings.ShowLyricsView);
            }

            ApplyDeckDisplayMode();
        }

        private void ClearLyricsCache()
        {
            var cachePath = AppSettings.GetLyricsCachePath();
            if (Directory.Exists(cachePath))
            {
                Directory.Delete(cachePath, true);
            }

            statusLabel.Text = "Lyrics cache cleared.";
        }

        private void ApplyDeckDisplayMode()
        {
            var deckCount = Math.Max(1, knownDeckCount);
            if (currentDisplayState != null)
            {
                deckCount = Math.Max(1, currentDisplayState.DeckCount);
                EnsureDeckPanels(deckCount);
                EnsureDeckLayout(deckDisplayController.SelectVisibleDecks(currentDisplayState, appSettings.DjMode), deckCount);
                return;
            }

            EnsureDeckPanels(deckCount);
            EnsureDeckLayout(DjDeckDisplayController.AllDecks(deckCount), deckCount);
        }

        private void EnsureDeckPanels(int deckCount)
        {
            deckCount = Math.Max(1, Math.Min(8, deckCount));
            var obsoleteDecks = deckPanels.Keys
                .Where(deck => deck < 1 || deck > deckCount)
                .ToList();

            foreach (var deck in obsoleteDecks)
            {
                var panel = deckPanels[deck];
                panel.RetryLyricsRequested -= DeckPanelOnRetryLyricsRequested;
                decksLayout.Controls.Remove(panel);
                deckPanels.Remove(deck);
                panel.Dispose();
            }

            for (var deck = 1; deck <= deckCount; deck++)
            {
                if (deckPanels.ContainsKey(deck))
                {
                    continue;
                }

                var panel = new DeckLyricsPanel(deck);
                panel.SetLyricsViewEnabled(appSettings.ShowLyricsView);
                panel.RetryLyricsRequested += DeckPanelOnRetryLyricsRequested;
                deckPanels[deck] = panel;
            }

            knownDeckCount = deckCount;
        }

        private void EnsureDeckLayout(IEnumerable<int> visibleDecks, int deckCount)
        {
            deckCount = Math.Max(1, Math.Min(8, deckCount));
            EnsureDeckPanels(deckCount);

            var normalizedDecks = NormalizeVisibleDecks(visibleDecks, deckCount);
            var columnCount = GetColumnCount(normalizedDecks.Count, decksLayout == null ? Size.Empty : decksLayout.ClientSize);
            if (displayedColumnCount == columnCount && DeckListsEqual(displayedDecks, normalizedDecks))
            {
                return;
            }

            decksLayout.SuspendLayout();
            decksLayout.Controls.Clear();
            decksLayout.ColumnStyles.Clear();
            decksLayout.RowStyles.Clear();
            decksLayout.ColumnCount = columnCount;
            decksLayout.RowCount = (int)Math.Ceiling(normalizedDecks.Count / (double)decksLayout.ColumnCount);

            for (var column = 0; column < decksLayout.ColumnCount; column++)
            {
                decksLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / decksLayout.ColumnCount));
            }

            for (var row = 0; row < decksLayout.RowCount; row++)
            {
                decksLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / decksLayout.RowCount));
            }

            for (var index = 0; index < normalizedDecks.Count; index++)
            {
                var deck = normalizedDecks[index];
                var panel = deckPanels[deck];
                panel.Visible = true;
                decksLayout.Controls.Add(panel, index % decksLayout.ColumnCount, index / decksLayout.ColumnCount);
            }

            displayedDecks = normalizedDecks;
            displayedColumnCount = columnCount;
            decksLayout.ResumeLayout(true);
        }

        private static List<int> NormalizeVisibleDecks(IEnumerable<int> visibleDecks, int deckCount)
        {
            var result = (visibleDecks ?? Enumerable.Empty<int>())
                .Where(deck => deck >= 1 && deck <= deckCount)
                .Distinct()
                .OrderBy(deck => deck)
                .ToList();

            return result.Count > 0
                ? result
                : DjDeckDisplayController.AllDecks(deckCount).ToList();
        }

        private static bool DeckListsEqual(IList<int> first, IList<int> second)
        {
            if (first == null || second == null || first.Count != second.Count)
            {
                return false;
            }

            for (var index = 0; index < first.Count; index++)
            {
                if (first[index] != second[index])
                {
                    return false;
                }
            }

            return true;
        }

        private static int GetColumnCount(int deckCount, Size availableSize)
        {
            if (deckCount <= 1)
            {
                return 1;
            }

            if (deckCount <= 4 && availableSize.Width >= deckCount * 250 && availableSize.Height < 620)
            {
                return deckCount;
            }

            if (deckCount == 3 && availableSize.Width >= 900)
            {
                return 3;
            }

            if (deckCount <= 4)
            {
                return 2;
            }

            return 3;
        }

        private static string FormatOverallStatus(MultiDeckLyricsDisplayState state)
        {
            var source = string.IsNullOrWhiteSpace(state.Status) ? "VirtualDJ" : TranslateStatusText(state.Status);
            var playingDecks = (state.Decks ?? Enumerable.Empty<LyricsDisplayState>())
                .Where(deck => deck.IsPlaying)
                .Select(deck => "Deck " + deck.Deck)
                .ToList();
            var playing = playingDecks.Count == 0
                ? "No deck playing"
                : "Playing: " + string.Join(", ", playingDecks);

            return source + " | " + state.DeckCount + " Deck(s) | " + playing;
        }

        private static string TranslateStatusText(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            return TrackStatusClassifier.IsFileNotFoundText(value)
                ? "File not found"
                : value;
        }

        private static string LimitSingleLine(string value, int maxLength)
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

            if (normalized.Length <= maxLength)
            {
                return normalized;
            }

            return normalized.Substring(0, Math.Max(0, maxLength - 1)).TrimEnd() + "...";
        }
    }
}
