using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MawqfiDisplay
{
    public class App : Application
    {
        [STAThread]
        public static void Main(string[] args)
        {
            string installDir = @"C:\MawqfiDisplay";
            string overridePinHash = "";
            bool watchdogMode = false;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--dir" && i + 1 < args.Length)
                    installDir = args[++i];
                else if (args[i] == "--pin-hash" && i + 1 < args.Length)
                    overridePinHash = args[++i];
                else if (args[i] == "--watchdog")
                    watchdogMode = true;
            }

            if (watchdogMode)
            {
                RunWatchdog(installDir, overridePinHash);
                return;
            }

            var app = new App();
            app.Run(new KioskWindow(installDir, overridePinHash));
        }

        private static void RunWatchdog(string installDir, string overridePinHash)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, @"Global\MawqfiKioskWatchdog", out createdNew))
            {
                if (!createdNew) return;

                string unlockFlag = System.IO.Path.Combine(installDir, "unlock.flag");
                try { if (File.Exists(unlockFlag)) File.Delete(unlockFlag); } catch { }

                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                string childArgs = "--dir \"" + installDir + "\"";
                if (!string.IsNullOrEmpty(overridePinHash))
                    childArgs += " --pin-hash \"" + overridePinHash + "\"";

                while (!File.Exists(unlockFlag))
                {
                    try
                    {
                        var psi = new ProcessStartInfo
                        {
                            FileName = exePath,
                            Arguments = childArgs,
                            UseShellExecute = false
                        };
                        using (var proc = Process.Start(psi))
                        {
                            if (proc != null)
                                proc.WaitForExit();
                        }
                    }
                    catch { }

                    if (File.Exists(unlockFlag)) break;
                    Thread.Sleep(250);
                }

                KioskWindow.RestoreTaskbarSafe();
            }
        }
    }

    public class KioskWindow : Window
    {
        // Win32 APIs for Always-On-Top, Win+D immunity, Taskbar hiding, and Keep-Awake
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int SW_HIDE = 0;
        private const int SW_SHOWMAXIMIZED = 3;
        private const int SW_SHOW = 5;
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;

        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;

        private readonly string _installDir;
        private readonly string _unlockFlagPath;
        private readonly string _pinHash;
        private readonly bool _hideTaskbar = true;

        private bool _allowExit = false;
        private IntPtr _hwnd = IntPtr.Zero;

        private DispatcherTimer _guardTimer;
        private DispatcherTimer _tapResetTimer;
        private DispatcherTimer _modalIdleTimer;
        private int _tapCount = 0;

        // UI Elements
        private Grid _rootGrid;
        private StackPanel _lockupPanel;
        private Grid _unlockOverlay;
        private Border _unlockCard;
        private PasswordBox _pinBox;
        private TextBlock _statusText;

        public KioskWindow(string installDir, string overridePinHash)
        {
            _installDir = installDir;
            _unlockFlagPath = System.IO.Path.Combine(_installDir, "unlock.flag");

            // Load PinHash & HideTaskbar from config.json if not overridden
            string loadedHash = "";
            string cfgPath = System.IO.Path.Combine(_installDir, "config.json");
            if (File.Exists(cfgPath))
            {
                try
                {
                    string json = File.ReadAllText(cfgPath, Encoding.UTF8);
                    var mHash = Regex.Match(json, "\"PinHash\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (mHash.Success) loadedHash = mHash.Groups[1].Value.Trim().ToLowerInvariant();
                    var mTaskbar = Regex.Match(json, "\"HideTaskbar\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
                    if (mTaskbar.Success) _hideTaskbar = mTaskbar.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
                catch { }
            }

            _pinHash = !string.IsNullOrEmpty(overridePinHash)
                ? overridePinHash.Trim().ToLowerInvariant()
                : loadedHash;

            // Core Window Configuration (Zero browser overhead, instant startup)
            Title = "MAWQFI";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            Topmost = true;
            ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(0x28, 0x53, 0x5A));
            Cursor = Cursors.None;

            BuildUI();

            Loaded += OnLoaded;
            Closing += OnClosing;
            StateChanged += OnStateChanged;
            Deactivated += OnDeactivated;
            SizeChanged += OnSizeChanged;
            PreviewKeyDown += OnPreviewKeyDown;
        }

        private void BuildUI()
        {
            _rootGrid = new Grid
            {
                Background = new SolidColorBrush(Color.FromRgb(0x28, 0x53, 0x5A)),
                ClipToBounds = true
            };

            // Main responsive Viewbox (scales cleanly to any 7-inch landscape or portrait resolution)
            var mainViewbox = new Viewbox
            {
                Stretch = Stretch.Uniform,
                Margin = new Thickness(32),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 1100,
                MaxHeight = 520
            };

            _lockupPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(0.96, 0.96)
            };

            // 1. MAWQFI Vector Logo (exact SVG paths from mawqfi-logo.svg)
            var logoViewbox = new Viewbox
            {
                Height = 230,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 44, 0),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 24,
                    ShadowDepth = 8,
                    Direction = 270,
                    Opacity = 0.22
                }
            };
            logoViewbox.Child = CreateLogoCanvas();
            _lockupPanel.Children.Add(logoViewbox);

            // 2. Brand Text Column (Arabic + Geometric Wordmark)
            var textPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var arabicTitle = new TextBlock
            {
                Text = "موقفي",
                FlowDirection = FlowDirection.RightToLeft,
                FontFamily = new FontFamily("Segoe UI, Tahoma, Arial"),
                FontSize = 116,
                FontWeight = FontWeights.ExtraBold,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 22)
            };
            textPanel.Children.Add(arabicTitle);

            var wordmarkViewbox = new Viewbox
            {
                Height = 46,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            wordmarkViewbox.Child = CreateWordmarkCanvas();
            textPanel.Children.Add(wordmarkViewbox);

            _lockupPanel.Children.Add(textPanel);
            mainViewbox.Child = _lockupPanel;
            _rootGrid.Children.Add(mainViewbox);

            // 3. Invisible Secret Corner Touch/Click Zone (Top-Left: 5 taps in 3s)
            var secretZone = new Border
            {
                Width = 90,
                Height = 90,
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            secretZone.MouseLeftButtonDown += OnSecretCornerTap;
            secretZone.TouchDown += OnSecretCornerTap;
            _rootGrid.Children.Add(secretZone);

            // 4. Hidden Emergency Exit PIN Modal
            BuildUnlockModal();
            _rootGrid.Children.Add(_unlockOverlay);

            Content = _rootGrid;
        }

        private Canvas CreateLogoCanvas()
        {
            var canvas = new Canvas { Width = 420, Height = 570 };
            var green = new SolidColorBrush(Color.FromRgb(0x50, 0xA8, 0x47));
            var teal1 = new SolidColorBrush(Color.FromRgb(0x2C, 0x58, 0x64));
            var teal2 = new SolidColorBrush(Color.FromRgb(0x22, 0x48, 0x50));
            green.Freeze(); teal1.Freeze(); teal2.Freeze();

            AddFillPath(canvas, "F0 M 39.675 8.531 L 377.383 8.531 C 385.554 8.604 393.365 11.882 399.116 17.652 C 404.866 23.423 408.089 31.218 408.084 39.340 L 408.084 365.831 C 408.086 373.944 404.860 381.729 399.108 387.486 C 393.356 393.243 385.546 396.504 377.383 396.558 L 39.675 396.558 C 31.512 396.504 23.702 393.243 17.950 387.486 C 12.198 381.729 8.971 373.944 8.974 365.831 L 8.974 39.340 C 8.969 31.218 12.192 23.423 17.942 17.652 C 23.692 11.882 31.504 8.604 39.675 8.531 M 37.505 21.327 L 379.614 21.327 C 383.721 21.356 387.651 22.999 390.544 25.898 C 393.437 28.796 395.059 32.714 395.056 36.796 L 395.056 368.374 C 395.054 372.448 393.427 376.356 390.533 379.242 C 387.639 382.127 383.713 383.756 379.614 383.772 L 37.454 383.772 C 33.366 383.748 29.454 382.114 26.576 379.227 C 23.699 376.340 22.090 372.437 22.104 368.374 L 22.104 36.796 C 22.087 32.725 23.693 28.813 26.569 25.915 C 29.445 23.016 33.358 21.367 37.454 21.327 Z", green);
            AddFillPath(canvas, "F0 M 112.865 88.018 L 221.587 88.018 C 259.133 88.018 291.032 113.375 301.101 147.885 C 303.436 148.560 305.535 149.867 307.164 151.660 C 308.793 153.454 309.887 155.662 310.324 158.039 C 310.760 160.416 310.523 162.866 309.637 165.116 C 308.752 167.366 307.253 169.327 305.309 170.778 C 303.366 172.229 301.054 173.114 298.633 173.332 C 296.212 173.551 293.778 173.096 291.603 172.016 C 289.428 170.938 287.598 169.278 286.319 167.224 C 285.039 165.169 284.361 162.801 284.359 160.386 C 284.348 158.411 284.795 156.462 285.664 154.687 C 286.534 152.913 287.803 151.361 289.374 150.153 C 280.307 121.827 253.781 101.119 222.692 101.119 L 126.128 101.119 L 126.128 144.051 L 112.824 144.051 Z M 176.364 267.324 C 177.879 267.304 179.366 267.732 180.636 268.553 C 181.905 269.374 182.901 270.552 183.496 271.936 C 184.092 273.321 184.259 274.850 183.979 276.330 C 183.698 277.809 182.981 279.173 181.919 280.247 C 180.857 281.321 179.498 282.057 178.015 282.362 C 176.531 282.667 174.990 282.526 173.587 281.959 C 172.183 281.392 170.981 280.423 170.133 279.176 C 169.285 277.928 168.828 276.458 168.822 274.952 C 168.809 273.958 168.993 272.971 169.366 272.048 C 169.739 271.125 170.292 270.284 170.993 269.575 C 171.694 268.866 172.530 268.302 173.452 267.915 C 174.374 267.529 175.364 267.328 176.364 267.324 M 297.335 152.757 C 298.850 152.737 300.337 153.165 301.607 153.986 C 302.877 154.807 303.872 155.985 304.467 157.369 C 305.063 158.754 305.230 160.283 304.950 161.762 C 304.669 163.242 303.952 164.605 302.890 165.680 C 301.828 166.754 300.469 167.490 298.986 167.795 C 297.502 168.100 295.961 167.960 294.558 167.392 C 293.154 166.825 291.952 165.856 291.104 164.609 C 290.256 163.361 289.799 161.891 289.793 160.386 C 289.781 159.391 289.967 158.405 290.340 157.482 C 290.713 156.560 291.266 155.720 291.967 155.011 C 292.668 154.302 293.503 153.738 294.425 153.351 C 295.346 152.964 296.335 152.763 297.335 152.757 M 119.496 161.341 C 121.003 161.329 122.480 161.762 123.738 162.586 C 124.997 163.409 125.981 164.586 126.566 165.967 C 127.150 167.347 127.309 168.869 127.022 170.339 C 126.735 171.809 126.014 173.161 124.952 174.224 C 123.891 175.286 122.535 176.011 121.058 176.307 C 119.580 176.602 118.048 176.455 116.655 175.883 C 115.263 175.312 114.072 174.341 113.235 173.096 C 112.398 171.851 111.952 170.386 111.954 168.889 C 111.943 167.899 112.131 166.917 112.505 166.000 C 112.880 165.082 113.434 164.248 114.136 163.546 C 114.838 162.844 115.673 162.287 116.593 161.909 C 117.514 161.530 118.500 161.337 119.496 161.341 M 183.569 264.069 C 185.362 265.272 186.829 266.895 187.841 268.795 C 188.853 270.695 189.378 272.813 189.371 274.963 C 189.356 277.242 188.734 279.477 187.567 281.439 C 186.400 283.402 184.731 285.022 182.729 286.135 C 180.727 287.247 178.465 287.813 176.171 287.773 C 173.878 287.734 171.636 287.091 169.674 285.911 C 167.713 284.730 166.101 283.053 165.003 281.052 C 163.905 279.051 163.360 276.796 163.424 274.517 C 163.488 272.239 164.159 270.018 165.368 268.081 C 166.577 266.143 168.281 264.559 170.306 263.490 L 170.306 244.164 L 224.544 244.164 C 258.970 244.164 287.603 218.228 292.086 184.877 L 303.967 184.877 C 299.771 225.348 265.335 257.234 223.807 257.234 L 183.538 257.234 Z M 119.496 155.880 C 122.348 155.910 125.111 156.864 127.369 158.595 C 129.626 160.327 131.255 162.742 132.008 165.475 C 132.760 168.209 132.597 171.111 131.541 173.744 C 130.486 176.377 128.596 178.596 126.158 180.066 L 126.158 298.651 L 183.057 298.651 L 183.057 311.944 L 112.865 311.944 L 112.865 180.066 C 110.414 178.607 108.511 176.392 107.444 173.758 C 106.378 171.123 106.207 168.215 106.959 165.475 C 107.710 162.736 109.341 160.316 111.605 158.583 C 113.868 156.851 116.640 155.901 119.496 155.880", green);
            AddFillPath(canvas, "F0 M 170.818 143.450 L 220.809 143.450 C 258.786 143.450 259.226 202.370 221.536 202.370 L 170.818 202.370 Z M 182.996 155.878 L 220.175 155.878 C 242.136 155.878 242.361 189.952 220.615 189.952 L 182.996 189.952 Z", green);
            AddFillPath(canvas, "M 136.392 401.155 H 280.634 V 443.223 H 136.392 Z", green);
            AddFillPath(canvas, "M 161.249 451.207 H 255.766 V 558.949 H 161.249 Z", green);
            AddFillPath(canvas, "M 344.691 43.192 L 339.413 43.192 C 333.908 43.192 329.445 47.655 329.445 53.159 L 329.445 133.254 L 334.724 133.254 C 340.228 133.254 344.691 128.791 344.691 123.286 Z", teal1);
            AddFillPath(canvas, "M 292.037 80.601 L 292.037 85.879 C 292.037 91.384 296.500 95.846 302.004 95.846 L 382.099 95.846 L 382.099 90.567 C 382.099 85.064 377.636 80.601 372.131 80.601 Z", teal2);

            return canvas;
        }

        private Canvas CreateWordmarkCanvas()
        {
            var canvas = new Canvas { Width = 420, Height = 62 };
            string[] strokes = new[]
            {
                "M10 54V16C10 10.5 16.5 8 20.5 12L38 30L55.5 12C59.5 8 66 10.5 66 16V54",
                "M84 54V24C84 14 91 9 102 9H122C133 9 140 14 140 24V54M84 35H140",
                "M158 10V40C158 49 164 54 174 54H180C186 54 190 50 190 44V26M190 44C190 50 194 54 200 54H206C216 54 222 49 222 40V10",
                "M256 9H280C291 9 298 16 298 27V36C298 47 291 54 280 54H256C245 54 238 47 238 36V27C238 16 245 9 256 9ZM293 48L303 55",
                "M320 54V23C320 14 326 9 336 9H374M320 33H364",
                "M396 10V54"
            };

            foreach (var d in strokes)
            {
                canvas.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(d),
                    Stroke = Brushes.White,
                    StrokeThickness = 7.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                });
            }
            return canvas;
        }

        private void AddFillPath(Canvas canvas, string data, Brush fill)
        {
            canvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(data),
                Fill = fill
            });
        }

        private void BuildUnlockModal()
        {
            _unlockOverlay = new Grid
            {
                Background = new SolidColorBrush(Color.FromArgb(204, 12, 28, 31)),
                Visibility = Visibility.Collapsed,
                Cursor = Cursors.Arrow
            };

            _unlockCard = new Border
            {
                Width = 330,
                Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x3A, 0x40)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(20, 18, 20, 18),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FlowDirection = FlowDirection.RightToLeft,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 32,
                    ShadowDepth = 10,
                    Opacity = 0.5
                }
            };

            var stack = new StackPanel { Orientation = Orientation.Vertical };

            stack.Children.Add(new TextBlock
            {
                Text = "خروج الطوارئ — الإدارة",
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            });

            stack.Children.Add(new TextBlock
            {
                Text = "أدخل الرمز السري للخروج من وضع العرض",
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            });

            _pinBox = new PasswordBox
            {
                MaxLength = 12,
                FontSize = 22,
                Padding = new Thickness(8, 6, 8, 6),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                FlowDirection = FlowDirection.LeftToRight,
                Background = new SolidColorBrush(Color.FromArgb(80, 0, 0, 0)),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 10)
            };
            stack.Children.Add(_pinBox);

            // On-screen numeric keypad for 7-inch touchscreens
            var keypad = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3,
                Rows = 4,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Thickness(0, 0, 0, 10)
            };

            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "مسح", "0", "فتح" };
            foreach (var k in keys)
            {
                string keyVal = k;
                var btn = new Button
                {
                    Content = keyVal,
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    Height = 42,
                    Margin = new Thickness(3),
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };

                if (keyVal == "فتح")
                    btn.Background = new SolidColorBrush(Color.FromRgb(0x50, 0xA8, 0x47));
                else if (keyVal == "مسح")
                    btn.Background = new SolidColorBrush(Color.FromArgb(120, 220, 38, 38));
                else
                    btn.Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255));

                btn.Click += (s, e) =>
                {
                    ResetModalIdleTimer();
                    if (keyVal == "مسح")
                    {
                        _pinBox.Password = "";
                        _statusText.Text = "";
                    }
                    else if (keyVal == "فتح")
                    {
                        VerifyPinAndExit();
                    }
                    else if (_pinBox.Password.Length < 12)
                    {
                        _pinBox.Password += keyVal;
                    }
                };
                keypad.Children.Add(btn);
            }
            stack.Children.Add(keypad);

            _statusText = new TextBlock
            {
                Text = "",
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)),
                TextAlignment = TextAlignment.Center,
                MinHeight = 20,
                Margin = new Thickness(0, 0, 0, 6)
            };
            stack.Children.Add(_statusText);

            var cancelBtn = new Button
            {
                Content = "إلغاء والعودة للعرض",
                FontSize = 14,
                Height = 36,
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += (s, e) => CloseModal();
            stack.Children.Add(cancelBtn);

            _unlockCard.Child = stack;
            _unlockOverlay.Children.Add(_unlockCard);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;

            // Keep display awake 24/7
            SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED);

            if (_hideTaskbar) SetTaskbarVisible(false);

            // Smooth entrance animation matching EntryDisplay.tsx
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500)) { EasingFunction = ease };
            var scale = new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(500)) { EasingFunction = ease };
            _lockupPanel.BeginAnimation(OpacityProperty, fade);
            var st = (ScaleTransform)_lockupPanel.RenderTransform;
            st.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, scale);

            EnforceFullscreenTopmost();

            // Lightweight 500ms guard timer (handles Win+D, startup apps, remote unlock.flag)
            _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _guardTimer.Tick += OnGuardTick;
            _guardTimer.Start();

            _tapResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _tapResetTimer.Tick += (s, ev) => { _tapCount = 0; _tapResetTimer.Stop(); };

            _modalIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _modalIdleTimer.Tick += (s, ev) => CloseModal();
        }

        private void OnGuardTick(object sender, EventArgs e)
        {
            // Remote admin unlock via mawqfi-exit
            if (File.Exists(_unlockFlagPath))
            {
                ExitCleanly();
                return;
            }

            if (_hideTaskbar) SetTaskbarVisible(false);
            EnforceFullscreenTopmost();
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            if (!_allowExit && WindowState != WindowState.Maximized)
            {
                EnforceFullscreenTopmost();
            }
        }

        private void OnDeactivated(object sender, EventArgs e)
        {
            if (!_allowExit)
            {
                Dispatcher.BeginInvoke(new Action(EnforceFullscreenTopmost), DispatcherPriority.Background);
            }
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Adapt to portrait 7-inch screens automatically
            if (_lockupPanel != null && ActualWidth > 0 && ActualHeight > 0)
            {
                bool isPortrait = ActualHeight > ActualWidth * 1.2;
                _lockupPanel.Orientation = isPortrait ? Orientation.Vertical : Orientation.Horizontal;
                if (_lockupPanel.Children.Count > 0)
                {
                    var logo = _lockupPanel.Children[0] as FrameworkElement;
                    if (logo != null)
                    {
                        logo.Margin = isPortrait ? new Thickness(0, 0, 0, 28) : new Thickness(0, 0, 44, 0);
                    }
                }
            }
        }

        private void EnforceFullscreenTopmost()
        {
            if (_allowExit || _hwnd == IntPtr.Zero) return;

            if (IsIconic(_hwnd) || WindowState != WindowState.Maximized)
            {
                ShowWindow(_hwnd, SW_SHOWMAXIMIZED);
                WindowState = WindowState.Maximized;
            }

            Topmost = true;
            int cx = GetSystemMetrics(SM_CXSCREEN);
            int cy = GetSystemMetrics(SM_CYSCREEN);
            if (cx > 0 && cy > 0)
            {
                ShowWindow(_hwnd, SW_SHOW);
                SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, cx, cy, SWP_SHOWWINDOW);
            }

            if (_unlockOverlay.Visibility == Visibility.Visible)
                SetForegroundWindow(_hwnd);
        }

        private void OnSecretCornerTap(object sender, RoutedEventArgs e)
        {
            _tapCount++;
            _tapResetTimer.Stop();
            if (_tapCount >= 5)
            {
                _tapCount = 0;
                OpenModal();
            }
            else
            {
                _tapResetTimer.Start();
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var mods = Keyboard.Modifiers;
            Key key = (e.Key == Key.System) ? e.SystemKey : e.Key;

            // Secret shortcut: Ctrl + Shift + Alt + X (or M)
            if ((mods & ModifierKeys.Control) != 0 &&
                (mods & ModifierKeys.Shift) != 0 &&
                (mods & ModifierKeys.Alt) != 0 &&
                (key == Key.X || key == Key.M))
            {
                e.Handled = true;
                if (_unlockOverlay.Visibility == Visibility.Visible) CloseModal();
                else OpenModal();
                return;
            }

            if (_unlockOverlay.Visibility == Visibility.Visible)
            {
                ResetModalIdleTimer();
                if (key == Key.Escape)
                {
                    e.Handled = true;
                    CloseModal();
                }
                else if (key == Key.Enter)
                {
                    e.Handled = true;
                    VerifyPinAndExit();
                }
                return;
            }

            // Block Alt+F4 when locked
            if ((mods & ModifierKeys.Alt) != 0 && key == Key.F4)
            {
                e.Handled = true;
            }
        }

        private void OpenModal()
        {
            _unlockOverlay.Visibility = Visibility.Visible;
            Cursor = Cursors.Arrow;
            _pinBox.Password = "";
            _statusText.Text = "";
            SetForegroundWindow(_hwnd);
            _pinBox.Focus();
            ResetModalIdleTimer();
        }

        private void CloseModal()
        {
            _modalIdleTimer.Stop();
            _unlockOverlay.Visibility = Visibility.Collapsed;
            Cursor = Cursors.None;
            _pinBox.Password = "";
            _statusText.Text = "";
        }

        private void ResetModalIdleTimer()
        {
            _modalIdleTimer.Stop();
            _modalIdleTimer.Start();
        }

        private void VerifyPinAndExit()
        {
            string pin = (_pinBox.Password ?? "").Trim();
            if (string.IsNullOrEmpty(pin))
            {
                _statusText.Text = "يرجى إدخال الرمز السري";
                return;
            }

            string computed = ComputeSha256Hex(pin);
            if (!string.IsNullOrEmpty(_pinHash) && computed == _pinHash)
            {
                _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC));
                _statusText.Text = "تم التحقق — جاري الخروج...";
                try
                {
                    if (Directory.Exists(_installDir))
                        File.WriteAllText(_unlockFlagPath, DateTime.UtcNow.ToString("o"), Encoding.UTF8);
                }
                catch { }
                ExitCleanly();
            }
            else
            {
                _statusText.Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));
                _statusText.Text = "الرمز السري غير صحيح";
                _pinBox.Password = "";
                _pinBox.Focus();
            }
        }

        private void ExitCleanly()
        {
            _allowExit = true;
            if (_guardTimer != null) _guardTimer.Stop();
            if (_modalIdleTimer != null) _modalIdleTimer.Stop();
            SetTaskbarVisible(true);
            SetThreadExecutionState(ES_CONTINUOUS);
            Close();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowExit)
            {
                e.Cancel = true;
                return;
            }
            SetTaskbarVisible(true);
            SetThreadExecutionState(ES_CONTINUOUS);
        }

        public static void RestoreTaskbarSafe()
        {
            SetTaskbarVisible(true);
        }

        private static void SetTaskbarVisible(bool visible)
        {
            int cmd = visible ? SW_SHOW : SW_HIDE;
            IntPtr h1 = FindWindow("Shell_TrayWnd", null);
            if (h1 != IntPtr.Zero) ShowWindow(h1, cmd);
            IntPtr h2 = FindWindow("Shell_SecondaryTrayWnd", null);
            if (h2 != IntPtr.Zero) ShowWindow(h2, cmd);
        }

        private static string ComputeSha256Hex(string input)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (byte b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
