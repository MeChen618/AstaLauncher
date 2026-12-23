using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AstaPSLauncher.Models;
using AstaPSLauncher.Services;

namespace AstaPSLauncher.UI.Panels
{
    public class DownloadStartRequest
    {
        public string RegionMode { get; set; }
        public string CustomUrl { get; set; }
        public string TargetDirectory { get; set; }
        public bool AutoExtract { get; set; }
        public List<OfficialPackageFile> Packages { get; set; }
    }

    public class DownloadPanel : Grid
    {
        private readonly Window _ownerWindow;
        private readonly LauncherConfig _config;
        private readonly Action<DownloadStartRequest> _onStartDownload;
        private readonly Action _onSwitchToMatch;
        private readonly Action _onClose;
        private readonly Action<string, Brush> _notify;

        private readonly ComboBox _cmbSource;
        private readonly StackPanel _officialInfoPanel;
        private readonly StackPanel _customUrlPanel;
        private readonly TextBlock _lblOfficialVersion;
        private readonly TextBlock _lblOfficialDetail;
        private readonly ToggleSwitchControl _tglZhCn;
        private readonly ToggleSwitchControl _tglEnUs;
        private readonly ToggleSwitchControl _tglJaJp;
        private readonly ToggleSwitchControl _tglKoKr;
        private readonly TextBox _txtCustomUrl;
        private readonly TextBox _txtDir;
        private readonly ToggleSwitchControl _tglExtract;
        private readonly Button _btnStart;

        private OfficialGameManifest _currentManifest;
        private string _selectedRegionMode;
        private bool _initialized;

        public DownloadPanel(
            Window ownerWindow,
            LauncherConfig config,
            Action<DownloadStartRequest> onStartDownload,
            Action onSwitchToMatch,
            Action onClose,
            Action<string, Brush> notify)
        {
            _ownerWindow = ownerWindow;
            _config = config;
            _onStartDownload = onStartDownload;
            _onSwitchToMatch = onSwitchToMatch;
            _onClose = onClose;
            _notify = notify;

            Width = 700;
            Height = 548;
            Background = Brushes.Transparent;
            HoYoControls.ApplyDarkScrollBars(this);

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(62) });

            Border header = OverlayHost.CreatePanelHeader(
                Icons.Download,
                L10n.T("下载官方游戏资源", "Download Official Game Resources"),
                L10n.T("米哈游官方 7.3.0 Sophon 高速直链 · 边下边解压与 MD5 校验", "Official 7.3.0 Sophon High-Speed CDN · Direct Stream & MD5 Verify"),
                _onClose);
            Grid.SetRow(header, 0);
            Children.Add(header);

            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(22, 14, 18, 10)
            };
            StackPanel body = new StackPanel();

            Border tipBanner = new Border
            {
                Background = UiTheme.BrushFromHex("#12FFFFFF"),
                BorderBrush = UiTheme.BrushFromHex("#22FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12)
            };
            tipBanner.Child = new TextBlock
            {
                Text = L10n.T(
                    "如电脑中已有原神客户端，直接点左下角「选择已安装目录」即可免下载匹配，并自动启用对应内置 CN/OS 7.3.0 Astrolabe.dll 保护。",
                    "Already have Genshin Impact installed? Click 'Locate Installed Client' at bottom-left to match instantly with built-in CN/OS 7.3.0 Astrolabe.dll protection."),
                Foreground = UiTheme.TextSecondary,
                FontSize = 12.2,
                TextWrapping = TextWrapping.Wrap
            };
            body.Children.Add(tipBanner);

            StackPanel srcContent = new StackPanel();
            srcContent.Children.Add(new TextBlock { Text = L10n.T("下载来源", "Download Channel"), Foreground = UiTheme.TextSecondary, FontSize = 12.2, Margin = new Thickness(0, 0, 0, 6) });

            int initIdx = _config.OfficialRegion == "Global" ? 1 : (_config.OfficialRegion == "Custom" ? 2 : 0);
            _cmbSource = HoYoControls.CreateDarkComboBox(new string[]
            {
                L10n.T("国服官方源（米哈游 CDN · CN）", "China Official CDN (miHoYo · CN)"),
                L10n.T("国际服官方源（HoYoverse CDN · OS）", "Global Official CDN (HoYoverse · OS)"),
                L10n.T("自定义资源直链（HTTP / HTTPS）", "Custom Direct URL (HTTP / HTTPS)")
            }, initIdx);
            _cmbSource.SelectionChanged += (s, e) => OnSourceModeChanged();
            srcContent.Children.Add(_cmbSource);

            _officialInfoPanel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            Border metaBox = new Border
            {
                Background = UiTheme.ObsidianTonal0,
                BorderBrush = UiTheme.BrushFromHex("#18FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10)
            };
            Grid metaGrid = new Grid();
            StackPanel metaTexts = new StackPanel { Margin = new Thickness(0, 0, 72, 0) };
            _lblOfficialVersion = new TextBlock { Text = L10n.T("正在获取米哈游官方最新版本信息...", "Fetching official latest build info..."), Foreground = UiTheme.GoldPrimary, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            metaTexts.Children.Add(_lblOfficialVersion);
            _lblOfficialDetail = new TextBlock { Text = L10n.T("请稍候...", "Please wait..."), Foreground = UiTheme.TextSecondary, FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            metaTexts.Children.Add(_lblOfficialDetail);
            metaGrid.Children.Add(metaTexts);

            Button btnRefresh = UiTheme.CreateStyledButton(L10n.T("刷新", "Refresh"), UiTheme.BrushFromHex("#18FFFFFF"), UiTheme.BrushFromHex("#2EFFFFFF"), UiTheme.TextPrimary, 30, 8, 12);
            btnRefresh.HorizontalAlignment = HorizontalAlignment.Right;
            btnRefresh.VerticalAlignment = VerticalAlignment.Top;
            btnRefresh.Click += (s, e) => FetchOfficialAsync(true);
            metaGrid.Children.Add(btnRefresh);
            metaBox.Child = metaGrid;
            _officialInfoPanel.Children.Add(metaBox);

            Grid audioGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            audioGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            audioGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            audioGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            audioGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            audioGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            audioGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid rZh = HoYoControls.CreateToggleRow(L10n.T("中文语音包", "Chinese Voice-Over"), "zh-cn", _config.DownloadAudioZhCn, out _tglZhCn);
            Grid rEn = HoYoControls.CreateToggleRow(L10n.T("英语语音包", "English Voice-Over"), "en-us", _config.DownloadAudioEnUs, out _tglEnUs);
            Grid rJa = HoYoControls.CreateToggleRow(L10n.T("日语语音包", "Japanese Voice-Over"), "ja-jp", _config.DownloadAudioJaJp, out _tglJaJp);
            Grid rKo = HoYoControls.CreateToggleRow(L10n.T("韩语语音包", "Korean Voice-Over"), "ko-kr", _config.DownloadAudioKoKr, out _tglKoKr);

            Grid.SetRow(rZh, 0); Grid.SetColumn(rZh, 0); audioGrid.Children.Add(rZh);
            Grid.SetRow(rEn, 0); Grid.SetColumn(rEn, 2); audioGrid.Children.Add(rEn);
            Grid.SetRow(rJa, 2); Grid.SetColumn(rJa, 0); audioGrid.Children.Add(rJa);
            Grid.SetRow(rKo, 2); Grid.SetColumn(rKo, 2); audioGrid.Children.Add(rKo);

            _tglZhCn.CheckedChanged += (v) => UpdateSummaryText();
            _tglEnUs.CheckedChanged += (v) => UpdateSummaryText();
            _tglJaJp.CheckedChanged += (v) => UpdateSummaryText();
            _tglKoKr.CheckedChanged += (v) => UpdateSummaryText();
            _officialInfoPanel.Children.Add(audioGrid);
            srcContent.Children.Add(_officialInfoPanel);

            _customUrlPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
            _customUrlPanel.Children.Add(new TextBlock { Text = L10n.T("自定义资源下载链接（HTTP / HTTPS）", "Custom Resource URL (HTTP / HTTPS)"), Foreground = UiTheme.TextSecondary, FontSize = 12.2, Margin = new Thickness(0, 0, 0, 6) });
            _txtCustomUrl = HoYoControls.CreateRoundedTextBox(_config.ResourceDownloadUrl, L10n.T("输入自定义安装包直链", "Enter direct archive URL"));
            _customUrlPanel.Children.Add(_txtCustomUrl);
            srcContent.Children.Add(_customUrlPanel);

            body.Children.Add(HoYoControls.CreateSettingCard(L10n.T("官方分发源与语音包选择", "Official CDN & Voice Packs"), srcContent));

            StackPanel dirContent = new StackPanel();
            dirContent.Children.Add(new TextBlock { Text = L10n.T("下载保存目录", "Install / Download Folder"), Foreground = UiTheme.TextSecondary, FontSize = 12.2, Margin = new Thickness(0, 0, 0, 6) });
            Grid dirRow = new Grid();
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string defaultDir = string.IsNullOrWhiteSpace(config.ResourceDownloadDirectory)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "downloads")
                : config.ResourceDownloadDirectory;
            _txtDir = HoYoControls.CreateRoundedTextBox(defaultDir, L10n.T("官方资源包下载保存目录", "Target directory for game files"));
            Grid.SetColumn(_txtDir, 0);
            dirRow.Children.Add(_txtDir);

            Button btnBrowse = UiTheme.CreateStyledButton(L10n.T("选择文件夹", "Browse"), UiTheme.BrushFromHex("#1AFFFFFF"), UiTheme.BrushFromHex("#2EFFFFFF"), UiTheme.TextPrimary, 38, 8, 12.5);
            btnBrowse.Click += (s, e) =>
            {
                string picked = ModernFolderDialog.PickFolder(_ownerWindow, L10n.T("选择官方资源下载目录", "Select Download Directory"), _txtDir.Text);
                if (!string.IsNullOrWhiteSpace(picked)) _txtDir.Text = picked;
            };
            Grid.SetColumn(btnBrowse, 2);
            dirRow.Children.Add(btnBrowse);
            dirContent.Children.Add(dirRow);

            dirContent.Children.Add(HoYoControls.CreateCardDivider());
            dirContent.Children.Add(HoYoControls.CreateToggleRow(L10n.T("下载完成后自动解压并匹配客户端", "Auto-extract & match client after download"), L10n.T("Sophon 协议将直接边下边解压出目录；自定义 .zip 支持自动解压", "Sophon streams directly into game folder; custom .zip archives auto-extract"), config.AutoExtractZipAfterDownload, out _tglExtract));
            body.Children.Add(HoYoControls.CreateSettingCard(L10n.T("存储位置", "Storage Location"), dirContent));

            sv.Content = body;
            Grid.SetRow(sv, 1);
            Children.Add(sv);

            Border footer = new Border
            {
                Background = UiTheme.BrushFromHex("#FF0B0C10"),
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            Grid footGrid = new Grid { Margin = new Thickness(20, 0, 20, 0) };

            Button btnLocate = UiTheme.CreateStyledButton(L10n.T("选择已安装目录（免下载）", "Locate Installed Client"), UiTheme.BrushFromHex("#18FFFFFF"), UiTheme.BrushFromHex("#2AFFFFFF"), UiTheme.TextPrimary, 36, 18, 12.5);
            btnLocate.HorizontalAlignment = HorizontalAlignment.Left;
            btnLocate.Click += (s, e) =>
            {
                if (_onClose != null) _onClose();
                if (_onSwitchToMatch != null) _onSwitchToMatch();
            };
            footGrid.Children.Add(btnLocate);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button btnCancel = UiTheme.CreateStyledButton(L10n.T("取消", "Cancel"), UiTheme.BrushFromHex("#18FFFFFF"), UiTheme.BrushFromHex("#2CFFFFFF"), UiTheme.TextPrimary, 36, 18, 13);
            btnCancel.Margin = new Thickness(0, 0, 10, 0);
            btnCancel.Click += (s, e) => { if (_onClose != null) _onClose(); };
            rightBtns.Children.Add(btnCancel);

            _btnStart = UiTheme.CreateStyledButton(L10n.T("开始官方下载", "Start Download"), UiTheme.GoldPrimary, UiTheme.GoldHover, UiTheme.GoldTextDark, 36, 18, 13);
            _btnStart.Click += OnConfirmDownloadClick;
            rightBtns.Children.Add(_btnStart);

            footGrid.Children.Add(rightBtns);
            footer.Child = footGrid;
            Grid.SetRow(footer, 2);
            Children.Add(footer);

            _initialized = true;
            OnSourceModeChanged();
        }

        private void OnSourceModeChanged()
        {
            if (!_initialized) return;
            int idx = _cmbSource.SelectedIndex;
            bool isCustom = (idx == 2);
            _selectedRegionMode = idx == 1 ? "Global" : (isCustom ? "Custom" : "CN");
            _officialInfoPanel.Visibility = isCustom ? Visibility.Collapsed : Visibility.Visible;
            _customUrlPanel.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
            _btnStart.Content = isCustom ? L10n.T("开始下载", "Start Download") : L10n.T("开始官方下载", "Start Official Download");

            if (!isCustom) FetchOfficialAsync(false);
        }

        private async void FetchOfficialAsync(bool forceRefresh)
        {
            string region = _cmbSource.SelectedIndex == 1 ? "Global" : "CN";
            _lblOfficialVersion.Text = L10n.T("正在获取米哈游官方 7.3.0 分发清单...", "Fetching official 7.3.0 Sophon manifest...");
            _lblOfficialVersion.Foreground = UiTheme.GoldPrimary;
            _lblOfficialDetail.Text = region == "Global" ? "sg-hyp-api.hoyoverse.com (Sophon)" : "hyp-api.mihoyo.com (Sophon)";
            _currentManifest = null;

            try
            {
                OfficialGameManifest m = await OfficialPackageService.FetchOfficialManifestAsync(region, forceRefresh);
                _currentManifest = m;
                UpdateSummaryText();
            }
            catch (Exception ex)
            {
                _lblOfficialVersion.Text = L10n.T("官方接口获取失败", "Failed to fetch official manifest");
                _lblOfficialVersion.Foreground = UiTheme.DangerRed;
                _lblOfficialDetail.Text = ex.Message;
            }
        }

        private void UpdateSummaryText()
        {
            if (_currentManifest == null) return;
            if (!_currentManifest.Success)
            {
                _lblOfficialVersion.Text = L10n.T("官方接口获取失败", "Failed to fetch official manifest");
                _lblOfficialVersion.Foreground = UiTheme.DangerRed;
                _lblOfficialDetail.Text = _currentManifest.ErrorMessage;
                return;
            }

            List<OfficialPackageFile> queue = BuildSelectedQueue();
            long totalSize = 0;
            long totalUncomp = 0;
            long totalChunks = 0;
            foreach (OfficialPackageFile f in queue)
            {
                totalSize += f.Size;
                totalUncomp += f.DecompressedSize;
                totalChunks += f.ChunkCount;
            }

            _lblOfficialVersion.Foreground = UiTheme.GoldPrimary;
            _lblOfficialVersion.Text = L10n.Tf("{0} · 官方最新 v{1}", "{0} · Latest v{1}", _currentManifest.RegionDisplay, _currentManifest.Version);
            if (_currentManifest.IsSophonBuild)
            {
                _lblOfficialDetail.Text = L10n.Tf(
                    "Sophon 高速分块协议（8 线程边下边解压直出目录，免额外解压空间）· 预计下载 {0} · 安装占用 {1}（{2} 块，支持断点续传与块级 MD5 校验）",
                    "Sophon High-Speed Stream (8 threads, direct assembly without extra extract space) · Download {0} · Disk {1} ({2} chunks, resume & MD5 verified)",
                    OfficialPackageService.FormatSize(totalSize),
                    OfficialPackageService.FormatSize(totalUncomp > 0 ? totalUncomp : totalSize),
                    totalChunks);
            }
            else
            {
                _lblOfficialDetail.Text = L10n.Tf(
                    "主程序 {0} 个分卷 + 已选语音包共 {1} 个文件 · 合计下载 {2}（支持断点续传与 MD5 校验）",
                    "{0} game archive(s) + selected voice packs ({1} files) · Total {2} (resume & MD5 verified)",
                    _currentManifest.GamePackages.Count, queue.Count, OfficialPackageService.FormatSize(totalSize));
            }
        }

        private List<OfficialPackageFile> BuildSelectedQueue()
        {
            List<OfficialPackageFile> list = new List<OfficialPackageFile>();
            if (_currentManifest == null || !_currentManifest.Success) return list;

            list.AddRange(_currentManifest.GamePackages);
            foreach (OfficialPackageFile audio in _currentManifest.AudioPackages)
            {
                string lang = (audio.Language ?? string.Empty).ToLowerInvariant();
                if ((lang == "zh-cn" && _tglZhCn.IsChecked) ||
                    (lang == "en-us" && _tglEnUs.IsChecked) ||
                    (lang == "ja-jp" && _tglJaJp.IsChecked) ||
                    (lang == "ko-kr" && _tglKoKr.IsChecked))
                    list.Add(audio);
            }
            return list;
        }

        private void OnConfirmDownloadClick(object sender, RoutedEventArgs e)
        {
            _config.OfficialRegion = _selectedRegionMode;
            _config.DownloadAudioZhCn = _tglZhCn.IsChecked;
            _config.DownloadAudioEnUs = _tglEnUs.IsChecked;
            _config.DownloadAudioJaJp = _tglJaJp.IsChecked;
            _config.DownloadAudioKoKr = _tglKoKr.IsChecked;

            List<OfficialPackageFile> pkgs;
            if (_selectedRegionMode == "Custom")
            {
                if (string.IsNullOrWhiteSpace(_txtCustomUrl.Text))
                {
                    if (_notify != null) _notify("请填写自定义下载链接，或切换为国服/国际服官方源。", UiTheme.WarningAmber);
                    return;
                }
                pkgs = new List<OfficialPackageFile>();
                pkgs.Add(new OfficialPackageFile { Url = _txtCustomUrl.Text.Trim(), DisplayLabel = "下载自定义资源" });
            }
            else
            {
                if (_currentManifest == null || !_currentManifest.Success)
                {
                    if (_notify != null) _notify("尚未成功获取官方分发列表，请点击「刷新」重试。", UiTheme.WarningAmber);
                    return;
                }
                pkgs = BuildSelectedQueue();
            }

            DownloadStartRequest req = new DownloadStartRequest
            {
                RegionMode = _selectedRegionMode,
                CustomUrl = (_txtCustomUrl.Text ?? string.Empty).Trim(),
                TargetDirectory = (_txtDir.Text ?? string.Empty).Trim(),
                AutoExtract = _tglExtract.IsChecked,
                Packages = pkgs
            };

            if (_onClose != null) _onClose();
            if (_onStartDownload != null) _onStartDownload(req);
        }
    }
}
