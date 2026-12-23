using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AstaPSLauncher.Services;
using ShapePath = System.Windows.Shapes.Path;

namespace AstaPSLauncher.UI.Panels
{
    /// <summary>
    /// First-run Obsidian Prism language selector modal allowing the user to pick
    /// Simplified Chinese or English on initial launch (also changeable anytime in Settings).
    /// </summary>
    public class LanguageWelcomePanel : Grid
    {
        public LanguageWelcomePanel(Action<string> onSelectLanguage)
        {
            Width = 576;
            Height = 392;
            Background = Brushes.Transparent;

            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top emblem & bilingual heading
            StackPanel headerStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(28, 24, 28, 12)
            };

            Border emblemBox = new Border
            {
                Width = 46,
                Height = 46,
                CornerRadius = new CornerRadius(14),
                Background = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderBrush = UiTheme.BrushFromHex("#24FFFFFF"),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            };
            ShapePath star = Icons.CreateFillIcon(Icons.AstaEmblem, 22, UiTheme.GoldPrimary);
            emblemBox.Child = star;
            headerStack.Children.Add(emblemBox);

            headerStack.Children.Add(new TextBlock
            {
                Text = "选择启动器语言  ·  Choose Language",
                Foreground = UiTheme.TextPrimary,
                FontFamily = UiTheme.MainFont,
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            headerStack.Children.Add(new TextBlock
            {
                Text = "AstaLauncher · 内置 CN / OS 双补丁与 AstaPS 一键环境部署，随时可在设置中切换语言",
                Foreground = UiTheme.TextSecondary,
                FontFamily = UiTheme.MainFont,
                FontSize = 12.2,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            });

            Grid.SetRow(headerStack, 0);
            Children.Add(headerStack);

            // Two interactive Obsidian Spotlight language cards
            Grid cardsGrid = new Grid { Margin = new Thickness(28, 10, 28, 12) };
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border zhCard = CreateLanguageCard(
                "中",
                "简体中文",
                "Simplified Chinese",
                "默认接入国服 Sophon 7.3.0 官方源",
                UiTheme.GoldPrimary,
                () => { if (onSelectLanguage != null) onSelectLanguage(L10n.LangZh); });
            Grid.SetColumn(zhCard, 0);
            cardsGrid.Children.Add(zhCard);

            Border enCard = CreateLanguageCard(
                "EN",
                "English",
                "Global Edition",
                "Defaults to Global (OS) 7.3.0 CDN & OS Patch",
                UiTheme.AccentIce,
                () => { if (onSelectLanguage != null) onSelectLanguage(L10n.LangEn); });
            Grid.SetColumn(enCard, 2);
            cardsGrid.Children.Add(enCard);

            Grid.SetRow(cardsGrid, 1);
            Children.Add(cardsGrid);

            // Subtle bilingual footer note
            TextBlock footerHint = new TextBlock
            {
                Text = "You can change the interface language anytime in Settings  ·  设置中可随时切换",
                Foreground = UiTheme.TextMuted,
                FontFamily = UiTheme.MainFont,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(24, 4, 24, 22)
            };
            Grid.SetRow(footerHint, 2);
            Children.Add(footerHint);
        }

        private static Border CreateLanguageCard(
            string glyph,
            string title,
            string subtitle,
            string desc,
            Brush accentBrush,
            Action onClick)
        {
            SolidColorBrush borderBrush = new SolidColorBrush(UiTheme.ColorFromHex("#1CFFFFFF"));
            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = UiTheme.CreateFrostCardBrush(),
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 18, 18, 16),
                Cursor = Cursors.Hand,
                ClipToBounds = true
            };

            Grid inner = new Grid();
            Border topRim = ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 16);
            topRim.Margin = new Thickness(0, -18, 0, 0);
            inner.Children.Add(topRim);

            StackPanel content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            Border badge = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(11),
                Background = UiTheme.BrushFromHex("#14FFFFFF"),
                BorderBrush = UiTheme.BrushFromHex("#22FFFFFF"),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 14)
            };
            badge.Child = new TextBlock
            {
                Text = glyph,
                Foreground = accentBrush,
                FontFamily = UiTheme.MainFont,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(badge);

            content.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = UiTheme.TextPrimary,
                FontFamily = UiTheme.MainFont,
                FontSize = 18,
                FontWeight = FontWeights.Bold
            });

            content.Children.Add(new TextBlock
            {
                Text = subtitle,
                Foreground = accentBrush,
                FontFamily = UiTheme.MainFont,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 2, 0, 8)
            });

            content.Children.Add(new TextBlock
            {
                Text = desc,
                Foreground = UiTheme.TextMuted,
                FontFamily = UiTheme.MainFont,
                FontSize = 11.4,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17
            });

            inner.Children.Add(content);
            card.Child = inner;

            ModernEffects.AttachSpotlightHover(card, Colors.White, UiTheme.ColorFromHex("#FFE8ECF5"), 0.72);
            MotionHelper.AttachSpringHover(card, 1.03, 0.97, -2.0);
            card.MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(borderBrush, UiTheme.ColorFromHex("#88FFCD28"), 180);
            };
            card.MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(borderBrush, UiTheme.ColorFromHex("#1CFFFFFF"), 180);
            };
            card.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };

            return card;
        }
    }
}
