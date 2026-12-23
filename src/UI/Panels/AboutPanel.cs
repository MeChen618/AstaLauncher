using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AstaPSLauncher.Services;

namespace AstaPSLauncher.UI.Panels
{
    public class AboutPanel : Grid
    {
        public AboutPanel(Action onClose)
        {
            Width = 616;
            Height = 466;
            Background = Brushes.Transparent;

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(62) });

            Border header = OverlayHost.CreatePanelHeader(
                Icons.HelpCircle,
                L10n.T("关于 AstaLauncher", "About AstaLauncher"),
                L10n.T("单窗口一体化双语启动器", "All-in-One Bilingual Launcher"),
                onClose);
            Grid.SetRow(header, 0);
            Children.Add(header);

            StackPanel body = new StackPanel { Margin = new Thickness(24, 16, 24, 10) };

            string[] bullets = L10n.IsEnglish
                ? new string[]
                {
                    "1. All-in-One Single Window: Settings, Server Console, AstaPS Deploy Center, Patch Center, and Official 7.3.0 Downloader are unified inside one frameless window.",
                    "2. GitHub AstaPS & Runtime Auto-Deploy: Pull pre-compiled AstaPS JAR releases from GitHub, auto-install portable Java 21 (Adoptium) & MongoDB Community, download 7.3.0 resources, and auto-configure config.json.",
                    "3. Built-in CN & OS 7.3.0 Patches: Both China (CN) and Global (OS) 7.3.0 Astrolabe.dll patches are embedded inside AstaLauncher.exe — auto-matched per client with SHA-256 backup & lossless restore on exit.",
                    "4. Dual-Buffer 2K Seamless Video Engine: Hardware-accelerated 2560×1440 background playback with zero-black-flash A/B handoff, 2.5D parallax, and custom MP4/GIF/PNG support.",
                    "5. Official 7.3.0 Sophon CDN Downloader: 8-thread download with embedded native Zstandard codec streaming directly into game layout, plus instant existing-client matching."
                }
                : new string[]
                {
                    "1. 单窗口全集成设计：设置、服务端控制台、AstaPS 环境部署中心、补丁中心与官方 7.3.0 下载全部集成在主窗口内，按 Esc 或点暗色区域随时返回。",
                    "2. GitHub 服务端拉取与全环境一键部署：支持在线拉取 GitHub 编译好的 AstaPS JAR 发行版，并一键自动下载配置便携 Java 21 (Adoptium)、MongoDB、7.3.0 资源包与 config.json。",
                    "3. 内置 CN + OS 双版本 7.3.0 补丁：国服与国际服 Astrolabe.dll 均直接内嵌于 AstaLauncher.exe，按客户端自动精准匹配，启动前 SHA-256 备份官服原文件、退出后无损还原。",
                    "4. 2K 双缓冲无缝动画引擎：纯 GPU 硬件直出 2560×1440 背景动画，A/B 乒乓接力 0 黑屏闪帧，支持自定义 MP4 / GIF / PNG 与 2.5D 鼠标视差。",
                    "5. 官方 7.3.0 Sophon 高速下载：支持国服/国际服官方最新 7.3.0 分块直链，内置 64 位 Zstd 边下边解压直出目录与块级 MD5 校验，也可定位已有客户端免下载匹配。"
                };

            StackPanel list = new StackPanel();
            foreach (string line in bullets)
            {
                list.Children.Add(new TextBlock
                {
                    Text = line,
                    Foreground = UiTheme.TextSecondary,
                    FontSize = 12.6,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 19.5,
                    Margin = new Thickness(0, 0, 0, 8)
                });
            }
            body.Children.Add(HoYoControls.CreateSettingCard(L10n.T("核心特性说明", "Key Highlights"), list));
            Grid.SetRow(body, 1);
            Children.Add(body);

            Border footer = new Border
            {
                Background = UiTheme.BrushFromHex("#C80B0C10"),
                BorderBrush = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            Button btnOk = UiTheme.CreateStyledButton(L10n.T("知道了", "Got It"), UiTheme.GoldPrimary, UiTheme.GoldHover, UiTheme.GoldTextDark, 34, 17, 13);
            btnOk.Width = 104;
            btnOk.HorizontalAlignment = HorizontalAlignment.Right;
            btnOk.Margin = new Thickness(0, 0, 22, 0);
            btnOk.Click += (s, e) => { if (onClose != null) onClose(); };
            footer.Child = btnOk;
            Grid.SetRow(footer, 2);
            Children.Add(footer);
        }
    }
}
