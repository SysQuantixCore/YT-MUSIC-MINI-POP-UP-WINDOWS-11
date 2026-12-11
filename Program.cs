using System;
using System.Drawing;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using Application = System.Windows.Application;
using Point = System.Drawing.Point;

namespace YTMusicPopup
{
    public class Program
    {
        private static Mutex? _mutex;
        private static NotifyIcon? _trayIcon;
        private static PopupWindow? _popupWindow;
        private static ToolStripMenuItem? _authMenuItem;

        [STAThread]
        public static void Main()
        {
            const string appName = "YTMusicPopup_SingleInstance_Mutex";
            _mutex = new Mutex(true, appName, out bool createdNew);

            if (!createdNew)
            {
                return;
            }

            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };

            SetupTrayIcon(app);

            _popupWindow = new PopupWindow();
            _popupWindow.LoginStateChanged += (s, e) => UpdateAuthMenuItem();
            _popupWindow.Show();
            _popupWindow.PositionNearTray();

            app.Run();

            _trayIcon?.Dispose();
            _mutex.ReleaseMutex();
        }

        private static void SetupTrayIcon(Application app)
        {
            _trayIcon = new NotifyIcon
            {
                Icon = CreateMinimalMusicIcon(),
                Visible = true,
                Text = "YouTube Music Mini"
            };

            var contextMenu = new ContextMenuStrip();
            contextMenu.Items.Add("Show / Hide Player", null, (s, e) => ToggleWindow());
            _authMenuItem = new ToolStripMenuItem("Sign In / Create Account");
            _authMenuItem.Click += (s, e) =>
            {
                if (_popupWindow == null) return;

                if (!_popupWindow.IsVisible)
                {
                    _popupWindow.Show();
                    _popupWindow.PositionNearTray();
                }
                _popupWindow.Activate();

                if (_popupWindow.IsLoggedIn)
                    _popupWindow.Logout();
                else
                    _popupWindow.OpenLoginOrRegister();
            };
            contextMenu.Items.Add(_authMenuItem);

            contextMenu.Opening += (s, e) => UpdateAuthMenuItem();
            
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add("Play / Pause", null, (s, e) => _popupWindow?.TogglePlayPause());
            contextMenu.Items.Add("Next Song", null, (s, e) => _popupWindow?.NextTrack());
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add("Exit", null, (s, e) =>
            {
                _trayIcon.Visible = false;
                _popupWindow?.CloseAndDispose();
                app.Shutdown();
            });

            _trayIcon.ContextMenuStrip = contextMenu;

            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    ToggleWindow();
                }
            };
        }

        private static void UpdateAuthMenuItem()
        {
            if (_authMenuItem == null) return;

            bool loggedIn = _popupWindow?.IsLoggedIn ?? false;
            string text = loggedIn ? "Sign Out" : "Sign In / Create Account";
            if (_authMenuItem.Text != text)
                _authMenuItem.Text = text;
        }

        private static void ToggleWindow()
        {
            if (_popupWindow == null) return;

            if (_popupWindow.IsVisible)
            {
                _popupWindow.Hide();
            }
            else
            {
                _popupWindow.Show();
                _popupWindow.PositionNearTray();
                _popupWindow.Activate();
            }
        }

        private static Icon CreateMinimalMusicIcon()
        {
            using var bitmap = new Bitmap(32, 32);
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var brush = new SolidBrush(Color.FromArgb(255, 0, 51));
            g.FillEllipse(brush, 2, 2, 28, 28);

            using var whiteBrush = new SolidBrush(Color.White);
            Point[] playTriangle = {
                new Point(13, 10),
                new Point(13, 22),
                new Point(23, 16)
            };
            g.FillPolygon(whiteBrush, playTriangle);

            return Icon.FromHandle(bitmap.GetHicon());
        }
    }
}