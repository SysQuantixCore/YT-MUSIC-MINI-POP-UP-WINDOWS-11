using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace YTMusicPopup
{
    public class PopupWindow : Window
    {
        private WebView2 _webView;
        private Button? _btnAuth;
        private bool _isClosing = false;
        private bool _keepOpenForAuth = false;
        private bool _isLoggedIn = false;

        /// <summary>Triggered whenever the login state changes.</summary>
        public event EventHandler? LoginStateChanged;

        /// <summary>Indicates whether an active Google/YouTube Music session exists in WebView2.</summary>
        public bool IsLoggedIn => _isLoggedIn;

        private const string OfficialLoginUrl =
            "https://accounts.google.com/ServiceLogin?service=youtube&uilel=3&passive=true&continue=https%3A%2F%2Fwww.youtube.com%2Fsignin%3Faction_handle_signin%3Dtrue%26app%3Ddesktop%26hl%3Dpt%26next%3Dhttps%253A%252F%252Fmusic.youtube.com%252F&hl=pt-BR";

        // Win32 API to trim working set memory when minimized/hidden
        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hwProc);

        public PopupWindow()
        {
            Title = "YT Music";
            Width = 390;
            Height = 540;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;

            // Hide when losing focus, unless performing authentication
            Deactivated += (s, e) =>
            {
                if (!_isClosing && !_keepOpenForAuth)
                {
                    Hide();
                    TrimMemory();
                }
            };

            var mainBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(18, 18, 18)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(45, 45, 45)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                ClipToBounds = true
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = CreateTopBar();
            Grid.SetRow(topBar, 0);
            grid.Children.Add(topBar);

            _webView = new WebView2
            {
                DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 18, 18, 18)
            };
            Grid.SetRow(_webView, 1);
            grid.Children.Add(_webView);

            mainBorder.Child = grid;
            Content = mainBorder;

            Loaded += async (s, e) => await InitializeWebViewAsync();
        }

        private Border CreateTopBar()
        {
            var bar = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(24, 24, 24)),
                Padding = new Thickness(12, 0, 8, 0)
            };

            bar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                    DragMove();
            };

            var dock = new DockPanel { LastChildFill = true };

            var title = new TextBlock
            {
                Text = "YT Music Mini",
                Foreground = new SolidColorBrush(Color.FromRgb(220, 220, 220)),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(title, Dock.Left);

            var controlsPanel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            _btnAuth = new Button
            {
                Content = _isLoggedIn ? "Log Out" : "Log In / Register",
                ToolTip = _isLoggedIn
                    ? "Sign out of YouTube Music"
                    : "Open official YouTube Music sign-in or account registration page",
                Height = 24,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 6, 0),
                Background = new SolidColorBrush(_isLoggedIn
                    ? Color.FromRgb(80, 80, 80)
                    : Color.FromRgb(204, 0, 41)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            _btnAuth.Click += (s, e) =>
            {
                if (_isLoggedIn)
                    Logout();
                else
                    OpenLoginOrRegister();
            };

            var btnPin = CreateHeaderButton("📌", "Always on Top (Toggle)", () =>
            {
                Topmost = !Topmost;
            });

            var btnHome = CreateHeaderButton("⌂", "Home", () =>
            {
                _keepOpenForAuth = false;
                _webView.CoreWebView2?.Navigate("https://music.youtube.com");
            });

            var btnHide = CreateHeaderButton("—", "Minimize to Tray", () =>
            {
                _keepOpenForAuth = false;
                Hide();
                TrimMemory();
            });

            controlsPanel.Children.Add(_btnAuth);
            controlsPanel.Children.Add(btnPin);
            controlsPanel.Children.Add(btnHome);
            controlsPanel.Children.Add(btnHide);

            dock.Children.Add(title);
            dock.Children.Add(controlsPanel);
            bar.Child = dock;

            return bar;
        }

        private Button CreateHeaderButton(string text, string tooltip, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Width = 26,
                Height = 26,
                Margin = new Thickness(2, 0, 0, 0),
                Background = Brushes.Transparent,
                Foreground = Brushes.LightGray,
                BorderThickness = new Thickness(0),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private async Task InitializeWebViewAsync()
        {
            string userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "YTMusicPopup_Profile"
            );

            // Arguments to significantly minimize Chromium RAM and CPU usage
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments =
                    "--disable-features=msWebOOUI,msPdfOOUI,Translate,OptimizationHints,MediaRouter " +
                    "--disable-background-networking " +
                    "--disable-default-apps " +
                    "--disable-extensions " +
                    "--disable-sync " +
                    "--disable-gpu-shader-disk-cache " +
                    "--disk-cache-size=33554432 " + // Limit HTTP disk cache to 32 MB
                    "--renderer-process-limit=1"    // Restrict to a single renderer process
            };

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
            await _webView.EnsureCoreWebView2Async(env);

            // Disable unnecessary features
            var settings = _webView.CoreWebView2.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.IsSwipeNavigationEnabled = false;

            // Detect when login/logout concludes and redirects back to YouTube Music
            _webView.CoreWebView2.NavigationCompleted += async (s, e) =>
            {
                string currentUrl = _webView.CoreWebView2.Source ?? "";
                if (currentUrl.StartsWith("https://music.youtube.com", StringComparison.OrdinalIgnoreCase))
                {
                    _keepOpenForAuth = false;
                    await UpdateLoginStateAsync();
                }
            };

            // Inject CSS optimizations only into YouTube Music (leaves the login UI untouched)
            await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(@"
                window.addEventListener('DOMContentLoaded', () => {
                    if (window.location.hostname === 'music.youtube.com') {
                        const style = document.createElement('style');
                        style.innerHTML = `
                            /* Hide heavy/unnecessary UI elements in mini mode */
                            ytmusic-nav-bar { height: 48px !important; }
                            #guide, tp-yt-app-drawer { display: none !important; }
                            /* Hide the visual video player surface to save GPU/CPU while keeping audio alive */
                            #song-video { opacity: 0 !important; pointer-events: none !important; height: 1px !important; }
                            ::-webkit-scrollbar { width: 4px; }
                            ::-webkit-scrollbar-thumb { background: #444; border-radius: 2px; }
                        `;
                        document.head.appendChild(style);
                    }
                });
            ");

            _webView.CoreWebView2.Navigate("https://music.youtube.com");
        }

        public void OpenLoginOrRegister()
        {
            _keepOpenForAuth = true;

            if (!IsVisible)
            {
                Show();
                PositionNearTray();
            }

            Activate();
            _webView.CoreWebView2?.Navigate(OfficialLoginUrl);
        }

        public void Logout()
        {
            _keepOpenForAuth = true;

            if (!IsVisible)
            {
                Show();
                PositionNearTray();
            }

            Activate();

            // Terminate Google session and redirect back to YouTube Music
            _webView.CoreWebView2?.Navigate(
                "https://accounts.google.com/Logout?hl=pt-BR&continue=https%3A%2F%2Fmusic.youtube.com");
        }

        private async Task UpdateLoginStateAsync()
        {
            if (_webView?.CoreWebView2 == null) return;

            bool loggedIn = false;

            try
            {
                // Google session cookies (only present during an active session)
                var cookieNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var uri in new[] { "https://music.youtube.com/", "https://accounts.google.com/" })
                {
                    var cookies = await _webView.CoreWebView2.CookieManager.GetCookiesAsync(uri);
                    foreach (var cookie in cookies)
                        cookieNames.Add(cookie.Name);
                }
                loggedIn = new[] { "SID", "HSID", "SSID" }.Any(name => cookieNames.Contains(name));
            }
            catch { }

            // Fallback: check DOM for account/avatar button presence in the navigation bar
            if (!loggedIn)
            {
                try
                {
                    string result = await _webView.CoreWebView2.ExecuteScriptAsync(@"
                        (() => {
                            const nav = document.querySelector('ytmusic-nav-bar');
                            if (!nav) return false;
                            return !!nav.querySelector('#avatar-button, ytmusic-avatar-button, #account-button, [aria-label*=\'account\' i], [aria-label*=\'conta\' i]');
                        })()
                    ");
                    loggedIn = result.Contains("true");
                }
                catch { }
            }

            if (loggedIn == _isLoggedIn) return;

            _isLoggedIn = loggedIn;
            RefreshAuthButton();
            LoginStateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void RefreshAuthButton()
        {
            if (_btnAuth == null) return;

            _btnAuth.Content = _isLoggedIn ? "Sign Out" : "Sign In / Register";
            _btnAuth.ToolTip = _isLoggedIn
                ? "Sign out of YouTube Music"
                : "Open official YouTube Music sign-in or account creation page";
            _btnAuth.Background = new SolidColorBrush(_isLoggedIn
                ? Color.FromRgb(80, 80, 80)
                : Color.FromRgb(204, 0, 41));
        }

        public void PositionNearTray()
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 12;
            Top = workArea.Bottom - Height - 12;
        }

        public async void TogglePlayPause()
        {
            if (_webView?.CoreWebView2 != null)
            {
                await _webView.CoreWebView2.ExecuteScriptAsync(
                    "document.querySelector('#play-pause-button')?.click();"
                );
            }
        }

        public async void NextTrack()
        {
            if (_webView?.CoreWebView2 != null)
            {
                await _webView.CoreWebView2.ExecuteScriptAsync(
                    "document.querySelector('.next-button')?.click();"
                );
            }
        }

        private void TrimMemory()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);
            }
            catch { }
        }

        public void CloseAndDispose()
        {
            _isClosing = true;
            _webView?.Dispose();
            Close();
        }
    }
}