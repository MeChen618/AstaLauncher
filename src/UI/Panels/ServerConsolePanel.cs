using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using AstaPSLauncher.Models;
using AstaPSLauncher.Services;

namespace AstaPSLauncher.UI.Panels
{
    /// <summary>
    /// Obsidian Prism styled server console inspired by RMvdesi/obsidian-prism:
    /// - Smoked obsidian tonal-0 recessed terminal with diagonal optical facets &amp; 4 async micro-glint anchors
    /// - Restrained 1px prism chromatic crown line
    /// - Tactile obsidian command bar with focus elevation &amp; live status beacon pill
    /// </summary>
    public class ServerConsolePanel : Grid
    {
        private readonly LauncherConfig _config;
        private readonly ServerManager _serverManager;
        private readonly Action<string, Brush> _notify;
        private readonly TextBox _logBox;
        private readonly TextBox _cmdInput;
        private readonly Ellipse _statusDot;
        private readonly Ellipse _statusPulse;
        private readonly TextBlock _statusLabel;
        private readonly Button _btnToggle;
        private readonly TextBlock _probeLabel;

        public ServerConsolePanel(LauncherConfig config, ServerManager serverManager, Action onClose, Action<string, Brush> notify)
        {
            _config = config;
            _serverManager = serverManager;
            _notify = notify;

            Width = 890;
            Height = 556;
            Background = Brushes.Transparent;
            HoYoControls.ApplyDarkScrollBars(this);

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(54) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });

            Border header = OverlayHost.CreatePanelHeader(
                Icons.Terminal,
                L10n.T("AstaPS 服务端控制台", "AstaPS Server Console"),
                L10n.T("关闭面板不影响后台运行", "Closing keeps server running"),
                onClose);
            Grid.SetRow(header, 0);
            Children.Add(header);

            // Toolbar with smoked obsidian status capsule
            Grid bar = new Grid { Margin = new Thickness(18, 8, 18, 6) };
            StackPanel leftRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border statusPill = new Border
            {
                Height = 32,
                CornerRadius = new CornerRadius(16),
                Background = UiTheme.BrushFromHex("#FF13151C"),
                BorderBrush = UiTheme.BrushFromHex("#1AFFFFFF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 0, 13, 0),
                Margin = new Thickness(0, 0, 12, 0)
            };
            StackPanel statusInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid dotHost = new Grid { Width = 14, Height = 14, Margin = new Thickness(0, 0, 7, 0) };
            _statusPulse = new Ellipse
            {
                Width = 9,
                Height = 9,
                Stroke = UiTheme.SuccessGreen,
                StrokeThickness = 1.4,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1.0, 1.0)
            };
            dotHost.Children.Add(_statusPulse);
            _statusDot = new Ellipse { Width = 8, Height = 8, Fill = UiTheme.TextMuted };
            dotHost.Children.Add(_statusDot);
            statusInner.Children.Add(dotHost);

            _statusLabel = new TextBlock
            {
                FontSize = 12.6,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusInner.Children.Add(_statusLabel);
            statusPill.Child = statusInner;
            leftRow.Children.Add(statusPill);

            _btnToggle = UiTheme.CreateStyledButton(L10n.T("启动服务端", "Start Server"), UiTheme.GoldPrimary, UiTheme.GoldHover, UiTheme.GoldTextDark, 32, 16, 12.6);
            _btnToggle.Margin = new Thickness(0, 0, 9, 0);
            _btnToggle.Click += OnToggleServerClick;
            leftRow.Children.Add(_btnToggle);

            Button btnProbe = UiTheme.CreateStyledButton(L10n.T("探测状态接口", "Probe Status"), UiTheme.BrushFromHex("#14FFFFFF"), UiTheme.BrushFromHex("#24FFFFFF"), UiTheme.TextPrimary, 32, 16, 12.4);
            btnProbe.Margin = new Thickness(0, 0, 9, 0);
            btnProbe.Click += OnProbeClick;
            leftRow.Children.Add(btnProbe);

            Button btnClear = UiTheme.CreateStyledButton(L10n.T("清空日志", "Clear Logs"), UiTheme.BrushFromHex("#10FFFFFF"), UiTheme.BrushFromHex("#20FFFFFF"), UiTheme.TextSecondary, 32, 16, 12.4);
            btnClear.Click += (s, e) => { _serverManager.ClearLogs(); _logBox.Clear(); };
            leftRow.Children.Add(btnClear);

            bar.Children.Add(leftRow);

            _probeLabel = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = UiTheme.TextMuted,
                FontSize = 12,
                MaxWidth = 270,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            bar.Children.Add(_probeLabel);

            Grid.SetRow(bar, 1);
            Children.Add(bar);

            // Obsidian Prism recessed terminal viewport (#08090C + optical facets + 4 async micro-glints)
            Border logFrame = new Border
            {
                Margin = new Thickness(18, 2, 18, 8),
                CornerRadius = new CornerRadius(12),
                Background = UiTheme.ObsidianTonal0,
                BorderBrush = UiTheme.BrushFromHex("#18FFFFFF"),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };

            Grid terminalLayers = new Grid();
            ObsidianPrismBackdrop prismBackdrop = new ObsidianPrismBackdrop();
            prismBackdrop.AttachPointerSource(logFrame);
            terminalLayers.Children.Add(prismBackdrop);

            // Subtle 1px prism chromatic rim along terminal crown
            terminalLayers.Children.Add(ModernEffects.CreatePrismSpectrumHairline(1.0, 36, 0.45));

            _logBox = new TextBox
            {
                Background = Brushes.Transparent,
                Foreground = UiTheme.BrushFromHex("#FFE3E6EE"),
                CaretBrush = UiTheme.GoldPrimary,
                SelectionBrush = UiTheme.BrushFromHex("#44FFFFFF"),
                BorderThickness = new Thickness(0),
                FontFamily = UiTheme.MonoFont,
                FontSize = 12.5,
                IsReadOnly = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.NoWrap,
                Padding = new Thickness(12, 10, 12, 10)
            };
            terminalLayers.Children.Add(_logBox);
            logFrame.Child = terminalLayers;

            Grid.SetRow(logFrame, 2);
            Children.Add(logFrame);

            // Obsidian Prism bottom command capsule bar
            Border cmdFooter = new Border
            {
                Background = UiTheme.BrushFromHex("#FF0B0C10"),
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(18, 10, 18, 12)
            };

            Grid cmdGrid = new Grid();
            cmdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cmdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            cmdGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border inputShell = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = UiTheme.BrushFromHex("#FF12141B"),
                BorderBrush = UiTheme.BrushFromHex("#1CFFFFFF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 0, 8, 0)
            };
            Grid inputInner = new Grid();
            inputInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock promptGlyph = new TextBlock
            {
                Text = "›",
                Foreground = UiTheme.GoldPrimary,
                FontFamily = UiTheme.MonoFont,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 8, 0)
            };
            Grid.SetColumn(promptGlyph, 0);
            inputInner.Children.Add(promptGlyph);

            _cmdInput = new TextBox
            {
                Background = Brushes.Transparent,
                Foreground = UiTheme.TextPrimary,
                CaretBrush = UiTheme.GoldPrimary,
                SelectionBrush = UiTheme.BrushFromHex("#55FFCD28"),
                BorderThickness = new Thickness(0),
                FontFamily = UiTheme.MonoFont,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = L10n.T("向 AstaPS 服务端发送指令（回车发送，例如 help / account create）", "Send command to AstaPS server (press Enter, e.g. help)")
            };
            _cmdInput.GotKeyboardFocus += (s, e) => { inputShell.BorderBrush = UiTheme.BrushFromHex("#88FFCD28"); };
            _cmdInput.LostKeyboardFocus += (s, e) => { inputShell.BorderBrush = UiTheme.BrushFromHex("#1CFFFFFF"); };
            _cmdInput.KeyDown += (s, e) => { if (e.Key == Key.Enter) SendCurrentCommand(); };
            Grid.SetColumn(_cmdInput, 1);
            inputInner.Children.Add(_cmdInput);
            inputShell.Child = inputInner;

            Grid.SetColumn(inputShell, 0);
            cmdGrid.Children.Add(inputShell);

            Button btnSend = UiTheme.CreateStyledButton(L10n.T("发送指令", "Send"), UiTheme.BrushFromHex("#1EFFFFFF"), UiTheme.BrushFromHex("#30FFFFFF"), UiTheme.TextPrimary, 40, 10, 13);
            btnSend.MinWidth = 96;
            btnSend.Click += (s, e) => SendCurrentCommand();
            Grid.SetColumn(btnSend, 2);
            cmdGrid.Children.Add(btnSend);

            cmdFooter.Child = cmdGrid;
            Grid.SetRow(cmdFooter, 3);
            Children.Add(cmdFooter);

            List<string> snapshot = _serverManager.GetLogSnapshot();
            if (snapshot.Count > 0)
            {
                _logBox.Text = string.Join(Environment.NewLine, snapshot) + Environment.NewLine;
                _logBox.ScrollToEnd();
            }
            else
            {
                _logBox.Text = L10n.T(
                    "[AstaPS] 尚未产生运行日志。点击上方「启动服务端」即可拉起 AstaPS 服务端并在此实时交互。",
                    "[AstaPS] No logs yet. Click 'Start Server' above to stream live output here.") + Environment.NewLine;
            }

            _serverManager.LogReceived += OnLogReceived;
            _serverManager.RunningStateChanged += OnStateChanged;
            UpdateUiState();
        }

        public void Detach()
        {
            _serverManager.LogReceived -= OnLogReceived;
            _serverManager.RunningStateChanged -= OnStateChanged;
        }

        private void OnLogReceived(string line, bool isErr)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _logBox.AppendText(line + Environment.NewLine);
                if (_logBox.Text.Length > 180000)
                    _logBox.Text = _logBox.Text.Substring(_logBox.Text.Length - 120000);
                _logBox.ScrollToEnd();
            }));
        }

        private void OnStateChanged(bool running)
        {
            Dispatcher.BeginInvoke(new Action(UpdateUiState));
        }

        private void UpdateUiState()
        {
            bool running = _serverManager.IsRunning;
            _statusDot.Fill = running ? UiTheme.SuccessGreen : UiTheme.TextMuted;
            _statusLabel.Text = running
                ? L10n.Tf("运行中 · PID {0}", "Running · PID {0}", _serverManager.ServerPid)
                : L10n.T("服务端未启动", "Server Stopped");

            ScaleTransform st = _statusPulse.RenderTransform as ScaleTransform;
            if (st != null)
            {
                if (running)
                {
                    Duration dur = new Duration(TimeSpan.FromMilliseconds(1600));
                    DoubleAnimation aS = new DoubleAnimation(1.0, 2.1, dur) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = MotionHelper.EaseOutCubic() };
                    DoubleAnimation aO = new DoubleAnimation(0.75, 0.0, dur) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = MotionHelper.EaseOutCubic() };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, aS);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, aS);
                    _statusPulse.BeginAnimation(OpacityProperty, aO);
                }
                else
                {
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    _statusPulse.BeginAnimation(OpacityProperty, null);
                    _statusPulse.Opacity = 0;
                }
            }

            _btnToggle.Content = running ? L10n.T("优雅停止服务端", "Stop Server") : L10n.T("启动服务端", "Start Server");
            _btnToggle.Background = running ? UiTheme.BrushFromHex("#28EA5B66") : UiTheme.GoldPrimary;
            _btnToggle.Foreground = running ? UiTheme.DangerRed : UiTheme.GoldTextDark;
        }

        private async void OnToggleServerClick(object sender, RoutedEventArgs e)
        {
            if (_serverManager.IsRunning)
            {
                _btnToggle.IsEnabled = false;
                await _serverManager.StopServerAsync(false);
                _btnToggle.IsEnabled = true;
                UpdateUiState();
            }
            else
            {
                _btnToggle.IsEnabled = false;
                Tuple<bool, string> startRes = await _serverManager.StartServerAsync(_config);
                if (_serverManager.IsShuttingDown) return;
                _btnToggle.IsEnabled = true;
                if (!startRes.Item1)
                {
                    if (_notify != null) _notify(startRes.Item2, UiTheme.WarningAmber);
                }
                UpdateUiState();
            }
        }

        private async void OnProbeClick(object sender, RoutedEventArgs e)
        {
            _probeLabel.Text = L10n.T("正在探测状态接口...", "Probing status endpoint...");
            _probeLabel.Text = await ServerManager.ProbeStatusAsync(_config.ServerStatusUrl);
        }

        private void SendCurrentCommand()
        {
            string cmd = (_cmdInput.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cmd)) return;
            if (_serverManager.SendCommand(cmd))
                _cmdInput.Clear();
            else if (_notify != null)
                _notify(L10n.T("服务端当前未运行，无法发送控制台指令。", "Server is not running; cannot send command."), UiTheme.WarningAmber);
        }
    }
}
