using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Orientation = System.Windows.Controls.Orientation;

namespace YTMusicPopup
{
    /// <summary>
    /// Small Material/Android-style toast. Uses its own top-level window so it is
    /// never hidden behind the WebView2 child HWND, and never steals focus.
    /// </summary>
    internal sealed class ToastWindow : Window
    {
        private readonly DispatcherTimer _timer;

        public ToastWindow(string message)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight;

            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(50, 50, 50)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 12,
                    ShadowDepth = 2,
                    Opacity = 0.55,
                    Color = Colors.Black
                }
            };

            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(new TextBlock
            {
                Text = "📷",
                FontSize = 15,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            panel.Children.Add(new TextBlock
            {
                Text = message,
                Foreground = Brushes.White,
                FontSize = 12,
                MaxWidth = 300,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });

            border.Child = panel;
            Content = border;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _timer.Tick += (s, e) =>
            {
                _timer.Stop();
                Close();
            };
        }

        public void ShowNear(Window owner)
        {
            Show();

            double left = owner.Left + (owner.Width - ActualWidth) / 2;
            // Just below the 38px top bar
            double top = owner.Top + 46;
            Left = Math.Max(0, left);
            Top = Math.Max(0, top);

            _timer.Start();
        }
    }
}
