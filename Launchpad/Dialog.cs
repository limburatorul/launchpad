using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Launchpad;

/// <summary>A question in Launchpad's own look, in place of Windows' message box. Esc and closing it mean no.</summary>
public static class Dialog
{
    public static bool Ask(Window? owner, ImageSource icon, string title, string text, string yes)
    {
        var window = Build(icon, title, text, yes);
        if (owner is { IsVisible: true }) window.Owner = owner;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return window.ShowDialog() == true;
    }

    internal static Window Build(ImageSource icon, string title, string text, string yes)
    {
        var window = new Window
        {
            Title = "Launchpad", Width = 440, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Foreground = Theme.Text, FontSize = 13,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/app.ico")),
        };
        Theme.DarkTitleBar(window);
        window.SetResourceReference(Control.BackgroundProperty, "Ground");

        var picture = new Image { Source = icon, Width = 44, Height = 44, Margin = new Thickness(0, 2, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        var words = new StackPanel();
        words.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        words.Children.Add(new TextBlock { Text = text, Foreground = Theme.TextDim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        var cancel = new Button { Content = "Cancel", Style = Theme.GhostButton, IsCancel = true };
        var ok = new Button { Content = yes, Style = Theme.PrimaryButton, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => window.DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        words.Children.Add(buttons);

        var body = new DockPanel();
        DockPanel.SetDock(picture, Dock.Left);
        body.Children.Add(picture);
        body.Children.Add(words);
        window.Content = new Border { Padding = new Thickness(22, 20, 22, 18), Child = body };
        window.Loaded += (_, _) => { cancel.Focus(); Theme.Say(words.Children[0], $"{title}. {text}"); };      // the answer that closes nothing
        return window;
    }
}
