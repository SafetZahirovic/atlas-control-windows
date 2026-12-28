using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The full-screen Download Mode splash and its plain black cover.</summary>
internal static class DownloadSplash
{
    private static readonly IBrush Page = Brush.Parse("#0B1017"), Card = Brush.Parse("#151D27"), Line = Brush.Parse("#24303D"),
        Accent = Ui.Accent, Dim = Brush.Parse("#B9C2CF"), Quiet = Brush.Parse("#8794A6"), Ink = Brush.Parse("#EDF2F8");

    private static Window? _window;
    private static Grid? _splashLayer, _completeLayer;
    private static Image? _art;
    private static Border? _artFallback;
    private static TextBlock? _artInitial, _source, _name, _subtitle, _percent, _queue;
    private static TextBlock? _glance1, _glance2;
    private static TextBlock? _countdown, _wake, _exit;
    private static ProgressBar? _bar, _countdownBar;
    private static readonly Border[] Dots = new Border[4];
    private static TextBlock? _completeTitle, _completeDetail, _completeCountdown;
    private static uint? _artKey;
    private static int _artRequest;
    private static Bitmap? _artBitmap;
    private static bool _dark;

    private static void Build()
    {
        _glance1 = new TextBlock { FontSize = 16, Foreground = Ink, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Right };
        _glance2 = new TextBlock { FontSize = 13.5, Foreground = Quiet, HorizontalAlignment = HorizontalAlignment.Right };
        var mode = new Border
        {
            Background = Brush.Parse("#165FD0C5"), CornerRadius = new(20), Padding = new(14, 6),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children =
                {
                    new Border { Width = 8, Height = 8, CornerRadius = new(4), Background = Accent, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = "DOWNLOAD MODE", FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = Accent }
                }
            }
        };
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Border
                {
                    Width = 34, Height = 34, CornerRadius = new(9), Background = Accent,
                    Child = new TextBlock { Text = "A", FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Ui.OnAccent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                },
                new TextBlock { Text = "ATLAS CONTROL", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center },
                mode
            }
        };
        var glances = new StackPanel { Spacing = 4, Children = { _glance1, _glance2 } };
        var header = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 24, Children = { brand, glances } };
        Grid.SetColumn(glances, 1);

        _artInitial = new TextBlock { FontSize = 52, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _artFallback = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#28505A"), 0), new GradientStop(Color.Parse("#1C2739"), 1) }
            },
            Child = _artInitial
        };
        _art = new Image { Stretch = Stretch.UniformToFill, IsVisible = false };
        var artGrid = new Grid { Children = { _artFallback, _art } };
        var artFrame = new Border
        {
            Width = 132, Height = 184, CornerRadius = new(18), Background = Card, BorderBrush = Line, BorderThickness = new(1),
            ClipToBounds = true, Child = artGrid, VerticalAlignment = VerticalAlignment.Top
        };

        _source = new TextBlock { FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Accent };
        _name = new TextBlock { Text = "Downloading", FontSize = 44, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, LineHeight = 50 };
        _percent = new TextBlock { Text = "", FontSize = 42, FontWeight = FontWeight.Bold, Foreground = Accent, VerticalAlignment = VerticalAlignment.Top, Margin = new(18, 2, 0, 0) };
        var titleRow = new Grid { ColumnDefinitions = new("*,Auto"), Children = { _name, _percent } };
        Grid.SetColumn(_percent, 1);
        _subtitle = new TextBlock { FontSize = 19, Foreground = Dim };
        _bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 12, MinWidth = 680, Foreground = Accent, Background = Brush.Parse("#26303C") };
        _queue = new TextBlock { FontSize = 16, Foreground = Quiet, IsVisible = false };
        var cardBody = new StackPanel
        {
            Spacing = 13, Width = 720,
            Children = { _source, titleRow, _subtitle, _bar, _queue }
        };
        var main = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 40, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { artFrame, cardBody } };
        Grid.SetColumn(cardBody, 1);

        _countdown = new TextBlock { Text = "Screen darkens in 5 s", FontSize = 20, Foreground = Ink };
        _countdownBar = new ProgressBar { Minimum = 0, Maximum = 5, Value = 5, Width = 290, Height = 4, Foreground = Accent, Background = Brush.Parse("#26303C") };
        _countdownBar.HorizontalAlignment = HorizontalAlignment.Left;
        var leftFoot = new StackPanel { Spacing = 10, Children = { _countdown, _countdownBar } };

        _wake = new TextBlock { Text = "Power · Guide · A wakes", FontSize = 18, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Right };
        _exit = new TextBlock { Text = "Press any button ×4 to leave", FontSize = 18, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center };
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < Dots.Length; i++)
        {
            Dots[i] = new Border { Width = 14, Height = 14, CornerRadius = new(7), BorderThickness = new(1.5), BorderBrush = Quiet, Background = Brushes.Transparent };
            dots.Children.Add(Dots[i]);
        }
        var exitRow = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _exit, dots }
        };
        var rightFoot = new StackPanel { Spacing = 10, Children = { _wake, exitRow } };
        var footer = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 24, Children = { leftFoot, rightFoot } };
        Grid.SetColumn(rightFoot, 1);

        _splashLayer = new Grid
        {
            RowDefinitions = new("Auto,*,Auto"), Margin = new(64, 50, 64, 46),
            Children = { header, main, footer }
        };
        Grid.SetRow(main, 1);
        Grid.SetRow(footer, 2);

        _completeTitle = new TextBlock { Text = "Downloads complete", FontSize = 42, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
        _completeDetail = new TextBlock { Text = "", FontSize = 22, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
        _completeCountdown = new TextBlock { Text = "Returning to normal power in 3 s", FontSize = 18, Foreground = Quiet, HorizontalAlignment = HorizontalAlignment.Center };
        var check = new Border
        {
            Width = 78, Height = 78, CornerRadius = new(39), Background = Accent, HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock { Text = "✓", FontSize = 46, FontWeight = FontWeight.Bold, Foreground = Ui.OnAccent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        _completeLayer = new Grid
        {
            IsVisible = false,
            Children =
            {
                new StackPanel
                {
                    Spacing = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Children = { check, _completeTitle, _completeDetail, _completeCountdown }
                }
            }
        };

        var root = new Grid { Background = Page, Children = { _splashLayer, _completeLayer } };
        _window = new Window
        {
            WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, Topmost = true, ShowActivated = false, Focusable = false,
            CanResize = false, WindowState = WindowState.FullScreen, Background = Page, WindowStartupLocation = WindowStartupLocation.Manual, Content = root
        };
    }

    private static void Ensure() { if (_window is null) Build(); }

    public static void Show(IReadOnlyList<DownloadItem> items, GlanceSnapshot? glance = null)
    {
        Dispatcher.UIThread.Post(() =>
        {
            Ensure();
            _dark = false;
            _window!.Background = Page;
            _splashLayer!.IsVisible = true;
            _completeLayer!.IsVisible = false;
            UpdateNow(items, glance);
            if (!_window.IsVisible) _window.Show();
        });
    }

    public static void ShowComplete(IReadOnlyList<DownloadItem> items, GlanceSnapshot? glance, int seconds)
    {
        Dispatcher.UIThread.Post(() =>
        {
            Ensure();
            _dark = false;
            _window!.Background = Page;
            _splashLayer!.IsVisible = false;
            _completeLayer!.IsVisible = true;
            var first = items.FirstOrDefault()?.Name ?? "Your game";
            _completeDetail!.Text = items.Count > 1 ? $"{first} and {items.Count - 1} more are installed" : $"{first} is installed";
            CompleteCountdown(seconds);
            if (!_window.IsVisible) _window.Show();
        });
    }

    public static void CompleteCountdown(int seconds) => Dispatcher.UIThread.Post(() =>
    {
        if (_completeCountdown is null) return;
        _completeCountdown.Text = seconds > 0 ? $"Returning to normal power in {seconds} s" : "Returning to your desktop";
    });

    /// <summary>Leaves a plain black full-screen cover while the download keeps the device awake.</summary>
    public static void Dark() => Dispatcher.UIThread.Post(() =>
    {
        Ensure();
        _dark = true;
        _window!.Background = Brushes.Black;
        _splashLayer!.IsVisible = false;
        _completeLayer!.IsVisible = false;
        if (!_window.IsVisible) _window.Show();
    });

    public static void Update(IReadOnlyList<DownloadItem> items, GlanceSnapshot? glance = null) =>
        Dispatcher.UIThread.Post(() => { if (!_dark) UpdateNow(items, glance); });

    public static void UpdateGlance(GlanceSnapshot glance) => Dispatcher.UIThread.Post(() => ShowGlance(glance));

    private static void UpdateNow(IReadOnlyList<DownloadItem> items, GlanceSnapshot? glance)
    {
        if (_window is null || items.Count == 0) return;
        ShowGlance(glance);
        var one = items[0];
        _name!.Text = one.Name;
        _source!.Text = DownloadPresentation.Source(one).ToUpperInvariant();
        _subtitle!.Text = DownloadPresentation.Subtitle(one);
        _queue!.IsVisible = items.Count > 1;
        _queue.Text = items.Count == 2 ? "1 more download queued" : $"{items.Count - 1} more downloads queued";
        _artInitial!.Text = Initial(one.Name);
        LoadArt(one);
        if (one.Percent is { } percent)
        {
            _bar!.IsIndeterminate = false;
            _bar.Value = Math.Clamp(percent, 0, 100);
            _percent!.Text = $"{percent:0}%";
        }
        else
        {
            _bar!.IsIndeterminate = true;
            _percent!.Text = "";
        }
    }

    private static void ShowGlance(GlanceSnapshot? glance)
    {
        if (glance is null || _glance1 is null || _glance2 is null) return;
        string?[] first = [glance.Time, glance.Battery, glance.Power, glance.Thermal];
        _glance1!.Text = string.Join("   ·   ", first.Where(x => !string.IsNullOrWhiteSpace(x)));
        _glance2!.Text = glance.Network ?? "";
        _glance2.IsVisible = _glance2.Text.Length > 0;
    }

    private static string Initial(string name)
    {
        var text = name.Trim();
        return text.Length == 0 ? "?" : char.ToUpperInvariant(text[0]).ToString();
    }

    private static void LoadArt(DownloadItem item)
    {
        var key = item.SteamAppId ?? 0;
        if (_artKey == key && (key != 0 || _art is { IsVisible: true })) return;
        _artKey = key;
        var request = ++_artRequest;
        var path = GameArt.Find(item);
        if (path is null)
        {
            SetArt(request, null);
            return;
        }
        _ = Task.Run(() =>
        {
            Bitmap? bitmap = null;
            try { bitmap = new Bitmap(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            Dispatcher.UIThread.Post(() => SetArt(request, bitmap));
        });
    }

    private static void SetArt(int request, Bitmap? bitmap)
    {
        if (request != _artRequest)
        {
            bitmap?.Dispose();
            return;
        }
        if (_art is null || _artFallback is null) { bitmap?.Dispose(); return; }
        if (bitmap is null)
        {
            _art.IsVisible = false;
            _artFallback.IsVisible = true;
            return;
        }
        _artBitmap?.Dispose();
        _artBitmap = bitmap;
        _art.Source = bitmap;
        _art.IsVisible = true;
        _artFallback.IsVisible = false;
    }

    public static void Countdown(int seconds, int total = 5) => Dispatcher.UIThread.Post(() =>
    {
        if (_countdown is not null) _countdown.Text = seconds > 0 ? $"Screen darkens in {seconds} s" : "Screen darkening…";
        if (_countdownBar is not null)
        {
            _countdownBar.Maximum = Math.Max(1, total);
            _countdownBar.Value = Math.Clamp(seconds, 0, Math.Max(1, total));
        }
    });

    public static void SetPresses(int count) => Dispatcher.UIThread.Post(() =>
    {
        for (var i = 0; i < Dots.Length; i++)
        {
            var filled = i < count;
            Dots[i].Background = filled ? Accent : Brushes.Transparent;
            Dots[i].BorderBrush = filled ? Accent : Quiet;
        }
        if (_exit is not null) _exit.Text = count >= 4 ? "Leaving Download Mode…" : "Press any button ×4 to leave";
    });

    public static void Hide() => Dispatcher.UIThread.Post(() =>
    {
        _window?.Hide();
        _dark = false;
        _artRequest++;
    });
}
