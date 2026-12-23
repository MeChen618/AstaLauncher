using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AstaPSLauncher.Models;
using AstaPSLauncher.Services;

namespace AstaPSLauncher.UI.Panels
{
    public class PatchManagerPanel : Grid
    {
        private readonly LauncherConfig _config;
        private readonly PatchBackupEngine _engine;
        private readonly Action _onChanged;
        private readonly Action<string, Brush> _notify;
        private readonly TextBlock _lblSessionState;
        private readonly ListBox _lstPlan;

        public PatchManagerPanel(LauncherConfig config, PatchBackupEngine engine, Action onChanged, Action onClose, Action<string, Brush> notify)
        {
            _config = config;
            _engine = engine;
            _onChanged = onChanged;
            _notify = notify;

            Width = 830;
            Height = 520;
            Background = Brushes.Transparent;
            HoYoControls.ApplyDarkScrollBars(this);

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(62) });

            Border header = OverlayHost.CreatePanelHeader(
                Icons.ShieldPatch,
                L10n.T("内置补丁与官服还原中心", "Built-in Patches & Official Restore Center"),
                L10n.T("CN + OS 7.3.0 双内置补丁 · SHA-256 无损备份保护", "Embedded CN & OS 7.3.0 Patches · SHA-256 Lossless Backup"),
                onClose);
            Grid.SetRow(header, 0);
            Children.Add(header);

            Border statusCard = new Border
            {
                Margin = new Thickness(20, 14, 20, 10),
                Padding = new Thickness(15, 11, 15, 11),
                CornerRadius = new CornerRadius(12),
                Background = UiTheme.CreateFrostCardBrush(),
                BorderBrush = UiTheme.BrushFromHex("#18FFFFFF"),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            _lblSessionState = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap };
            statusCard.Child = _lblSessionState;
            ModernEffects.AttachSpotlightHover(statusCard, Colors.White, UiTheme.ColorFromHex("#FFE8ECF5"), 0.65);
            Grid.SetRow(statusCard, 1);
            Children.Add(statusCard);

            Grid listWrap = new Grid { Margin = new Thickness(20, 0, 20, 10) };
            listWrap.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listWrap.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            TextBlock listHeader = new TextBlock
            {
                Text = L10n.T("启动游戏时将自动备份并应用的补丁文件清单：", "Patch files to be backed up & applied upon launching the game:"),
                Foreground = UiTheme.TextSecondary,
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(listHeader, 0);
            listWrap.Children.Add(listHeader);

            Border listFrame = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = UiTheme.ObsidianTonal0,
                BorderBrush = UiTheme.BrushFromHex("#18FFFFFF"),
                BorderThickness = new Thickness(1)
            };
            _lstPlan = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ItemContainerStyle = HoYoControls.GetDarkListBoxItemStyle(),
                FontFamily = UiTheme.MonoFont,
                FontSize = 12.2
            };
            listFrame.Child = _lstPlan;
            Grid.SetRow(listFrame, 1);
            listWrap.Children.Add(listFrame);

            Grid.SetRow(listWrap, 2);
            Children.Add(listWrap);

            Border footer = new Border
            {
                Background = UiTheme.BrushFromHex("#C80B0C10"),
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            StackPanel btns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 20, 0)
            };

            Button btnOpenPatch = UiTheme.CreateStyledButton(L10n.T("打开外部补丁目录", "Open Patch Folder"), UiTheme.BrushFromHex("#18FFFFFF"), UiTheme.BrushFromHex("#2CFFFFFF"), UiTheme.TextPrimary, 34, 17, 12.5);
            btnOpenPatch.Margin = new Thickness(0, 0, 10, 0);
            btnOpenPatch.Click += (s, e) => OpenDirSafe(_config.PatchDirectory);
            btns.Children.Add(btnOpenPatch);

            Button btnOpenBak = UiTheme.CreateStyledButton(L10n.T("查看备份目录", "Open Backups"), UiTheme.BrushFromHex("#18FFFFFF"), UiTheme.BrushFromHex("#2CFFFFFF"), UiTheme.TextPrimary, 34, 17, 12.5);
            btnOpenBak.Margin = new Thickness(0, 0, 10, 0);
            btnOpenBak.Click += (s, e) => OpenDirSafe(_engine.BackupRootDir);
            btns.Children.Add(btnOpenBak);

            Button btnRefresh = UiTheme.CreateStyledButton(L10n.T("刷新清单", "Refresh"), UiTheme.BrushFromHex("#18FFFFFF"), UiTheme.BrushFromHex("#2CFFFFFF"), UiTheme.TextPrimary, 34, 17, 12.5);
            btnRefresh.Margin = new Thickness(0, 0, 10, 0);
            btnRefresh.Click += (s, e) => RefreshView();
            btns.Children.Add(btnRefresh);

            Button btnRestore = UiTheme.CreateStyledButton(L10n.T("立即还原官服文件", "Restore Official Now"), UiTheme.GoldPrimary, UiTheme.GoldHover, UiTheme.GoldTextDark, 34, 17, 13);
            btnRestore.Click += (s, e) =>
            {
                PatchOperationResult res = _engine.RestoreOfficialFiles();
                if (_notify != null) _notify(res.Message, res.Success ? UiTheme.SuccessGreen : UiTheme.WarningAmber);
                RefreshView();
                if (_onChanged != null) _onChanged();
            };
            btns.Children.Add(btnRestore);

            footer.Child = btns;
            Grid.SetRow(footer, 3);
            Children.Add(footer);

            RefreshView();
        }

        private void RefreshView()
        {
            PatchSession active = _engine.GetActiveSession();
            if (active != null)
            {
                _lblSessionState.Text = L10n.Tf(
                    "【补丁生效中 / 待还原】会话 {0} 已备份并修改 {1} 个文件。游戏退出后会自动还原，也可点击右下角手动立即还原。",
                    "[Patch Active / Pending Restore] Session {0} backed up & modified {1} file(s). Official files restore automatically on game exit, or click Restore Now.",
                    active.SessionId, active.Files.Count);
                _lblSessionState.Foreground = UiTheme.WarningAmber;
            }
            else
            {
                string flavor = _config.HasValidClient()
                    ? (_config.IsGlobalClient() ? "OS 7.3.0" : "CN 7.3.0")
                    : "CN / OS 7.3.0";
                _lblSessionState.Text = L10n.Tf(
                    "【官服原版状态】当前无残留补丁锁定。启动游戏时将自动备份官服原文件并写入内置 {0} Astrolabe.dll，退出后无损恢复。",
                    "[Clean Official State] No active patch lock. Launching will back up official files, inject built-in {0} Astrolabe.dll, and restore losslessly on exit.",
                    flavor);
                _lblSessionState.Foreground = UiTheme.SuccessGreen;
            }

            _lstPlan.Items.Clear();
            if (!_config.HasValidClient())
            {
                _lstPlan.Items.Add(L10n.T("尚未匹配原神客户端目录，请先选择已安装目录。", "No Genshin Impact client directory matched yet. Please locate your installation first."));
                return;
            }

            List<PatchPlanItem> plan = _engine.BuildPatchPlan(_config);
            if (plan.Count == 0)
            {
                _lstPlan.Items.Add(L10n.T("当前未启用任何补丁文件，请在设置中开启内置 Astrolabe.dll 补丁或配置外部补丁。", "No patch files enabled. Enable built-in Astrolabe.dll or add external patches in Settings."));
                return;
            }

            bool isOs = _config.IsGlobalClient();
            foreach (PatchPlanItem item in plan)
            {
                string srcTag = item.IsBuiltInResource
                    ? L10n.Tf("[内置 {0} Astrolabe.dll · ", "[Built-in {0} Astrolabe.dll · ", isOs ? "OS 7.3.0" : "CN 7.3.0")
                    : L10n.T("[附加/外部补丁 · ", "[Extra/External Patch · ");
                string actTag = item.TargetExistsCurrently
                    ? L10n.T("备份官服并替换]", "Backup & Replace]")
                    : L10n.T("新增并在退出时清理]", "Add & Clean on Exit]");
                _lstPlan.Items.Add(string.Format("{0}{1}  {2}  ({3:0.0} KB)", srcTag, actTag, item.RelativePath, item.SourceSize / 1024.0));
            }
        }

        private void OpenDirSafe(string dir)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    Process.Start("explorer.exe", dir);
                }
            }
            catch (Exception ex)
            {
                if (_notify != null) _notify(L10n.T("无法打开目录：", "Failed to open folder: ") + ex.Message, UiTheme.WarningAmber);
            }
        }
    }
}
