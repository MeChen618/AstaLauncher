using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AstaPSLauncher.Models;
using AstaPSLauncher.Services;
using ShapePath = System.Windows.Shapes.Path;

namespace AstaPSLauncher.UI.Panels
{
    public class SettingsPanel : Grid
    {
        private class NavItemVisual
        {
            public Border Root;
            public SolidColorBrush BgBrush;
            public Border ActiveBar;
            public ShapePath Icon;
            public TextBlock Label;
        }

        private readonly Window _ownerWindow;
        private readonly LauncherConfig _config;
        private readonly PatchBackupEngine _patchEngine;
        private readonly Action _onSaved;
        private readonly Action _onClose;
        private readonly Action<string, Brush> _notify;
        private readonly Action _onOpenServerDeploy;

        private readonly Grid _contentHost;
        private readonly Border _navSlidingPill;
        private readonly TranslateTransform _navPillShift;
        private readonly List<NavItemVisual> _navItems = new List<NavItemVisual>();
        private readonly List<UIElement> _tabPanels = new List<UIElement>();
        private int _activeTabIndex = -1;

        // Language & Client
        private ComboBox _cmbLanguage;
        private TextBox _txtClientDir;
        private TextBlock _lblClientStatus;
        private Border _clientStatusBadge;
        private ComboBox _cmbGameDisplayMode;
        private TextBox _txtLaunchArgs;
        private ToggleSwitchControl _tglRunAsAdmin;

        // Patch
        private ToggleSwitchControl _tglEnablePatch;
        private ToggleSwitchControl _tglBuiltInAstrolabe;
        private ToggleSwitchControl _tglAutoRestore;
        private ComboBox _cmbPatchMode;
        private TextBox _txtPatchDir;
        private ListBox _lstMappings;
        private TextBox _txtNewMapSource;
        private TextBox _txtNewMapTarget;
        private readonly List<PatchFileMapping> _workingMappings;

        // Server
        private ComboBox _cmbServerMode;
        private TextBox _txtServerDir;
        private TextBox _txtServerJar;
        private TextBox _txtServerScript;
        private TextBox _txtJavaPath;
        private TextBox _txtJvmArgs;
        private TextBox _txtServerArgs;
        private ToggleSwitchControl _tglMongoAuto;
        private TextBox _txtMongoExe;
        private TextBox _txtMongoArgs;
        private TextBox _txtWaitSec;
        private TextBox _txtStatusUrl;

        // Animation & Look
        private TextBox _txtMediaPath;
        private ComboBox _cmbFitMode;
        private ComboBox _cmbBuiltinTheme;
        private ToggleSwitchControl _tglStartFullscreen;
        private ToggleSwitchControl _tglParticles;
        private Slider _sldVignette;
        private TextBlock _lblVignettePct;
        private TextBox _txtTitle;
        private TextBox _txtSubtitle;
        private TextBox _txtCustomVersion;

        // Download
        private ComboBox _cmbOfficialRegion;
        private TextBox _txtDownloadUrl;
        private TextBox _txtDownloadDir;
        private ToggleSwitchControl _tglAutoExtract;

        public SettingsPanel(
            Window ownerWindow,
            LauncherConfig config,
            PatchBackupEngine patchEngine,
            int initialTabIndex,
            Action onSaved,
            Action onClose,
            Action<string, Brush> notify,
            Action onOpenServerDeploy)
        {
            _ownerWindow = ownerWindow;
            _config = config;
            _patchEngine = patchEngine;
            _onSaved = onSaved;
            _onClose = onClose;
            _notify = notify;
            _onOpenServerDeploy = onOpenServerDeploy;

            _workingMappings = new List<PatchFileMapping>();
            if (_config.FileMappings != null)
            {
                foreach (PatchFileMapping m in _config.FileMappings)
                {
                    _workingMappings.Add(new PatchFileMapping
                    {
                        Enabled = m.Enabled,
                        SourceFile = m.SourceFile,
                        TargetRelativePath = m.TargetRelativePath
                    });
                }
            }

            Width = 920;
            Height = 568;
            Background = Brushes.Transparent;
            HoYoControls.ApplyDarkScrollBars(this);

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(62) });

            Border header = OverlayHost.CreatePanelHeader(
                Icons.HexGear,
                L10n.T("设置", "Settings"),
                L10n.T("AstaLauncher 偏好配置", "AstaLauncher Preferences"),
                _onClose);
            Grid.SetRow(header, 0);
            Children.Add(header);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(226) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border navBorder = new Border
            {
                Background = UiTheme.BrushFromHex("#AD0A0B0F"),
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 0, 1, 0)
            };

            // Smoked Obsidian shared-element sliding active facet
            Grid navHost = new Grid { Margin = new Thickness(12, 14, 12, 14) };

            _navPillShift = new TranslateTransform(0, 0);
            _navSlidingPill = new Border
            {
                Height = 42,
                CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderBrush = UiTheme.BrushFromHex("#22FFFFFF"),
                BorderThickness = new Thickness(1),
                RenderTransform = _navPillShift,
                IsHitTestVisible = false
            };
            Grid pillInner = new Grid();
            pillInner.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 10));
            pillInner.Children.Add(new Border
            {
                Width = 3.0,
                Height = 18,
                CornerRadius = new CornerRadius(1.5),
                Background = UiTheme.GoldPrimary,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            });
            _navSlidingPill.Child = pillInner;
            navHost.Children.Add(_navSlidingPill);

            StackPanel navStack = new StackPanel();
            navHost.Children.Add(navStack);
            navBorder.Child = navHost;
            Grid.SetColumn(navBorder, 0);
            body.Children.Add(navBorder);

            _contentHost = new Grid { Margin = new Thickness(22, 14, 14, 8) };
            Grid.SetColumn(_contentHost, 1);
            body.Children.Add(_contentHost);

            Grid.SetRow(body, 1);
            Children.Add(body);

            AddTab(navStack, Icons.FolderSearch, L10n.T("客户端与目录", "Client & Language"), BuildClientTab());
            AddTab(navStack, Icons.ShieldPatch, L10n.T("补丁备份与还原", "Patches & Backup"), BuildPatchTab());
            AddTab(navStack, Icons.Terminal, L10n.T("AstaPS 服务端", "AstaPS Server"), BuildServerTab());
            AddTab(navStack, Icons.SparkleMedia, L10n.T("右侧动画与外观", "Background & Look"), BuildAnimationTab());
            AddTab(navStack, Icons.Download, L10n.T("资源下载配置", "Resource Download"), BuildDownloadTab());

            // Footer
            Border footer = new Border
            {
                Background = UiTheme.BrushFromHex("#C80A0B0F"),
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            Grid footGrid = new Grid { Margin = new Thickness(22, 0, 22, 0) };
            footGrid.Children.Add(new TextBlock
            {
                Text = L10n.T("按 Esc 或点击外部暗色区域可快速关闭", "Press Esc or click backdrop to close"),
                Foreground = UiTheme.TextMuted,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });

            StackPanel footBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            Button btnCancel = UiTheme.CreateStyledButton(L10n.T("取消", "Cancel"), UiTheme.BrushFromHex("#1EFFFFFF"), UiTheme.BrushFromHex("#34FFFFFF"), UiTheme.TextPrimary, 36, 18, 13.5);
            btnCancel.Width = 92;
            btnCancel.Margin = new Thickness(0, 0, 12, 0);
            btnCancel.Click += (s, e) => { if (_onClose != null) _onClose(); };
            footBtns.Children.Add(btnCancel);

            Button btnSave = UiTheme.CreateStyledButton(L10n.T("保存并应用", "Save & Apply"), UiTheme.GoldPrimary, UiTheme.GoldHover, UiTheme.GoldTextDark, 36, 18, 13.5);
            btnSave.Width = 136;
            btnSave.Click += OnSaveClick;
            footBtns.Children.Add(btnSave);

            footGrid.Children.Add(footBtns);
            footer.Child = footGrid;
            Grid.SetRow(footer, 2);
            Children.Add(footer);

            SelectTab(Math.Max(0, Math.Min(_tabPanels.Count - 1, initialTabIndex)));
        }

        private void AddTab(StackPanel navStack, string iconData, string title, UIElement panel)
        {
            int idx = _tabPanels.Count;
            SolidColorBrush bg = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
            Border item = new Border
            {
                Height = 42,
                CornerRadius = new CornerRadius(10),
                Background = bg,
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            Border activeBar = new Border
            {
                Width = 3.5,
                Height = 18,
                CornerRadius = new CornerRadius(2),
                Background = UiTheme.GoldPrimary,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0),
                Opacity = 0
            };
            g.Children.Add(activeBar);

            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(15, 0, 10, 0)
            };
            ShapePath icon = Icons.CreateStrokeIcon(iconData, 15.5, UiTheme.TextSecondary, 1.7);
            icon.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(icon);

            TextBlock lbl = new TextBlock
            {
                Text = title,
                Foreground = UiTheme.TextSecondary,
                FontSize = 13.2,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(lbl);
            g.Children.Add(row);
            item.Child = g;

            NavItemVisual vis = new NavItemVisual { Root = item, BgBrush = bg, ActiveBar = activeBar, Icon = icon, Label = lbl };
            item.MouseEnter += (s, e) => { if (_activeTabIndex != idx) MotionHelper.AnimateBrushColor(bg, Color.FromArgb(24, 255, 255, 255), 140); };
            item.MouseLeave += (s, e) => { if (_activeTabIndex != idx) MotionHelper.AnimateBrushColor(bg, Color.FromArgb(0, 255, 255, 255), 140); };
            item.MouseLeftButtonUp += (s, e) => SelectTab(idx);

            navStack.Children.Add(item);
            _navItems.Add(vis);

            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 14, 6),
                Content = panel,
                Visibility = Visibility.Collapsed
            };
            _contentHost.Children.Add(sv);
            _tabPanels.Add(sv);
        }

        private void SelectTab(int index)
        {
            bool firstInit = (_activeTabIndex < 0);
            if (_activeTabIndex == index) return;
            _activeTabIndex = index;

            // Motion Primitives shared-element spring glide to active row (row height 42 + bottom margin 6 = 48)
            double targetY = index * 48.0;
            if (firstInit)
            {
                _navPillShift.Y = targetY;
            }
            else
            {
                MotionHelper.AnimateTranslate(_navPillShift, 0, targetY, 260, MotionHelper.EaseOutBack(0.28));
            }

            for (int i = 0; i < _tabPanels.Count; i++)
            {
                bool active = (i == index);
                _tabPanels[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;

                NavItemVisual nav = _navItems[i];
                MotionHelper.AnimateBrushColor(nav.BgBrush, Color.FromArgb(0, 255, 255, 255), 140);
                nav.ActiveBar.Opacity = 0;
                nav.Icon.Stroke = active ? UiTheme.GoldPrimary : UiTheme.TextSecondary;
                nav.Label.Foreground = active ? UiTheme.TextPrimary : UiTheme.TextSecondary;
                nav.Label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;

                if (active && _tabPanels[i] is FrameworkElement)
                    MotionHelper.PlayEntranceReveal((FrameworkElement)_tabPanels[i], 14, 0, 0.985, 220, 0);
            }
        }

        private UIElement BuildClientTab()
        {
            StackPanel sp = new StackPanel();

            // Interface Language Card (instant bilingual hot-switch!)
            StackPanel langContent = new StackPanel();
            langContent.Children.Add(CreateSubLabel(L10n.T("启动器界面语言（保存后立即热切换，无需重启）", "Launcher UI Language (switches immediately upon saving)")));
            int langIdx = L10n.IsEnglish ? 1 : 0;
            _cmbLanguage = HoYoControls.CreateDarkComboBox(new string[]
            {
                "简体中文 (Simplified Chinese)",
                "English (Global)"
            }, langIdx);
            langContent.Children.Add(_cmbLanguage);
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("界面语言 / Language", "Interface Language"), langContent));

            StackPanel matchContent = new StackPanel();
            _clientStatusBadge = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 10) };
            _lblClientStatus = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Medium };
            _clientStatusBadge.Child = _lblClientStatus;
            RefreshClientStatusLabel();
            matchContent.Children.Add(_clientStatusBadge);

            matchContent.Children.Add(CreateSubLabel(L10n.T("原神客户端安装目录（支持 CN / OS 7.3.0，选总目录或游戏目录均可自动识别）", "Genshin Impact Client Directory (CN YuanShen.exe or OS GenshinImpact.exe)")));
            _txtClientDir = HoYoControls.CreateRoundedTextBox(_config.ClientDirectory, L10n.T("自动搜索 YuanShen.exe 或 GenshinImpact.exe", "Auto-detects YuanShen.exe or GenshinImpact.exe"));
            matchContent.Children.Add(CreateBrowseRow(_txtClientDir, L10n.T("选择并匹配", "Browse & Match"), () =>
            {
                string init = Directory.Exists(_txtClientDir.Text) ? _txtClientDir.Text : string.Empty;
                string folder = ModernFolderDialog.PickFolder(_ownerWindow, L10n.T("选择文件夹（请选择已安装的原神目录）", "Select Installed Genshin Impact Directory"), init);
                if (!string.IsNullOrWhiteSpace(folder))
                {
                    ClientMatchResult match = ClientDetector.MatchDirectory(folder);
                    if (match.Success)
                    {
                        _txtClientDir.Text = match.ClientDirectory;
                        _config.ClientDirectory = match.ClientDirectory;
                        _config.ClientExecutable = match.ExeName;
                        _config.DetectedVersion = match.Version;
                        _config.DetectedRegion = match.Region;
                        RefreshClientStatusLabel();
                        Notify(match.Message, UiTheme.SuccessGreen);
                    }
                    else
                    {
                        Notify(match.Message, UiTheme.WarningAmber);
                    }
                }
            }));

            Button btnClearClient = UiTheme.CreateStyledButton(L10n.T("解除当前客户端绑定（回到下载资源状态）", "Unbind Current Client Directory"), UiTheme.BrushFromHex("#1FF87171"), UiTheme.BrushFromHex("#3CF87171"), UiTheme.DangerRed, 32, 8, 12.2);
            btnClearClient.HorizontalAlignment = HorizontalAlignment.Left;
            btnClearClient.Margin = new Thickness(0, 12, 0, 0);
            btnClearClient.Click += (s, e) =>
            {
                _txtClientDir.Text = string.Empty;
                _config.ClientDirectory = string.Empty;
                _config.ClientExecutable = string.Empty;
                _config.DetectedVersion = string.Empty;
                _config.DetectedRegion = string.Empty;
                RefreshClientStatusLabel();
            };
            matchContent.Children.Add(btnClearClient);
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("已安装客户端匹配（免重新下载）", "Match Existing Client (No Re-Download)"), matchContent));

            StackPanel launchContent = new StackPanel();
            launchContent.Children.Add(CreateSubLabel(L10n.T("游戏启动画面模式", "Game Display Mode")));
            int dispIdx = 0;
            if (string.Equals(_config.GameDisplayMode, "Fullscreen", StringComparison.OrdinalIgnoreCase)) dispIdx = 1;
            else if (string.Equals(_config.GameDisplayMode, "Borderless", StringComparison.OrdinalIgnoreCase)) dispIdx = 2;
            else if (string.Equals(_config.GameDisplayMode, "Windowed", StringComparison.OrdinalIgnoreCase)) dispIdx = 3;
            _cmbGameDisplayMode = HoYoControls.CreateDarkComboBox(new string[]
            {
                L10n.T("默认（沿用游戏内画面设置）", "Default (use in-game display settings)"),
                L10n.T("独占全屏启动（-screen-fullscreen 1）", "Exclusive Fullscreen (-screen-fullscreen 1)"),
                L10n.T("无边框全屏窗口（-popupwindow -screen-fullscreen 0）", "Borderless Fullscreen (-popupwindow -screen-fullscreen 0)"),
                L10n.T("窗口模式启动（-screen-fullscreen 0）", "Windowed Mode (-screen-fullscreen 0)")
            }, dispIdx);
            launchContent.Children.Add(_cmbGameDisplayMode);

            launchContent.Children.Add(CreateSubLabel(L10n.T("附加启动参数（可选，例如：-screen-width 1920 -screen-height 1080）", "Extra Launch Arguments (optional, e.g. -screen-width 1920 -screen-height 1080)")));
            _txtLaunchArgs = HoYoControls.CreateRoundedTextBox(_config.GameLaunchArgs, L10n.T("附加到游戏主程序的命令行参数", "Extra CLI arguments passed to game executable"));
            launchContent.Children.Add(_txtLaunchArgs);
            launchContent.Children.Add(HoYoControls.CreateCardDivider());
            launchContent.Children.Add(HoYoControls.CreateToggleRow(
                L10n.T("以管理员身份启动游戏客户端", "Launch Game as Administrator"),
                L10n.T("部分补丁加载或特定系统权限下可开启此项", "Enable if elevated privileges are required on your system"),
                _config.RunGameAsAdmin,
                out _tglRunAsAdmin));
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("启动行为配置", "Launch Behavior"), launchContent));

            return sp;
        }

        private void RefreshClientStatusLabel()
        {
            if (_config.HasValidClient())
            {
                string patchFlavor = _config.IsGlobalClient() ? "OS 7.3.0" : "CN 7.3.0";
                _lblClientStatus.Text = L10n.Tf(
                    "✓ 已匹配客户端：{0} · v{1}（{2} → 自动使用内置 {3} 补丁）",
                    "✓ Matched Client: {0} · v{1} ({2} -> Built-in {3} Patch)",
                    string.IsNullOrEmpty(_config.DetectedRegion) ? L10n.T("原神客户端", "Genshin Client") : _config.DetectedRegion,
                    string.IsNullOrEmpty(_config.DetectedVersion) ? L10n.T("未知", "Unknown") : _config.DetectedVersion,
                    _config.ClientExecutable,
                    patchFlavor);
                _lblClientStatus.Foreground = UiTheme.SuccessGreen;
                _clientStatusBadge.Background = UiTheme.BrushFromHex("#1A34D399");
                _clientStatusBadge.BorderBrush = UiTheme.BrushFromHex("#4434D399");
                _clientStatusBadge.BorderThickness = new Thickness(1);
            }
            else
            {
                _lblClientStatus.Text = L10n.T(
                    "尚未匹配客户端（主界面将保留官方 7.3.0 下载入口与快速定位按钮）",
                    "No client matched yet (main screen shows Official 7.3.0 Download & Locate Client buttons)");
                _lblClientStatus.Foreground = UiTheme.WarningAmber;
                _clientStatusBadge.Background = UiTheme.BrushFromHex("#1AFBBF24");
                _clientStatusBadge.BorderBrush = UiTheme.BrushFromHex("#44FBBF24");
                _clientStatusBadge.BorderThickness = new Thickness(1);
            }
        }

        private UIElement BuildPatchTab()
        {
            StackPanel sp = new StackPanel();
            StackPanel toggleCard = new StackPanel();

            Border builtInBadge = new Border
            {
                Background = UiTheme.BrushFromHex("#1A34D399"),
                BorderBrush = UiTheme.BrushFromHex("#4434D399"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };
            bool hasCn = PatchBackupEngine.HasBuiltInAstrolabeResource(false);
            bool hasOs = PatchBackupEngine.HasBuiltInAstrolabeResource(true);
            long cnSize = PatchBackupEngine.GetBuiltInAstrolabeSize(false);
            long osSize = PatchBackupEngine.GetBuiltInAstrolabeSize(true);
            string badgeText;
            if (hasCn && hasOs)
            {
                badgeText = L10n.Tf(
                    "✓ 已内置双版本 7.3.0 Astrolabe.dll 补丁：国服 CN ({0:0.0} KB) + 国际服 OS ({1:0.0} KB) · 按客户端自动匹配替换",
                    "✓ Dual Built-in 7.3.0 Astrolabe.dll Patches Ready: CN ({0:0.0} KB) + Global OS ({1:0.0} KB) · Auto-matched by client",
                    cnSize / 1024.0, osSize / 1024.0);
            }
            else if (hasCn)
            {
                badgeText = L10n.Tf("✓ 已内置 CN 7.3.0 Astrolabe.dll 补丁（{0:0.0} KB）", "✓ Built-in CN 7.3.0 Astrolabe.dll ready ({0:0.0} KB)", cnSize / 1024.0);
            }
            else if (hasOs)
            {
                badgeText = L10n.Tf("✓ 已内置 OS 7.3.0 Astrolabe.dll 补丁（{0:0.0} KB）", "✓ Built-in OS 7.3.0 Astrolabe.dll ready ({0:0.0} KB)", osSize / 1024.0);
            }
            else
            {
                badgeText = L10n.T("未检测到内置 Astrolabe.dll 资源", "No built-in Astrolabe.dll resource found");
            }
            builtInBadge.Child = new TextBlock
            {
                Text = badgeText,
                Foreground = (hasCn || hasOs) ? UiTheme.SuccessGreen : UiTheme.WarningAmber,
                FontSize = 12.2,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap
            };
            toggleCard.Children.Add(builtInBadge);

            toggleCard.Children.Add(HoYoControls.CreateToggleRow(
                L10n.T("启用启动器内置 Astrolabe.dll 补丁（CN / OS 7.3.0 自动识别）", "Enable Built-in Astrolabe.dll Patch (Auto CN / OS 7.3.0)"),
                L10n.T("免手动放置，按 YuanShen.exe / GenshinImpact.exe 自动释出对应 7.3.0 补丁，退出自动还原", "Automatically injects matching CN or OS 7.3.0 patch from launcher binary and restores on exit"),
                _config.EnableBuiltInAstrolabePatch,
                out _tglBuiltInAstrolabe));
            toggleCard.Children.Add(HoYoControls.CreateCardDivider());
            toggleCard.Children.Add(HoYoControls.CreateToggleRow(
                L10n.T("启动游戏时自动备份官服并应用补丁", "Auto Backup Official Files & Apply Patches on Launch"),
                L10n.T("替换前对官服原文件执行 SHA-256 校验与独立备份，绝不破坏原文件", "Computes SHA-256 & backs up official files before patching"),
                _config.EnablePatchOnLaunch,
                out _tglEnablePatch));
            toggleCard.Children.Add(HoYoControls.CreateCardDivider());
            toggleCard.Children.Add(HoYoControls.CreateToggleRow(
                L10n.T("退出游戏后自动无损还原官服补丁", "Auto Restore Official Files on Game Exit"),
                L10n.T("监听游戏进程完全退出后自动恢复备份并清理新增的补丁文件", "Watches game process exit and restores original official files losslessly"),
                _config.AutoRestoreOnExit,
                out _tglAutoRestore));
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("内置补丁与官服保护开关", "Built-in Patches & Protection"), toggleCard));

            StackPanel srcCard = new StackPanel();
            srcCard.Children.Add(CreateSubLabel(L10n.T("额外外部补丁来源模式（可补充或覆盖内置补丁）", "Extra External Patch Source Mode (supplements or overrides built-in patch)")));
            _cmbPatchMode = HoYoControls.CreateDarkComboBox(new string[]
            {
                L10n.T("同时使用补丁目录 + 单文件映射（推荐）", "Patch Folder + Custom Mappings (Recommended)"),
                L10n.T("仅使用补丁目录镜像（按目录相对路径替换）", "Patch Folder Mirror Only"),
                L10n.T("仅使用下方自定义单文件映射列表", "Custom File Mappings Only")
            }, _config.PatchMode == "Directory" ? 1 : (_config.PatchMode == "Mappings" ? 2 : 0));
            srcCard.Children.Add(_cmbPatchMode);

            srcCard.Children.Add(CreateSubLabel(L10n.T("外部补丁文件夹路径", "External Patch Folder Path")));
            _txtPatchDir = HoYoControls.CreateRoundedTextBox(_config.PatchDirectory, L10n.T("可选：放入额外补丁文件", "Optional extra patch directory"));
            srcCard.Children.Add(CreateBrowseRow(_txtPatchDir, L10n.T("选择文件夹", "Browse"), () =>
            {
                string folder = ModernFolderDialog.PickFolder(_ownerWindow, L10n.T("选择外部补丁文件夹", "Select External Patch Folder"), _txtPatchDir.Text);
                if (!string.IsNullOrWhiteSpace(folder)) _txtPatchDir.Text = folder;
            }));
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("外部补丁目录（可选）", "External Patch Directory (Optional)"), srcCard));

            // Inline custom file mapping card (ZERO extra popup windows!)
            StackPanel mapCard = new StackPanel();
            Border listBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = UiTheme.ObsidianTonal0,
                BorderBrush = UiTheme.BrushFromHex("#1AFFFFFF"),
                BorderThickness = new Thickness(1),
                Height = 96
            };
            _lstMappings = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ItemContainerStyle = HoYoControls.GetDarkListBoxItemStyle(),
                FontSize = 12
            };
            RefreshMappingList();
            listBorder.Child = _lstMappings;
            mapCard.Children.Add(listBorder);

            Grid addGrid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _txtNewMapSource = HoYoControls.CreateRoundedTextBox(string.Empty, L10n.T("点击右侧选择本地补丁文件", "Pick local patch file"));
            Grid.SetColumn(_txtNewMapSource, 0);
            addGrid.Children.Add(_txtNewMapSource);

            _txtNewMapTarget = HoYoControls.CreateRoundedTextBox(string.Empty, L10n.T("目标相对路径，如 mhypbase.dll", "Target relative path, e.g. mhypbase.dll"));
            Grid.SetColumn(_txtNewMapTarget, 2);
            addGrid.Children.Add(_txtNewMapTarget);

            Button btnPickMap = UiTheme.CreateStyledButton(L10n.T("选文件", "Pick File"), UiTheme.BrushFromHex("#1AFFFFFF"), UiTheme.BrushFromHex("#2EFFFFFF"), UiTheme.TextPrimary, 38, 8, 12);
            btnPickMap.Click += (s, e) =>
            {
                string f = BrowseFile(L10n.T("选择本地补丁文件", "Select Local Patch File"), "All Files (*.*)|*.*|DLL (*.dll)|*.dll", _txtNewMapSource.Text);
                if (!string.IsNullOrEmpty(f))
                {
                    _txtNewMapSource.Text = f;
                    if (string.IsNullOrWhiteSpace(_txtNewMapTarget.Text))
                        _txtNewMapTarget.Text = Path.GetFileName(f);
                }
            };
            Grid.SetColumn(btnPickMap, 4);
            addGrid.Children.Add(btnPickMap);
            mapCard.Children.Add(addGrid);

            StackPanel mapBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            Button btnAddMap = UiTheme.CreateStyledButton(L10n.T("添加映射", "Add Mapping"), UiTheme.BrushFromHex("#1EFFFFFF"), UiTheme.BrushFromHex("#30FFFFFF"), UiTheme.TextPrimary, 32, 8, 12.2);
            btnAddMap.Margin = new Thickness(0, 0, 8, 0);
            btnAddMap.Click += (s, e) =>
            {
                string src = (_txtNewMapSource.Text ?? string.Empty).Trim();
                string dst = (_txtNewMapTarget.Text ?? string.Empty).Trim().TrimStart('\\', '/');
                if (string.IsNullOrEmpty(src) || !File.Exists(src))
                {
                    Notify(L10n.T("请先选择有效的本地补丁文件。", "Please pick a valid local patch file first."), UiTheme.WarningAmber);
                    return;
                }
                if (string.IsNullOrEmpty(dst)) dst = Path.GetFileName(src);
                _workingMappings.Add(new PatchFileMapping { Enabled = true, SourceFile = src, TargetRelativePath = dst });
                _txtNewMapSource.Clear();
                _txtNewMapTarget.Clear();
                RefreshMappingList();
            };
            mapBtns.Children.Add(btnAddMap);

            Button btnDelMap = UiTheme.CreateStyledButton(L10n.T("移除选中", "Remove"), UiTheme.BrushFromHex("#1FF87171"), UiTheme.BrushFromHex("#3CF87171"), UiTheme.DangerRed, 32, 8, 12.2);
            btnDelMap.Margin = new Thickness(0, 0, 8, 0);
            btnDelMap.Click += (s, e) =>
            {
                int idx = _lstMappings.SelectedIndex;
                if (idx >= 0 && idx < _workingMappings.Count)
                {
                    _workingMappings.RemoveAt(idx);
                    RefreshMappingList();
                }
            };
            mapBtns.Children.Add(btnDelMap);

            Button btnRestoreNow = UiTheme.CreateStyledButton(L10n.T("立即还原官服备份", "Restore Official Now"), UiTheme.BrushFromHex("#2434D399"), UiTheme.BrushFromHex("#4234D399"), UiTheme.SuccessGreen, 32, 8, 12.2);
            btnRestoreNow.Click += (s, e) =>
            {
                PatchOperationResult res = _patchEngine.RestoreOfficialFiles();
                Notify(res.Message, res.Success ? UiTheme.SuccessGreen : UiTheme.WarningAmber);
            };
            mapBtns.Children.Add(btnRestoreNow);
            mapCard.Children.Add(mapBtns);

            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("单文件映射与手动还原", "Custom File Mappings & Manual Restore"), mapCard));
            return sp;
        }

        private void RefreshMappingList()
        {
            _lstMappings.Items.Clear();
            if (_workingMappings.Count == 0)
            {
                _lstMappings.Items.Add(L10n.T("暂无额外单文件映射（内置 CN / OS 7.3.0 Astrolabe.dll 已自动生效）", "No extra file mappings (built-in CN / OS 7.3.0 Astrolabe.dll active automatically)"));
                return;
            }
            foreach (PatchFileMapping m in _workingMappings)
                _lstMappings.Items.Add(string.Format("{0}   →   {1}\\{2}", Path.GetFileName(m.SourceFile), L10n.T("客户端", "Client"), m.TargetRelativePath));
        }

        private UIElement BuildServerTab()
        {
            StackPanel sp = new StackPanel();

            // Quick launch banner for GitHub AstaPS JAR + Java 21 / MongoDB Auto-Deploy Center
            if (_onOpenServerDeploy != null)
            {
                StackPanel deployBanner = new StackPanel();
                deployBanner.Children.Add(new TextBlock
                {
                    Text = L10n.T(
                        "可直接从 GitHub (MeChen618/AstaPS) 拉取已编译好的 JAR 发行版，并一键下载配置便携版 Java 21、MongoDB、7.3.0 资源包与 config.json。",
                        "Pull pre-compiled AstaPS JAR releases directly from GitHub and auto-install portable Java 21, MongoDB, 7.3.0 resources & config.json."),
                    Foreground = UiTheme.TextSecondary,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18,
                    Margin = new Thickness(0, 0, 0, 10)
                });
                Button btnOpenDeploy = UiTheme.CreateStyledButton(
                    L10n.T("打开 GitHub AstaPS 拉取与环境一键部署中心", "Open GitHub AstaPS & Runtime Deploy Center"),
                    UiTheme.GoldPrimary,
                    UiTheme.GoldHover,
                    UiTheme.GoldTextDark, 36, 18, 12.6);
                btnOpenDeploy.Padding = new Thickness(18, 0, 18, 0);
                btnOpenDeploy.HorizontalAlignment = HorizontalAlignment.Left;
                btnOpenDeploy.Click += (s, e) => _onOpenServerDeploy();
                deployBanner.Children.Add(btnOpenDeploy);
                sp.Children.Add(HoYoControls.CreateSettingCard(
                    L10n.T("GitHub 服务端拉取与环境一键部署", "GitHub Pull & Environment Auto-Deploy"),
                    deployBanner));
            }

            StackPanel srvCard = new StackPanel();
            srvCard.Children.Add(CreateSubLabel(L10n.T("服务端启动方式", "Server Launch Mode")));
            _cmbServerMode = HoYoControls.CreateDarkComboBox(new string[]
            {
                L10n.T("通过 Java 直接启动 .jar（推荐用于 AstaPS）", "Launch .jar via Java (Recommended for AstaPS)"),
                L10n.T("运行启动脚本或可执行程序（.bat / .cmd / .exe）", "Run Custom Script / Executable (.bat / .cmd / .exe)")
            }, _config.ServerStartMode == "ScriptOrExe" ? 1 : 0);
            srvCard.Children.Add(_cmbServerMode);

            srvCard.Children.Add(CreateSubLabel(L10n.T("AstaPS 服务端 .jar 路径（Jar 模式必填）", "AstaPS Server .jar Path (Jar Mode)")));
            _txtServerJar = HoYoControls.CreateRoundedTextBox(_config.ServerJarPath, "D:\\AstaLauncher\\server\\AstaPS.jar");
            srvCard.Children.Add(CreateBrowseRow(_txtServerJar, L10n.T("选择 Jar", "Select Jar"), () =>
            {
                string f = BrowseFile(L10n.T("选择 AstaPS 服务端 Jar 文件", "Select AstaPS Server Jar File"), "Java Archive (*.jar)|*.jar|All Files (*.*)|*.*", _txtServerJar.Text);
                if (!string.IsNullOrEmpty(f))
                {
                    _txtServerJar.Text = f;
                    if (string.IsNullOrWhiteSpace(_txtServerDir.Text))
                        _txtServerDir.Text = Path.GetDirectoryName(f);
                }
            }));

            srvCard.Children.Add(CreateSubLabel(L10n.T("服务端启动脚本 / 程序路径（脚本模式必填）", "Server Script / Executable Path (Script Mode)")));
            _txtServerScript = HoYoControls.CreateRoundedTextBox(_config.ServerScriptPath, "D:\\AstaLauncher\\start.bat");
            srvCard.Children.Add(CreateBrowseRow(_txtServerScript, L10n.T("选择脚本", "Select Script"), () =>
            {
                string f = BrowseFile(L10n.T("选择服务端启动脚本或程序", "Select Server Script / Exe"), "Executable (*.bat;*.cmd;*.exe)|*.bat;*.cmd;*.exe|All Files (*.*)|*.*", _txtServerScript.Text);
                if (!string.IsNullOrEmpty(f))
                {
                    _txtServerScript.Text = f;
                    if (string.IsNullOrWhiteSpace(_txtServerDir.Text))
                        _txtServerDir.Text = Path.GetDirectoryName(f);
                }
            }));

            srvCard.Children.Add(CreateSubLabel(L10n.T("服务端工作目录（留空自动使用 Jar / 脚本所在目录）", "Server Working Directory (auto-inferred if empty)")));
            _txtServerDir = HoYoControls.CreateRoundedTextBox(_config.ServerDirectory, L10n.T("AstaPS 服务端工作目录", "AstaPS server working directory"));
            srvCard.Children.Add(CreateBrowseRow(_txtServerDir, L10n.T("选择目录", "Browse"), () =>
            {
                string d = ModernFolderDialog.PickFolder(_ownerWindow, L10n.T("选择 AstaPS 服务端工作目录", "Select AstaPS Server Working Directory"), _txtServerDir.Text);
                if (!string.IsNullOrWhiteSpace(d)) _txtServerDir.Text = d;
            }));
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("AstaPS 服务端路径与模式", "AstaPS Server Path & Mode"), srvCard));

            StackPanel jvmCard = new StackPanel();
            jvmCard.Children.Add(CreateSubLabel(L10n.T("Java 路径（未配置环境变量请指定 JDK 21 的 java.exe）", "Java Runtime Path (JDK 21 java.exe)")));
            _txtJavaPath = HoYoControls.CreateRoundedTextBox(_config.JavaPath, "java.exe");
            jvmCard.Children.Add(CreateBrowseRow(_txtJavaPath, L10n.T("选择 java", "Select java"), () =>
            {
                string f = BrowseFile(L10n.T("选择 java.exe", "Select java.exe"), "Java (java.exe)|java.exe|Executable (*.exe)|*.exe", _txtJavaPath.Text);
                if (!string.IsNullOrEmpty(f)) _txtJavaPath.Text = f;
            }));

            Grid argsGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            argsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            argsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            argsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel leftJvm = new StackPanel();
            leftJvm.Children.Add(CreateSubLabel(L10n.T("JVM 参数", "JVM Arguments")));
            _txtJvmArgs = HoYoControls.CreateRoundedTextBox(_config.JvmArgs, "-Xms1G -Xmx4G");
            leftJvm.Children.Add(_txtJvmArgs);
            Grid.SetColumn(leftJvm, 0);
            argsGrid.Children.Add(leftJvm);

            StackPanel rightSrv = new StackPanel();
            rightSrv.Children.Add(CreateSubLabel(L10n.T("服务端附加参数（可选）", "Extra Server Args (Optional)")));
            _txtServerArgs = HoYoControls.CreateRoundedTextBox(_config.ServerArgs, L10n.T("可选参数", "Optional args"));
            rightSrv.Children.Add(_txtServerArgs);
            Grid.SetColumn(rightSrv, 2);
            argsGrid.Children.Add(rightSrv);
            jvmCard.Children.Add(argsGrid);

            Grid extraGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
            extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            extraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel waitCol = new StackPanel();
            waitCol.Children.Add(CreateSubLabel(L10n.T("一键启动等待秒数", "Combo Launch Wait (s)")));
            _txtWaitSec = HoYoControls.CreateRoundedTextBox(_config.ServerWaitSecondsBeforeGame.ToString(), "6");
            waitCol.Children.Add(_txtWaitSec);
            Grid.SetColumn(waitCol, 0);
            extraGrid.Children.Add(waitCol);

            StackPanel statusCol = new StackPanel();
            statusCol.Children.Add(CreateSubLabel(L10n.T("状态接口探测 URL", "Status Probe URL")));
            _txtStatusUrl = HoYoControls.CreateRoundedTextBox(_config.ServerStatusUrl, "http://127.0.0.1:8088/api/status");
            statusCol.Children.Add(_txtStatusUrl);
            Grid.SetColumn(statusCol, 2);
            extraGrid.Children.Add(statusCol);
            jvmCard.Children.Add(extraGrid);
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("运行环境与状态探测", "Runtime & Status Probe"), jvmCard));

            StackPanel mongoCard = new StackPanel();
            mongoCard.Children.Add(HoYoControls.CreateToggleRow(L10n.T("启动服务端前自动检查并拉起 MongoDB", "Auto-start Bundled MongoDB Before Server"), L10n.T("未安装系统服务时可自动拉起 mongod.exe", "Launches bundled mongod.exe automatically if port 27017 is idle"), _config.EnableMongoAutoStart, out _tglMongoAuto));
            mongoCard.Children.Add(HoYoControls.CreateCardDivider());
            mongoCard.Children.Add(CreateSubLabel(L10n.T("mongod.exe 路径（可选）", "mongod.exe Path (Optional)")));
            _txtMongoExe = HoYoControls.CreateRoundedTextBox(_config.MongoExePath, "mongod.exe");
            mongoCard.Children.Add(CreateBrowseRow(_txtMongoExe, L10n.T("选择 mongod", "Select"), () =>
            {
                string f = BrowseFile(L10n.T("选择 mongod.exe", "Select mongod.exe"), "MongoDB (mongod.exe)|mongod.exe|All Files (*.*)|*.*", _txtMongoExe.Text);
                if (!string.IsNullOrEmpty(f)) _txtMongoExe.Text = f;
            }));
            mongoCard.Children.Add(CreateSubLabel(L10n.T("MongoDB 启动参数（可选）", "MongoDB Arguments (Optional)")));
            _txtMongoArgs = HoYoControls.CreateRoundedTextBox(_config.MongoArgs, "--dbpath ...");
            mongoCard.Children.Add(_txtMongoArgs);
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("MongoDB 联动（可选）", "MongoDB Integration (Optional)"), mongoCard));

            return sp;
        }

        private UIElement BuildAnimationTab()
        {
            StackPanel sp = new StackPanel();
            StackPanel mediaCard = new StackPanel();
            mediaCard.Children.Add(CreateSubLabel(L10n.T("背景动画 / 立绘文件（支持 MP4 / WMV / AVI / MOV / GIF / PNG / JPG）", "Custom Background Video / Image (MP4 / WMV / GIF / PNG / JPG)")));
            _txtMediaPath = HoYoControls.CreateRoundedTextBox(_config.BackgroundMediaPath, L10n.T("留空使用内置霜星动态背景", "Leave empty for built-in FrostStar scene"));
            mediaCard.Children.Add(CreateBrowseRow(_txtMediaPath, L10n.T("选择动画/图片", "Pick Media"), () =>
            {
                string f = BrowseFile(L10n.T("选择自定义背景动画或图片", "Choose Custom Background Media"),
                    "Media (*.mp4;*.wmv;*.avi;*.mov;*.gif;*.png;*.jpg;*.jpeg;*.bmp)|*.mp4;*.wmv;*.avi;*.mov;*.gif;*.png;*.jpg;*.jpeg;*.bmp|All Files (*.*)|*.*",
                    _txtMediaPath.Text);
                if (!string.IsNullOrEmpty(f)) _txtMediaPath.Text = f;
            }));

            Button btnClearMedia = UiTheme.CreateStyledButton(L10n.T("恢复内置默认动态霜星", "Reset to Built-in FrostStar"), UiTheme.BrushFromHex("#18FFFFFF"), UiTheme.BrushFromHex("#2EFFFFFF"), UiTheme.TextSecondary, 30, 8, 12);
            btnClearMedia.HorizontalAlignment = HorizontalAlignment.Left;
            btnClearMedia.Margin = new Thickness(0, 10, 0, 2);
            btnClearMedia.Click += (s, e) => { _txtMediaPath.Text = string.Empty; };
            mediaCard.Children.Add(btnClearMedia);

            mediaCard.Children.Add(HoYoControls.CreateCardDivider());
            Grid comboGrid = new Grid();
            comboGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            comboGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            comboGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel fitCol = new StackPanel();
            fitCol.Children.Add(CreateSubLabel(L10n.T("画面构图对齐", "Background Alignment")));
            _cmbFitMode = HoYoControls.CreateDarkComboBox(new string[] { L10n.T("右侧聚焦（角色靠右构图）", "Right Focus"), L10n.T("全屏居中铺满", "Center Fill") }, _config.BackgroundFitMode == "Fill" ? 1 : 0);
            fitCol.Children.Add(_cmbFitMode);
            Grid.SetColumn(fitCol, 0);
            comboGrid.Children.Add(fitCol);

            StackPanel themeCol = new StackPanel();
            themeCol.Children.Add(CreateSubLabel(L10n.T("内置默认动画主题", "Built-in Scene Theme")));
            int themeIdx = _config.BuiltinThemeStyle == "CelestialGold" ? 1 : (_config.BuiltinThemeStyle == "AbyssViolet" ? 2 : 0);
            _cmbBuiltinTheme = HoYoControls.CreateDarkComboBox(new string[] { L10n.T("霜星极夜（冰蓝深空）", "FrostStar Night"), L10n.T("晨曦星辉（暖金蓝调）", "Celestial Gold"), L10n.T("深空极光（星紫秘境）", "Abyss Violet") }, themeIdx);
            themeCol.Children.Add(_cmbBuiltinTheme);
            Grid.SetColumn(themeCol, 2);
            comboGrid.Children.Add(themeCol);
            mediaCard.Children.Add(comboGrid);

            mediaCard.Children.Add(HoYoControls.CreateCardDivider());
            mediaCard.Children.Add(HoYoControls.CreateToggleRow(L10n.T("启动器默认全屏显示", "Start Launcher in Fullscreen"), L10n.T("打开启动器时自动全屏（随时可按 F11、双击背景或右上角全屏按钮切换）", "Launch fullscreen automatically (toggle anytime via F11 or double-click)"), _config.StartInFullscreen, out _tglStartFullscreen));
            mediaCard.Children.Add(HoYoControls.CreateCardDivider());
            mediaCard.Children.Add(HoYoControls.CreateToggleRow(L10n.T("叠加柔和星屑光斑与 2.5D 视差动效", "Ambient Frost Particles & 2.5D Mouse Parallax"), L10n.T("锁定显示器刷新率渲染柔和漂浮光斑，增强层次感", "VSync-locked floating frost bokeh particles with smooth mouse parallax"), _config.EnableAmbientParticles, out _tglParticles));
            mediaCard.Children.Add(HoYoControls.CreateCardDivider());

            Grid sliderHeader = new Grid();
            sliderHeader.Children.Add(new TextBlock { Text = L10n.T("左侧渐变暗角浓度（保证标题清晰可读）", "Left Vignette Opacity (Hero Text Contrast)"), Foreground = UiTheme.TextPrimary, FontSize = 13, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center });
            _lblVignettePct = new TextBlock { Text = string.Format("{0:0}%", _config.LeftVignetteOpacity * 100), Foreground = UiTheme.GoldPrimary, FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            sliderHeader.Children.Add(_lblVignettePct);
            mediaCard.Children.Add(sliderHeader);

            _sldVignette = new Slider { Style = HoYoControls.GetDarkSliderStyle(), Minimum = 0.2, Maximum = 0.95, Value = _config.LeftVignetteOpacity, Margin = new Thickness(0, 6, 0, 0) };
            _sldVignette.ValueChanged += (s, e) => { _lblVignettePct.Text = string.Format("{0:0}%", _sldVignette.Value * 100); };
            mediaCard.Children.Add(_sldVignette);
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("右侧背景动画与视觉特效", "Background Video & Visual Effects"), mediaCard));

            StackPanel textCard = new StackPanel();
            Grid titleGrid = new Grid();
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel tCol = new StackPanel();
            tCol.Children.Add(CreateSubLabel(L10n.T("主大标题文字", "Hero Title")));
            _txtTitle = HoYoControls.CreateRoundedTextBox(_config.LauncherTitle, L10n.T("例如：星夜启程", "e.g. Starlit Departure"));
            tCol.Children.Add(_txtTitle);
            Grid.SetColumn(tCol, 0);
            titleGrid.Children.Add(tCol);

            StackPanel vCol = new StackPanel();
            vCol.Children.Add(CreateSubLabel(L10n.T("版本标签（留空自动读取客户端版本）", "Version Badge (auto-detected if empty)")));
            _txtCustomVersion = HoYoControls.CreateRoundedTextBox(_config.CustomVersionTag, L10n.T("留空自动同步", "Auto-sync if empty"));
            vCol.Children.Add(_txtCustomVersion);
            Grid.SetColumn(vCol, 2);
            titleGrid.Children.Add(vCol);
            textCard.Children.Add(titleGrid);

            textCard.Children.Add(CreateSubLabel(L10n.T("副标题标语（暖金色小字）", "Hero Subtitle")));
            _txtSubtitle = HoYoControls.CreateRoundedTextBox(_config.LauncherSubtitle, L10n.T("主标题下方标语", "Subtitle under hero heading"));
            textCard.Children.Add(_txtSubtitle);
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("主界面标题与标语", "Hero Branding Text"), textCard));

            return sp;
        }

        private UIElement BuildDownloadTab()
        {
            StackPanel sp = new StackPanel();
            StackPanel dlCard = new StackPanel();
            dlCard.Children.Add(CreateSubLabel(L10n.T("默认官方资源下载通道", "Default Official CDN Channel")));
            int regIdx = _config.OfficialRegion == "Global" ? 1 : (_config.OfficialRegion == "Custom" ? 2 : 0);
            _cmbOfficialRegion = HoYoControls.CreateDarkComboBox(new string[]
            {
                L10n.T("国服官方分发源（米哈游 7.3.0 Sophon）", "China Official CDN (miHoYo 7.3.0 Sophon)"),
                L10n.T("国际服官方分发源（HoYoverse 7.3.0 Sophon）", "Global Official CDN (HoYoverse 7.3.0 Sophon)"),
                L10n.T("自定义资源直链（HTTP / HTTPS）", "Custom Direct Archive URL (HTTP / HTTPS)")
            }, regIdx);
            dlCard.Children.Add(_cmbOfficialRegion);

            dlCard.Children.Add(CreateSubLabel(L10n.T("备用自定义资源下载直链 URL（仅当选择自定义直链时使用）", "Custom Archive Direct URL (used only in Custom mode)")));
            _txtDownloadUrl = HoYoControls.CreateRoundedTextBox(_config.ResourceDownloadUrl, "https://example.com/client.zip");
            dlCard.Children.Add(_txtDownloadUrl);

            dlCard.Children.Add(CreateSubLabel(L10n.T("下载保存目录（留空则保存到启动器目录下 downloads）", "Download Directory (defaults to launcher's downloads folder)")));
            _txtDownloadDir = HoYoControls.CreateRoundedTextBox(_config.ResourceDownloadDirectory, L10n.T("下载文件保存位置", "Target download directory"));
            dlCard.Children.Add(CreateBrowseRow(_txtDownloadDir, L10n.T("选择目录", "Browse"), () =>
            {
                string d = ModernFolderDialog.PickFolder(_ownerWindow, L10n.T("选择下载保存目录", "Select Download Directory"), _txtDownloadDir.Text);
                if (!string.IsNullOrWhiteSpace(d)) _txtDownloadDir.Text = d;
            }));

            dlCard.Children.Add(HoYoControls.CreateCardDivider());
            dlCard.Children.Add(HoYoControls.CreateToggleRow(L10n.T("下载 .zip 完成后自动解压并匹配客户端", "Auto-extract .zip & match client after download"), L10n.T("解压后若检测到原神目录将自动绑定", "Automatically binds detected client directory after completion"), _config.AutoExtractZipAfterDownload, out _tglAutoExtract));
            sp.Children.Add(HoYoControls.CreateSettingCard(L10n.T("官方资源与下载源配置", "Official CDN & Download Options"), dlCard));

            return sp;
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            if (_cmbLanguage != null)
            {
                string pickedLang = _cmbLanguage.SelectedIndex == 1 ? L10n.LangEn : L10n.LangZh;
                _config.Language = pickedLang;
                _config.LanguageSelected = true;
                L10n.SetLanguage(pickedLang);
            }
            string newClientDir = (_txtClientDir.Text ?? string.Empty).Trim();
            if (!string.Equals(newClientDir, _config.ClientDirectory, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(newClientDir))
                {
                    _config.ClientDirectory = string.Empty;
                    _config.ClientExecutable = string.Empty;
                    _config.DetectedVersion = string.Empty;
                    _config.DetectedRegion = string.Empty;
                }
                else
                {
                    ClientMatchResult m = ClientDetector.MatchDirectory(newClientDir);
                    if (m.Success)
                    {
                        _config.ClientDirectory = m.ClientDirectory;
                        _config.ClientExecutable = m.ExeName;
                        _config.DetectedVersion = m.Version;
                        _config.DetectedRegion = m.Region;
                    }
                    else
                    {
                        Notify(m.Message, UiTheme.WarningAmber);
                        return;
                    }
                }
            }
            string[] dispModes = new string[] { "Default", "Fullscreen", "Borderless", "Windowed" };
            int dIdx = _cmbGameDisplayMode != null ? _cmbGameDisplayMode.SelectedIndex : 0;
            _config.GameDisplayMode = (dIdx >= 0 && dIdx < dispModes.Length) ? dispModes[dIdx] : "Default";
            _config.GameLaunchArgs = (_txtLaunchArgs.Text ?? string.Empty).Trim();
            _config.RunGameAsAdmin = _tglRunAsAdmin.IsChecked;

            _config.EnablePatchOnLaunch = _tglEnablePatch.IsChecked;
            _config.EnableBuiltInAstrolabePatch = _tglBuiltInAstrolabe.IsChecked;
            _config.AutoRestoreOnExit = _tglAutoRestore.IsChecked;
            _config.PatchMode = _cmbPatchMode.SelectedIndex == 1 ? "Directory" : (_cmbPatchMode.SelectedIndex == 2 ? "Mappings" : "Both");
            _config.PatchDirectory = (_txtPatchDir.Text ?? string.Empty).Trim();
            _config.FileMappings = new List<PatchFileMapping>(_workingMappings);

            _config.ServerStartMode = _cmbServerMode.SelectedIndex == 1 ? "ScriptOrExe" : "Jar";
            _config.ServerDirectory = (_txtServerDir.Text ?? string.Empty).Trim();
            _config.ServerJarPath = (_txtServerJar.Text ?? string.Empty).Trim();
            _config.ServerScriptPath = (_txtServerScript.Text ?? string.Empty).Trim();
            _config.JavaPath = string.IsNullOrWhiteSpace(_txtJavaPath.Text) ? "java" : _txtJavaPath.Text.Trim();
            _config.JvmArgs = (_txtJvmArgs.Text ?? string.Empty).Trim();
            _config.ServerArgs = (_txtServerArgs.Text ?? string.Empty).Trim();
            _config.EnableMongoAutoStart = _tglMongoAuto.IsChecked;
            _config.MongoExePath = (_txtMongoExe.Text ?? string.Empty).Trim();
            _config.MongoArgs = (_txtMongoArgs.Text ?? string.Empty).Trim();
            int waitSec;
            _config.ServerWaitSecondsBeforeGame = int.TryParse(_txtWaitSec.Text, out waitSec) ? Math.Max(0, Math.Min(60, waitSec)) : 4;
            _config.ServerStatusUrl = (_txtStatusUrl.Text ?? string.Empty).Trim();

            _config.BackgroundMediaPath = (_txtMediaPath.Text ?? string.Empty).Trim();
            _config.BackgroundFitMode = _cmbFitMode.SelectedIndex == 1 ? "Fill" : "RightFocus";
            _config.BuiltinThemeStyle = _cmbBuiltinTheme.SelectedIndex == 1 ? "CelestialGold" : (_cmbBuiltinTheme.SelectedIndex == 2 ? "AbyssViolet" : "FrostStar");
            _config.StartInFullscreen = _tglStartFullscreen.IsChecked;
            _config.EnableAmbientParticles = _tglParticles.IsChecked;
            _config.LeftVignetteOpacity = _sldVignette.Value;
            _config.LauncherTitle = string.IsNullOrWhiteSpace(_txtTitle.Text) ? "星夜启程" : _txtTitle.Text.Trim();
            _config.LauncherSubtitle = (_txtSubtitle.Text ?? string.Empty).Trim();
            _config.CustomVersionTag = (_txtCustomVersion.Text ?? string.Empty).Trim();

            _config.OfficialRegion = _cmbOfficialRegion.SelectedIndex == 1 ? "Global" : (_cmbOfficialRegion.SelectedIndex == 2 ? "Custom" : "CN");
            _config.ResourceDownloadUrl = (_txtDownloadUrl.Text ?? string.Empty).Trim();
            _config.ResourceDownloadDirectory = (_txtDownloadDir.Text ?? string.Empty).Trim();
            _config.AutoExtractZipAfterDownload = _tglAutoExtract.IsChecked;

            if (_onSaved != null) _onSaved();
            if (_onClose != null) _onClose();
        }

        private void Notify(string msg, Brush color)
        {
            if (_notify != null) _notify(msg, color);
        }

        private static TextBlock CreateSubLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = UiTheme.TextSecondary,
                FontFamily = UiTheme.MainFont,
                FontSize = 12.2,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 6)
            };
        }

        private static Grid CreateBrowseRow(TextBox box, string buttonText, Action onClick)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(box, 0);
            g.Children.Add(box);

            Button btn = UiTheme.CreateStyledButton(buttonText, UiTheme.BrushFromHex("#24FFFFFF"), UiTheme.BrushFromHex("#3CFFFFFF"), UiTheme.TextPrimary, 38, 8, 12.5);
            btn.MinWidth = 94;
            btn.Click += (s, e) => onClick();
            Grid.SetColumn(btn, 2);
            g.Children.Add(btn);
            return g;
        }

        private string BrowseFile(string title, string filter, string initialFile)
        {
            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog();
            ofd.Title = title;
            ofd.Filter = filter;
            if (!string.IsNullOrWhiteSpace(initialFile))
            {
                string dir = Path.GetDirectoryName(initialFile);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    ofd.InitialDirectory = dir;
            }
            return ofd.ShowDialog(_ownerWindow) == true ? ofd.FileName : null;
        }
    }
}
