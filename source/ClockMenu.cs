using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PinClock
{
    /// <summary>Dark, rounded popup menu used for right-click and the "more" button.</summary>
    public sealed class ClockMenu : Popup
    {
        private static readonly Brush MenuBackground = FrozenBrush(0x1C, 0x1C, 0x1E);
        private static readonly Brush MenuBorder = FrozenBrush(0x3A, 0x3A, 0x3C);
        private static readonly Brush RowHover = FrozenBrush(0x2C, 0x2C, 0x2E);
        private static readonly Brush SeparatorBrush = FrozenBrush(0x3A, 0x3A, 0x3C);
        private static readonly Brush TextBrush = FrozenBrush(0xF5, 0xF5, 0xF8);
        private static readonly Brush MutedBrush = FrozenBrush(0xA1, 0xA1, 0xA6);
        private static readonly Brush AccentBrush = FrozenBrush(0xFF, 0x9F, 0x0A);
        private static readonly Brush DarkInk = FrozenBrush(0x0A, 0x0A, 0x0A);
        private static readonly Brush SwitchOff = FrozenBrush(0x48, 0x48, 0x4A);
        private static readonly Brush DangerBrush = FrozenBrush(0xFF, 0x69, 0x61);
        private static readonly FontFamily MenuFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        private static readonly string[] SizeLabels = new string[] { "小", "中", "大", "特大" };
        private static readonly double[] PillWidths = new double[] { 31, 31, 31, 43 };

        private Border _root;

        public ClockMenu(
            bool topmost, bool showSeconds, bool locked, double size,
            Action<bool> setTopmost, Action<bool> setShowSeconds, Action<bool> setLocked,
            Action<double> setSize, Action resetPosition, Action exit)
        {
            AllowsTransparency = true;
            StaysOpen = false;
            PopupAnimation = PopupAnimation.Fade;
            Placement = PlacementMode.MousePoint;
            HorizontalOffset = 6;
            VerticalOffset = 6;

            StackPanel panel = new StackPanel();

            panel.Children.Add(MakeToggleRow("置顶显示", topmost, delegate { CloseAndInvoke(delegate { setTopmost(!topmost); }); }));
            panel.Children.Add(MakeToggleRow("显示秒针", showSeconds, delegate { CloseAndInvoke(delegate { setShowSeconds(!showSeconds); }); }));
            panel.Children.Add(MakeToggleRow("锁定位置", locked, delegate { CloseAndInvoke(delegate { setLocked(!locked); }); }));

            panel.Children.Add(MakeSeparator());

            panel.Children.Add(MakeSizeRow(size, delegate(double newSize)
            {
                CloseAndInvoke(delegate { setSize(newSize); });
            }));

            panel.Children.Add(MakeSeparator());

            panel.Children.Add(MakeActionRow("重置位置", delegate { CloseAndInvoke(resetPosition); }, false));
            panel.Children.Add(MakeActionRow("退出", delegate { CloseAndInvoke(exit); }, true));

            _root = new Border();
            _root.Width = 238;
            _root.Background = MenuBackground;
            _root.BorderBrush = MenuBorder;
            _root.BorderThickness = new Thickness(1);
            _root.CornerRadius = new CornerRadius(14);
            _root.Padding = new Thickness(6);
            _root.Child = panel;
            _root.Focusable = true;
            _root.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    IsOpen = false;
                    e.Handled = true;
                }
            };
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 26;
            shadow.ShadowDepth = 8;
            shadow.Direction = 270;
            shadow.Opacity = 0.5;
            shadow.Color = Colors.Black;
            shadow.RenderingBias = RenderingBias.Quality;
            _root.Effect = shadow;

            Child = _root;
            Opened += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_root != null) _root.Focus();
                }), System.Windows.Threading.DispatcherPriority.Input);
            };
        }

        private void CloseAndInvoke(Action action)
        {
            IsOpen = false;
            if (action != null) action();
        }

        private static Brush FrozenBrush(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private Border MakeToggleRow(string label, bool isOn, Action action)
        {
            return MakeRow(label, MakeSwitch(isOn), action, false);
        }

        private Border MakeActionRow(string label, Action action, bool danger)
        {
            return MakeRow(label, null, action, danger);
        }

        private static FrameworkElement MakeSwitch(bool isOn)
        {
            Grid g = new Grid();
            g.Width = 30;
            g.Height = 18;
            Border track = new Border();
            track.Width = 30;
            track.Height = 18;
            track.CornerRadius = new CornerRadius(9);
            track.Background = isOn ? AccentBrush : SwitchOff;
            Border knob = new Border();
            knob.Width = 14;
            knob.Height = 14;
            knob.CornerRadius = new CornerRadius(7);
            knob.Background = Brushes.White;
            knob.VerticalAlignment = VerticalAlignment.Center;
            knob.HorizontalAlignment = isOn ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            knob.Margin = new Thickness(2, 0, 2, 0);
            g.Children.Add(track);
            g.Children.Add(knob);
            return g;
        }

        private Border MakeRow(string label, FrameworkElement trailing, Action action, bool danger)
        {
            Border row = new Border();
            row.Height = 38;
            row.CornerRadius = new CornerRadius(8);
            row.Background = Brushes.Transparent;
            row.Padding = new Thickness(11, 0, 10, 0);
            row.Cursor = Cursors.Hand;

            Grid grid = new Grid();
            ColumnDefinition labelCol = new ColumnDefinition();
            labelCol.Width = new GridLength(1, GridUnitType.Star);
            grid.ColumnDefinitions.Add(labelCol);
            ColumnDefinition trailCol = new ColumnDefinition();
            trailCol.Width = GridLength.Auto;
            grid.ColumnDefinitions.Add(trailCol);

            TextBlock text = new TextBlock();
            text.Text = label;
            text.FontFamily = MenuFont;
            text.FontSize = 13;
            text.Foreground = TextBrush;
            text.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(text);

            if (trailing != null)
            {
                trailing.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(trailing, 1);
                grid.Children.Add(trailing);
            }
            row.Child = grid;

            row.MouseEnter += delegate
            {
                row.Background = RowHover;
                if (danger) text.Foreground = DangerBrush;
            };
            row.MouseLeave += delegate
            {
                row.Background = Brushes.Transparent;
                if (danger) text.Foreground = TextBrush;
            };
            row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (action != null) action();
            };
            return row;
        }

        private Border MakeSizeRow(double currentSize, Action<double> chooseSize)
        {
            Border row = new Border();
            row.Height = 38;
            row.Padding = new Thickness(11, 0, 7, 0);
            row.CornerRadius = new CornerRadius(8);

            Grid grid = new Grid();
            ColumnDefinition a = new ColumnDefinition();
            a.Width = GridLength.Auto;
            grid.ColumnDefinitions.Add(a);
            ColumnDefinition b = new ColumnDefinition();
            b.Width = new GridLength(1, GridUnitType.Star);
            grid.ColumnDefinitions.Add(b);

            TextBlock label = new TextBlock();
            label.Text = "尺寸";
            label.FontFamily = MenuFont;
            label.FontSize = 13;
            label.Foreground = TextBrush;
            label.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(label);

            StackPanel pills = new StackPanel();
            pills.Orientation = Orientation.Horizontal;
            pills.HorizontalAlignment = HorizontalAlignment.Right;
            pills.VerticalAlignment = VerticalAlignment.Center;
            int selected = AppSettings.PresetIndex(currentSize);
            for (int i = 0; i < AppSettings.SizePresets.Length; i++)
            {
                int index = i;
                Border pill = MakePill(SizeLabels[i], PillWidths[i], i == selected, i);
                pill.Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0);
                pills.Children.Add(pill);
                pill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    chooseSize(AppSettings.SizePresets[index]);
                };
            }
            Grid.SetColumn(pills, 1);
            grid.Children.Add(pills);
            row.Child = grid;
            return row;
        }

        private Border MakePill(string text, double width, bool selected, int index)
        {
            Border pill = new Border();
            pill.Width = width;
            pill.Height = 25;
            pill.CornerRadius = new CornerRadius(7);
            pill.Cursor = Cursors.Hand;
            pill.Background = selected ? AccentBrush : Brushes.Transparent;
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontFamily = MenuFont;
            tb.FontSize = 12;
            tb.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            tb.Foreground = selected ? DarkInk : MutedBrush;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.VerticalAlignment = VerticalAlignment.Center;
            pill.Child = tb;
            if (!selected)
            {
                pill.MouseEnter += delegate { pill.Background = RowHover; tb.Foreground = TextBrush; };
                pill.MouseLeave += delegate { pill.Background = Brushes.Transparent; tb.Foreground = MutedBrush; };
            }
            return pill;
        }

        private Border MakeSeparator()
        {
            Border line = new Border();
            line.Height = 1;
            line.Background = SeparatorBrush;
            line.Margin = new Thickness(6, 5, 6, 5);
            line.Opacity = 0.85;
            return line;
        }
    }
}
