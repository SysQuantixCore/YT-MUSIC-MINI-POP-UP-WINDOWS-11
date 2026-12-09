using System;
using System.IO;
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
        private bool _isClosing = false;
        private bool _keepOpenForAuth = false;

        private const string OfficialLoginUrl =
            "https://accounts.google.com/ServiceLogin?service=youtube&uilel=3&passive=true&continue=https%3A%2F%2Fwww.youtube.com%2Fsignin%3Faction_handle_signin%3Dtrue%26app%3Ddesktop%26hl%3Dpt%26next%3Dhttps%253A%252F%252Fmusic.youtube.com%252F&hl=pt-BR";

        // API Win32 para liberar memória Working Set quando oculto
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

            // Oculta ao clicar fora, exceto durante o processo de login/registro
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

            // Barra superior compacta
            var topBar = CreateTopBar();
            Grid.SetRow(topBar, 0);
            grid.Children.Add(topBar);

            // WebView2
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

            // Permite arrastar o pop-up se desejar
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

            var btnAuth = new Button
            {
                Content = "Entrar / Registrar",
                ToolTip = "Abrir página oficial de login ou criação de conta do YouTube Music",
                Height = 24,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 6, 0),
                Background = new SolidColorBrush(Color.FromRgb(204, 0, 41)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            btnAuth.Click += (s, e) => OpenLoginOrRegister();

            var btnPin = CreateHeaderButton("📌", "Fixar no topo (Alternar)", () =>
            {
                Topmost = !Topmost;
            });

            var btnHome = CreateHeaderButton("⌂", "Início", () =>
            {
                _keepOpenForAuth = false;
                _webView.CoreWebView2?.Navigate("https://music.youtube.com");
            });

            var btnHide = CreateHeaderButton("—", "Minimizar para bandeja", () =>
            {
                _keepOpenForAuth = false;
                Hide();
                TrimMemory();
            });

            controlsPanel.Children.Add(btnAuth);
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

            // Argumentos para reduzir drasticamente o consumo de RAM e CPU do Chromium
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments =
                    "--disable-features=msWebOOUI,msPdfOOUI,Translate,OptimizationHints,MediaRouter " +
                    "--disable-background-networking " +
                    "--disable-default-apps " +
                    "--disable-extensions " +
                    "--disable-sync " +
                    "--disable-gpu-shader-disk-cache " +
                    "--disk-cache-size=33554432 " + // Limita cache em disco a 32MB
                    "--media-cache-size=16777216 " + // Limita cache de mídia a 16MB
                    "--renderer-process-limit=1"      // Força processo único de renderização
            };

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
            await _webView.EnsureCoreWebView2Async(env);

            // Desativa recursos pesados desnecessários
            var settings = _webView.CoreWebView2.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.IsSwipeNavigationEnabled = false;

            // Detecta quando o login conclui e retorna ao music.youtube.com
            _webView.CoreWebView2.NavigationCompleted += (s, e) =>
            {
                string currentUrl = _webView.CoreWebView2.Source ?? "";
                if (currentUrl.StartsWith("https://music.youtube.com", StringComparison.OrdinalIgnoreCase))
                {
                    _keepOpenForAuth = false;
                }
            };

            // Injeta script de otimização visual apenas no YouTube Music (sem afetar a tela de login)
            await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(@"
                window.addEventListener('DOMContentLoaded', () => {
                    if (window.location.hostname === 'music.youtube.com') {
                        const style = document.createElement('style');
                        style.innerHTML = `
                            /* Oculta elementos pesados e desnecessários no modo mini */
                            ytmusic-nav-bar { height: 48px !important; }
                            #guide, tp-yt-app-drawer { display: none !important; }
                            /* Esconde o player de vídeo visual para economizar GPU/CPU, mantendo o áudio */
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