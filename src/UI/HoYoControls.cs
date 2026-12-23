using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// Custom HoYoPlay-grade dark UI controls eliminating all default white Windows controls:
    /// - Thin translucent dark ScrollViewer / ScrollBar
    /// - Full dark rounded ComboBox with dark popup dropdown
    /// - Animated pill ToggleSwitch
    /// - Sleek golden-filled custom Slider with live readout
    /// - Rounded focus-glow dark TextBox
    /// - Matte rounded SettingCard groups
    /// </summary>
    public static class HoYoControls
    {
        private static Style _darkScrollBarStyle;
        private static Style _darkComboBoxStyle;
        private static Style _darkComboBoxItemStyle;
        private static Style _darkSliderStyle;
        private static Style _darkTextBoxStyle;
        private static Style _darkListBoxItemStyle;

        public static Style GetDarkScrollBarStyle()
        {
            if (_darkScrollBarStyle != null) return _darkScrollBarStyle;
            string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ScrollBar'>
  <Setter Property='Width' Value='7'/>
  <Setter Property='MinWidth' Value='7'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Grid Background='Transparent' Margin='1,4,1,4'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>
            </Track.DecreaseRepeatButton>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Border x:Name='thumbBd' Background='#44FFFFFF' CornerRadius='3.5' Margin='0,2,0,2'/>
                    <ControlTemplate.Triggers>
                      <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='thumbBd' Property='Background' Value='#80FFFFFF'/>
                      </Trigger>
                      <Trigger Property='IsDragging' Value='True'>
                        <Setter TargetName='thumbBd' Property='Background' Value='#CCFFCD28'/>
                      </Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>
            </Track.IncreaseRepeatButton>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
  <Style.Triggers>
    <Trigger Property='Orientation' Value='Horizontal'>
      <Setter Property='Height' Value='7'/>
      <Setter Property='MinHeight' Value='7'/>
      <Setter Property='Width' Value='Auto'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='Transparent' Margin='4,1,4,1'>
              <Track x:Name='PART_Track' IsDirectionReversed='False'>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='Thumb'>
                        <Border Background='#44FFFFFF' CornerRadius='3.5'/>
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Trigger>
  </Style.Triggers>
</Style>";
            _darkScrollBarStyle = (Style)XamlReader.Parse(xaml);
            return _darkScrollBarStyle;
        }

        public static void ApplyDarkScrollBars(FrameworkElement host)
        {
            if (host == null) return;
            host.Resources[typeof(ScrollBar)] = GetDarkScrollBarStyle();
        }

        public static Style GetDarkComboBoxItemStyle()
        {
            if (_darkComboBoxItemStyle != null) return _darkComboBoxItemStyle;
            string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ComboBoxItem'>
  <Setter Property='Foreground' Value='#FFE8EEF9'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Padding' Value='12,8,12,8'/>
  <Setter Property='FontSize' Value='13'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ComboBoxItem'>
        <Border x:Name='itemBd' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}' Margin='4,2,4,2'>
          <ContentPresenter VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'>
            <Setter TargetName='itemBd' Property='Background' Value='#2EFFFFFF'/>
            <Setter Property='Foreground' Value='#FFFFFFFF'/>
          </Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='itemBd' Property='Background' Value='#2BFFCD28'/>
            <Setter Property='Foreground' Value='#FFFFD658'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
            _darkComboBoxItemStyle = (Style)XamlReader.Parse(xaml);
            return _darkComboBoxItemStyle;
        }

        public static Style GetDarkComboBoxStyle()
        {
            if (_darkComboBoxStyle != null) return _darkComboBoxStyle;
            string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ComboBox'>
  <Setter Property='Foreground' Value='#FFF0F4FC'/>
  <Setter Property='Background' Value='#FF141925'/>
  <Setter Property='BorderBrush' Value='#26FFFFFF'/>
  <Setter Property='BorderThickness' Value='1'/>
  <Setter Property='Height' Value='38'/>
  <Setter Property='FontSize' Value='13'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='SnapsToDevicePixels' Value='True'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ComboBox'>
        <Grid>
          <ToggleButton x:Name='ToggleButton'
                        Focusable='False'
                        IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'
                        ClickMode='Press'>
            <ToggleButton.Template>
              <ControlTemplate TargetType='ToggleButton'>
                <Border x:Name='cbBd'
                        Background='#FF0D0F14'
                        BorderBrush='#1CFFFFFF'
                        BorderThickness='1'
                        CornerRadius='8'>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width='*'/>
                      <ColumnDefinition Width='32'/>
                    </Grid.ColumnDefinitions>
                    <Path x:Name='arrow'
                          Grid.Column='1'
                          HorizontalAlignment='Center'
                          VerticalAlignment='Center'
                          RenderTransformOrigin='0.5,0.5'
                          Data='M 0 0 L 4.5 4.5 L 9 0'
                          Stroke='#FF9A9FA8'
                          StrokeThickness='1.7'
                          StrokeStartLineCap='Round'
                          StrokeEndLineCap='Round'
                          StrokeLineJoin='Round'>
                      <Path.RenderTransform>
                        <RotateTransform x:Name='arrowRot' Angle='0'/>
                      </Path.RenderTransform>
                    </Path>
                  </Grid>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property='IsMouseOver' Value='True'>
                    <Setter TargetName='cbBd' Property='Background' Value='#FF14161D'/>
                    <Setter TargetName='cbBd' Property='BorderBrush' Value='#36FFFFFF'/>
                    <Setter TargetName='arrow' Property='Stroke' Value='#FFF2F3F7'/>
                  </Trigger>
                  <Trigger Property='IsChecked' Value='True'>
                    <Setter TargetName='cbBd' Property='BorderBrush' Value='#99FFCD28'/>
                    <Setter TargetName='arrow' Property='Stroke' Value='#FFFFCD28'/>
                    <Trigger.EnterActions>
                      <BeginStoryboard>
                        <Storyboard>
                          <DoubleAnimation Storyboard.TargetName='arrowRot' Storyboard.TargetProperty='Angle' To='180' Duration='0:0:0.2'>
                            <DoubleAnimation.EasingFunction>
                              <CubicEase EasingMode='EaseOut'/>
                            </DoubleAnimation.EasingFunction>
                          </DoubleAnimation>
                        </Storyboard>
                      </BeginStoryboard>
                    </Trigger.EnterActions>
                    <Trigger.ExitActions>
                      <BeginStoryboard>
                        <Storyboard>
                          <DoubleAnimation Storyboard.TargetName='arrowRot' Storyboard.TargetProperty='Angle' To='0' Duration='0:0:0.18'>
                            <DoubleAnimation.EasingFunction>
                              <CubicEase EasingMode='EaseOut'/>
                            </DoubleAnimation.EasingFunction>
                          </DoubleAnimation>
                        </Storyboard>
                      </BeginStoryboard>
                    </Trigger.ExitActions>
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </ToggleButton.Template>
          </ToggleButton>

          <ContentPresenter x:Name='ContentSite'
                            IsHitTestVisible='False'
                            Content='{TemplateBinding SelectionBoxItem}'
                            ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                            Margin='12,0,34,0'
                            VerticalAlignment='Center'
                            HorizontalAlignment='Left'/>

          <Popup x:Name='Popup'
                 Placement='Bottom'
                 IsOpen='{TemplateBinding IsDropDownOpen}'
                 AllowsTransparency='True'
                 Focusable='False'
                 PopupAnimation='Slide'>
            <Border Margin='0,4,0,6'
                    MinWidth='{TemplateBinding ActualWidth}'
                    MaxHeight='220'
                    Background='#FA111318'
                    BorderBrush='#24FFFFFF'
                    BorderThickness='1'
                    CornerRadius='10'
                    Padding='0,4,0,4'>
              <ScrollViewer VerticalScrollBarVisibility='Auto'>
                <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Contained'/>
              </ScrollViewer>
            </Border>
          </Popup>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
            _darkComboBoxStyle = (Style)XamlReader.Parse(xaml);
            return _darkComboBoxStyle;
        }

        public static ComboBox CreateDarkComboBox(string[] items, int selectedIndex)
        {
            ComboBox cb = new ComboBox();
            cb.Style = GetDarkComboBoxStyle();
            cb.ItemContainerStyle = GetDarkComboBoxItemStyle();
            cb.FontFamily = UiTheme.MainFont;
            ApplyDarkScrollBars(cb);
            foreach (string s in items) cb.Items.Add(s);
            cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selectedIndex));
            return cb;
        }

        public static Style GetDarkTextBoxStyle()
        {
            if (_darkTextBoxStyle != null) return _darkTextBoxStyle;
            string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='TextBox'>
  <Setter Property='Height' Value='38'/>
  <Setter Property='Padding' Value='10,0,10,0'/>
  <Setter Property='Background' Value='#FF0B0C10'/>
  <Setter Property='Foreground' Value='#FFF2F3F7'/>
  <Setter Property='CaretBrush' Value='#FFFFCD28'/>
  <Setter Property='SelectionBrush' Value='#55FFCD28'/>
  <Setter Property='BorderBrush' Value='#1CFFFFFF'/>
  <Setter Property='BorderThickness' Value='1'/>
  <Setter Property='FontSize' Value='13'/>
  <Setter Property='VerticalContentAlignment' Value='Center'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='TextBox'>
        <Border x:Name='tbBd'
                Background='{TemplateBinding Background}'
                BorderBrush='{TemplateBinding BorderBrush}'
                BorderThickness='{TemplateBinding BorderThickness}'
                CornerRadius='8'>
          <ScrollViewer x:Name='PART_ContentHost' Margin='2,0,2,0' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='tbBd' Property='BorderBrush' Value='#34FFFFFF'/>
            <Setter TargetName='tbBd' Property='Background' Value='#FF111319'/>
          </Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'>
            <Setter TargetName='tbBd' Property='BorderBrush' Value='#AAFFCD28'/>
            <Setter TargetName='tbBd' Property='Background' Value='#FF13151C'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
            _darkTextBoxStyle = (Style)XamlReader.Parse(xaml);
            return _darkTextBoxStyle;
        }

        public static TextBox CreateRoundedTextBox(string text, string tooltip)
        {
            TextBox tb = new TextBox();
            tb.Style = GetDarkTextBoxStyle();
            tb.FontFamily = UiTheme.MainFont;
            tb.Text = text ?? string.Empty;
            if (!string.IsNullOrEmpty(tooltip)) tb.ToolTip = tooltip;
            return tb;
        }

        public static Style GetDarkSliderStyle()
        {
            if (_darkSliderStyle != null) return _darkSliderStyle;
            string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='Slider'>
  <Setter Property='Height' Value='26'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Slider'>
        <Grid VerticalAlignment='Center'>
          <Border Height='5' CornerRadius='2.5' Background='#2EFFFFFF' VerticalAlignment='Center'/>
          <Track x:Name='PART_Track'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                <RepeatButton.Template>
                  <ControlTemplate TargetType='RepeatButton'>
                    <Border Height='5' CornerRadius='2.5,0,0,2.5' Background='#FFFFCD28' VerticalAlignment='Center'/>
                  </ControlTemplate>
                </RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command='Slider.IncreaseLarge' Focusable='False' Opacity='0'/>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb Width='16' Height='16'>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Grid>
                      <Ellipse x:Name='outer' Width='16' Height='16' Fill='#FFFFF8E1' Stroke='#FFFFCD28' StrokeThickness='2.5'/>
                    </Grid>
                    <ControlTemplate.Triggers>
                      <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='outer' Property='Fill' Value='#FFFFFFFF'/>
                      </Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
            _darkSliderStyle = (Style)XamlReader.Parse(xaml);
            return _darkSliderStyle;
        }

        public static Style GetDarkListBoxItemStyle()
        {
            if (_darkListBoxItemStyle != null) return _darkListBoxItemStyle;
            string xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ListBoxItem'>
  <Setter Property='Foreground' Value='#FFE3ECFA'/>
  <Setter Property='Padding' Value='10,7,10,7'/>
  <Setter Property='Margin' Value='4,2,4,2'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ListBoxItem'>
        <Border x:Name='bd' Background='Transparent' CornerRadius='6' Padding='{TemplateBinding Padding}'>
          <ContentPresenter VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='#1EFFFFFF'/>
          </Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='bd' Property='Background' Value='#2EFFCD28'/>
            <Setter Property='Foreground' Value='#FFFFDF73'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
            _darkListBoxItemStyle = (Style)XamlReader.Parse(xaml);
            return _darkListBoxItemStyle;
        }

        /// <summary>
        /// Smoked Obsidian facet setting card with ultra-subtle specular top edge and neutral white spotlight.
        /// </summary>
        public static Border CreateSettingCard(string title, UIElement content)
        {
            Border card = new Border();
            card.Background = UiTheme.CreateFrostCardBrush();
            card.BorderBrush = UiTheme.BrushFromHex("#14FFFFFF");
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(12);
            card.Padding = new Thickness(16, 14, 16, 14);
            card.Margin = new Thickness(0, 0, 0, 14);
            card.ClipToBounds = true;

            Grid innerHost = new Grid();

            // Delicate neutral 1px top specular facet edge (--ag-cs-specular)
            Border topHairline = ModernEffects.CreateTopHairlineGlow(Colors.White, 1.0, 20);
            topHairline.Margin = new Thickness(8, -14, 8, 0);
            innerHost.Children.Add(topHairline);

            StackPanel sp = new StackPanel();
            if (!string.IsNullOrEmpty(title))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = title,
                    Foreground = UiTheme.TextPrimary,
                    FontFamily = UiTheme.MainFont,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 11)
                });
            }
            sp.Children.Add(content);
            innerHost.Children.Add(sp);
            card.Child = innerHost;

            ModernEffects.AttachSpotlightHover(
                card,
                Colors.White,
                UiTheme.ColorFromHex("#FFE8ECF5"),
                0.55);

            return card;
        }

        /// <summary>
        /// Creates a HoYoPlay-style setting row with title + subtitle on left and animated pill ToggleSwitch on right.
        /// </summary>
        public static Grid CreateToggleRow(string title, string description, bool initialValue, out ToggleSwitchControl toggleOut)
        {
            Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textCol.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = UiTheme.TextPrimary,
                FontFamily = UiTheme.MainFont,
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap
            });
            if (!string.IsNullOrEmpty(description))
            {
                textCol.Children.Add(new TextBlock
                {
                    Text = description,
                    Foreground = UiTheme.TextMuted,
                    FontFamily = UiTheme.MainFont,
                    FontSize = 11.8,
                    Margin = new Thickness(0, 2, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            Grid.SetColumn(textCol, 0);
            row.Children.Add(textCol);

            toggleOut = new ToggleSwitchControl(initialValue);
            toggleOut.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(toggleOut, 2);
            row.Children.Add(toggleOut);
            return row;
        }

        public static Border CreateCardDivider()
        {
            return new Border
            {
                Height = 1,
                Background = UiTheme.BrushFromHex("#14FFFFFF"),
                Margin = new Thickness(0, 10, 0, 10)
            };
        }
    }

    /// <summary>
    /// Animate UI inspired tactile pill Toggle Switch with jelly squish-stretch press physics
    /// and soft luminous active glow.
    /// </summary>
    public class ToggleSwitchControl : Border
    {
        private readonly SolidColorBrush _trackBrush;
        private readonly SolidColorBrush _borderBrush;
        private readonly Border _thumb;
        private readonly TranslateTransform _thumbShift;
        private bool _isChecked;

        public event Action<bool> CheckedChanged;

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                AnimateState(true);
            }
        }

        public ToggleSwitchControl(bool initialValue)
        {
            _isChecked = initialValue;
            Width = 46;
            Height = 25;
            CornerRadius = new CornerRadius(12.5);
            Cursor = Cursors.Hand;
            BorderThickness = new Thickness(1);

            _trackBrush = new SolidColorBrush(initialValue ? UiTheme.ColorFromHex("#FFFFCD28") : UiTheme.ColorFromHex("#FF272930"));
            _borderBrush = new SolidColorBrush(initialValue ? UiTheme.ColorFromHex("#88FFE680") : UiTheme.ColorFromHex("#22FFFFFF"));
            Background = _trackBrush;
            BorderBrush = _borderBrush;

            _thumb = new Border();
            _thumb.Width = 18;
            _thumb.Height = 18;
            _thumb.CornerRadius = new CornerRadius(9);
            _thumb.Background = Brushes.White;
            _thumb.HorizontalAlignment = HorizontalAlignment.Left;
            _thumb.VerticalAlignment = VerticalAlignment.Center;
            _thumb.Margin = new Thickness(2.5, 0, 0, 0);

            _thumbShift = new TranslateTransform(initialValue ? 21.0 : 0.0, 0);
            _thumb.RenderTransform = _thumbShift;
            Child = _thumb;

            MouseEnter += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(_borderBrush, _isChecked ? UiTheme.ColorFromHex("#CCFFE888") : UiTheme.ColorFromHex("#44FFFFFF"), 160);
            };
            MouseLeave += (s, e) =>
            {
                MotionHelper.AnimateBrushColor(_borderBrush, _isChecked ? UiTheme.ColorFromHex("#88FFE680") : UiTheme.ColorFromHex("#22FFFFFF"), 180);
                MotionHelper.AnimateWidth(_thumb, 18.0, 150, MotionHelper.EaseOutCubic());
                MotionHelper.AnimateTranslate(_thumbShift, _isChecked ? 21.0 : 0.0, 0, 150, MotionHelper.EaseOutCubic());
            };
            MouseLeftButtonDown += (s, e) =>
            {
                // Animate UI jelly stretch on press!
                MotionHelper.AnimateWidth(_thumb, 23.0, 100, MotionHelper.EaseOutCubic());
                if (_isChecked)
                {
                    MotionHelper.AnimateTranslate(_thumbShift, 16.0, 0, 100, MotionHelper.EaseOutCubic());
                }
            };
            MouseLeftButtonUp += (s, e) =>
            {
                _isChecked = !_isChecked;
                AnimateState(true);
                Action<bool> handler = CheckedChanged;
                if (handler != null) handler(_isChecked);
            };
        }

        private void AnimateState(bool animate)
        {
            Color targetBg = _isChecked ? UiTheme.ColorFromHex("#FFFFCD28") : UiTheme.ColorFromHex("#FF272930");
            Color targetBd = _isChecked ? UiTheme.ColorFromHex("#88FFE680") : UiTheme.ColorFromHex("#22FFFFFF");
            double targetX = _isChecked ? 21.0 : 0.0;

            if (animate)
            {
                MotionHelper.AnimateBrushColor(_trackBrush, targetBg, 200);
                MotionHelper.AnimateBrushColor(_borderBrush, targetBd, 200);
                MotionHelper.AnimateWidth(_thumb, 18.0, 210, MotionHelper.EaseOutBack(0.45));
                MotionHelper.AnimateTranslate(_thumbShift, targetX, 0, 220, MotionHelper.EaseOutBack(0.38));
            }
            else
            {
                _trackBrush.Color = targetBg;
                _borderBrush.Color = targetBd;
                _thumb.Width = 18.0;
                _thumbShift.X = targetX;
            }
        }
    }
}
