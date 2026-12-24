using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using AstaPSLauncher.Models;
using AstaPSLauncher.Services;
using AstaPSLauncher.UI.Panels;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;
using ShapePath = System.Windows.Shapes.Path;

namespace AstaPSLauncher.UI
{
    public class MainWindow : Window
    {
        private readonly string _appBaseDir;
        private readonly string _configPath;
        private LauncherConfig _config;
        private readonly PatchBackupEngine _patchEngine;
        private readonly ServerManager _serverManager;
        private readonly ResourceDownloader _downloader;

        // Visual core
        private readonly AnimatedBackgroundHost _bgHost;
        private readonly Grid _windowInnerGrid;
        private readonly Border _innerEdge;
        private Border _btnFullscreen;
        private ShapePath _fullscreenIcon;
        private bool _isFullscreen;
        private double _restoreLeft;
        private double _restoreTop;
        private double _restoreWidth;
        private double _restoreHeight;

        // Dynamic localization updaters so switching zh-CN / en-US refreshes every main-window label instantly
        private readonly List<Action> _localizedUpdaters = new List<Action>();

        // Entrance choreography targets
        private readonly List<FrameworkElement> _heroEntranceItems = new List<FrameworkElement>();
        private readonly List<FrameworkElement> _rightBarEntranceItems = new List<FrameworkElement>();
        private FrameworkElement _bottomRightEntranceTarget;

        // Left sidebar controls
        private readonly Border _gameIconFrame;
        private readonly Border _gameActivePill;
        private readonly Image _gameIconImage;
        private readonly ShapePath _gameIconFallback;
        private readonly Ellipse _gameStatusDot;
        private readonly Ellipse _gameStatusPulseRing;

        // Hero left branding
        private readonly TextBlock _lblTopBrand;
        private readonly TextBlock _lblVersionTag;
        private readonly Ellipse _heroStatusDot;
        private readonly Ellipse _heroStatusPulse;
        private readonly TextBlock _lblHeroTitle;
        private readonly TextBlock _lblHeroSubtitle;
        private readonly Button _btnPauseAnim;
        private readonly ShapePath _pauseAnimIcon;

        // React Bits ClickSpark visual overlay
        private readonly ClickSparkLayer _clickSparkLayer;

        // Bottom-right HoYoPlay cluster
        private readonly Button _btnLocateExisting;
        private readonly Border _mainCapsuleBorder;
        private readonly SolidColorBrush _mainCapsuleBgBrush;
        private readonly DropShadowEffect _mainCapsuleShadow;
        private readonly TranslateTransform _capsuleShimmerTransform;
        private readonly Grid _mainCapsuleGrid;
        private readonly StackPanel _capsuleReadyPanel;
        private readonly TextBlock _capsuleReadyTitle;
        private readonly Border _capsulePlayBadge;
        private readonly Ellipse _capsuleServerDot;
        private readonly TextBlock _capsuleReadySub;

        private readonly Grid _capsuleProgressPanel;
        private readonly CircularProgressRing _progressRing;
        private readonly TextBlock _progressTitle;
        private readonly TextBlock _progressSub;

        private readonly Button _btnMenuCircle;
        private readonly RotateTransform _menuCircleIconRotate;

        // Hover Server Popover above the main Start Game capsule
        private readonly Grid _hoverServerPopover;
        private readonly Ellipse _popServerDot;
        private readonly Ellipse _popServerPulseRing;
        private readonly TextBlock _popServerStatus;
        private readonly TextBlock _popPatchStatus;
        private readonly Button _popBtnToggleServer;
        private readonly Button _popBtnComboLaunch;
        private readonly Button _popBtnDirectLaunch;
        private readonly DispatcherTimer _hoverCloseTimer;
        private bool _hoverPopoverShown;

        // Context menu popup for circular ≡ button (auto-expands on hover!)
        private readonly Grid _hamburgerMenuPopup;
        private readonly DispatcherTimer _menuHoverCloseTimer;
        private bool _hamburgerMenuShown;

        // Periodic subtle shimmer sweep on main golden capsule
        private readonly DispatcherTimer _idleShimmerTimer;

        // Floating Dynamic Island toast notification
        private readonly Border _toastBorder;
        private readonly Ellipse _toastDot;
        private readonly Border _toastProgressBar;
        private readonly TextBlock _toastText;
        private readonly DispatcherTimer _toastTimer;

        // Integrated in-window overlay host (zero extra OS windows!)
        private readonly OverlayHost _overlayHost;

        // Active runtime state
        private bool _isBusy;
        private bool _isDownloading;
        private bool _isGameRunning;
        private bool _isClosing;
        private string _mountedAsciiDrive;
        private CancellationTokenSource _downloadCts;
        private CancellationTokenSource _gameWatchCts;

        public MainWindow()
        {
            _appBaseDir = AppDomain.CurrentDomain.BaseDirectory;
            _configPath = Path.Combine(_appBaseDir, "launcher_config.json");
            _patchEngine = new PatchBackupEngine(_appBaseDir);
            _serverManager = new ServerManager();
            _downloader = new ResourceDownloader();

            LoadOrInitializeConfig();
            L10n.SetLanguage(_config.Language);

            Title = "AstaLauncher";
            // True GPU hardware-accelerated frameless window with Windows 11 DWM native rounded corners & shadow!
            DwmHelper.ConfigureHardwareRoundedWindow(this, true);

            Rect workArea = SystemParameters.WorkArea;
            double scale = Math.Min(1.0, Math.Min((workArea.Width - 64.0) / 1200.0, (workArea.Height - 56.0) / 675.0));
            scale = Math.Max(0.74, scale);
            Width = Math.Round(1200.0 * scale);
            Height = Math.Round(675.0 * scale);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = UiTheme.MainFont;

            // Inner fixed 1200x675 design canvas cleanly scaled by Viewbox for crisp 16:9 fidelity on every DPI
            _windowInnerGrid = new Grid { Width = 1200, Height = 675, ClipToBounds = true };

            // 1. Background custom animation & 2.5D mouse parallax layer
            _bgHost = new AnimatedBackgroundHost();
            _bgHost.MouseLeftButtonDown += (s, e) =>
            {
                SetHamburgerMenuVisible(false);
                if (e.ClickCount == 2)
                {
                    e.Handled = true;
                    ToggleFullscreen();
                    return;
                }
                if (!_isFullscreen && e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            _windowInnerGrid.Children.Add(_bgHost);

            // Feed smooth normalized cursor position into background parallax
            MouseMove += (s, e) =>
            {
                Point p = e.GetPosition(this);
                if (ActualWidth > 10 && ActualHeight > 10)
                {
                    double nx = (p.X / ActualWidth) * 2.0 - 1.0;
                    double ny = (p.Y / ActualHeight) * 2.0 - 1.0;
                    _bgHost.SetMouseParallax(nx, ny);
                }
            };
            MouseLeave += (s, e) => _bgHost.SetMouseParallax(0, 0);

            // 2. Left translucent vertical rail (exact 64px HoYoPlay rail + glowing active bar + hover motion)
            Border leftRail = BuildLeftSidebar(
                out _gameIconFrame,
                out _gameActivePill,
                out _gameIconImage,
                out _gameIconFallback,
                out _gameStatusDot,
                out _gameStatusPulseRing);
            _windowInnerGrid.Children.Add(leftRail);

            // 3. Top-right window controls (Cult UI sleek horizontal glass pill matching right Dock)
            Border topRightControls = BuildTopRightControls();
            _windowInnerGrid.Children.Add(topRightControls);

            // 4. Right vertical Cult UI floating frost glass dock with macOS magnification wave!
            Border rightFloatingBar = BuildRightFloatingToolbar();
            _windowInnerGrid.Children.Add(rightFloatingBar);

            // 5. Left hero branding & animation toggle (NO announcement block below!)
            Grid heroBlock = BuildHeroBranding(
                out _lblTopBrand,
                out _lblVersionTag,
                out _heroStatusDot,
                out _heroStatusPulse,
                out _lblHeroTitle,
                out _lblHeroSubtitle,
                out _btnPauseAnim,
                out _pauseAnimIcon);
            _windowInnerGrid.Children.Add(heroBlock);

            // 6. Bottom-right signature HoYoPlay action capsule (with golden shimmer sweep & spring hover) + ≡ button
            Grid bottomRightCluster = BuildBottomRightCluster(
                out _btnLocateExisting,
                out _mainCapsuleBorder,
                out _mainCapsuleBgBrush,
                out _mainCapsuleShadow,
                out _capsuleShimmerTransform,
                out _mainCapsuleGrid,
                out _capsuleReadyPanel,
                out _capsuleReadyTitle,
                out _capsulePlayBadge,
                out _capsuleServerDot,
                out _capsuleReadySub,
                out _capsuleProgressPanel,
                out _progressRing,
                out _progressTitle,
                out _progressSub,
                out _btnMenuCircle,
                out _menuCircleIconRotate);
            _bottomRightEntranceTarget = bottomRightCluster;
            _windowInnerGrid.Children.Add(bottomRightCluster);

            // 7. Hover Server Popover (silky spring slide-up above Start Game button on mouse hover)
            _hoverServerPopover = BuildHoverServerPopover(
                out _popServerDot,
                out _popServerPulseRing,
                out _popServerStatus,
                out _popPatchStatus,
                out _popBtnToggleServer,
                out _popBtnComboLaunch,
                out _popBtnDirectLaunch);
            _windowInnerGrid.Children.Add(_hoverServerPopover);

            // 8. Hamburger ≡ animated popup menu
            _hamburgerMenuPopup = BuildHamburgerMenuPopup();
            _windowInnerGrid.Children.Add(_hamburgerMenuPopup);

            // 9. Unified in-window overlay host (Settings / Console / Patch / Download / About)
            _overlayHost = new OverlayHost();
            _windowInnerGrid.Children.Add(_overlayHost);

            // 10. Cult UI Dynamic Island toast notification banner (floats above overlays too!)
            _toastBorder = BuildToastBanner(out _toastDot, out _toastProgressBar, out _toastText);
            _windowInnerGrid.Children.Add(_toastBorder);

            // 11. React Bits ClickSpark top-most zero-hit-test particle spark layer
            _clickSparkLayer = new ClickSparkLayer();
            _windowInnerGrid.Children.Add(_clickSparkLayer);
            _windowInnerGrid.PreviewMouseLeftButtonDown += (s, e) =>
            {
                Point pt = e.GetPosition(_windowInnerGrid);
                _clickSparkLayer.TriggerSpark(pt, UiTheme.ColorFromHex("#FFE8ECF5"), UiTheme.ColorFromHex("#FFFFD966"));
            };

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.F11)
                {
                    ToggleFullscreen();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    if (_overlayHost.IsOverlayOpen)
                    {
                        _overlayHost.CloseOverlay();
                        e.Handled = true;
                    }
                    else if (_isFullscreen)
                    {
                        SetFullscreen(false);
                        e.Handled = true;
                    }
                }
            };

            // Delicate inner specular top-highlight edge
            _innerEdge = new Border();
            _innerEdge.BorderBrush = UiTheme.BrushFromHex("#24FFFFFF");
            _innerEdge.BorderThickness = new Thickness(1);
            _innerEdge.IsHitTestVisible = false;
            _windowInnerGrid.Children.Add(_innerEdge);

            Viewbox mainViewbox = new Viewbox();
            mainViewbox.Stretch = Stretch.Uniform;
            mainViewbox.Child = _windowInnerGrid;
            Content = mainViewbox;

            // Timers
            _hoverCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _hoverCloseTimer.Tick += (s, e) =>
            {
                _hoverCloseTimer.Stop();
                SetHoverPopoverVisible(false);
            };

            _menuHoverCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _menuHoverCloseTimer.Tick += (s, e) =>
            {
                _menuHoverCloseTimer.Stop();
                SetHamburgerMenuVisible(false);
            };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.0) };
            _toastTimer.Tick += (s, e) =>
            {
                _toastTimer.Stop();
                HideToast();
            };

            // Gentle periodic golden light-sweep gleam across main capsule (signature HoYoPlay polish!)
            _idleShimmerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.6) };
            _idleShimmerTimer.Tick += (s, e) =>
            {
                if (!_isBusy && !_isDownloading && !_isGameRunning && IsActive)
                {
                    MotionHelper.TriggerLightSweep(_capsuleShimmerTransform, -110, 310, 760);
                }
            };
            _idleShimmerTimer.Start();

            // Wire server & patch events
            _serverManager.RunningStateChanged += (running) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    RefreshLauncherStateUi();
                    ShowToast(
                        running
                            ? L10n.T("AstaPS 服务端已启动运行", "AstaPS server started")
                            : L10n.T("AstaPS 服务端已停止", "AstaPS server stopped"),
                        running ? UiTheme.SuccessGreen : UiTheme.TextSecondary);
                }));
            };

            _patchEngine.ProgressChanged += (pct, msg) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_isBusy && !_isDownloading)
                    {
                        _progressRing.SetProgress(pct);
                        _progressSub.Text = msg;
                    }
                }));
            };

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            StateChanged += OnWindowStateChanged;
            Activated += (s, e) => { _bgHost.EnsureVideoAlive(true); };

            ApplyConfigToUi();
        }

        private void LoadOrInitializeConfig()
        {
            bool existed = File.Exists(_configPath);
            _config = JsonHelper.LoadFromFile<LauncherConfig>(_configPath);

            string defaultPatchDir = Path.Combine(_appBaseDir, "patches");
            string defaultServerDir = Path.Combine(_appBaseDir, "server");
            string defaultDownloadDir = Path.Combine(_appBaseDir, "downloads");

            if (string.IsNullOrWhiteSpace(_config.PatchDirectory) || !Directory.Exists(_config.PatchDirectory))
                _config.PatchDirectory = defaultPatchDir;
            if ((string.IsNullOrWhiteSpace(_config.ServerDirectory) || !Directory.Exists(_config.ServerDirectory)) && Directory.Exists(defaultServerDir))
                _config.ServerDirectory = defaultServerDir;
            if (string.IsNullOrWhiteSpace(_config.ResourceDownloadDirectory))
                _config.ResourceDownloadDirectory = defaultDownloadDir;

            // Auto-wire bundled portable runtime (JRE 21 + MongoDB) & newest AstaPS / grasscutter JAR!
            string bundledJava = Path.Combine(_appBaseDir, "runtime", "java", "bin", "java.exe");
            if (File.Exists(bundledJava) && (string.IsNullOrWhiteSpace(_config.JavaPath) || _config.JavaPath == "java" || !File.Exists(_config.JavaPath)))
            {
                _config.JavaPath = bundledJava;
            }

            bool mongoAutoWired = ServerEnvDeployService.TryAutoWireMongo(_config, _appBaseDir);

            string bundledJar = string.Empty;
            if (Directory.Exists(defaultServerDir))
            {
                string[] jars = Directory.GetFiles(defaultServerDir, "*.jar");
                if (jars.Length > 0)
                {
                    Array.Sort(jars, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                    bundledJar = jars[0];
                }
            }
            if (!string.IsNullOrEmpty(bundledJar) && File.Exists(bundledJar) && (string.IsNullOrWhiteSpace(_config.ServerJarPath) || !File.Exists(_config.ServerJarPath)))
            {
                _config.ServerStartMode = "Jar";
                _config.ServerDirectory = defaultServerDir;
                _config.ServerJarPath = bundledJar;
            }

            if (string.IsNullOrWhiteSpace(_config.ServerStatusUrl) || _config.ServerStatusUrl.Contains(":443/"))
            {
                _config.ServerStatusUrl = "http://127.0.0.1:8088/api/status";
            }

            if (!existed || string.IsNullOrWhiteSpace(_config.BackgroundMediaPath) || !File.Exists(_config.BackgroundMediaPath))
            {
                string bundledVideo = EnsureBundledBackgroundVideoExtracted();
                if (!string.IsNullOrEmpty(bundledVideo) && File.Exists(bundledVideo))
                {
                    _config.BackgroundMediaPath = bundledVideo;
                    _config.BackgroundFitMode = "Fill";
                    _config.EnableAmbientParticles = true; // Delicate VSync bokeh frost particles w/ 2.5D parallax
                    _config.LeftVignetteOpacity = 0.42;
                }
            }

            if (!existed || mongoAutoWired)
            {
                SaveConfig();
            }
        }

        private string EnsureBundledBackgroundVideoExtracted()
        {
            string localPath = Path.Combine(_appBaseDir, "assets", "background.mp4");
            try
            {
                if (File.Exists(localPath) && new FileInfo(localPath).Length > 0)
                {
                    return localPath;
                }
            }
            catch { }

            string fallbackPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AstaLauncher",
                "assets",
                "background.mp4"
            );

            try
            {
                using (Stream resStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AstaLauncher.Embedded.background.mp4"))
                {
                    if (resStream == null)
                    {
                        if (File.Exists(fallbackPath) && new FileInfo(fallbackPath).Length > 0)
                        {
                            return fallbackPath;
                        }
                        return string.Empty;
                    }

                    if (TryExtractResourceStream(resStream, localPath))
                    {
                        return localPath;
                    }
                }

                if (File.Exists(fallbackPath) && new FileInfo(fallbackPath).Length > 0)
                {
                    return fallbackPath;
                }

                using (Stream resStream2 = Assembly.GetExecutingAssembly().GetManifestResourceStream("AstaLauncher.Embedded.background.mp4"))
                {
                    if (resStream2 != null && TryExtractResourceStream(resStream2, fallbackPath))
                    {
                        return fallbackPath;
                    }
                }
            }
            catch { }

            return string.Empty;
        }

        private static bool TryExtractResourceStream(Stream source, string targetPath)
        {
            string tmpPath = targetPath + ".tmp";
            try
            {
                string dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(fs);
                }
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
                File.Move(tmpPath, targetPath);
                return File.Exists(targetPath) && new FileInfo(targetPath).Length > 0;
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                return false;
            }
        }

        private void SaveConfig()
        {
            try { JsonHelper.SaveToFileAtomic(_configPath, _config); }
            catch { }
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            if (_isFullscreen && WindowState == WindowState.Normal)
            {
                DwmHelper.ApplyDwmCornerAndFrame(this, true);
            }
            if (WindowState != WindowState.Minimized)
            {
                _bgHost.EnsureVideoAlive(true);
            }
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (_config.StartInFullscreen && !_isFullscreen)
            {
                SetFullscreen(true);
            }

            PlayLaunchEntranceChoreography();

            // Silently pre-warm official 7.3.0 Sophon manifest in background so Download panel opens instantaneously
            string warmupRegion = string.Equals(_config.OfficialRegion, "Global", StringComparison.OrdinalIgnoreCase) ? "Global" : "CN";
            Task.Run(() => OfficialPackageService.FetchOfficialManifestAsync(warmupRegion, false));

            PatchSession pending = _patchEngine.GetActiveSession();
            if (pending != null)
            {
                MessageBoxResult choice = MessageBox.Show(
                    this,
                    L10n.Tf(
                        "检测到上次运行残留了 {0} 个尚未还原的补丁文件（可能是上次异常退出了启动器）。\n\n是否立即将客户端还原回官服原版文件？",
                        "Detected {0} unrestored patch file(s) from an unexpected previous exit.\n\nRestore original official client files now?",
                        pending.Files.Count),
                    L10n.T("检测到未还原的官服备份", "Unrestored Official Backup Detected"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (choice == MessageBoxResult.Yes)
                {
                    PatchOperationResult res = _patchEngine.RestoreOfficialFiles();
                    ShowToast(res.Message, res.Success ? UiTheme.SuccessGreen : UiTheme.WarningAmber);
                }
            }

            RefreshLocalizedStrings();
            RefreshLauncherStateUi();

            // First-run language selection prompt (can also be switched anytime in Settings)
            if (!_config.LanguageSelected)
            {
                DispatcherTimer langPromptTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
                langPromptTimer.Tick += (ts, te) =>
                {
                    langPromptTimer.Stop();
                    ShowFirstRunLanguageSelector();
                };
                langPromptTimer.Start();
            }
        }

        private void ShowFirstRunLanguageSelector()
        {
            bool picked = false;
            LanguageWelcomePanel welcome = new LanguageWelcomePanel(lang =>
            {
                picked = true;
                _config.Language = lang;
                _config.LanguageSelected = true;
                L10n.SetLanguage(lang);

                // Match default official CDN & voice pack to chosen language on first launch
                if (!_config.HasValidClient())
                {
                    if (L10n.IsEnglish)
                    {
                        _config.OfficialRegion = "Global";
                        _config.DownloadAudioZhCn = false;
                        _config.DownloadAudioEnUs = true;
                    }
                    else
                    {
                        _config.OfficialRegion = "CN";
                        _config.DownloadAudioZhCn = true;
                        _config.DownloadAudioEnUs = false;
                    }
                    Task.Run(() => OfficialPackageService.FetchOfficialManifestAsync(_config.OfficialRegion, false));
                }

                SaveConfig();
                _overlayHost.CloseOverlay();
                RefreshLocalizedStrings();
                ApplyConfigToUi();
                ShowToast(
                    L10n.T("已切换为简体中文 · 随时可在设置中更改语言", "Switched to English · You can change language anytime in Settings"),
                    UiTheme.SuccessGreen);
            });

            _overlayHost.ShowPanel(welcome, () =>
            {
                if (!picked)
                {
                    _config.LanguageSelected = true;
                    SaveConfig();
                }
            });
        }

        private void RefreshLocalizedStrings()
        {
            Title = "AstaLauncher";
            foreach (Action updater in _localizedUpdaters)
            {
                try { updater(); } catch { }
            }
            if (_btnFullscreen != null)
            {
                _btnFullscreen.ToolTip = _isFullscreen
                    ? L10n.T("退出全屏 (F11 / Esc)", "Exit Fullscreen (F11 / Esc)")
                    : L10n.T("切换全屏 (F11)", "Toggle Fullscreen (F11)");
            }
        }

        private void PlayLaunchEntranceChoreography()
        {
            // Staggered HoYoPlay entrance choreography (smooth GPU slides & fades)
            for (int i = 0; i < _heroEntranceItems.Count; i++)
            {
                MotionHelper.PlayEntranceReveal(_heroEntranceItems[i], -14, 16, 0.98, 420, 60 + i * 55);
            }

            for (int i = 0; i < _rightBarEntranceItems.Count; i++)
            {
                MotionHelper.PlayEntranceReveal(_rightBarEntranceItems[i], 18, 0, 0.92, 340, 120 + i * 36);
            }

            if (_bottomRightEntranceTarget != null)
            {
                MotionHelper.PlayEntranceReveal(_bottomRightEntranceTarget, 0, 22, 0.96, 420, 200);
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isGameRunning || _patchEngine.HasPendingRestore())
            {
                MessageBoxResult r = MessageBox.Show(
                    this,
                    L10n.T(
                        "当前游戏正在运行或补丁尚未还原官服文件！\n\n如果现在关闭启动器，将无法在游戏退出后自动还原官服补丁。\n\n· 点击「是」：尝试立即强制还原官服文件并关闭\n· 点击「否」：取消关闭（保持启动器后台等待还原）",
                        "The game is currently running or official files have not been restored yet!\n\nClosing the launcher now prevents automatic official patch restoration on exit.\n\n• Yes: Force restore official files now and exit\n• No: Cancel closing and keep waiting in background"),
                    L10n.T("官服补丁保护提醒", "Official Patch Protection"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (r == MessageBoxResult.No)
                {
                    e.Cancel = true;
                    return;
                }

                PatchOperationResult res = _patchEngine.RestoreOfficialFiles();
                if (!res.Success)
                {
                    MessageBox.Show(this, res.Message, L10n.T("未能完全还原（下次打开启动器会自动提示继续还原）", "Incomplete Restore (will prompt again on next launch)"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            if (_serverManager.IsStarting)
            {
                MessageBoxResult sr = MessageBox.Show(
                    this,
                    L10n.T(
                        "AstaPS 服务端或 MongoDB 正在启动中，现在退出将取消启动并停止已拉起的托管进程。\n\n是否确认取消启动并退出？",
                        "AstaPS Server or MongoDB is currently starting. Exiting now will cancel startup and stop any managed processes already launched.\n\nCancel startup and exit?"),
                    L10n.T("取消启动确认", "Cancel Startup Confirmation"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (sr != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _isClosing = true;
                try { _serverManager.CancelStartupAndStopAsync(true).Wait(6500); } catch { }
            }
            else if (_serverManager.IsRunning)
            {
                MessageBoxResult sr = MessageBox.Show(
                    this,
                    L10n.T("AstaPS 服务端仍在后台运行，退出启动器时是否一并关闭服务端？", "AstaPS Server is still running in the background. Stop it when exiting?"),
                    L10n.T("关闭服务端确认", "Stop Server Confirmation"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                _isClosing = true;
                if (sr == MessageBoxResult.Yes)
                {
                    try { _serverManager.CancelStartupAndStopAsync(true).Wait(6500); } catch { }
                }
                else
                {
                    _serverManager.MarkClosing();
                }
            }
            else if (_serverManager.HasManagedMongoProcess)
            {
                _isClosing = true;
                try { _serverManager.CancelStartupAndStopAsync(true).Wait(3000); } catch { }
            }
            else
            {
                _isClosing = true;
                _serverManager.MarkClosing();
            }

            if (!string.IsNullOrEmpty(_mountedAsciiDrive))
            {
                PatchBackupEngine.UnmountAsciiDrive(_mountedAsciiDrive);
                _mountedAsciiDrive = null;
            }
            if (_downloadCts != null)
            {
                try { _downloadCts.Cancel(); } catch { }
            }
            _idleShimmerTimer.Stop();
            SaveConfig();
        }

        // ======================== Left Translucent Rail ========================

        private Border BuildLeftSidebar(
            out Border gameIconFrame,
            out Border gameActivePill,
            out Image gameIconImage,
            out ShapePath gameIconFallback,
            out Ellipse gameStatusDot,
            out Ellipse gameStatusPulseRing)
        {
            Border rail = new Border();
            rail.Width = 64;
            rail.HorizontalAlignment = HorizontalAlignment.Left;
            LinearGradientBrush railBg = new LinearGradientBrush();
            railBg.StartPoint = new Point(0, 0);
            railBg.EndPoint = new Point(0, 1);
            railBg.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#880C0D11"), 0.0));
            railBg.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#7E0A0B0F"), 0.55));
            railBg.GradientStops.Add(new GradientStop(UiTheme.ColorFromHex("#9208090C"), 1.0));
            railBg.Freeze();
            rail.Background = railBg;
            rail.BorderBrush = UiTheme.BrushFromHex("#18FFFFFF");
            rail.BorderThickness = new Thickness(0, 0, 1, 0);
            rail.MouseLeftButtonDown += (s, e) =>
            {
                SetHamburgerMenuVisible(false);
                if (e.ClickCount == 2)
                {
                    e.Handled = true;
                    ToggleFullscreen();
                    return;
                }
                if (!_isFullscreen && e.ButtonState == MouseButtonState.Pressed) DragMove();
            };

            Grid railGrid = new Grid();

            // Top brand crest with smooth orbital rotation & spring lift on hover
            Grid brandHost = new Grid
            {
                Width = 42,
                Height = 42,
                Margin = new Thickness(0, 15, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = Cursors.Hand
            };

            Border brandBg = new Border
            {
                CornerRadius = new CornerRadius(21),
                Background = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255))
            };
            brandHost.Children.Add(brandBg);

            Grid brandBadge = new Grid { Width = 34, Height = 34 };
            Ellipse brandOuter = new Ellipse
            {
                Width = 32,
                Height = 32,
                Stroke = Brushes.White,
                StrokeThickness = 2.1,
                Fill = UiTheme.BrushFromHex("#28FFFFFF")
            };
            brandBadge.Children.Add(brandOuter);
            ShapePath topStar = Icons.CreateFillIcon(Icons.AstaEmblem, 17, Brushes.White);
            RotateTransform topStarRot = new RotateTransform(0);
            topStar.RenderTransformOrigin = new Point(0.5, 0.5);
            topStar.RenderTransform = topStarRot;
            brandBadge.Children.Add(topStar);
            brandHost.Children.Add(brandBadge);

            ModernEffects.AttachMagneticHover(brandHost, 4.0, 1.11, 0.91);
            brandHost.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor((SolidColorBrush)brandBg.Background, Color.FromArgb(46, 255, 255, 255), 180);
                MotionHelper.AnimateRotate(topStarRot, 72, 360, MotionHelper.EaseOutQuart());
            };
            brandHost.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor((SolidColorBrush)brandBg.Background, Color.FromArgb(0, 255, 255, 255), 180);
                MotionHelper.AnimateRotate(topStarRot, 0, 320, MotionHelper.EaseOutCubic());
            };
            brandHost.MouseLeftButtonUp += (s, e) => ShowAboutDialog();
            railGrid.Children.Add(brandHost);

            // Bottom icon stack: Game square (with HoYoPlay active left bar + pulse dot) + 4-square Grid icon
            StackPanel bottomStack = new StackPanel();
            bottomStack.VerticalAlignment = VerticalAlignment.Bottom;
            bottomStack.HorizontalAlignment = HorizontalAlignment.Stretch;
            bottomStack.Margin = new Thickness(0, 0, 0, 16);

            Grid gameSlotRow = new Grid { Height = 48, Cursor = Cursors.Hand };

            // Official HoYoPlay glowing vertical indicator bar on left edge!
            gameActivePill = new Border();
            gameActivePill.Width = 3.5;
            gameActivePill.Height = 20;
            gameActivePill.CornerRadius = new CornerRadius(2);
            gameActivePill.Background = Brushes.White;
            gameActivePill.HorizontalAlignment = HorizontalAlignment.Left;
            gameActivePill.VerticalAlignment = VerticalAlignment.Center;
            gameActivePill.Margin = new Thickness(2, 0, 0, 0);
            gameSlotRow.Children.Add(gameActivePill);

            Grid gameSlot = new Grid { Width = 46, Height = 46, HorizontalAlignment = HorizontalAlignment.Center };

            gameIconFrame = new Border();
            gameIconFrame.Width = 42;
            gameIconFrame.Height = 42;
            gameIconFrame.CornerRadius = new CornerRadius(10);
            gameIconFrame.Background = UiTheme.BrushFromHex("#CC1D2942");
            gameIconFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(185, 255, 255, 255));
            gameIconFrame.BorderThickness = new Thickness(1.5);
            gameIconFrame.ClipToBounds = true;

            Grid iconInside = new Grid();
            gameIconImage = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
            RenderOptions.SetBitmapScalingMode(gameIconImage, BitmapScalingMode.HighQuality);
            iconInside.Children.Add(gameIconImage);

            gameIconFallback = Icons.CreateFillIcon(Icons.AstaEmblem, 22, UiTheme.GoldPrimary);
            iconInside.Children.Add(gameIconFallback);
            gameIconFrame.Child = iconInside;
            gameSlot.Children.Add(gameIconFrame);

            // Status dot + pulsing sonar ring at top-right corner of game icon
            Grid dotCluster = new Grid
            {
                Width = 18,
                Height = 18,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -3, -3, 0),
                IsHitTestVisible = false
            };

            gameStatusPulseRing = new Ellipse
            {
                Width = 12,
                Height = 12,
                Stroke = UiTheme.SuccessGreen,
                StrokeThickness = 1.6,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1.0, 1.0)
            };
            dotCluster.Children.Add(gameStatusPulseRing);

            gameStatusDot = new Ellipse
            {
                Width = 11,
                Height = 11,
                Fill = UiTheme.GoldPrimary,
                Stroke = UiTheme.BrushFromHex("#FF0D1526"),
                StrokeThickness = 1.6
            };
            dotCluster.Children.Add(gameStatusDot);
            gameSlot.Children.Add(dotCluster);

            gameSlotRow.Children.Add(gameSlot);

            Border capturedPill = gameActivePill;
            Border capturedFrame = gameIconFrame;
            ModernEffects.AttachMagneticHover(gameSlot, 3.5, 1.09, 0.93);
            gameSlotRow.MouseEnter += (s, e) =>
            {
                DoubleAnimation pillStretch = new DoubleAnimation(30, new Duration(TimeSpan.FromMilliseconds(200))) { EasingFunction = MotionHelper.EaseOutBack(0.4) };
                capturedPill.BeginAnimation(HeightProperty, pillStretch);
                MotionHelper.AnimateBrushColor((SolidColorBrush)capturedFrame.BorderBrush, UiTheme.ColorFromHex("#FFFFDE6A"), 180);
            };
            gameSlotRow.MouseLeave += (s, e) =>
            {
                DoubleAnimation pillShrink = new DoubleAnimation(20, new Duration(TimeSpan.FromMilliseconds(180))) { EasingFunction = MotionHelper.EaseOutCubic() };
                capturedPill.BeginAnimation(HeightProperty, pillShrink);
                MotionHelper.AnimateBrushColor((SolidColorBrush)capturedFrame.BorderBrush, Color.FromArgb(185, 255, 255, 255), 180);
            };
            gameSlotRow.MouseLeftButtonUp += (s, e) => OpenSettingsDialog(0);
            bottomStack.Children.Add(gameSlotRow);

            // Bottom 4-square grid button (opens AstaPS Server Console)
            Border gridBtnWrap = new Border
            {
                Width = 42,
                Height = 42,
                Margin = new Thickness(0, 12, 0, 0),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = Cursors.Hand
            };
            ShapePath gridIcon = Icons.CreateFillIcon(Icons.Grid4, 18, UiTheme.BrushFromHex("#EEFFFFFF"));
            RotateTransform gridIconRot = new RotateTransform(0);
            gridIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            gridIcon.RenderTransform = gridIconRot;
            gridBtnWrap.Child = gridIcon;

            ModernEffects.AttachMagneticHover(gridBtnWrap, 3.5, 1.10, 0.91);
            gridBtnWrap.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor((SolidColorBrush)gridBtnWrap.Background, Color.FromArgb(85, 255, 255, 255), 170);
                MotionHelper.AnimateRotate(gridIconRot, 90, 320, MotionHelper.EaseOutQuart());
            };
            gridBtnWrap.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor((SolidColorBrush)gridBtnWrap.Background, Color.FromArgb(40, 255, 255, 255), 170);
                MotionHelper.AnimateRotate(gridIconRot, 0, 280, MotionHelper.EaseOutCubic());
            };
            gridBtnWrap.MouseLeftButtonUp += (s, e) => OpenServerConsole();
            bottomStack.Children.Add(gridBtnWrap);

            railGrid.Children.Add(bottomStack);
            rail.Child = railGrid;
            return rail;
        }

        // ======================== Top-Right Window Controls (Glass Pill) ========================

        private Border BuildTopRightControls()
        {
            Border pill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 13, 14, 0),
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = UiTheme.BrushFromHex("#780B0C10"),
                BorderBrush = UiTheme.BrushFromHex("#1CFFFFFF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 0, 5, 0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 2, Opacity = 0.48 }
            };

            Grid pillGrid = new Grid();
            pillGrid.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 14));

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            ShapePath dummyIcon;
            Border bSet = CreateTopControlIcon(Icons.HexGear, 16.5, Color.FromArgb(42, 255, 255, 255), true, L10n.T("设置", "Settings"), () => OpenSettingsDialog(0), out dummyIcon);
            Border bMin = CreateTopControlIcon(Icons.Minimize, 14.5, Color.FromArgb(42, 255, 255, 255), false, L10n.T("最小化", "Minimize"), () => { WindowState = WindowState.Minimized; }, out dummyIcon);
            _btnFullscreen = CreateTopControlIcon(Icons.FullscreenEnter, 14.0, Color.FromArgb(42, 255, 255, 255), false, L10n.T("切换全屏 (F11)", "Toggle Fullscreen (F11)"), () => ToggleFullscreen(), out _fullscreenIcon);
            Border bCls = CreateTopControlIcon(Icons.Close, 13.5, Color.FromArgb(208, 224, 52, 62), false, L10n.T("关闭", "Close"), () => Close(), out dummyIcon);
            sp.Children.Add(bSet);
            sp.Children.Add(bMin);
            sp.Children.Add(_btnFullscreen);
            sp.Children.Add(bCls);

            _localizedUpdaters.Add(() =>
            {
                bSet.ToolTip = L10n.T("设置", "Settings");
                bMin.ToolTip = L10n.T("最小化", "Minimize");
                bCls.ToolTip = L10n.T("关闭", "Close");
            });

            pillGrid.Children.Add(sp);
            pill.Child = pillGrid;
            return pill;
        }

        private Border CreateTopControlIcon(string pathData, double iconSize, Color hoverBgColor, bool rotateOnHover, string toolTip, Action onClick, out ShapePath createdIcon)
        {
            SolidColorBrush bg = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
            Border bd = new Border
            {
                Width = 32,
                Height = 32,
                Margin = new Thickness(2, 0, 2, 0),
                CornerRadius = new CornerRadius(16),
                Background = bg,
                Cursor = Cursors.Hand,
                ToolTip = toolTip
            };

            ShapePath icon = Icons.CreateStrokeIcon(pathData, iconSize, UiTheme.BrushFromHex("#F2FFFFFF"), 1.85);
            icon.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 1, Opacity = 0.65 };
            RotateTransform rot = new RotateTransform(0);
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            icon.RenderTransform = rot;
            bd.Child = icon;
            createdIcon = icon;

            ModernEffects.AttachMagneticHover(bd, 2.8, 1.10, 0.90);
            bd.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(bg, hoverBgColor, 170);
                if (rotateOnHover) MotionHelper.AnimateRotate(rot, 60, 320, MotionHelper.EaseOutQuart());
            };
            bd.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(bg, Color.FromArgb(0, 255, 255, 255), 170);
                if (rotateOnHover) MotionHelper.AnimateRotate(rot, 0, 280, MotionHelper.EaseOutCubic());
            };
            bd.MouseLeftButtonUp += (s, e) =>
            {
                SetHamburgerMenuVisible(false);
                onClick();
            };
            return bd;
        }

        private void ToggleFullscreen()
        {
            SetFullscreen(!_isFullscreen);
        }

        private void SetFullscreen(bool fullscreen)
        {
            if (_isFullscreen == fullscreen) return;

            if (fullscreen)
            {
                if (WindowState == WindowState.Normal)
                {
                    _restoreLeft = Left;
                    _restoreTop = Top;
                    _restoreWidth = Width;
                    _restoreHeight = Height;
                }

                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                Forms.Screen scr = hwnd != IntPtr.Zero ? Forms.Screen.FromHandle(hwnd) : Forms.Screen.PrimaryScreen;
                Point topLeft = new Point(scr.Bounds.Left, scr.Bounds.Top);
                Point bottomRight = new Point(scr.Bounds.Right, scr.Bounds.Bottom);

                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    Matrix m = src.CompositionTarget.TransformFromDevice;
                    topLeft = m.Transform(topLeft);
                    bottomRight = m.Transform(bottomRight);
                }

                double fullW = Math.Max(640, bottomRight.X - topLeft.X);
                double fullH = Math.Max(360, bottomRight.Y - topLeft.Y);

                _isFullscreen = true;
                DwmHelper.ApplyDwmCornerAndFrame(this, true);
                WindowState = WindowState.Normal;
                Left = topLeft.X;
                Top = topLeft.Y;
                Width = fullW;
                Height = fullH;

                double aspect = fullW / fullH;
                if (aspect >= 16.0 / 9.0)
                {
                    _windowInnerGrid.Height = 675;
                    _windowInnerGrid.Width = Math.Round(675.0 * aspect);
                }
                else
                {
                    _windowInnerGrid.Width = 1200;
                    _windowInnerGrid.Height = Math.Round(1200.0 / aspect);
                }

                if (_innerEdge != null) _innerEdge.Visibility = Visibility.Collapsed;
                if (_fullscreenIcon != null) _fullscreenIcon.Data = Geometry.Parse(Icons.FullscreenExit);
                if (_btnFullscreen != null) _btnFullscreen.ToolTip = "退出全屏 (F11 / Esc)";
            }
            else
            {
                _isFullscreen = false;
                WindowState = WindowState.Normal;
                _windowInnerGrid.Width = 1200;
                _windowInnerGrid.Height = 675;

                if (_restoreWidth > 200 && _restoreHeight > 120)
                {
                    Left = _restoreLeft;
                    Top = _restoreTop;
                    Width = _restoreWidth;
                    Height = _restoreHeight;
                }
                else
                {
                    Rect workArea = SystemParameters.WorkArea;
                    double scale = Math.Min(1.0, Math.Min((workArea.Width - 64.0) / 1200.0, (workArea.Height - 56.0) / 675.0));
                    scale = Math.Max(0.74, scale);
                    Width = Math.Round(1200.0 * scale);
                    Height = Math.Round(675.0 * scale);
                    Left = workArea.Left + (workArea.Width - Width) / 2.0;
                    Top = workArea.Top + (workArea.Height - Height) / 2.0;
                }

                DwmHelper.ApplyDwmCornerAndFrame(this, false);
                if (_innerEdge != null) _innerEdge.Visibility = Visibility.Visible;
                if (_fullscreenIcon != null) _fullscreenIcon.Data = Geometry.Parse(Icons.FullscreenEnter);
                if (_btnFullscreen != null) _btnFullscreen.ToolTip = "切换全屏 (F11)";
            }
        }

        // ======================== Right Cult UI Floating Frost Dock w/ Wave Magnification ========================

        private Border BuildRightFloatingToolbar()
        {
            Border dockHost = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 68, 14, 0),
                Background = Brushes.Transparent
            };

            Grid dockGrid = new Grid();

            // Neutral smoked-obsidian floating dock capsule sitting cleanly on the right edge
            Border dockBackplate = new Border
            {
                Width = 48,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                CornerRadius = new CornerRadius(24),
                Background = UiTheme.BrushFromHex("#780B0C10"),
                BorderBrush = UiTheme.BrushFromHex("#1CFFFFFF"),
                BorderThickness = new Thickness(1),
                IsHitTestVisible = false,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 3, Opacity = 0.48 }
            };
            Grid backplateInner = new Grid();
            backplateInner.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 8));
            dockBackplate.Child = backplateInner;
            dockGrid.Children.Add(dockBackplate);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 5, 8)
            };

            List<FrameworkElement> dockIcons = new List<FrameworkElement>();
            AddSideActionItem(sp, dockIcons, Icons.SparkleMedia, "自定义右侧背景动画", "Customize Background", () => OpenSettingsDialog(3));
            AddSideActionItem(sp, dockIcons, Icons.Terminal, "AstaPS 服务端控制台", "AstaPS Console", () => OpenServerConsole());
            AddSideActionItem(sp, dockIcons, Icons.CloudDownload, "拉取 GitHub AstaPS 与配置环境", "Deploy AstaPS & Java/MongoDB", () => OpenServerDeployCenter());
            AddSideActionItem(sp, dockIcons, Icons.ShieldPatch, "内置补丁与官服备份管理", "Patches & Backup Center", () => OpenPatchManager());
            AddSideActionItem(sp, dockIcons, Icons.FolderSearch, "选择已安装原神目录", "Locate Installed Client", () => MatchExistingClientInteractive());
            AddSideActionItem(sp, dockIcons, Icons.RestoreUndo, "校验并还原官服补丁", "Verify & Restore Official Files", () => RestoreOfficialInteractive());
            AddSideActionItem(sp, dockIcons, Icons.HelpCircle, "功能指南与关于", "Guide & About", () => ShowAboutDialog());

            ModernEffects.AttachVerticalDockWave(dockIcons, 1.22, 1.07, -3.5);

            dockGrid.Children.Add(sp);
            dockHost.Child = dockGrid;
            return dockHost;
        }

        private void AddSideActionItem(StackPanel container, List<FrameworkElement> dockIcons, string pathData, string labelZh, string labelEn, Action onClick)
        {
            Grid row = new Grid
            {
                Height = 38,
                Margin = new Thickness(0, 4, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Right
            };

            // Sliding smoked-obsidian label pill with subtle specular top edge & gold accent dot
            Border labelPill = new Border
            {
                Height = 30,
                Padding = new Thickness(12, 0, 13, 0),
                CornerRadius = new CornerRadius(15),
                Background = UiTheme.BrushFromHex("#F2111318"),
                BorderBrush = UiTheme.BrushFromHex("#24FFFFFF"),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 52, 0),
                Opacity = 0,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 2, Opacity = 0.58 }
            };
            TranslateTransform labelShift = new TranslateTransform(16, 0);
            labelPill.RenderTransform = labelShift;

            Grid pillInner = new Grid();
            pillInner.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 10));
            StackPanel pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            pillRow.Children.Add(new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Fill = UiTheme.GoldPrimary,
                Margin = new Thickness(0, 0, 7, 0)
            });
            TextBlock pillText = new TextBlock
            {
                Text = L10n.T(labelZh, labelEn),
                Foreground = UiTheme.TextPrimary,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            _localizedUpdaters.Add(() => { pillText.Text = L10n.T(labelZh, labelEn); });
            pillRow.Children.Add(pillText);
            pillInner.Children.Add(pillRow);
            labelPill.Child = pillInner;
            row.Children.Add(labelPill);

            // Circular icon button inside dock
            SolidColorBrush circleBg = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
            SolidColorBrush circleRim = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
            Border iconBtn = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(19),
                Background = circleBg,
                BorderBrush = circleRim,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };

            ShapePath icon = Icons.CreateStrokeIcon(pathData, 20, UiTheme.BrushFromHex("#F0FFFFFF"), 1.8);
            icon.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 1, Opacity = 0.65 };
            iconBtn.Child = icon;

            iconBtn.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(circleBg, Color.FromArgb(36, 255, 255, 255), 160);
                MotionHelper.AnimateBrushColor(circleRim, Color.FromArgb(52, 255, 255, 255), 160);
                icon.Stroke = UiTheme.GoldPrimary;
                MotionHelper.AnimateOpacity(labelPill, 1.0, 170, null);
                MotionHelper.AnimateTranslate(labelShift, 0, 0, 200, MotionHelper.EaseOutBack(0.30));
            };
            iconBtn.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(circleBg, Color.FromArgb(0, 255, 255, 255), 160);
                MotionHelper.AnimateBrushColor(circleRim, Color.FromArgb(0, 255, 255, 255), 160);
                icon.Stroke = UiTheme.BrushFromHex("#F0FFFFFF");
                MotionHelper.AnimateOpacity(labelPill, 0.0, 140, null);
                MotionHelper.AnimateTranslate(labelShift, 16, 0, 150, MotionHelper.EaseOutCubic());
            };
            iconBtn.MouseLeftButtonUp += (s, e) =>
            {
                SetHamburgerMenuVisible(false);
                onClick();
            };

            row.Children.Add(iconBtn);
            container.Children.Add(row);
            dockIcons.Add(iconBtn);
            _rightBarEntranceItems.Add(row);
        }

        // ======================== Left Hero Branding & React Bits ShinyText ========================

        private Grid BuildHeroBranding(
            out TextBlock lblTopBrand,
            out TextBlock lblVersionTag,
            out Ellipse heroStatusDot,
            out Ellipse heroStatusPulse,
            out TextBlock lblHeroTitle,
            out TextBlock lblHeroSubtitle,
            out Button btnPauseAnim,
            out ShapePath pauseAnimIcon)
        {
            Grid g = new Grid();
            g.HorizontalAlignment = HorizontalAlignment.Left;
            g.VerticalAlignment = VerticalAlignment.Top;
            g.Margin = new Thickness(108, 46, 0, 0);

            StackPanel sp = new StackPanel();

            // 1. Top Brand Mark (crisp pure white with gentle dark elevation)
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ShapePath starMark = Icons.CreateFillIcon(Icons.AstaEmblem, 26, Brushes.White);
            starMark.Margin = new Thickness(0, 0, 10, 0);
            starMark.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 1, Opacity = 0.72 };
            brandRow.Children.Add(starMark);

            lblTopBrand = new TextBlock
            {
                Text = "AstaLauncher",
                Foreground = ModernEffects.CreateShinyTextBrush(
                    Colors.White,
                    UiTheme.ColorFromHex("#FFE8EBF2"),
                    Colors.White,
                    8.0),
                FontSize = 27,
                FontWeight = FontWeights.Bold,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 1, Opacity = 0.75 }
            };
            brandRow.Children.Add(lblTopBrand);
            sp.Children.Add(brandRow);
            _heroEntranceItems.Add(brandRow);

            // 2. Smoked-Obsidian Live-Status Version Pill
            Border versionPill = ModernEffects.CreateGlassVersionBadge("ASTALAUNCHER", out lblVersionTag, out heroStatusDot, out heroStatusPulse);
            versionPill.Margin = new Thickness(0, 62, 0, 10);
            sp.Children.Add(versionPill);
            _heroEntranceItems.Add(versionPill);

            // 3. Large Hero Title (silk white -> cool silver sheen)
            lblHeroTitle = new TextBlock
            {
                Text = "星夜启程",
                Foreground = ModernEffects.CreateShinyTextBrush(
                    Colors.White,
                    UiTheme.ColorFromHex("#FFDFE5F0"),
                    Colors.White,
                    6.5),
                FontSize = 42,
                FontWeight = FontWeights.Bold,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 16, ShadowDepth = 2, Opacity = 0.78 }
            };
            sp.Children.Add(lblHeroTitle);
            _heroEntranceItems.Add(lblHeroTitle);

            // 4. Warm Gold Subtitle
            lblHeroSubtitle = new TextBlock
            {
                Text = "AstaPS 7.3.0 服务端 · 内置 CN/OS 双补丁与运行环境一键部署",
                Foreground = UiTheme.BrushFromHex("#FFEEDDB0"),
                FontSize = 14.5,
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(2, 7, 0, 0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 9, ShadowDepth = 1, Opacity = 0.85 }
            };
            sp.Children.Add(lblHeroSubtitle);
            _heroEntranceItems.Add(lblHeroSubtitle);

            // 5. Smoked-Obsidian Glass Action Row: [ ✦ 自定义动画 ] + ( ⏸ / ▶ )
            StackPanel actionRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 24, 0, 0) };

            SolidColorBrush pillBg = new SolidColorBrush(Color.FromArgb(145, 13, 15, 20));
            SolidColorBrush pillBorder = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255));
            Border btnCustomAnimWrap = new Border
            {
                Height = 40,
                Width = 136,
                CornerRadius = new CornerRadius(10),
                Background = pillBg,
                BorderBrush = pillBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ClipToBounds = true,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Opacity = 0.45 }
            };

            Grid pillInner = new Grid();
            pillInner.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 14));

            TranslateTransform pillShimmer;
            pillInner.Children.Add(MotionHelper.CreateShimmerSheen(136, 40, 10, Colors.White, out pillShimmer));

            StackPanel btnContentRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ShapePath sparkIc = Icons.CreateStrokeIcon(Icons.SparkleMedia, 14.5, UiTheme.BrushFromHex("#FFE8ECF4"), 1.75);
            sparkIc.Margin = new Thickness(0, 0, 7, 0);
            btnContentRow.Children.Add(sparkIc);
            TextBlock customAnimLbl = new TextBlock
            {
                Text = L10n.T("自定义动画", "Custom Media"),
                Foreground = Brushes.White,
                FontSize = 13.2,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            _localizedUpdaters.Add(() => { customAnimLbl.Text = L10n.T("自定义动画", "Custom Media"); });
            btnContentRow.Children.Add(customAnimLbl);
            pillInner.Children.Add(btnContentRow);
            btnCustomAnimWrap.Child = pillInner;

            ModernEffects.AttachMagneticHover(btnCustomAnimWrap, 3.0, 1.04, 0.96);
            btnCustomAnimWrap.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(pillBg, Color.FromArgb(196, 24, 26, 34), 170);
                MotionHelper.AnimateBrushColor(pillBorder, Color.FromArgb(105, 255, 255, 255), 170);
                MotionHelper.TriggerLightSweep(pillShimmer, -95, 185, 520);
            };
            btnCustomAnimWrap.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(pillBg, Color.FromArgb(145, 13, 15, 20), 170);
                MotionHelper.AnimateBrushColor(pillBorder, Color.FromArgb(52, 255, 255, 255), 170);
            };
            btnCustomAnimWrap.MouseLeftButtonUp += (s, e) => QuickPickBackgroundMedia();
            btnCustomAnimWrap.MouseRightButtonUp += (s, e) => OpenSettingsDialog(3);
            actionRow.Children.Add(btnCustomAnimWrap);

            // Pause / Play circular smoked-obsidian button
            SolidColorBrush pauseBg = new SolidColorBrush(Color.FromArgb(168, 13, 15, 20));
            btnPauseAnim = new Button
            {
                Width = 40,
                Height = 40,
                Margin = new Thickness(12, 0, 0, 0),
                Background = pauseBg,
                BorderBrush = UiTheme.BrushFromHex("#34FFFFFF"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Template = CreateCleanIconTemplate(20, UiTheme.BrushFromHex("#E61C1E26")),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 12, ShadowDepth = 2, Opacity = 0.45 }
            };
            pauseAnimIcon = Icons.CreateFillIcon(Icons.Pause, 13.5, Brushes.White);
            btnPauseAnim.Content = pauseAnimIcon;
            ModernEffects.AttachMagneticHover(btnPauseAnim, 3.5, 1.11, 0.90);
            btnPauseAnim.Click += (s, e) => ToggleAnimationPause();
            actionRow.Children.Add(btnPauseAnim);

            sp.Children.Add(actionRow);
            _heroEntranceItems.Add(actionRow);

            g.Children.Add(sp);
            return g;
        }

        // ======================== Bottom-Right HoYoPlay Capsule Cluster ========================

        private Grid BuildBottomRightCluster(
            out Button btnLocateExisting,
            out Border mainCapsuleBorder,
            out SolidColorBrush mainCapsuleBgBrush,
            out DropShadowEffect mainCapsuleShadow,
            out TranslateTransform capsuleShimmerTransform,
            out Grid mainCapsuleGrid,
            out StackPanel capsuleReadyPanel,
            out TextBlock capsuleReadyTitle,
            out Border capsulePlayBadge,
            out Ellipse capsuleServerDot,
            out TextBlock capsuleReadySub,
            out Grid capsuleProgressPanel,
            out CircularProgressRing progressRing,
            out TextBlock progressTitle,
            out TextBlock progressSub,
            out Button btnMenuCircle,
            out RotateTransform menuCircleIconRotate)
        {
            Grid host = new Grid();
            host.HorizontalAlignment = HorizontalAlignment.Right;
            host.VerticalAlignment = VerticalAlignment.Bottom;
            host.Margin = new Thickness(0, 0, 34, 34);

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // Quick "Locate Existing Genshin Directory" smoked-obsidian pill
            Button locateBtn = UiTheme.CreateStyledButton(
                L10n.T("选择已安装目录", "Locate Client"),
                UiTheme.BrushFromHex("#D8101218"),
                UiTheme.BrushFromHex("#EE1B1E27"),
                UiTheme.TextPrimary,
                46,
                23,
                13.5);
            _localizedUpdaters.Add(() => { locateBtn.Content = L10n.T("选择已安装目录", "Locate Client"); });
            btnLocateExisting = locateBtn;
            btnLocateExisting.BorderBrush = UiTheme.BrushFromHex("#2AFFFFFF");
            btnLocateExisting.BorderThickness = new Thickness(1);
            btnLocateExisting.Margin = new Thickness(0, 0, 12, 0);
            btnLocateExisting.Click += (s, e) => MatchExistingClientInteractive();
            row.Children.Add(btnLocateExisting);

            // Signature HoYoPlay Main Golden Rounded Capsule (clean tactile luxury, zero blue rim!)
            mainCapsuleBgBrush = new SolidColorBrush(UiTheme.ColorFromHex("#FFFFCD28"));
            mainCapsuleShadow = new DropShadowEffect
            {
                Color = UiTheme.ColorFromHex("#FF000000"),
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.48
            };

            mainCapsuleBorder = new Border();
            mainCapsuleBorder.Width = 240;
            mainCapsuleBorder.Height = 56;
            mainCapsuleBorder.CornerRadius = new CornerRadius(28);
            mainCapsuleBorder.Background = mainCapsuleBgBrush;
            mainCapsuleBorder.Cursor = Cursors.Hand;
            mainCapsuleBorder.Effect = mainCapsuleShadow;

            mainCapsuleGrid = new Grid();

            // Delicate pure-white specular rim on golden capsule
            mainCapsuleGrid.Children.Add(ModernEffects.CreateMovingBorderOverlay(
                28,
                Colors.White,
                UiTheme.ColorFromHex("#FFFFF2B8"),
                1.2,
                6.5,
                0.52));

            // Diagonal HoYoPlay golden light-sweep gleam layer!
            Border shimmerLayer = MotionHelper.CreateShimmerSheen(240, 56, 28, Colors.White, out capsuleShimmerTransform);
            mainCapsuleGrid.Children.Add(shimmerLayer);

            // Ready state content
            capsuleReadyPanel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            StackPanel titleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            // Official HoYoPlay dark circular Play (▶) badge on the left of "开始游戏"
            capsulePlayBadge = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Background = UiTheme.BrushFromHex("#FF1E1910"),
                Margin = new Thickness(0, 0, 10, 0),
                Visibility = Visibility.Collapsed
            };
            ShapePath playTri = Icons.CreateFillIcon(Icons.Play, 12, UiTheme.GoldPrimary);
            playTri.Margin = new Thickness(2, 0, 0, 0);
            capsulePlayBadge.Child = playTri;
            titleRow.Children.Add(capsulePlayBadge);

            capsuleServerDot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = UiTheme.SuccessGreen,
                Margin = new Thickness(0, 0, 8, 0),
                Visibility = Visibility.Collapsed
            };
            titleRow.Children.Add(capsuleServerDot);

            capsuleReadyTitle = new TextBlock
            {
                Text = "下载资源",
                Foreground = UiTheme.GoldTextDark,
                FontSize = 18.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(capsuleReadyTitle);
            capsuleReadyPanel.Children.Add(titleRow);

            capsuleReadySub = new TextBlock
            {
                Text = string.Empty,
                Foreground = UiTheme.BrushFromHex("#CC3C2B00"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0),
                Visibility = Visibility.Collapsed
            };
            capsuleReadyPanel.Children.Add(capsuleReadySub);
            mainCapsuleGrid.Children.Add(capsuleReadyPanel);

            // Progress Ring state (exact 1:1 HoYoPlay dark progress ring capsule!)
            capsuleProgressPanel = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(8, 0, 14, 0) };
            capsuleProgressPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            capsuleProgressPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            capsuleProgressPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            progressRing = new CircularProgressRing(40);
            progressRing.HorizontalAlignment = HorizontalAlignment.Left;
            progressRing.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(progressRing, 0);
            capsuleProgressPanel.Children.Add(progressRing);

            StackPanel progTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            progressTitle = new TextBlock
            {
                Text = "正在校验资源",
                Foreground = Brushes.White,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            progTextStack.Children.Add(progressTitle);

            StackPanel subRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ShapePath clockIcon = Icons.CreateStrokeIcon(Icons.Clock, 11.5, UiTheme.TextSecondary, 1.6);
            clockIcon.Margin = new Thickness(0, 0, 5, 0);
            subRow.Children.Add(clockIcon);

            progressSub = new TextBlock
            {
                Text = "00:00:00",
                Foreground = UiTheme.TextSecondary,
                FontSize = 11.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            subRow.Children.Add(progressSub);
            progTextStack.Children.Add(subRow);

            Grid.SetColumn(progTextStack, 2);
            capsuleProgressPanel.Children.Add(progTextStack);

            mainCapsuleGrid.Children.Add(capsuleProgressPanel);
            mainCapsuleBorder.Child = mainCapsuleGrid;

            // Attach React Bits Magnetic pull + smooth color morph + golden sweep + luminous aura!
            ModernEffects.AttachMagneticHover(mainCapsuleBorder, 4.5, 1.038, 0.968);
            TranslateTransform capturedShimmer = capsuleShimmerTransform;
            SolidColorBrush capturedCapsuleBrush = mainCapsuleBgBrush;
            DropShadowEffect capturedShadow = mainCapsuleShadow;

            mainCapsuleBorder.MouseEnter += (s, e) =>
            {
                if (!_isBusy && !_isGameRunning)
                {
                    MotionHelper.AnimateBrushColor(capturedCapsuleBrush, UiTheme.ColorFromHex("#FFFFE066"), 190);
                    capturedShadow.Color = UiTheme.ColorFromHex("#FFFFCD28");
                    capturedShadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(24, new Duration(TimeSpan.FromMilliseconds(220))));
                    capturedShadow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.55, new Duration(TimeSpan.FromMilliseconds(220))));
                    MotionHelper.TriggerLightSweep(capturedShimmer, -110, 310, 620);
                }
                if (_config.HasValidClient() && !_isDownloading)
                {
                    _hoverCloseTimer.Stop();
                    UpdateHoverPopoverContent();
                    SetHoverPopoverVisible(true);
                }
            };
            mainCapsuleBorder.MouseLeave += (s, e) =>
            {
                if (!_isBusy && !_isGameRunning)
                {
                    MotionHelper.AnimateBrushColor(capturedCapsuleBrush, UiTheme.ColorFromHex("#FFFFCD28"), 190);
                    capturedShadow.Color = Colors.Black;
                    capturedShadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(16, new Duration(TimeSpan.FromMilliseconds(220))));
                    capturedShadow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.45, new Duration(TimeSpan.FromMilliseconds(220))));
                }
                _hoverCloseTimer.Start();
            };
            mainCapsuleBorder.MouseLeftButtonUp += (s, e) =>
            {
                SetHamburgerMenuVisible(false);
                OnMainCapsuleClick();
            };

            row.Children.Add(mainCapsuleBorder);

            // Signature Circular Menu Button (≡) with hover auto-expand + spring scale & rotation
            btnMenuCircle = new Button();
            btnMenuCircle.Width = 56;
            btnMenuCircle.Height = 56;
            btnMenuCircle.Margin = new Thickness(12, 0, 0, 0);
            btnMenuCircle.Background = UiTheme.BrushFromHex("#D8101218");
            btnMenuCircle.BorderBrush = UiTheme.BrushFromHex("#28FFFFFF");
            btnMenuCircle.BorderThickness = new Thickness(1);
            btnMenuCircle.Cursor = Cursors.Hand;
            btnMenuCircle.Template = CreateCleanIconTemplate(28, UiTheme.BrushFromHex("#F21C1F28"));
            ShapePath menuIcon = Icons.CreateStrokeIcon(Icons.MenuBars, 20, UiTheme.BrushFromHex("#F2FFFFFF"), 2.0);
            menuCircleIconRotate = new RotateTransform(0);
            menuIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            menuIcon.RenderTransform = menuCircleIconRotate;
            btnMenuCircle.Content = menuIcon;
            btnMenuCircle.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Opacity = 0.48 };
            ModernEffects.AttachMagneticHover(btnMenuCircle, 3.2, 1.07, 0.92);
            btnMenuCircle.MouseEnter += (s, e) =>
            {
                _menuHoverCloseTimer.Stop();
                SetHamburgerMenuVisible(true);
            };
            btnMenuCircle.MouseLeave += (s, e) =>
            {
                _menuHoverCloseTimer.Start();
            };
            btnMenuCircle.Click += (s, e) =>
            {
                _menuHoverCloseTimer.Stop();
                SetHamburgerMenuVisible(!_hamburgerMenuShown);
            };
            row.Children.Add(btnMenuCircle);

            host.Children.Add(row);
            return host;
        }

        // ======================== Hover Server Popover ========================

        private Grid BuildHoverServerPopover(
            out Ellipse popServerDot,
            out Ellipse popServerPulseRing,
            out TextBlock popServerStatus,
            out TextBlock popPatchStatus,
            out Button popBtnToggleServer,
            out Button popBtnComboLaunch,
            out Button popBtnDirectLaunch)
        {
            Grid outer = new Grid
            {
                Width = 308,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 86, 98),
                Visibility = Visibility.Collapsed,
                Opacity = 0
            };
            outer.MouseEnter += (s, e) => _hoverCloseTimer.Stop();
            outer.MouseLeave += (s, e) => _hoverCloseTimer.Start();

            Border card = new Border();
            card.CornerRadius = new CornerRadius(15);
            card.Background = UiTheme.ObsidianTonal1;
            card.BorderBrush = UiTheme.BrushFromHex("#1FFFFFFF");
            card.BorderThickness = new Thickness(1);
            card.ClipToBounds = true;
            card.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 8, Opacity = 0.78 };

            Grid cardLayers = new Grid();
            cardLayers.SizeChanged += (s, e) =>
            {
                if (cardLayers.ActualWidth > 2 && cardLayers.ActualHeight > 2)
                    cardLayers.Clip = new RectangleGeometry(new Rect(0, 0, cardLayers.ActualWidth, cardLayers.ActualHeight), 14, 14);
            };
            InteractivePanelBackdrop popBackdrop = new InteractivePanelBackdrop(true, 14);
            popBackdrop.AttachPointerSource(card);
            cardLayers.Children.Add(popBackdrop);

            StackPanel sp = new StackPanel { Margin = new Thickness(15, 13, 15, 13) };

            // Smoked Obsidian translucent status tray
            Border statusTray = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = UiTheme.BrushFromHex("#B808090C"),
                BorderBrush = UiTheme.BrushFromHex("#16FFFFFF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };
            StackPanel trayStack = new StackPanel();

            StackPanel headRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid dotWrap = new Grid { Width = 16, Height = 16, Margin = new Thickness(0, 0, 7, 0) };
            popServerPulseRing = new Ellipse
            {
                Width = 10,
                Height = 10,
                Stroke = UiTheme.SuccessGreen,
                StrokeThickness = 1.5,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1.0, 1.0)
            };
            dotWrap.Children.Add(popServerPulseRing);
            popServerDot = new Ellipse { Width = 9, Height = 9, Fill = UiTheme.TextMuted };
            dotWrap.Children.Add(popServerDot);
            headRow.Children.Add(dotWrap);

            popServerStatus = new TextBlock { Text = "AstaPS 服务端：未启动", Foreground = UiTheme.TextPrimary, FontSize = 13, FontWeight = FontWeights.SemiBold };
            headRow.Children.Add(popServerStatus);
            trayStack.Children.Add(headRow);

            popPatchStatus = new TextBlock
            {
                Text = "内置 Astrolabe.dll · 退出后自动还原官服",
                Foreground = UiTheme.TextSecondary,
                FontSize = 11.4,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 0)
            };
            trayStack.Children.Add(popPatchStatus);
            statusTray.Child = trayStack;
            sp.Children.Add(statusTray);

            popBtnToggleServer = UiTheme.CreateStyledButton(
                "启动 AstaPS 服务端",
                UiTheme.BrushFromHex("#16FFFFFF"),
                UiTheme.BrushFromHex("#28FFFFFF"),
                UiTheme.TextPrimary,
                36,
                10,
                13.2);
            popBtnToggleServer.BorderBrush = UiTheme.BrushFromHex("#26FFFFFF");
            popBtnToggleServer.BorderThickness = new Thickness(1);
            popBtnToggleServer.Margin = new Thickness(0, 0, 0, 8);
            popBtnToggleServer.Click += (s, e) => ToggleServerFromPopover();
            sp.Children.Add(popBtnToggleServer);

            Button comboBtn = UiTheme.CreateStyledButton(
                L10n.T("一键启动（服务端 + 游戏）", "Launch Server + Game"),
                UiTheme.BrushFromHex("#24FFCD28"),
                UiTheme.BrushFromHex("#3EFFCD28"),
                UiTheme.GoldPrimary,
                35,
                10,
                12.8);
            comboBtn.BorderBrush = UiTheme.BrushFromHex("#44FFCD28");
            comboBtn.Margin = new Thickness(0, 0, 0, 8);
            comboBtn.Click += (s, e) =>
            {
                SetHoverPopoverVisible(false);
                LaunchServerAndGameAsync();
            };
            _localizedUpdaters.Add(() => { comboBtn.Content = L10n.T("一键启动（服务端 + 游戏）", "Launch Server + Game"); });
            popBtnComboLaunch = comboBtn;
            sp.Children.Add(popBtnComboLaunch);

            Grid subBtns = new Grid();
            subBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            subBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            subBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button btnConsole = UiTheme.CreateStyledButton(L10n.T("服务端控制台", "Server Console"), UiTheme.BrushFromHex("#12FFFFFF"), UiTheme.BrushFromHex("#22FFFFFF"), UiTheme.TextPrimary, 31, 9, 12);
            btnConsole.Padding = new Thickness(6, 0, 6, 0);
            btnConsole.Click += (s, e) => { SetHoverPopoverVisible(false); OpenServerConsole(); };
            _localizedUpdaters.Add(() => { btnConsole.Content = L10n.T("服务端控制台", "Server Console"); });
            Grid.SetColumn(btnConsole, 0);
            subBtns.Children.Add(btnConsole);

            Button directBtn = UiTheme.CreateStyledButton(L10n.T("原版直连启动", "Launch Vanilla"), UiTheme.BrushFromHex("#0DFFFFFF"), UiTheme.BrushFromHex("#1EFFFFFF"), UiTheme.TextSecondary, 31, 9, 12);
            directBtn.Padding = new Thickness(6, 0, 6, 0);
            directBtn.Click += (s, e) =>
            {
                SetHoverPopoverVisible(false);
                LaunchGameFlowAsync(false);
            };
            _localizedUpdaters.Add(() => { directBtn.Content = L10n.T("原版直连启动", "Launch Vanilla"); });
            popBtnDirectLaunch = directBtn;
            Grid.SetColumn(popBtnDirectLaunch, 2);
            subBtns.Children.Add(popBtnDirectLaunch);

            sp.Children.Add(subBtns);
            cardLayers.Children.Add(sp);
            card.Child = cardLayers;

            outer.Children.Add(card);
            outer.Children.Add(ModernEffects.CreatePrismSpectrumHairline(1.0, 28, 0.45));
            outer.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 20));
            return outer;
        }

        private Grid BuildHamburgerMenuPopup()
        {
            Grid outer = new Grid
            {
                Width = 248,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 34, 98),
                Visibility = Visibility.Collapsed,
                Opacity = 0
            };
            outer.MouseEnter += (s, e) => _menuHoverCloseTimer.Stop();
            outer.MouseLeave += (s, e) => _menuHoverCloseTimer.Start();

            Border card = new Border();
            card.CornerRadius = new CornerRadius(15);
            card.Background = UiTheme.ObsidianTonal1;
            card.BorderBrush = UiTheme.BrushFromHex("#1FFFFFFF");
            card.BorderThickness = new Thickness(1);
            card.ClipToBounds = true;
            card.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 8, Opacity = 0.78 };

            Grid menuLayers = new Grid();
            menuLayers.SizeChanged += (s, e) =>
            {
                if (menuLayers.ActualWidth > 2 && menuLayers.ActualHeight > 2)
                    menuLayers.Clip = new RectangleGeometry(new Rect(0, 0, menuLayers.ActualWidth, menuLayers.ActualHeight), 14, 14);
            };
            InteractivePanelBackdrop menuBackdrop = new InteractivePanelBackdrop(true, 14);
            menuBackdrop.AttachPointerSource(card);
            menuLayers.Children.Add(menuBackdrop);

            StackPanel sp = new StackPanel { Margin = new Thickness(9, 10, 9, 10) };
            sp.Children.Add(CreateMenuItemButton(Icons.FolderSearch, "选择已安装原神目录", "Locate Installed Client", () => MatchExistingClientInteractive()));
            sp.Children.Add(CreateMenuItemButton(Icons.Download, "官方资源 / 客户端下载", "Official 7.3.0 Download", () => OpenDownloadDialog()));
            sp.Children.Add(CreateMenuSeparator());
            sp.Children.Add(CreateMenuItemButton(Icons.CloudDownload, "拉取 GitHub AstaPS 与环境", "Deploy AstaPS & Env (GitHub)", () => OpenServerDeployCenter()));
            sp.Children.Add(CreateMenuItemButton(Icons.Terminal, "AstaPS 服务端控制台", "AstaPS Server Console", () => OpenServerConsole()));
            sp.Children.Add(CreateMenuItemButton(Icons.ShieldPatch, "内置补丁与备份预览", "Built-in Patches & Backups", () => OpenPatchManager()));
            sp.Children.Add(CreateMenuItemButton(Icons.RestoreUndo, "校验并还原官服补丁", "Restore Official Files", () => RestoreOfficialInteractive()));
            sp.Children.Add(CreateMenuSeparator());
            sp.Children.Add(CreateMenuItemButton(Icons.SparkleMedia, "自定义右侧背景动画", "Customize Background", () => OpenSettingsDialog(3)));
            sp.Children.Add(CreateMenuItemButton(Icons.ServerRack, "打开原神客户端目录", "Open Client Folder", () => OpenFolderOrWarn(_config.ClientDirectory, L10n.T("尚未匹配原神客户端目录。", "No Genshin Impact client folder matched yet."))));
            sp.Children.Add(CreateMenuItemButton(Icons.HexGear, "启动器设置 / 语言", "Settings & Language", () => OpenSettingsDialog(0)));

            menuLayers.Children.Add(sp);
            card.Child = menuLayers;

            outer.Children.Add(card);
            outer.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 20));
            return outer;
        }

        private Border CreateMenuItemButton(string iconData, string textZh, string textEn, Action action)
        {
            SolidColorBrush bg = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
            Border item = new Border
            {
                Height = 36,
                CornerRadius = new CornerRadius(8),
                Background = bg,
                Padding = new Thickness(8, 0, 10, 0),
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            Border accentBar = new Border
            {
                Width = 3,
                Height = 16,
                CornerRadius = new CornerRadius(1.5),
                Background = UiTheme.GoldPrimary,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0
            };
            g.Children.Add(accentBar);

            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            TranslateTransform rowShift = new TranslateTransform(0, 0);
            row.RenderTransform = rowShift;

            ShapePath ic = Icons.CreateStrokeIcon(iconData, 15, UiTheme.BrushFromHex("#CCA6AAB8"), 1.7);
            ic.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(ic);

            TextBlock lbl = new TextBlock
            {
                Text = L10n.T(textZh, textEn),
                Foreground = UiTheme.TextPrimary,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            _localizedUpdaters.Add(() => { lbl.Text = L10n.T(textZh, textEn); });
            row.Children.Add(lbl);
            g.Children.Add(row);
            item.Child = g;

            item.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(bg, Color.FromArgb(20, 255, 255, 255), 140);
                MotionHelper.AnimateOpacity(accentBar, 1.0, 140, null);
                MotionHelper.AnimateTranslate(rowShift, 3.5, 0, 170, MotionHelper.EaseOutQuart());
                ic.Stroke = UiTheme.GoldPrimary;
                lbl.Foreground = Brushes.White;
            };
            item.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(bg, Color.FromArgb(0, 255, 255, 255), 140);
                MotionHelper.AnimateOpacity(accentBar, 0.0, 140, null);
                MotionHelper.AnimateTranslate(rowShift, 0.0, 0, 160, MotionHelper.EaseOutCubic());
                ic.Stroke = UiTheme.BrushFromHex("#CCA6AAB8");
                lbl.Foreground = UiTheme.TextPrimary;
            };
            item.MouseLeftButtonUp += (s, e) =>
            {
                _menuHoverCloseTimer.Stop();
                SetHamburgerMenuVisible(false);
                action();
            };
            return item;
        }

        private Border CreateMenuSeparator()
        {
            return new Border { Height = 1, Background = UiTheme.BrushFromHex("#1FFFFFFF"), Margin = new Thickness(8, 4, 8, 4) };
        }

        private Border BuildToastBanner(out Ellipse toastDot, out Border toastProgressBar, out TextBlock toastText)
        {
            Border b = new Border();
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.VerticalAlignment = VerticalAlignment.Top;
            b.Margin = new Thickness(0, 16, 0, 0);
            b.CornerRadius = new CornerRadius(20);
            b.Background = UiTheme.CreateFrostGlassSurfaceBrush();
            b.BorderBrush = UiTheme.BrushFromHex("#22FFFFFF");
            b.BorderThickness = new Thickness(1);
            b.ClipToBounds = true;
            b.Visibility = Visibility.Collapsed;
            b.Opacity = 0;
            b.IsHitTestVisible = false;
            b.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Opacity = 0.72 };

            Grid g = new Grid();
            g.Children.Add(ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 20));

            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 9, 18, 10)
            };

            toastDot = new Ellipse
            {
                Width = 7.5,
                Height = 7.5,
                Fill = UiTheme.GoldPrimary,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(toastDot);

            toastText = new TextBlock
            {
                Text = string.Empty,
                Foreground = UiTheme.TextPrimary,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(toastText);
            g.Children.Add(row);

            // Dynamic Island sleek inset decay bar (never pokes outside rounded pill corners)
            toastProgressBar = new Border
            {
                Height = 2.0,
                CornerRadius = new CornerRadius(1.0),
                Margin = new Thickness(18, 0, 18, 2),
                Background = UiTheme.GoldPrimary,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                RenderTransformOrigin = new Point(0, 0.5),
                RenderTransform = new ScaleTransform(1.0, 1.0),
                Opacity = 0.80
            };
            g.Children.Add(toastProgressBar);

            b.Child = g;
            return b;
        }

        private static ControlTemplate CreateCleanIconTemplate(double cornerRadius, Brush hoverBrush)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBrush, "bd"));
            tpl.Triggers.Add(hover);
            return tpl;
        }

        // ======================== State & Animated Transitions ========================

        private void SetPulseRingActive(Ellipse ring, bool active)
        {
            if (ring == null) return;
            ScaleTransform st = ring.RenderTransform as ScaleTransform;
            if (st == null) return;

            if (active)
            {
                Duration dur = new Duration(TimeSpan.FromMilliseconds(1500));
                DoubleAnimation aScale = new DoubleAnimation(1.0, 2.1, dur) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = MotionHelper.EaseOutCubic() };
                DoubleAnimation aOp = new DoubleAnimation(0.85, 0.0, dur) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = MotionHelper.EaseOutCubic() };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, aScale);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, aScale);
                ring.BeginAnimation(OpacityProperty, aOp);
            }
            else
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                ring.BeginAnimation(OpacityProperty, null);
                ring.Opacity = 0;
            }
        }

        private void ApplyConfigToUi()
        {
            L10n.SetLanguage(_config.Language);
            _bgHost.ApplyConfig(_config);

            string rawTitle = (_config.LauncherTitle ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(rawTitle) || rawTitle == "星夜启程" || rawTitle == "Starlit Departure")
                _lblHeroTitle.Text = L10n.T("星夜启程", "Starlit Departure");
            else
                _lblHeroTitle.Text = rawTitle;

            string rawSub = (_config.LauncherSubtitle ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(rawSub) ||
                rawSub == "Snezhnaya GI 服务端 · 内置 Astrolabe 补丁无损备份与还原" ||
                rawSub == "Snezhnaya GI Server · Built-in CN & OS 7.3.0 Astrolabe Patch Protection" ||
                rawSub == "AstaPS 7.3.0 服务端 · 内置 CN/OS 双补丁与运行环境一键部署")
            {
                _lblHeroSubtitle.Text = L10n.T(
                    "AstaPS 7.3.0 服务端 · 内置 CN/OS 双补丁与运行环境一键部署",
                    "AstaPS 7.3.0 Server · Built-in CN/OS Patches & One-Click Env Deploy");
            }
            else
            {
                _lblHeroSubtitle.Text = rawSub;
            }
            _lblTopBrand.Text = "AstaLauncher";

            if (!string.IsNullOrWhiteSpace(_config.CustomVersionTag))
                _lblVersionTag.Text = _config.CustomVersionTag;
            else if (_config.HasValidClient() && !string.IsNullOrWhiteSpace(_config.DetectedVersion))
                _lblVersionTag.Text = "VERSION " + _config.DetectedVersion;
            else
                _lblVersionTag.Text = "ASTALAUNCHER";

            _pauseAnimIcon.Data = Geometry.Parse(_bgHost.IsPaused ? Icons.Play : Icons.Pause);

            if (_config.HasValidClient())
            {
                ImageSource exeIcon = UiTheme.ExtractExeIcon(_config.GetFullClientExePath());
                if (exeIcon != null)
                {
                    _gameIconImage.Source = exeIcon;
                    _gameIconImage.Visibility = Visibility.Visible;
                    _gameIconFallback.Visibility = Visibility.Collapsed;
                }
                else
                {
                    _gameIconImage.Visibility = Visibility.Collapsed;
                    _gameIconFallback.Visibility = Visibility.Visible;
                }
            }
            else
            {
                _gameIconImage.Visibility = Visibility.Collapsed;
                _gameIconFallback.Visibility = Visibility.Visible;
            }

            RefreshLauncherStateUi();
        }

        private void RefreshLauncherStateUi()
        {
            bool hasClient = _config.HasValidClient();
            bool serverRunning = _serverManager.IsRunning;

            _gameStatusDot.Fill = serverRunning
                ? UiTheme.SuccessGreen
                : (hasClient ? UiTheme.GoldPrimary : UiTheme.TextMuted);
            SetPulseRingActive(_gameStatusPulseRing, serverRunning);
            SetPulseRingActive(_popServerPulseRing, serverRunning);

            if (_heroStatusDot != null && _heroStatusPulse != null)
            {
                _heroStatusDot.Fill = serverRunning ? UiTheme.SuccessGreen : UiTheme.GoldPrimary;
                _heroStatusPulse.Stroke = serverRunning ? UiTheme.SuccessGreen : UiTheme.GoldPrimary;
                SetPulseRingActive(_heroStatusPulse, serverRunning);
            }

            _btnLocateExisting.Visibility = (!hasClient && !_isBusy && !_isDownloading)
                ? Visibility.Visible
                : Visibility.Collapsed;

            if (_isBusy || _isDownloading)
            {
                MotionHelper.AnimateBrushColor(_mainCapsuleBgBrush, UiTheme.ColorFromHex("#EB10151E"), 180);
                _mainCapsuleBorder.BorderBrush = UiTheme.BrushFromHex("#33FFFFFF");
                _mainCapsuleBorder.BorderThickness = new Thickness(1);
                _capsuleReadyPanel.Visibility = Visibility.Collapsed;
                _capsuleProgressPanel.Visibility = Visibility.Visible;
            }
            else if (_isGameRunning)
            {
                MotionHelper.AnimateBrushColor(_mainCapsuleBgBrush, UiTheme.ColorFromHex("#EB141B28"), 200);
                _mainCapsuleBorder.BorderBrush = UiTheme.BrushFromHex("#88FFCD28");
                _mainCapsuleBorder.BorderThickness = new Thickness(1.2);
                _capsuleProgressPanel.Visibility = Visibility.Collapsed;
                _capsuleReadyPanel.Visibility = Visibility.Visible;
                _capsulePlayBadge.Visibility = Visibility.Collapsed;
                _capsuleServerDot.Visibility = Visibility.Visible;
                _capsuleServerDot.Fill = UiTheme.GoldPrimary;
                _capsuleReadyTitle.Text = L10n.T("游戏运行中", "Game Running");
                _capsuleReadyTitle.Foreground = UiTheme.GoldPrimary;
                _capsuleReadyTitle.FontSize = 16;
                _capsuleReadySub.Text = _patchEngine.HasPendingRestore()
                    ? L10n.T("退出后自动还原官服补丁", "Auto-restores official files on exit")
                    : L10n.T("原版客户端运行中", "Vanilla client running");
                _capsuleReadySub.Foreground = UiTheme.TextSecondary;
                _capsuleReadySub.Visibility = Visibility.Visible;
            }
            else if (hasClient)
            {
                MotionHelper.AnimateBrushColor(_mainCapsuleBgBrush, UiTheme.ColorFromHex("#FFFFCD28"), 200);
                _mainCapsuleBorder.BorderThickness = new Thickness(0);
                _capsuleProgressPanel.Visibility = Visibility.Collapsed;
                _capsuleReadyPanel.Visibility = Visibility.Visible;
                _capsulePlayBadge.Visibility = Visibility.Visible;
                _capsuleServerDot.Visibility = serverRunning ? Visibility.Visible : Visibility.Collapsed;
                _capsuleServerDot.Fill = UiTheme.BrushFromHex("#FF0B7A47");
                _capsuleReadyTitle.Text = L10n.T("开始游戏", "Launch Game");
                _capsuleReadyTitle.Foreground = UiTheme.GoldTextDark;
                _capsuleReadyTitle.FontSize = 18.5;
                _capsuleReadySub.Visibility = Visibility.Collapsed;
            }
            else
            {
                MotionHelper.AnimateBrushColor(_mainCapsuleBgBrush, UiTheme.ColorFromHex("#FFFFCD28"), 200);
                _mainCapsuleBorder.BorderThickness = new Thickness(0);
                _capsuleProgressPanel.Visibility = Visibility.Collapsed;
                _capsuleReadyPanel.Visibility = Visibility.Visible;
                _capsulePlayBadge.Visibility = Visibility.Collapsed;
                _capsuleServerDot.Visibility = Visibility.Collapsed;
                _capsuleReadyTitle.Text = L10n.T("下载资源", "Get Game");
                _capsuleReadyTitle.Foreground = UiTheme.GoldTextDark;
                _capsuleReadyTitle.FontSize = 18.5;
                _capsuleReadySub.Visibility = Visibility.Collapsed;
            }

            UpdateHoverPopoverContent();
        }

        private void UpdateHoverPopoverContent()
        {
            bool running = _serverManager.IsRunning;
            _popServerDot.Fill = running ? UiTheme.SuccessGreen : UiTheme.TextMuted;
            _popServerStatus.Text = running
                ? L10n.Tf("AstaPS 服务端：运行中 (PID {0})", "AstaPS Server: Running (PID {0})", _serverManager.ServerPid)
                : L10n.T("AstaPS 服务端：未启动", "AstaPS Server: Stopped");

            _popBtnToggleServer.Content = running
                ? L10n.T("停止 AstaPS 服务端", "Stop AstaPS Server")
                : L10n.T("启动 AstaPS 服务端", "Start AstaPS Server");
            _popBtnToggleServer.Background = running ? UiTheme.BrushFromHex("#28EA5B66") : UiTheme.BrushFromHex("#18FFFFFF");
            _popBtnToggleServer.Foreground = running ? UiTheme.DangerRed : UiTheme.TextPrimary;
            _popBtnToggleServer.BorderBrush = running ? UiTheme.BrushFromHex("#48EA5B66") : UiTheme.BrushFromHex("#28FFFFFF");

            int patchCount = _config.HasValidClient() ? _patchEngine.BuildPatchPlan(_config).Count : 0;
            bool isOs = _config.IsGlobalClient();
            string flavor = isOs ? "OS 7.3.0" : "CN 7.3.0";

            if (_patchEngine.HasPendingRestore())
            {
                _popPatchStatus.Text = L10n.T("官服备份已锁存 · 退出游戏自动还原", "Official backup locked · Auto-restores on exit");
                _popPatchStatus.Foreground = UiTheme.WarningAmber;
            }
            else if (!_config.EnablePatchOnLaunch)
            {
                _popPatchStatus.Text = L10n.T("自动补丁替换已关闭（原版启动）", "Auto-patching disabled (vanilla launch)");
                _popPatchStatus.Foreground = UiTheme.TextSecondary;
            }
            else if (patchCount > 0)
            {
                _popPatchStatus.Text = _config.EnableBuiltInAstrolabePatch && PatchBackupEngine.HasBuiltInAstrolabeResource(isOs)
                    ? L10n.Tf("内置 {0} 补丁就绪 · 退出自动还原 ({1}项)", "{0} patch ready · Auto-restore ({1})", flavor, patchCount)
                    : L10n.Tf("已就绪 {0} 个补丁 · 启动备份/退出还原", "{0} patch(es) ready · Backup & auto-restore", patchCount);
                _popPatchStatus.Foreground = UiTheme.SuccessGreen;
            }
            else
            {
                _popPatchStatus.Text = L10n.T("未启用任何补丁文件", "No patch files enabled");
                _popPatchStatus.Foreground = UiTheme.TextMuted;
            }

            _popBtnComboLaunch.IsEnabled = !_isBusy && !_isGameRunning;
            _popBtnDirectLaunch.IsEnabled = !_isBusy && !_isGameRunning;
        }

        private void SetHoverPopoverVisible(bool show)
        {
            if (show == _hoverPopoverShown) return;
            _hoverPopoverShown = show;

            if (show)
            {
                SetHamburgerMenuVisible(false);
                _hoverServerPopover.Visibility = Visibility.Visible;
                MotionHelper.PlayEntranceReveal(_hoverServerPopover, 0, 16, 0.94, 220, 0);
            }
            else
            {
                MotionHelper.PlaySlideFadeOut(_hoverServerPopover, 0, 10, 0.96, 150, () =>
                {
                    if (!_hoverPopoverShown)
                        _hoverServerPopover.Visibility = Visibility.Collapsed;
                });
            }
        }

        private void SetHamburgerMenuVisible(bool show)
        {
            if (show == _hamburgerMenuShown) return;
            _hamburgerMenuShown = show;
            MotionHelper.AnimateRotate(_menuCircleIconRotate, show ? 90 : 0, 220, MotionHelper.EaseOutQuart());

            if (show)
            {
                SetHoverPopoverVisible(false);
                _hamburgerMenuPopup.Visibility = Visibility.Visible;
                MotionHelper.PlayEntranceReveal(_hamburgerMenuPopup, 0, 16, 0.94, 210, 0);
            }
            else
            {
                MotionHelper.PlaySlideFadeOut(_hamburgerMenuPopup, 0, 10, 0.96, 150, () =>
                {
                    if (!_hamburgerMenuShown)
                        _hamburgerMenuPopup.Visibility = Visibility.Collapsed;
                });
            }
        }

        private void ShowToast(string message, Brush textColor)
        {
            Brush accent = textColor ?? UiTheme.GoldPrimary;
            _toastText.Text = message;
            _toastText.Foreground = UiTheme.TextPrimary;
            if (_toastDot != null) _toastDot.Fill = accent;
            if (_toastProgressBar != null)
            {
                _toastProgressBar.Background = accent;
                ScaleTransform st = _toastProgressBar.RenderTransform as ScaleTransform;
                if (st != null)
                {
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromSeconds(4.0))));
                }
            }
            _toastBorder.Visibility = Visibility.Visible;
            MotionHelper.PlayEntranceReveal(_toastBorder, 0, -18, 0.92, 260, 0);
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void HideToast()
        {
            MotionHelper.PlaySlideFadeOut(_toastBorder, 0, -14, 0.96, 200, () =>
            {
                _toastBorder.Visibility = Visibility.Collapsed;
            });
        }

        // ======================== Core Actions ========================

        private void OnMainCapsuleClick()
        {
            if (_isDownloading)
            {
                MessageBoxResult r = MessageBox.Show(
                    this,
                    L10n.T("正在下载资源中，是否取消当前下载？", "Download is in progress. Cancel current download?"),
                    L10n.T("取消下载", "Cancel Download"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (r == MessageBoxResult.Yes && _downloadCts != null)
                {
                    _downloadCts.Cancel();
                }
                return;
            }

            if (_isBusy) return;

            if (_isGameRunning)
            {
                ShowToast(L10n.T("游戏正在运行中，退出游戏后会自动还原官服补丁。", "Game is running. Official files will auto-restore on exit."), UiTheme.WarningAmber);
                return;
            }

            if (!_config.HasValidClient())
            {
                OpenDownloadDialog();
                return;
            }

            SetHoverPopoverVisible(false);
            LaunchGameFlowAsync(_config.EnablePatchOnLaunch);
        }

        private async void LaunchServerAndGameAsync()
        {
            if (_isClosing || _isBusy || _isGameRunning) return;

            if (!_serverManager.IsRunning)
            {
                _isBusy = true;
                RefreshLauncherStateUi();
                string mongoHost;
                int mongoPort;
                ServerManager.ResolveMongoEndpoint(_config.MongoArgs, _config.MongoExePath, _appBaseDir, out mongoHost, out mongoPort);
                string mongoEndpoint = ServerManager.FormatHostPort(mongoHost, mongoPort);
                _progressTitle.Text = L10n.T("正在启动数据库与服务端...", "Starting MongoDB & Server...");
                _progressSub.Text = L10n.Tf("检查 MongoDB ({0}) 与 AstaPS 进程", "Checking MongoDB ({0}) & AstaPS", mongoEndpoint);
                _progressRing.SetProgress(15);

                Tuple<bool, string> startRes = await _serverManager.StartServerAsync(_config);
                if (_isClosing || _serverManager.IsShuttingDown)
                {
                    _isBusy = false;
                    return;
                }
                if (!startRes.Item1)
                {
                    _isBusy = false;
                    RefreshLauncherStateUi();
                    MessageBox.Show(this, startRes.Item2, L10n.T("无法启动 AstaPS 服务端", "Cannot Start AstaPS Server"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    OpenServerDeployCenter();
                    return;
                }
                SaveConfig();

                int waitSec = Math.Max(0, _config.ServerWaitSecondsBeforeGame);
                if (waitSec > 0)
                {
                    _progressTitle.Text = L10n.T("等待服务端就绪", "Waiting for Server");
                    for (int i = 0; i < waitSec * 4; i++)
                    {
                        if (_isClosing || _serverManager.IsShuttingDown)
                        {
                            _isBusy = false;
                            return;
                        }
                        int pct = (int)((i + 1) * 100.0 / (waitSec * 4));
                        _progressRing.SetProgress(pct);
                        _progressSub.Text = L10n.Tf("预计 {0:0.0} 秒后启动游戏", "Launching game in {0:0.0}s", (waitSec * 4 - i) * 0.25);
                        await Task.Delay(250);
                    }
                }
                _isBusy = false;
                if (_isClosing || _serverManager.IsShuttingDown) return;
                RefreshLauncherStateUi();
            }

            if (_isClosing || _serverManager.IsShuttingDown) return;
            LaunchGameFlowAsync(_config.EnablePatchOnLaunch);
        }

        private string BuildEffectiveGameLaunchArgs()
        {
            string raw = (_config.GameLaunchArgs ?? string.Empty).Trim();
            string mode = _config.GameDisplayMode ?? "Default";
            string extra = string.Empty;

            if (string.Equals(mode, "Fullscreen", StringComparison.OrdinalIgnoreCase))
            {
                if (raw.IndexOf("-screen-fullscreen", StringComparison.OrdinalIgnoreCase) < 0)
                    extra = "-screen-fullscreen 1";
            }
            else if (string.Equals(mode, "Borderless", StringComparison.OrdinalIgnoreCase))
            {
                List<string> parts = new List<string>();
                if (raw.IndexOf("-popupwindow", StringComparison.OrdinalIgnoreCase) < 0)
                    parts.Add("-popupwindow");
                if (raw.IndexOf("-screen-fullscreen", StringComparison.OrdinalIgnoreCase) < 0)
                    parts.Add("-screen-fullscreen 0");
                extra = string.Join(" ", parts.ToArray());
            }
            else if (string.Equals(mode, "Windowed", StringComparison.OrdinalIgnoreCase))
            {
                if (raw.IndexOf("-screen-fullscreen", StringComparison.OrdinalIgnoreCase) < 0)
                    extra = "-screen-fullscreen 0";
            }

            if (string.IsNullOrEmpty(extra)) return raw;
            if (string.IsNullOrEmpty(raw)) return extra;
            return extra + " " + raw;
        }

        private async void LaunchGameFlowAsync(bool applyPatches)
        {
            if (_isBusy || _isGameRunning) return;
            if (!_config.HasValidClient())
            {
                ShowToast(L10n.T("尚未匹配原神客户端目录，请先选择已安装目录。", "No Genshin client located yet. Please locate your installation folder first."), UiTheme.WarningAmber);
                return;
            }

            if (applyPatches && _patchEngine.HasPendingRestore())
            {
                MessageBoxResult r = MessageBox.Show(
                    this,
                    L10n.T(
                        "检测到存在未还原的官服备份会话！为防止官服原文件被覆盖，需要先还原官服文件后再重新应用补丁。\n\n是否立即先还原官服文件？",
                        "An unrestored official backup session was detected. To prevent overwriting original files, official files must be restored before re-applying patches.\n\nRestore official files now?"),
                    L10n.T("官服备份安全保护", "Official Backup Protection"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (r != MessageBoxResult.Yes) return;

                PatchOperationResult restoreFirst = _patchEngine.RestoreOfficialFiles();
                if (!restoreFirst.Success)
                {
                    MessageBox.Show(this, restoreFirst.Message, L10n.T("还原失败", "Restore Failed"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            _isBusy = true;
            RefreshLauncherStateUi();
            _progressRing.SetProgress(5);
            _progressTitle.Text = applyPatches ? L10n.T("备份官服并替换补丁", "Backing Up & Patching") : L10n.T("正在准备启动游戏", "Preparing Launch");
            _progressSub.Text = L10n.T("正在校验客户端文件...", "Verifying client files...");

            bool patchesWereApplied = false;
            if (applyPatches)
            {
                PatchOperationResult patchRes = await Task.Run(() => _patchEngine.ApplyPatchesWithBackup(_config));
                if (!patchRes.Success)
                {
                    _isBusy = false;
                    RefreshLauncherStateUi();
                    MessageBox.Show(this, patchRes.Message, L10n.T("补丁替换失败", "Patch Failed"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                patchesWereApplied = patchRes.AffectedCount > 0;
                if (patchesWereApplied)
                {
                    string flavor = _config.IsGlobalClient() ? "OS 7.3.0" : "CN 7.3.0";
                    ShowToast(L10n.Tf("已备份官服并替换 {0} 个 {1} 补丁，正在启动游戏...", "Backed up official files & applied {0} {1} patch(es). Launching...", patchRes.AffectedCount, flavor), UiTheme.AccentIce);
                }
            }

            string exePath = _config.GetFullClientExePath();
            string launchExePath = exePath;
            string launchWorkDir = _config.ClientDirectory;

            // If client directory contains Chinese/non-ASCII chars, mount a temporary pure-ASCII drive (e.g. S:\)
            // so Astrolabe.dll's GetModuleFileNameA UTF-8 check properly recognizes YuanShen.exe and hooks everything!
            if (patchesWereApplied && PatchBackupEngine.ContainsNonAscii(_config.ClientDirectory))
            {
                string asciiRoot;
                string mountErr;
                if (PatchBackupEngine.TryMountAsciiDrive(_config.ClientDirectory, out asciiRoot, out mountErr))
                {
                    string mappedExe = Path.Combine(asciiRoot, Path.GetFileName(exePath));
                    if (File.Exists(mappedExe))
                    {
                        _mountedAsciiDrive = asciiRoot;
                        launchExePath = mappedExe;
                        launchWorkDir = asciiRoot;
                    }
                    else
                    {
                        PatchBackupEngine.UnmountAsciiDrive(asciiRoot);
                    }
                }
            }

            Process gameProc = null;
            Exception launchEx = null;
            try
            {
                _progressRing.SetProgress(100);
                _progressTitle.Text = L10n.T("正在拉起游戏客户端", "Starting Game Client");
                _progressSub.Text = !string.IsNullOrEmpty(_mountedAsciiDrive)
                    ? L10n.Tf("{0}（已映射 {1} 避开中文路径）", "{0} (mapped {1} for ASCII path)", Path.GetFileName(exePath), _mountedAsciiDrive)
                    : Path.GetFileName(exePath);

                string prevNoProxy = Environment.GetEnvironmentVariable("NO_PROXY");
                string prevNoProxyLower = Environment.GetEnvironmentVariable("no_proxy");
                try
                {
                    if (!_config.RunGameAsAdmin)
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo();
                            psi.FileName = launchExePath;
                            psi.WorkingDirectory = launchWorkDir;
                            psi.Arguments = BuildEffectiveGameLaunchArgs();
                            psi.UseShellExecute = false;
                            psi.EnvironmentVariables["NO_PROXY"] = "*";
                            psi.EnvironmentVariables["no_proxy"] = "*";
                            psi.EnvironmentVariables["HTTP_PROXY"] = string.Empty;
                            psi.EnvironmentVariables["HTTPS_PROXY"] = string.Empty;
                            psi.EnvironmentVariables["http_proxy"] = string.Empty;
                            psi.EnvironmentVariables["https_proxy"] = string.Empty;
                            gameProc = Process.Start(psi);
                        }
                        catch (System.ComponentModel.Win32Exception wex)
                        {
                            if (wex.NativeErrorCode != 740) throw; // Fallback to runas only if UAC elevation required
                            gameProc = null;
                        }
                    }

                    if (gameProc == null)
                    {
                        Environment.SetEnvironmentVariable("NO_PROXY", "*");
                        Environment.SetEnvironmentVariable("no_proxy", "*");
                        ProcessStartInfo psiAdmin = new ProcessStartInfo();
                        psiAdmin.FileName = launchExePath;
                        psiAdmin.WorkingDirectory = launchWorkDir;
                        psiAdmin.Arguments = BuildEffectiveGameLaunchArgs();
                        psiAdmin.UseShellExecute = true;
                        psiAdmin.Verb = "runas";
                        gameProc = Process.Start(psiAdmin);
                    }
                }
                finally
                {
                    Environment.SetEnvironmentVariable("NO_PROXY", prevNoProxy);
                    Environment.SetEnvironmentVariable("no_proxy", prevNoProxyLower);
                }
            }
            catch (Exception ex)
            {
                launchEx = ex;
            }

            if (launchEx != null)
            {
                if (!string.IsNullOrEmpty(_mountedAsciiDrive))
                {
                    PatchBackupEngine.UnmountAsciiDrive(_mountedAsciiDrive);
                    _mountedAsciiDrive = null;
                }
                if (patchesWereApplied)
                {
                    _progressTitle.Text = L10n.T("启动取消，正在还原官服", "Launch Cancelled · Restoring");
                    await Task.Run(() => _patchEngine.RestoreOfficialFiles());
                }
                _isBusy = false;
                RefreshLauncherStateUi();
                ShowToast(L10n.Tf("启动取消或失败，官服原文件已自动还原：{0}", "Launch cancelled or failed; official files restored: {0}", launchEx.Message), UiTheme.WarningAmber);
                return;
            }

            _isBusy = false;
            _isGameRunning = true;
            RefreshLauncherStateUi();

            _gameWatchCts = new CancellationTokenSource();
            try
            {
                if (patchesWereApplied)
                {
                    // Swap official signed AccountPlatNative.dll back into on-disk slot once loaded in RAM
                    Task swapTask = _patchEngine.SwapSignedAccountPlatWhenLoadedAsync(_gameWatchCts.Token);
                    if (swapTask == null) { }
                }
                await _patchEngine.WaitForGameProcessExitAsync(gameProc, launchExePath, _gameWatchCts.Token);
            }
            catch
            {
            }
            finally
            {
                try { if (gameProc != null) gameProc.Dispose(); } catch { }
                if (!string.IsNullOrEmpty(_mountedAsciiDrive))
                {
                    PatchBackupEngine.UnmountAsciiDrive(_mountedAsciiDrive);
                    _mountedAsciiDrive = null;
                }
            }

            _isGameRunning = false;

            if (patchesWereApplied && _config.AutoRestoreOnExit)
            {
                _isBusy = true;
                RefreshLauncherStateUi();
                _progressRing.SetProgress(20);
                _progressTitle.Text = L10n.T("正在还原官服补丁", "Restoring Official Files");
                _progressSub.Text = L10n.T("恢复备份并校验 SHA-256...", "Restoring backups & verifying SHA-256...");

                PatchOperationResult restoreRes = await Task.Run(() => _patchEngine.RestoreOfficialFiles());
                _isBusy = false;
                RefreshLauncherStateUi();

                if (restoreRes.Success)
                {
                    ShowToast(L10n.Tf("游戏已退出，{0}", "Game exited. {0}", restoreRes.Message), UiTheme.SuccessGreen);
                }
                else
                {
                    MessageBox.Show(this, restoreRes.Message, L10n.T("官服补丁还原提醒", "Official File Restore Notice"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                RefreshLauncherStateUi();
                ShowToast(L10n.T("游戏客户端已退出。", "Game client exited."), UiTheme.TextSecondary);
            }
        }

        private async void ToggleServerFromPopover()
        {
            if (_isClosing || _serverManager.IsShuttingDown) return;
            if (_serverManager.IsRunning)
            {
                _popBtnToggleServer.IsEnabled = false;
                await _serverManager.StopServerAsync(false);
                if (_isClosing || _serverManager.IsShuttingDown) return;
                _popBtnToggleServer.IsEnabled = true;
                RefreshLauncherStateUi();
            }
            else
            {
                _popBtnToggleServer.IsEnabled = false;
                Tuple<bool, string> startRes = await _serverManager.StartServerAsync(_config);
                if (_isClosing || _serverManager.IsShuttingDown) return;
                _popBtnToggleServer.IsEnabled = true;
                if (!startRes.Item1)
                {
                    SetHoverPopoverVisible(false);
                    MessageBox.Show(this, startRes.Item2, L10n.T("请先部署或配置 AstaPS 服务端", "Deploy or Configure AstaPS Server First"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    OpenServerDeployCenter();
                }
                else
                {
                    SaveConfig();
                    RefreshLauncherStateUi();
                }
            }
        }

        private void MatchExistingClientInteractive()
        {
            string initDir = string.Empty;
            if (!string.IsNullOrWhiteSpace(_config.ClientDirectory) && Directory.Exists(_config.ClientDirectory))
                initDir = _config.ClientDirectory;
            else if (Directory.Exists(@"C:\Program Files\Genshin Impact\Genshin Impact game"))
                initDir = @"C:\Program Files\Genshin Impact\Genshin Impact game";

            string picked = ModernFolderDialog.PickFolder(this, L10n.T("选择文件夹（请选择 YuanShen.exe / GenshinImpact.exe 所在目录或上级目录）", "Select Folder (folder containing YuanShen.exe or GenshinImpact.exe)"), initDir);
            if (string.IsNullOrWhiteSpace(picked)) return;

            ClientMatchResult match = ClientDetector.MatchDirectory(picked);
            if (match.Success)
            {
                _config.ClientDirectory = match.ClientDirectory;
                _config.ClientExecutable = match.ExeName;
                _config.DetectedVersion = match.Version;
                _config.DetectedRegion = match.Region;
                SaveConfig();
                ApplyConfigToUi();
                MotionHelper.TriggerLightSweep(_capsuleShimmerTransform, -110, 310, 680);
                string flavor = _config.IsGlobalClient() ? "OS 7.3.0" : "CN 7.3.0";
                ShowToast(L10n.Tf("{0}（已自动匹配内置 {1} Astrolabe.dll）", "{0} (auto-selected built-in {1} Astrolabe.dll)", match.Message, flavor), UiTheme.SuccessGreen);
            }
            else
            {
                MessageBox.Show(this, match.Message, L10n.T("未检测到原神客户端", "Genshin Impact Client Not Found"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OpenDownloadDialog()
        {
            SetHoverPopoverVisible(false);
            SetHamburgerMenuVisible(false);
            DownloadPanel panel = new DownloadPanel(
                this,
                _config,
                req => StartDownloadFromRequestAsync(req),
                () => MatchExistingClientInteractive(),
                () => _overlayHost.CloseOverlay(),
                (msg, color) => ShowToast(msg, color));
            _overlayHost.ShowPanel(panel, null);
        }

        private async void StartDownloadFromRequestAsync(DownloadStartRequest req)
        {
            if (req == null || req.Packages == null || req.Packages.Count == 0) return;

            _config.OfficialRegion = req.RegionMode;
            if (req.RegionMode == "Custom")
                _config.ResourceDownloadUrl = req.CustomUrl;
            _config.ResourceDownloadDirectory = req.TargetDirectory;
            _config.AutoExtractZipAfterDownload = req.AutoExtract;
            SaveConfig();

            _isDownloading = true;
            _isBusy = true;
            _downloadCts = new CancellationTokenSource();
            RefreshLauncherStateUi();
            _progressRing.SetProgress(0);
            _progressTitle.Text = L10n.T("正在连接官方分发节点", "Connecting to Official CDN");
            _progressSub.Text = L10n.T("准备队列...", "Preparing queue...");

            Progress<DownloadProgressInfo> prog = new Progress<DownloadProgressInfo>(info =>
            {
                _progressRing.SetProgress(info.Percent);
                _progressTitle.Text = info.StatusTitle;
                _progressSub.Text = info.SubText;
            });

            DownloadResult res = await _downloader.DownloadQueueAsync(
                req.Packages,
                _config.ResourceDownloadDirectory,
                _config.AutoExtractZipAfterDownload,
                prog,
                _downloadCts.Token);

            _isDownloading = false;
            _isBusy = false;

            if (res.Success)
            {
                string checkDir = !string.IsNullOrWhiteSpace(res.ExtractedDirectory)
                    ? res.ExtractedDirectory
                    : _config.ResourceDownloadDirectory;
                ClientMatchResult autoMatch = ClientDetector.MatchDirectory(checkDir);
                if (autoMatch.Success)
                {
                    _config.ClientDirectory = autoMatch.ClientDirectory;
                    _config.ClientExecutable = autoMatch.ExeName;
                    _config.DetectedVersion = autoMatch.Version;
                    _config.DetectedRegion = autoMatch.Region;
                    SaveConfig();
                    ApplyConfigToUi();
                    ShowToast(L10n.Tf("官方资源下载并自动匹配成功：{0}", "Download complete & auto-matched client: {0}", autoMatch.Version), UiTheme.SuccessGreen);
                }
                else
                {
                    RefreshLauncherStateUi();
                    ShowToast(res.Message, UiTheme.SuccessGreen);
                }
            }
            else if (res.Cancelled)
            {
                RefreshLauncherStateUi();
                ShowToast(res.Message, UiTheme.TextSecondary);
            }
            else
            {
                RefreshLauncherStateUi();
                ShowToast(res.Message, UiTheme.DangerRed);
            }
        }

        private void QuickPickBackgroundMedia()
        {
            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog();
            ofd.Title = L10n.T("选择自定义背景动画或图片（MP4 / WMV / GIF / PNG / JPG）", "Select Custom Background Video or Image (MP4 / WMV / GIF / PNG / JPG)");
            ofd.Filter = L10n.T(
                "动画与图片 (*.mp4;*.wmv;*.avi;*.mov;*.gif;*.png;*.jpg;*.jpeg;*.bmp)|*.mp4;*.wmv;*.avi;*.mov;*.gif;*.png;*.jpg;*.jpeg;*.bmp|所有文件 (*.*)|*.*",
                "Videos & Images (*.mp4;*.wmv;*.avi;*.mov;*.gif;*.png;*.jpg;*.jpeg;*.bmp)|*.mp4;*.wmv;*.avi;*.mov;*.gif;*.png;*.jpg;*.jpeg;*.bmp|All Files (*.*)|*.*");
            if (ofd.ShowDialog(this) == true)
            {
                _config.BackgroundMediaPath = ofd.FileName;
                _config.AnimationPaused = false;
                SaveConfig();
                ApplyConfigToUi();
                ShowToast(L10n.Tf("已更新自定义背景动画：{0}", "Updated custom background: {0}", Path.GetFileName(ofd.FileName)), UiTheme.AccentIce);
            }
        }

        private void ToggleAnimationPause()
        {
            _config.AnimationPaused = !_bgHost.IsPaused;
            _bgHost.SetPaused(_config.AnimationPaused);
            _pauseAnimIcon.Data = Geometry.Parse(_bgHost.IsPaused ? Icons.Play : Icons.Pause);
            SaveConfig();
            ShowToast(
                _config.AnimationPaused ? L10n.T("背景动画已暂停", "Background animation paused") : L10n.T("背景动画已继续播放", "Background animation resumed"),
                UiTheme.TextSecondary);
        }

        private void OpenSettingsDialog(int tabIndex)
        {
            SetHoverPopoverVisible(false);
            SetHamburgerMenuVisible(false);
            bool prevStartFullscreen = _config.StartInFullscreen;
            SettingsPanel panel = new SettingsPanel(
                this,
                _config,
                _patchEngine,
                tabIndex,
                () =>
                {
                    SaveConfig();
                    RefreshLocalizedStrings();
                    ApplyConfigToUi();
                    if (_config.StartInFullscreen != prevStartFullscreen)
                    {
                        SetFullscreen(_config.StartInFullscreen);
                    }
                    ShowToast(L10n.T("设置已保存并生效。", "Settings saved and applied."), UiTheme.SuccessGreen);
                },
                () => _overlayHost.CloseOverlay(),
                (msg, color) => ShowToast(msg, color),
                () =>
                {
                    _overlayHost.CloseOverlay();
                    OpenServerDeployCenter();
                });
            _overlayHost.ShowPanel(panel, null);
        }

        private void OpenServerDeployCenter()
        {
            SetHoverPopoverVisible(false);
            SetHamburgerMenuVisible(false);
            ServerDeployPanel panel = new ServerDeployPanel(
                _config,
                _appBaseDir,
                () =>
                {
                    SaveConfig();
                    ApplyConfigToUi();
                },
                () => _overlayHost.CloseOverlay(),
                (msg, color) => ShowToast(msg, color));
            _overlayHost.ShowPanel(panel, () => panel.Detach());
        }

        private void OpenServerConsole()
        {
            SetHoverPopoverVisible(false);
            SetHamburgerMenuVisible(false);
            ServerConsolePanel panel = new ServerConsolePanel(
                _config,
                _serverManager,
                () => _overlayHost.CloseOverlay(),
                (msg, color) => ShowToast(msg, color));
            _overlayHost.ShowPanel(panel, () => panel.Detach());
        }

        private void OpenPatchManager()
        {
            SetHoverPopoverVisible(false);
            SetHamburgerMenuVisible(false);
            PatchManagerPanel panel = new PatchManagerPanel(
                _config,
                _patchEngine,
                RefreshLauncherStateUi,
                () => _overlayHost.CloseOverlay(),
                (msg, color) => ShowToast(msg, color));
            _overlayHost.ShowPanel(panel, null);
        }

        private void RestoreOfficialInteractive()
        {
            if (!_patchEngine.HasPendingRestore())
            {
                ShowToast(L10n.T("当前客户端已处于官服原版状态，无需还原。", "Client is already in official vanilla state."), UiTheme.SuccessGreen);
                return;
            }

            PatchOperationResult res = _patchEngine.RestoreOfficialFiles();
            RefreshLauncherStateUi();
            ShowToast(res.Message, res.Success ? UiTheme.SuccessGreen : UiTheme.WarningAmber);
        }

        private void OpenFolderOrWarn(string path, string warnMsg)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                ShowToast(warnMsg, UiTheme.WarningAmber);
                return;
            }
            try { Process.Start("explorer.exe", path); }
            catch (Exception ex) { ShowToast(L10n.Tf("无法打开目录：{0}", "Failed to open folder: {0}", ex.Message), UiTheme.WarningAmber); }
        }

        private void ShowAboutDialog()
        {
            SetHoverPopoverVisible(false);
            SetHamburgerMenuVisible(false);
            AboutPanel panel = new AboutPanel(() => _overlayHost.CloseOverlay());
            _overlayHost.ShowPanel(panel, null);
        }
    }
}
