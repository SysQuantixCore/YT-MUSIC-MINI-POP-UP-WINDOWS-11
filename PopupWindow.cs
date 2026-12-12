using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Bitmap = System.Drawing.Bitmap;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Encoder = System.Drawing.Imaging.Encoder;
using EncoderParameter = System.Drawing.Imaging.EncoderParameter;
using EncoderParameters = System.Drawing.Imaging.EncoderParameters;
using Graphics = System.Drawing.Graphics;
using ImageCodecInfo = System.Drawing.Imaging.ImageCodecInfo;
using ImageFormat = System.Drawing.Imaging.ImageFormat;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace YTMusicPopup
{
    public class PopupWindow : Window
    {
        private WebView2 _webView;
        private Button? _btnAuth;
        private Border? _settingsPanel;
        private ToastWindow? _toast;
        private readonly AppSettings _settings = AppSettings.Load();
        private bool _isClosing = false;
        private bool _keepOpenForAuth = false;
        private bool _isLoggedIn = false;
        private int _screenshotIndex = 0;

        // Atalhos de teclado (escopo configurável em Configurações)
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int VK_LEFT = 0x25;
        private const int VK_UP = 0x26;
        private const int VK_RIGHT = 0x27;
        private const int VK_DOWN = 0x28;
        private const int VK_SNAPSHOT = 0x2C;
        private const int VK_CONTROL = 0x11;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        private LowLevelKeyboardProc? _keyboardProc;
        private IntPtr _keyboardHook = IntPtr.Zero;

        /// <summary>Triggered whenever the login state changes.</summary>
        public event EventHandler? LoginStateChanged;

        /// <summary>Indicates whether an active Google/YouTube Music session exists in WebView2.</summary>
        public bool IsLoggedIn => _isLoggedIn;

        private const string OfficialLoginUrl =
            "https://accounts.google.com/ServiceLogin?service=youtube&uilel=3&passive=true&continue=https%3A%2F%2Fwww.youtube.com%2Fsignin%3Faction_handle_signin%3Dtrue%26app%3Ddesktop%26hl%3Dpt%26next%3Dhttps%253A%252F%252Fmusic.youtube.com%252F&hl=pt-BR";

        // Win32 API to trim working set memory when minimized/hidden
        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hwProc);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int nVirtKey);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);

        public PopupWindow()
        {
            Title = "YT Music";
            Width = 390;
            Height = 540;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = _settings.AlwaysOnTop;
            ShowInTaskbar = false;

            // Hide when losing focus, unless performing authentication
            Deactivated += (s, e) =>
            {
                if (!_isClosing && !_keepOpenForAuth)
                {
                    SetSettingsOpen(false);
                    _toast?.Close();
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

            var root = new Grid();
            root.Children.Add(grid);

            _settingsPanel = CreateSettingsPanel();
            root.Children.Add(_settingsPanel);

            mainBorder.Child = root;
            Content = mainBorder;

            Loaded += async (s, e) => await InitializeWebViewAsync();

            // Install low-level keyboard hook for playback shortcuts
            _keyboardProc = KeyboardHookProc;
            _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, GetModuleHandle(null), 0);
        }

        private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && wParam == (IntPtr)WM_KEYDOWN && !_isClosing)
            {
                bool active = IsActive;
                bool enabled = active
                    ? _settings.ShortcutsWhenActive
                    : _settings.ShortcutsInStandby;

                if (enabled)
                {
                    // Standby uses Ctrl + arrows so plain arrows keep working in other apps
                    bool ctrlDown = (GetKeyState(VK_CONTROL) & 0x80) != 0;
                    if (active || ctrlDown)
                    {
                        int key = Marshal.ReadInt32(lParam);
                        bool handled = true;

                        switch (key)
                        {
                            case VK_RIGHT:
                                NextTrack();
                                break;
                            case VK_LEFT:
                                PreviousTrack();
                                break;
                            case VK_UP:
                                AdjustVolume(5);
                                break;
                            case VK_DOWN:
                                AdjustVolume(-5);
                                break;
                            case VK_SNAPSHOT:
                                if (active) CaptureScreenshot();
                                else handled = false;
                                break;
                            default:
                                handled = false;
                                break;
                        }

                        if (handled) return IntPtr.Zero;
                    }
                }
            }

            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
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
                if (e.ButtonState == MouseButtonState.Pressed && !IsClickOnButton(e.OriginalSource))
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

            var btnSettings = CreateHeaderButton("⚙", "Settings", () =>
                SetSettingsOpen(_settingsPanel?.Visibility != Visibility.Visible));

            var btnScreenshot = CreateHeaderButton("📷", "Take screenshot (ScreenShots folder)", () =>
                CaptureScreenshot());

            var btnHome = CreateHeaderButton("⌂", "Home", () =>
            {
                _keepOpenForAuth = false;
                _webView.CoreWebView2?.Navigate("https://music.youtube.com");
            });

            var btnHide = CreateHeaderButton("—", "Minimize to Tray", () =>
            {
                _keepOpenForAuth = false;
                SetSettingsOpen(false);
                _toast?.Close();
                Hide();
                TrimMemory();
            });

            controlsPanel.Children.Add(_btnAuth);
            controlsPanel.Children.Add(btnSettings);
            controlsPanel.Children.Add(btnScreenshot);
            controlsPanel.Children.Add(btnHome);
            controlsPanel.Children.Add(btnHide);

            dock.Children.Add(title);
            dock.Children.Add(controlsPanel);
            bar.Child = dock;

            return bar;
        }

        private Border CreateSettingsPanel()
        {
            var panel = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(248, 24, 24, 24)),
                Visibility = Visibility.Collapsed,
                Padding = new Thickness(18)
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var close = new Button
            {
                Content = "✕",
                Width = 24,
                Height = 24,
                Background = Brushes.Transparent,
                Foreground = Brushes.LightGray,
                BorderThickness = new Thickness(0),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
            close.Click += (s, e) => SetSettingsOpen(false);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(new TextBlock
            {
                Text = "Settings",
                Foreground = Brushes.White,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(header);

            stack.Children.Add(CreateSettingCheckBox(
                "Shortcuts when pop-up is active",
                "Arrow keys while the pop-up is focused",
                _settings.ShortcutsWhenActive,
                value =>
                {
                    _settings.ShortcutsWhenActive = value;
                    _settings.Save();
                }));

            stack.Children.Add(CreateSettingCheckBox(
                "Shortcuts in standby (Ctrl + arrows)",
                "Ctrl + arrows work even when the pop-up is in the tray",
                _settings.ShortcutsInStandby,
                value =>
                {
                    _settings.ShortcutsInStandby = value;
                    _settings.Save();
                }));

            stack.Children.Add(CreateSettingCheckBox(
                "Always on top",
                "Keep the pop-up above other windows",
                _settings.AlwaysOnTop,
                value =>
                {
                    _settings.AlwaysOnTop = value;
                    Topmost = value;
                    _settings.Save();
                }));

            stack.Children.Add(new TextBlock
            {
                Text = "Keys (pop-up active):\n  →  Next track        ←  Previous track\n  ↑  Volume +5%       ↓  Volume -5%\n  PrtSc  Take screenshot",
                Foreground = new SolidColorBrush(Color.FromRgb(170, 170, 170)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            });

            panel.Child = stack;
            return panel;
        }

        private void SetSettingsOpen(bool open)
        {
            if (_settingsPanel == null) return;

            // WebView2 uses a child HWND that is always drawn above WPF content.
            // Hide it while the settings panel is visible to avoid airspace issues.
            _webView.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            _settingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowToast(string message)
        {
            try
            {
                _toast?.Close();
                _toast = new ToastWindow(message);
                _toast.ShowNear(this);
            }
            catch
            {
                // Toast failures must never affect the screenshot itself
            }
        }

        private void CaptureScreenshot()
        {
            if (_settingsPanel?.Visibility == Visibility.Visible)
                SetSettingsOpen(false);

            // Let WPF/WebView2 finish rendering before copying the screen area
            Dispatcher.BeginInvoke(new Action(CaptureScreenshotCore), DispatcherPriority.Render);
        }

        private void CaptureScreenshotCore()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero || !GetWindowRect(handle, out RECT rect)) return;

                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;
                if (width <= 0 || height <= 0) return;

                string folder = Path.Combine(AppContext.BaseDirectory, "ScreenShots");
                Directory.CreateDirectory(folder);

                string stamp = DateTime.Now.ToString("MM_dd-HH-mm", System.Globalization.CultureInfo.InvariantCulture);
                string prefix = "Screen(" + stamp + ")-";
                string path;

                do
                {
                    string index = _screenshotIndex.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
                    path = Path.Combine(folder, prefix + index + ".jpg");
                    _screenshotIndex++;
                }
                while (File.Exists(path));

                using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using var graphics = Graphics.FromImage(bitmap);
                graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, new System.Drawing.Size(width, height));

                ImageCodecInfo jpegCodec = ImageCodecInfo.GetImageEncoders()
                    .First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

                using var encoderParams = new EncoderParameters(1);
                encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, 92L);
                bitmap.Save(path, jpegCodec, encoderParams);

                ShowToast("Screenshot salvo\n" + Path.GetFileName(path));
            }
            catch
            {
                // A screenshot failure must never close the popup
            }
        }

        private static bool IsClickOnButton(object originalSource)
        {
            DependencyObject? element = originalSource as DependencyObject;
            while (element != null)
            {
                if (element is Button) return true;
                element = VisualTreeHelper.GetParent(element);
            }
            return false;
        }

        private static CheckBox CreateSettingCheckBox(string text, string tooltip, bool isChecked, Action<bool> onChanged)
        {
            var checkBox = new CheckBox
            {
                Content = text,
                ToolTip = tooltip,
                IsChecked = isChecked,
                Foreground = new SolidColorBrush(Color.FromRgb(220, 220, 220)),
                Margin = new Thickness(0, 0, 0, 10),
                Cursor = Cursors.Hand
            };
            checkBox.Checked += (s, e) => onChanged(true);
            checkBox.Unchecked += (s, e) => onChanged(false);
            return checkBox;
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

        public async void PreviousTrack()
        {
            if (_webView?.CoreWebView2 == null) return;

            await _webView.CoreWebView2.ExecuteScriptAsync(@"
                (() => {
                    const selectors = [
                        '.prev-button',
                        '#previous-button',
                        'ytmusic-player-bar .prev-button',
                        'button[title*=Previous i]',
                        'button[aria-label*=previous i]'
                    ];
                    for (const selector of selectors) {
                        const button = document.querySelector(selector);
                        if (button) { button.click(); return; }
                    }
                })()
            ");
        }

        public async void AdjustVolume(int delta)
        {
            if (_webView?.CoreWebView2 == null) return;

            string script = @"
                (() => {
                    const roots = [document];
                    document.querySelectorAll('ytmusic-player-bar, ytmusic-app').forEach(el => {
                        if (el.shadowRoot) roots.push(el.shadowRoot);
                    });

                    const selectors = [
                        '#volume-slider',
                        'tp-yt-paper-slider[aria-label*=volume i]',
                        'tp-yt-paper-slider',
                        '[role=slider][aria-label*=volume i]'
                    ];

                    for (const root of roots) {
                        for (const selector of selectors) {
                            const slider = root.querySelector(selector);
                            if (!slider) continue;

                            let current = Number(slider.getAttribute('value'));
                            if (!Number.isFinite(current)) current = Number(slider.value);
                            if (!Number.isFinite(current)) current = 50;

                            const next = Math.max(0, Math.min(100, current + " + delta + @"));
                            slider.value = next;
                            slider.setAttribute('value', String(next));
                            slider.dispatchEvent(new Event('input', { bubbles: true, composed: true }));
                            slider.dispatchEvent(new Event('change', { bubbles: true, composed: true }));
                            return;
                        }
                    }
                })()
            ";

            await _webView.CoreWebView2.ExecuteScriptAsync(script);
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

            if (_keyboardHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = IntPtr.Zero;
            }
            _keyboardProc = null;

            _toast?.Close();
            _webView?.Dispose();
            Close();
        }
    }
}