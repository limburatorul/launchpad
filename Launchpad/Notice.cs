using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Launchpad;

/// <summary>What a notice says and offers. Later: the second button, left out when the notice only tells something
/// and its one button is the answer ("OK").</summary>
public sealed record NoticeContent(IReadOnlyList<ImageSource> Icons, string Title, string Body, string? OldPrice, string? NewPrice,
                                   string Primary, Action OnPrimary, Action? OnOpen, string Key, Func<bool> FirstTime, bool Later = true);

/// <summary>
/// Launchpad's own notifications, drawn in its look instead of Windows' toasts (the user's choice, 26.10): a card in the
/// corner above the taskbar with the app's real icon, the text, the offer and two buttons. It never takes the focus,
/// waits while a full-screen game or a presentation runs (or Focus assist says not now), stays while the pointer is
/// over it and leaves on its own after a while.
/// </summary>
public sealed class Notice : Window
{
    private static readonly List<Notice> Open = new();
    private static readonly Queue<NoticeContent> Waiting = new();
    private static DispatcherTimer? _retry;
    /// <summary>Set by --shots: a test run never puts a notice on the user's screen.</summary>
    internal static bool Muted;
    private readonly DispatcherTimer _life;

    /// <summary>Shows the notice now, or as soon as the user can be interrupted. Its FirstTime is asked at that moment
    /// (State.MarkOnce), so a notice that waited through a game is still shown once, not lost and not twice.</summary>
    public static void Post(NoticeContent content)
    {
        if (Muted) return;
        if (Waiting.Any(c => c.Key == content.Key) || Open.Any(n => n._key == content.Key)) return;
        Waiting.Enqueue(content);
        Pump();
    }

    private static void Pump()
    {
        while (Waiting.Count > 0 && CanInterrupt() && Open.Count < 3)
        {
            var content = Waiting.Dequeue();
            if (!content.FirstTime()) continue;
            new Notice(content).Appear();
        }
        if (Waiting.Count > 0 && _retry is null)
        {
            _retry = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _retry.Tick += (_, _) => { _retry!.Stop(); _retry = null; Pump(); };
            _retry.Start();
        }
    }

    /// <summary>The notice's card, laid out but never on screen: for the self-test's pictures.</summary>
    internal static FrameworkElement Preview(NoticeContent content)
    {
        var card = (FrameworkElement)new Notice(content).Content;
        ((Window)card.Parent).Content = null;
        card.Margin = new Thickness(0);
        card.Width = 372;
        card.Measure(new Size(392, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        return card;
    }

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, [Out] int[] rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint nearest);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, [In, Out] int[] info);

    /// <summary>Not during a full-screen app, a presentation or quiet hours. Windows also says "busy" (2) with nothing full
    /// screen (26.12.2026: with only the desktop covering it), and then a notice would never come: that one
    /// counts only while the window in front covers its screen.</summary>
    private static bool CanInterrupt()
    {
        if (SHQueryUserNotificationState(out int state) != 0 || state == 5) return true;
        if (state is not (2 or 7)) return false;
        var front = GetForegroundWindow();
        GetWindowThreadProcessId(front, out uint owner);
        GetWindowThreadProcessId(GetShellWindow(), out uint shell);
        int[] window = new int[4], screen = new int[10];
        screen[0] = 40; // MONITORINFO: its size, the screen, the work area, flags
        return owner == shell || IsZoomed(front) || !GetWindowRect(front, window) || !GetMonitorInfo(MonitorFromWindow(front, 2), screen)
            || window[0] > screen[1] || window[1] > screen[2] || window[2] < screen[3] || window[3] < screen[4];
    }

    private readonly string _key;
    private readonly TextBlock _title;
    private readonly string _spoken;

    private Notice(NoticeContent c)
    {
        _key = c.Key;
        _spoken = $"{c.Title}. {c.Body}";
        Title = c.Title;        // never drawn (no title bar): the name assistive technology finds the window by
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 392;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Foreground = Theme.Text;

        var card = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 14, 14, 14), Margin = new Thickness(10),
            Background = new LinearGradientBrush(Color.FromRgb(0x2a, 0x1a, 0x45), Color.FromRgb(0x18, 0x1a, 0x24), 30),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x4a, 0x35, 0x78)), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45 },
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        // the first app's icon; more apps show as a "+N" on its corner, so the notice stays one clean line of art
        var icons = new Grid { Width = 52, Height = 52, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 14, 0) };
        icons.Children.Add(new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Background = new ImageBrush(c.Icons[0]) });
        if (c.Icons.Count > 1)
            icons.Children.Add(new Border
            {
                Background = Theme.Accent, CornerRadius = new CornerRadius(10), MinWidth = 22, Height = 20, Padding = new Thickness(5, 0, 5, 0),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x22, 0x1a, 0x36)), BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -7, -5),
                Child = new TextBlock { Text = $"+{c.Icons.Count - 1}", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        grid.Children.Add(icons);

        var text = new StackPanel();
        Grid.SetColumn(text, 1);
        var top = new DockPanel();
        var close = new Button { Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, Style = Theme.IconButton, ToolTip = "Close" };
        System.Windows.Automation.AutomationProperties.SetName(close, "Close");
        close.Click += (_, _) => Leave();
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        _title = new TextBlock { Text = c.Title, Foreground = Theme.Text, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) };
        top.Children.Add(_title);
        text.Children.Add(top);
        text.Children.Add(new TextBlock { Text = c.Body, Foreground = Theme.TextDim, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        if (c.NewPrice is not null)
        {
            var price = new TextBlock { Margin = new Thickness(0, 8, 0, 0), FontSize = 13 };
            if (c.OldPrice is not null) price.Inlines.Add(new System.Windows.Documents.Run(c.OldPrice + "  ") { Foreground = Theme.TextMute, TextDecorations = TextDecorations.Strikethrough });
            // plain accent text, not the gradient: the gradient is for what can be pressed, and its violet end was 3.6:1 here
            price.Inlines.Add(new System.Windows.Documents.Run(c.NewPrice) { FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Theme.AccentText });
            price.Inlines.Add(new System.Windows.Documents.Run("  with 20% off") { Foreground = Theme.TextDim });
            text.Children.Add(price);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var primary = new Button { Content = c.Primary, Style = Theme.PrimaryButton, Padding = new Thickness(16, 7, 16, 7) };
        primary.Click += (_, _) => { c.OnPrimary(); Leave(); };
        var later = new Button { Content = "Later", Style = Theme.GhostButton, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(8, 0, 0, 0) };
        later.Click += (_, _) => Leave();
        buttons.Children.Add(primary);
        if (c.Later) buttons.Children.Add(later);
        text.Children.Add(buttons);
        grid.Children.Add(text);
        card.Child = grid;
        Content = card;

        if (c.OnOpen is not null) card.Cursor = Cursors.Hand;
        // dragged anywhere but on its buttons (they keep the press to themselves); a press that didn't move it opens
        card.MouseLeftButtonDown += (_, _) =>
        {
            double left = Left, top = Top;
            _life!.Stop();
            DragMove();
            _life.Start();
            if (Math.Abs(Left - left) + Math.Abs(Top - top) < 4)
            {
                (Left, Top) = (left, top);
                if (c.OnOpen is { } open) { open(); Leave(); }
                return;
            }
            _moved = true;
            Left = Math.Clamp(Left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - ActualWidth);
            Top = Math.Clamp(Top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - ActualHeight);
            Place();
        };

        _life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(c.NewPrice is null ? 20 : 40) };
        _life.Tick += (_, _) => { if (!IsMouseOver) Leave(); };
        MouseLeave += (_, _) => { _life.Stop(); _life.Start(); };
        SourceInitialized += (_, _) =>
        {
            // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: never steals the focus from a game or a text being typed, and stays out of Alt+Tab
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
        };
    }

    private void Appear()
    {
        Open.Add(this);
        Left = -10000; Top = -10000;
        Show();
        Place();
        var slide = new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var shift = new TranslateTransform();
        ((FrameworkElement)Content).RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.XProperty, slide);
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        // a notice never takes the focus, so a screen reader would otherwise never know it came
        Theme.Say(_title, _spoken);
        _life.Start();
    }

    /// <summary>Bottom right of the screen the taskbar is on, the newest at the bottom, the others above it.</summary>
    private static void Place()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom - 6;
        for (int i = Open.Count - 1; i >= 0; i--)
        {
            var n = Open[i];
            if (n._moved) continue;     // where the user put it
            n.Left = area.Right - n.ActualWidth - 6;
            n.Top = bottom - n.ActualHeight;
            bottom = n.Top;
        }
    }

    private bool _leaving, _moved;

    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        _life.Stop();
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => { Close(); Open.Remove(this); Place(); Pump(); };
        BeginAnimation(OpacityProperty, fade);
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
