using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using CustomWFUI.Controls;
using CustomWFUI.Factories;
using CustomWFUI.Forms;
using CustomWFUI.Styles;
using LyricsSync.Application.Services;

namespace LyricsSync.WinForms
{
    internal sealed class SettingsForm : StyledForm
    {
        private readonly AppSettings settings;
        private readonly Action settingsChanged;
        private readonly Action clearCache;
        private readonly ToggleSwitch topMostToggle;
        private readonly ToggleSwitch lyricsToggle;
        private readonly ComboBox djModeComboBox;

        public SettingsForm(AppSettings settings, Action settingsChanged, Action clearCache)
            : base(new StyledFormOptions
            {
                Type = StyledFormType.Dialog,
                Borderless = true,
                Resizable = false,
                Title = "Settings",
                TitleTextAlign = ContentAlignment.MiddleLeft,
                ShowMinimizeButton = false,
                ShowMaximizeButton = false,
                ShowCloseButton = true,
                AllowWindowSnapAndMaximize = false
            })
        {
            this.settings = settings ?? new AppSettings();
            this.settingsChanged = settingsChanged;
            this.clearCache = clearCache;

            Text = "Settings";
            Size = new Size(520, 260);
            MinimumSize = Size;
            MaximumSize = Size;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UIColors.BackgroundDark;
            ContentPanel.BackColor = UIColors.BackgroundDark;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 1,
                Padding = new Padding(12),
                BackColor = UIColors.BackgroundDark
            };
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var table = UIStyledPropertyTableFactory.Create();
            table.Dock = DockStyle.Top;
            table.Height = 184;
            table.BackColor = Color.FromArgb(38, 38, 38);
            table.AddSection("App");

            topMostToggle = UIToggleSwitchFactory.CreateStandard(
                settings.TopMost,
                "On",
                "Off");
            topMostToggle.Anchor = AnchorStyles.Left;
            topMostToggle.CheckedChanged += SettingsControlOnChanged;

            lyricsToggle = UIToggleSwitchFactory.CreateStandard(
                settings.ShowLyricsView,
                "On",
                "Off");
            lyricsToggle.Anchor = AnchorStyles.Left;
            lyricsToggle.CheckedChanged += SettingsControlOnChanged;

            djModeComboBox = UIComboBoxFactory.CreateStandard(ComboBoxStyle.DropDownList);
            djModeComboBox.Dock = DockStyle.Fill;
            djModeComboBox.Items.Add(new ModeItem(DjDisplayMode.AllDecks, "All decks"));
            djModeComboBox.Items.Add(new ModeItem(DjDisplayMode.ActiveDecks, "Active decks"));
            djModeComboBox.Items.Add(new ModeItem(DjDisplayMode.SingleDeck, "Single deck"));
            SelectDjMode(settings.DjMode);
            djModeComboBox.SelectedIndexChanged += SettingsControlOnChanged;

            table.AddRow("Always on top", 38, topMostToggle);
            table.AddRow("Show lyrics", 38, lyricsToggle);
            table.AddRow("Deck mode", 38, djModeComboBox);

            var openCacheFolderButton = UIButtonFactory.CreateBrowseInFolder("Open lyrics cache folder", new Size(30, 24), true);
            openCacheFolderButton.AutoSize = false;
            openCacheFolderButton.Size = new Size(30, 24);
            openCacheFolderButton.Anchor = AnchorStyles.Left;
            openCacheFolderButton.Margin = new Padding(0);
            openCacheFolderButton.Padding = new Padding(0);
            openCacheFolderButton.Font = new Font("Segoe UI Emoji", 8f, FontStyle.Regular);
            openCacheFolderButton.TextAlign = ContentAlignment.MiddleCenter;
            openCacheFolderButton.Click += OpenCacheFolderButtonOnClick;

            var cacheButtonSpacer = new Panel
            {
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            var clearCacheButton = UIButtonFactory.CreateDanger("Clear", "Delete cached lyrics", new Size(68, 24), true);
            clearCacheButton.AutoSize = false;
            clearCacheButton.Size = new Size(68, 24);
            clearCacheButton.Anchor = AnchorStyles.Left;
            clearCacheButton.Margin = new Padding(0);
            clearCacheButton.Padding = new Padding(0);
            clearCacheButton.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            clearCacheButton.TextAlign = ContentAlignment.MiddleCenter;
            clearCacheButton.Click += ClearCacheButtonOnClick;
            table.AddRow(
                "Lyrics cache",
                38,
                UIColumn.Percent(cacheButtonSpacer, 100f),
                UIColumn.Absolute(openCacheFolderButton, 42),
                UIColumn.Absolute(clearCacheButton, 86));

            root.Controls.Add(table, 0, 0);
            ContentPanel.Controls.Add(root);
        }

        private void OpenCacheFolderButtonOnClick(object sender, EventArgs e)
        {
            try
            {
                var cachePath = AppSettings.GetLyricsCachePath();
                Directory.CreateDirectory(cachePath);
                Process.Start(new ProcessStartInfo
                {
                    FileName = cachePath,
                    UseShellExecute = true
                });
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is System.ComponentModel.Win32Exception)
            {
                CustomMessageBox.Show(
                    "The cache folder could not be opened.\r\n" + exception.Message,
                    "Cache folder",
                    CustomMessageBoxButtons.OK,
                    CustomMessageBoxIcon.Error,
                    this,
                    CustomMessageBoxSize.Medium);
            }
        }

        private void SettingsControlOnChanged(object sender, EventArgs e)
        {
            settings.TopMost = topMostToggle.Checked;
            settings.ShowLyricsView = lyricsToggle.Checked;

            var modeItem = djModeComboBox.SelectedItem as ModeItem;
            if (modeItem != null)
            {
                settings.DjMode = modeItem.Mode;
            }

            var handler = settingsChanged;
            if (handler != null)
            {
                handler();
            }
        }

        private void ClearCacheButtonOnClick(object sender, EventArgs e)
        {
            var result = CustomMessageBox.Show(
                "Delete all cached lyrics? The next search will download or read them again.",
                "Clear cache",
                CustomMessageBoxButtons.YesNo,
                CustomMessageBoxIcon.Warning,
                this,
                CustomMessageBoxSize.Small);

            if (result != DialogResult.Yes)
            {
                return;
            }

            try
            {
                var action = clearCache;
                if (action != null)
                {
                    action();
                }

                CustomMessageBox.Show(
                    "Lyrics cache cleared.",
                    "Cache cleared",
                    CustomMessageBoxButtons.OK,
                    CustomMessageBoxIcon.Success,
                    this,
                    CustomMessageBoxSize.Small);
            }
            catch (IOException exception)
            {
                ShowClearCacheError(exception);
            }
            catch (UnauthorizedAccessException exception)
            {
                ShowClearCacheError(exception);
            }
        }

        private void ShowClearCacheError(Exception exception)
        {
            CustomMessageBox.Show(
                "The cache could not be cleared.\r\n" + exception.Message,
                "Cache error",
                CustomMessageBoxButtons.OK,
                CustomMessageBoxIcon.Error,
                this,
                CustomMessageBoxSize.Medium);
        }

        private void SelectDjMode(DjDisplayMode mode)
        {
            for (var index = 0; index < djModeComboBox.Items.Count; index++)
            {
                var item = djModeComboBox.Items[index] as ModeItem;
                if (item != null && item.Mode == mode)
                {
                    djModeComboBox.SelectedIndex = index;
                    return;
                }
            }

            djModeComboBox.SelectedIndex = 0;
        }

        private sealed class ModeItem
        {
            public ModeItem(DjDisplayMode mode, string text)
            {
                Mode = mode;
                Text = text ?? string.Empty;
            }

            public DjDisplayMode Mode { get; private set; }

            private string Text { get; set; }

            public override string ToString()
            {
                return Text;
            }
        }
    }
}
