using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AstaPSLauncher.Models;
using AstaPSLauncher.Services;

namespace AstaPSLauncher.UI.Panels
{
    /// <summary>
    /// All-in-one Obsidian Prism panel for pulling pre-compiled AstaPS JAR releases from GitHub
    /// and automatically installing/configuring portable Java 21, MongoDB, 7.3.0 Resources, and config.json.
    /// </summary>
    public class ServerDeployPanel : Grid
    {
        private readonly LauncherConfig _config;
        private readonly string _appBaseDir;
        private readonly Action _onConfigUpdated;
        private readonly Action _onClose;
        private readonly Action<string, Brush> _onToast;

        private readonly TextBox _txtRepo;
        private readonly ComboBox _cmbMirror;
        private readonly ComboBox _cmbReleases;
        private readonly Button _btnRefreshReleases;
        private readonly Button _btnPullSelectedJar;
        private readonly TextBlock _lblReleaseHint;

        private readonly List<GitHubJarRelease> _releases = new List<GitHubJarRelease>();

        // Environment status rows
        private Ellipse _dotJava;
        private TextBlock _lblJavaDetail;
        private Button _btnInstallJava;

        private Ellipse _dotMongo;
        private TextBlock _lblMongoDetail;
        private Button _btnInstallMongo;

        private Ellipse _dotJar;
        private TextBlock _lblJarDetail;
        private Button _btnInstallJar;

        private Ellipse _dotRes;
        private TextBlock _lblResDetail;
        private Button _btnInstallRes;

        private Ellipse _dotCfg;
        private TextBlock _lblCfgDetail;
        private Button _btnAutoConfig;

        // Progress & live log
        private readonly TextBlock _lblProgStage;
        private readonly TextBlock _lblProgDetail;
        private readonly Border _progBarFill;
        private readonly TextBox _logBox;

        // Footer controls
        private readonly CheckBox _chkIncludeRes;
        private readonly Button _btnRescan;
        private readonly Button _btnCancelOrOpen;
        private readonly Button _btnDeployAll;

        private CancellationTokenSource _activeCts;
        private bool _isBusy;

        public ServerDeployPanel(
            LauncherConfig config,
            string appBaseDir,
            Action onConfigUpdated,
            Action onClose,
            Action<string, Brush> onToast)
        {
            _config = config;
            _appBaseDir = appBaseDir;
            _onConfigUpdated = onConfigUpdated;
            _onClose = onClose;
            _onToast = onToast;

            Width = 846;
            Height = 584;
            Background = Brushes.Transparent;
            HoYoControls.ApplyDarkScrollBars(this);

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });

            Border header = OverlayHost.CreatePanelHeader(
                Icons.CloudDownload,
                L10n.T("AstaPS 部署中心", "AstaPS Deploy Center"),
                L10n.T("拉取 GitHub 编译版 JAR · 自动部署 Java 21 / MongoDB / 资源与配置", "Pull GitHub compiled JAR · Auto-deploy Java 21, MongoDB & config"),
                () =>
                {
                    if (_isBusy && _activeCts != null)
                    {
                        try { _activeCts.Cancel(); } catch { }
                    }
                    if (_onClose != null) _onClose();
                });
            Grid.SetRow(header, 0);
            Children.Add(header);

            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(22, 12, 22, 10)
            };
            StackPanel body = new StackPanel();

            // ======================== Card 1: GitHub AstaPS Compiled JAR ========================
            StackPanel ghStack = new StackPanel();

            Grid repoRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            repoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            repoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            repoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            StackPanel repoCol = new StackPanel();
            repoCol.Children.Add(CreateFieldLabel(L10n.T("GitHub 服务端仓库（支持自定义 Fork）", "GitHub Server Repository (Custom Fork Supported)")));
            string initRepo = string.IsNullOrWhiteSpace(_config.GitHubServerRepo)
                ? ServerEnvDeployService.DefaultAstaPSRepo
                : _config.GitHubServerRepo;
            _txtRepo = HoYoControls.CreateRoundedTextBox(initRepo, ServerEnvDeployService.DefaultAstaPSRepo);
            repoCol.Children.Add(_txtRepo);
            Grid.SetColumn(repoCol, 0);
            repoRow.Children.Add(repoCol);

            StackPanel mirrorCol = new StackPanel();
            mirrorCol.Children.Add(CreateFieldLabel(L10n.T("GitHub 下载加速通道（国内建议开启）", "GitHub Download Accelerator")));
            _cmbMirror = HoYoControls.CreateDarkComboBox(new string[]
            {
                L10n.T("直连 GitHub（默认 / 遵循系统代理）", "Direct GitHub (Default / Uses System Proxy)"),
                "gh-proxy.com  (https://gh-proxy.com/)",
                "ghfast.top  (https://ghfast.top/)"
            }, GetInitialMirrorIndex(_config.GitHubMirrorPrefix));
            mirrorCol.Children.Add(_cmbMirror);
            Grid.SetColumn(mirrorCol, 2);
            repoRow.Children.Add(mirrorCol);

            ghStack.Children.Add(repoRow);

            ghStack.Children.Add(CreateFieldLabel(L10n.T("选择预编译发行版 JAR（自动读取 GitHub Releases）", "Select Pre-Compiled Release JAR (Live from GitHub Releases)")));
            Grid relRow = new Grid();
            relRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            relRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            relRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            relRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            relRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _cmbReleases = HoYoControls.CreateDarkComboBox(new string[]
            {
                L10n.T("正在拉取 GitHub 发行版列表...", "Loading GitHub releases...")
            }, 0);
            Grid.SetColumn(_cmbReleases, 0);
            relRow.Children.Add(_cmbReleases);

            _btnRefreshReleases = UiTheme.CreateStyledButton(
                L10n.T("刷新列表", "Refresh"),
                UiTheme.BrushFromHex("#18FFFFFF"),
                UiTheme.BrushFromHex("#2AFFFFFF"),
                UiTheme.TextPrimary, 36, 9, 12.2);
            _btnRefreshReleases.Padding = new Thickness(12, 0, 12, 0);
            _btnRefreshReleases.Click += (s, e) => RefreshReleasesAsync();
            Grid.SetColumn(_btnRefreshReleases, 2);
            relRow.Children.Add(_btnRefreshReleases);

            _btnPullSelectedJar = UiTheme.CreateStyledButton(
                L10n.T("拉取选中 JAR", "Pull Selected JAR"),
                UiTheme.BrushFromHex("#28FFCD28"),
                UiTheme.BrushFromHex("#42FFCD28"),
                UiTheme.GoldPrimary, 36, 9, 12.2);
            _btnPullSelectedJar.BorderBrush = UiTheme.BrushFromHex("#58FFCD28");
            _btnPullSelectedJar.BorderThickness = new Thickness(1);
            _btnPullSelectedJar.Padding = new Thickness(14, 0, 14, 0);
            _btnPullSelectedJar.Click += (s, e) => RunPullSelectedJarAsync();
            Grid.SetColumn(_btnPullSelectedJar, 4);
            relRow.Children.Add(_btnPullSelectedJar);

            ghStack.Children.Add(relRow);

            _lblReleaseHint = new TextBlock
            {
                Text = L10n.T("提示：拉取后将自动保存至 server\\ 目录并切换启动器绑定路径。", "Tip: Downloaded JAR is automatically saved under server\\ and bound as the active server."),
                Foreground = UiTheme.TextMuted,
                FontSize = 11.4,
                Margin = new Thickness(0, 6, 0, 0)
            };
            ghStack.Children.Add(_lblReleaseHint);

            body.Children.Add(HoYoControls.CreateSettingCard(
                L10n.T("GitHub AstaPS 编译版拉取", "GitHub AstaPS Pre-Compiled JAR"),
                ghStack));

            // ======================== Card 2: Runtime Environment Inspection ========================
            StackPanel envStack = new StackPanel();
            envStack.Children.Add(BuildEnvRow(
                "Java 21 (Adoptium Temurin JRE)",
                L10n.T("安装 Java 21", "Install Java 21"),
                out _dotJava, out _lblJavaDetail, out _btnInstallJava,
                () => RunSingleActionAsync((prog, ct) => ServerEnvDeployService.InstallPortableJava21Async(_config, _appBaseDir, GetSelectedMirrorPrefix(), prog, ct))));
            envStack.Children.Add(CreateRowDivider());

            envStack.Children.Add(BuildEnvRow(
                "MongoDB Community Server",
                L10n.T("安装 MongoDB", "Install MongoDB"),
                out _dotMongo, out _lblMongoDetail, out _btnInstallMongo,
                () => RunSingleActionAsync((prog, ct) => ServerEnvDeployService.InstallPortableMongoDbAsync(_config, _appBaseDir, prog, ct))));
            envStack.Children.Add(CreateRowDivider());

            envStack.Children.Add(BuildEnvRow(
                L10n.T("AstaPS 服务端 JAR", "AstaPS Server JAR"),
                L10n.T("拉取最新 JAR", "Pull Latest JAR"),
                out _dotJar, out _lblJarDetail, out _btnInstallJar,
                () => RunPullSelectedJarAsync()));
            envStack.Children.Add(CreateRowDivider());

            envStack.Children.Add(BuildEnvRow(
                L10n.T("7.3.0 游戏数据资源包 (AstaPS-Resource)", "7.3.0 Game Resources (AstaPS-Resource)"),
                L10n.T("拉取资源包", "Download Pack"),
                out _dotRes, out _lblResDetail, out _btnInstallRes,
                () => RunSingleActionAsync((prog, ct) => ServerEnvDeployService.DownloadAstaPSResourcesAsync(_config, _appBaseDir, _config.GitHubResourceRepo, GetSelectedMirrorPrefix(), prog, ct))));
            envStack.Children.Add(CreateRowDivider());

            envStack.Children.Add(BuildEnvRow(
                L10n.T("服务端配置与目录初始化 (config.json)", "Server Config & Folders (config.json)"),
                L10n.T("自动配置环境", "Auto-Configure"),
                out _dotCfg, out _lblCfgDetail, out _btnAutoConfig,
                () => RunSingleActionAsync((prog, ct) => ServerEnvDeployService.AutoConfigureServerEnvironmentAsync(_config, _appBaseDir, prog, ct))));

            body.Children.Add(HoYoControls.CreateSettingCard(
                L10n.T("运行环境检测与一键配置（Java / MongoDB / 资源 / 配置）", "Runtime Environment Status (Java / MongoDB / Resources / Config)"),
                envStack));

            // ======================== Card 3: Live Progress & Log ========================
            StackPanel progStack = new StackPanel();
            Grid progTop = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            progTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            progTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _lblProgStage = new TextBlock
            {
                Text = L10n.T("就绪 · 可点击下方「一键部署全部缺失项」或单独安装所需组件", "Ready · Click 'Deploy All Missing' below or install individual components"),
                Foreground = UiTheme.TextPrimary,
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_lblProgStage, 0);
            progTop.Children.Add(_lblProgStage);

            _lblProgDetail = new TextBlock
            {
                Text = string.Empty,
                Foreground = UiTheme.AccentIce,
                FontSize = 11.8,
                Margin = new Thickness(12, 0, 0, 0)
            };
            Grid.SetColumn(_lblProgDetail, 1);
            progTop.Children.Add(_lblProgDetail);
            progStack.Children.Add(progTop);

            Border progTrack = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = UiTheme.BrushFromHex("#18FFFFFF"),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _progBarFill = new Border
            {
                Height = 6,
                Width = 0,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(3),
                Background = UiTheme.GoldPrimary
            };
            progTrack.Child = _progBarFill;
            progStack.Children.Add(progTrack);

            _logBox = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                Height = 72,
                Background = UiTheme.BrushFromHex("#CC08090C"),
                Foreground = UiTheme.BrushFromHex("#FFD2D8E6"),
                BorderBrush = UiTheme.BrushFromHex("#18FFFFFF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 6, 10, 6),
                FontFamily = UiTheme.MonoFont,
                FontSize = 11.4,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                TextWrapping = TextWrapping.Wrap,
                Text = L10n.T("[部署中心] 正在检测本机 Java 21、MongoDB、AstaPS JAR 与资源包状态...", "[Deploy Center] Inspecting Java 21, MongoDB, AstaPS JAR, and resource status...") + Environment.NewLine
            };
            progStack.Children.Add(_logBox);

            body.Children.Add(HoYoControls.CreateSettingCard(
                L10n.T("部署进度与日志", "Deployment Progress & Log"),
                progStack));

            scroll.Content = body;
            Grid.SetRow(scroll, 1);
            Children.Add(scroll);

            // ======================== Footer ========================
            Border footer = new Border
            {
                Background = UiTheme.BrushFromHex("#C80B0C10"),
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            Grid fg = new Grid { Margin = new Thickness(22, 0, 22, 0) };
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftFoot = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _chkIncludeRes = new CheckBox
            {
                Content = L10n.T("一键部署时自动拉取 7.3.0 资源包", "Include 7.3.0 Resources in One-Click Deploy"),
                IsChecked = true,
                Foreground = UiTheme.TextSecondary,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            leftFoot.Children.Add(_chkIncludeRes);

            _btnRescan = UiTheme.CreateStyledButton(
                L10n.T("重新体检", "Re-Scan"),
                UiTheme.BrushFromHex("#14FFFFFF"),
                UiTheme.BrushFromHex("#24FFFFFF"),
                UiTheme.TextSecondary, 32, 16, 12);
            _btnRescan.Padding = new Thickness(12, 0, 12, 0);
            _btnRescan.Click += (s, e) => RefreshEnvironmentStatusAsync();
            leftFoot.Children.Add(_btnRescan);
            Grid.SetColumn(leftFoot, 0);
            fg.Children.Add(leftFoot);

            StackPanel rightFoot = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnCancelOrOpen = UiTheme.CreateStyledButton(
                L10n.T("打开服务端目录", "Open Server Dir"),
                UiTheme.BrushFromHex("#18FFFFFF"),
                UiTheme.BrushFromHex("#2AFFFFFF"),
                UiTheme.TextPrimary, 36, 18, 12.5);
            _btnCancelOrOpen.Padding = new Thickness(14, 0, 14, 0);
            _btnCancelOrOpen.Margin = new Thickness(0, 0, 10, 0);
            _btnCancelOrOpen.Click += (s, e) =>
            {
                if (_isBusy)
                {
                    if (_activeCts != null) { try { _activeCts.Cancel(); } catch { } }
                }
                else
                {
                    string dir = ServerEnvDeployService.ResolveServerDirectory(_config, _appBaseDir);
                    try
                    {
                        Directory.CreateDirectory(dir);
                        Process.Start("explorer.exe", dir);
                    }
                    catch { }
                }
            };
            rightFoot.Children.Add(_btnCancelOrOpen);

            _btnDeployAll = UiTheme.CreateStyledButton(
                L10n.T("一键部署全部缺失环境", "Deploy All Missing"),
                UiTheme.GoldPrimary,
                UiTheme.GoldHover,
                UiTheme.GoldTextDark, 36, 18, 13);
            _btnDeployAll.Padding = new Thickness(18, 0, 18, 0);
            _btnDeployAll.Click += (s, e) => RunDeployAllMissingAsync();
            rightFoot.Children.Add(_btnDeployAll);

            Grid.SetColumn(rightFoot, 1);
            fg.Children.Add(rightFoot);

            footer.Child = fg;
            Grid.SetRow(footer, 2);
            Children.Add(footer);

            Loaded += (s, e) =>
            {
                RefreshEnvironmentStatusAsync();
                RefreshReleasesAsync();
            };
        }

        public void Detach()
        {
            if (_activeCts != null)
            {
                try { _activeCts.Cancel(); } catch { }
            }
        }

        private Grid BuildEnvRow(
            string title,
            string buttonText,
            out Ellipse dot,
            out TextBlock detailText,
            out Button actionBtn,
            Action onClick)
        {
            Grid row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            dot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = UiTheme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            Grid.SetColumn(dot, 0);
            row.Children.Add(dot);

            StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            textCol.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = UiTheme.TextPrimary,
                FontSize = 12.8,
                FontWeight = FontWeights.SemiBold
            });
            detailText = new TextBlock
            {
                Text = L10n.T("检测中...", "Inspecting..."),
                Foreground = UiTheme.TextSecondary,
                FontSize = 11.4,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            };
            textCol.Children.Add(detailText);
            Grid.SetColumn(textCol, 1);
            row.Children.Add(textCol);

            actionBtn = UiTheme.CreateStyledButton(
                buttonText,
                UiTheme.BrushFromHex("#16FFFFFF"),
                UiTheme.BrushFromHex("#28FFFFFF"),
                UiTheme.TextPrimary, 30, 8, 11.8);
            actionBtn.MinWidth = 104;
            actionBtn.Padding = new Thickness(12, 0, 12, 0);
            actionBtn.Click += (s, e) => { if (onClick != null) onClick(); };
            Grid.SetColumn(actionBtn, 2);
            row.Children.Add(actionBtn);

            return row;
        }

        private static Border CreateRowDivider()
        {
            return new Border
            {
                Height = 1,
                Background = UiTheme.BrushFromHex("#12FFFFFF"),
                Margin = new Thickness(0, 2, 0, 2)
            };
        }

        private static TextBlock CreateFieldLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = UiTheme.TextSecondary,
                FontSize = 11.8,
                Margin = new Thickness(0, 0, 0, 5)
            };
        }

        private static int GetInitialMirrorIndex(string prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix)) return 0;
            if (prefix.IndexOf("gh-proxy.com", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (prefix.IndexOf("ghfast.top", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            return 0;
        }

        private string GetSelectedMirrorPrefix()
        {
            int idx = _cmbMirror != null ? _cmbMirror.SelectedIndex : 0;
            if (idx == 1) return "https://gh-proxy.com/";
            if (idx == 2) return "https://ghfast.top/";
            return string.Empty;
        }

        private void PersistRepoSettings()
        {
            string repo = (_txtRepo.Text ?? string.Empty).Trim();
            _config.GitHubServerRepo = string.IsNullOrWhiteSpace(repo) ? ServerEnvDeployService.DefaultAstaPSRepo : repo;
            _config.GitHubMirrorPrefix = GetSelectedMirrorPrefix();
        }

        private async void RefreshEnvironmentStatusAsync()
        {
            ServerEnvSnapshot snap = await Task.Run(() => ServerEnvDeployService.InspectEnvironment(_config, _appBaseDir));
            ApplyEnvRow(_dotJava, _lblJavaDetail, _btnInstallJava, snap.Java,
                L10n.T("重装 Java 21", "Reinstall Java"), L10n.T("安装 Java 21", "Install Java 21"));
            ApplyEnvRow(_dotMongo, _lblMongoDetail, _btnInstallMongo, snap.Mongo,
                L10n.T("重装 MongoDB", "Reinstall Mongo"), L10n.T("安装 MongoDB", "Install MongoDB"));
            ApplyEnvRow(_dotJar, _lblJarDetail, _btnInstallJar, snap.ServerJar,
                L10n.T("更新 JAR", "Update JAR"), L10n.T("拉取最新 JAR", "Pull Latest JAR"));
            ApplyEnvRow(_dotRes, _lblResDetail, _btnInstallRes, snap.Resources,
                L10n.T("重下资源包", "Re-Download"), L10n.T("拉取资源包", "Download Pack"));
            ApplyEnvRow(_dotCfg, _lblCfgDetail, _btnAutoConfig, snap.ConfigJson,
                L10n.T("校验配置", "Verify Config"), L10n.T("生成配置", "Generate Config"));

            AppendLog(snap.AllCoreReady
                ? L10n.T("[体检] 所有服务端核心组件 (Java 21 / MongoDB / JAR / 资源 / config.json) 均已就绪。", "[Check] All core components (Java 21 / MongoDB / JAR / Resources / config.json) are ready.")
                : L10n.T("[体检] 检测到部分缺失组件，可点击「一键部署全部缺失环境」自动拉取并完成配置。", "[Check] Some components are missing. Click 'Deploy All Missing' to install & configure automatically."));
        }

        private static void ApplyEnvRow(Ellipse dot, TextBlock detail, Button btn, EnvComponentStatus st, string readyBtnText, string missingBtnText)
        {
            if (st == null) return;
            dot.Fill = st.Ready ? UiTheme.SuccessGreen : UiTheme.WarningAmber;
            detail.Text = st.Detail;
            detail.Foreground = st.Ready ? UiTheme.BrushFromHex("#FF8DE5B4") : UiTheme.TextSecondary;
            btn.Content = st.Ready ? readyBtnText : missingBtnText;
        }

        private async void RefreshReleasesAsync()
        {
            PersistRepoSettings();
            _btnRefreshReleases.IsEnabled = false;
            _cmbReleases.Items.Clear();
            _cmbReleases.Items.Add(L10n.T("正在从 GitHub 拉取发行版列表...", "Fetching releases from GitHub..."));
            _cmbReleases.SelectedIndex = 0;

            try
            {
                List<GitHubJarRelease> rels = await ServerEnvDeployService.FetchAstaPSReleasesAsync(_config.GitHubServerRepo, CancellationToken.None);
                _releases.Clear();
                _cmbReleases.Items.Clear();

                if (rels != null && rels.Count > 0)
                {
                    foreach (GitHubJarRelease r in rels)
                    {
                        _releases.Add(r);
                        _cmbReleases.Items.Add(r.DisplayText);
                    }
                    _cmbReleases.SelectedIndex = 0;
                    _lblReleaseHint.Text = L10n.Tf("已获取到 {0} 个含预编译 JAR 的发行版（最新：{1}）", "Found {0} release(s) with compiled JAR (latest: {1})", rels.Count, rels[0].TagName);
                    _lblReleaseHint.Foreground = UiTheme.SuccessGreen;
                    AppendLog(L10n.Tf("[GitHub] 成功获取 {0} 的 {1} 个编译发行版，最新为 {2} ({3})。", "[GitHub] Loaded {1} compiled release(s) from {0}. Latest: {2} ({3}).", _config.GitHubServerRepo, rels.Count, rels[0].TagName, rels[0].AssetName));
                }
                else
                {
                    _cmbReleases.Items.Add(L10n.T("该仓库暂无含 .jar 的 GitHub Release", "No GitHub Releases containing .jar found"));
                    _cmbReleases.SelectedIndex = 0;
                    _lblReleaseHint.Text = L10n.T("未找到可下载的 .jar 附件，请检查仓库名是否正确（默认 MeChen618/AstaPS）。", "No .jar assets found. Check the repository slug (default: MeChen618/AstaPS).");
                    _lblReleaseHint.Foreground = UiTheme.WarningAmber;
                }
            }
            catch (Exception ex)
            {
                _releases.Clear();
                _cmbReleases.Items.Clear();
                _cmbReleases.Items.Add(L10n.T("GitHub 列表加载失败（可点击右侧重试）", "Failed to load GitHub releases (click Refresh to retry)"));
                _cmbReleases.SelectedIndex = 0;
                _lblReleaseHint.Text = L10n.Tf("查询失败：{0}", "Query failed: {0}", ex.Message);
                _lblReleaseHint.Foreground = UiTheme.DangerRed;
                AppendLog("[GitHub] " + ex.Message);
            }
            finally
            {
                _btnRefreshReleases.IsEnabled = !_isBusy;
            }
        }

        private GitHubJarRelease GetSelectedRelease()
        {
            int idx = _cmbReleases.SelectedIndex;
            if (idx >= 0 && idx < _releases.Count)
                return _releases[idx];
            return _releases.Count > 0 ? _releases[0] : null;
        }

        private void RunPullSelectedJarAsync()
        {
            GitHubJarRelease rel = GetSelectedRelease();
            if (rel == null)
            {
                if (_onToast != null)
                    _onToast(L10n.T("请先等待或刷新 GitHub 发行版列表后再拉取 JAR。", "Please load or refresh the GitHub release list first."), UiTheme.WarningAmber);
                return;
            }

            RunSingleActionAsync(async (prog, ct) =>
            {
                DeployOperationResult r = await ServerEnvDeployService.DownloadAstaPSJarAsync(_config, _appBaseDir, rel, GetSelectedMirrorPrefix(), prog, ct);
                if (r.Success)
                {
                    await ServerEnvDeployService.AutoConfigureServerEnvironmentAsync(_config, _appBaseDir, prog, ct);
                }
                return r;
            });
        }

        private void RunDeployAllMissingAsync()
        {
            bool includeRes = _chkIncludeRes.IsChecked == true;
            GitHubJarRelease sel = GetSelectedRelease();
            RunSingleActionAsync((prog, ct) =>
                ServerEnvDeployService.DeployAllMissingAsync(_config, _appBaseDir, sel, includeRes, GetSelectedMirrorPrefix(), prog, ct));
        }

        private async void RunSingleActionAsync(Func<IProgress<DeployProgressInfo>, CancellationToken, Task<DeployOperationResult>> operation)
        {
            if (_isBusy) return;
            PersistRepoSettings();
            SetBusyState(true);
            SetProgressVisual(3, L10n.T("正在准备部署任务...", "Preparing deployment task..."), string.Empty);

            _activeCts = new CancellationTokenSource();
            Progress<DeployProgressInfo> progress = new Progress<DeployProgressInfo>(info =>
            {
                if (info == null) return;
                SetProgressVisual(info.Percent, info.StageTitle, info.DetailText);
                if (!string.IsNullOrWhiteSpace(info.LogLine))
                    AppendLog(info.LogLine);
            });

            DeployOperationResult res = null;
            try
            {
                res = await operation(progress, _activeCts.Token);
            }
            catch (Exception ex)
            {
                res = new DeployOperationResult { Success = false, Message = ex.Message };
            }
            finally
            {
                SetBusyState(false);
                if (_activeCts != null)
                {
                    _activeCts.Dispose();
                    _activeCts = null;
                }
            }

            if (res != null)
            {
                AppendLog((res.Success ? "[OK] " : "[!] ") + res.Message);
                SetProgressVisual(res.Success ? 100 : 0, res.Message, string.Empty);
                if (_onConfigUpdated != null) _onConfigUpdated();
                if (_onToast != null)
                {
                    Brush c = res.Success ? UiTheme.SuccessGreen : (res.Cancelled ? UiTheme.TextSecondary : UiTheme.DangerRed);
                    _onToast(res.Message, c);
                }
            }

            RefreshEnvironmentStatusAsync();
        }

        private void SetBusyState(bool busy)
        {
            _isBusy = busy;
            _btnRefreshReleases.IsEnabled = !busy;
            _btnPullSelectedJar.IsEnabled = !busy;
            _btnInstallJava.IsEnabled = !busy;
            _btnInstallMongo.IsEnabled = !busy;
            _btnInstallJar.IsEnabled = !busy;
            _btnInstallRes.IsEnabled = !busy;
            _btnAutoConfig.IsEnabled = !busy;
            _btnDeployAll.IsEnabled = !busy;
            _btnRescan.IsEnabled = !busy;
            _txtRepo.IsEnabled = !busy;
            _cmbMirror.IsEnabled = !busy;
            _cmbReleases.IsEnabled = !busy;

            _btnCancelOrOpen.Content = busy
                ? L10n.T("取消当前任务", "Cancel Task")
                : L10n.T("打开服务端目录", "Open Server Dir");
        }

        private void SetProgressVisual(int percent, string stage, string detail)
        {
            _lblProgStage.Text = stage ?? string.Empty;
            _lblProgDetail.Text = detail ?? string.Empty;
            double pct = Math.Max(0, Math.Min(100, percent)) / 100.0;
            Border track = _progBarFill.Parent as Border;
            double trackW = (track != null && track.ActualWidth > 10) ? track.ActualWidth : 750.0;
            _progBarFill.Width = Math.Round(trackW * pct);
        }

        private void AppendLog(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            _logBox.AppendText(line + Environment.NewLine);
            _logBox.ScrollToEnd();
        }
    }
}
