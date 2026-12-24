using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Automation;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
using ScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility;
using TextBox = System.Windows.Controls.TextBox;
using PathShape = System.Windows.Shapes.Path;

namespace AnikiVisualPackCreator;

internal static class CreatorDialog
{
    internal static Brush Paint(string hex) => (Brush)new System.Windows.Media.BrushConverter().ConvertFromString(hex)!;

    internal static Button Action(string caption, string style = "DialogSecondary") => new()
    {
        Content = caption,
        Style = (Style)Application.Current.FindResource(style)
    };

    internal static Window Create(Window? owner, string title, double width = 520)
    {
        var window = new Window
        {
            Title = title,
            Width = Math.Min(width, Math.Max(280, SystemParameters.WorkArea.Width - 40)),
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 40),
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            ResizeMode = ResizeMode.NoResize,
            Background = Brushes.Transparent,
            FontFamily = AnikiVisualPackCreator.Infrastructure.UiFont.Family,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "TextBrush");
        if (owner is { IsVisible: true })
        {
            window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        return window;
    }

    internal static PathShape Icon(string data, Brush color, double size = 22) => new()
    {
        Data = Geometry.Parse(data), Stroke = color, StrokeThickness = 1.8,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.Uniform,
        Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    internal static Border Frame(Window window, string heading, UIElement body, string kind = "info", bool draggable = false)
    {
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var header = new Grid { Margin = new Thickness(22, 18, 14, 14) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var (glyph, ink, fill) = kind switch
        {
            "warning" => ("M12,2 L22,21 H2 Z M12,9 V14 M12,17 V18", "WarningTextBrush", "WarningSurfaceBrush"),
            "error" => ("M12,2 A10,10 0 1 1 11.99,2 M12,7 V13 M12,16 V17", "DangerTextBrush", "DangerSurfaceBrush"),
            "success" => ("M3,12 L9,18 L21,5", "SuccessTextBrush", "SuccessSurfaceBrush"),
            _ => ("M12,2 A10,10 0 1 1 11.99,2 M12,10 V17 M12,6 V7", "AccentBrush", "SelectedSurfaceBrush")
        };
        var badgeIcon = Icon(glyph, Brushes.Transparent);
        badgeIcon.SetResourceReference(PathShape.StrokeProperty, ink);
        var badge = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Child = badgeIcon };
        badge.SetResourceReference(Border.BackgroundProperty, fill);
        header.Children.Add(badge);
        var title = new TextBlock { Text = heading, FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12,0,10,0) };
        Grid.SetColumn(title, 1); header.Children.Add(title);
        var close = Action("", "DialogClose");
        var closeIcon = Icon("M5,5 L19,19 M19,5 L5,19", Brushes.Transparent, 13);
        closeIcon.SetResourceReference(PathShape.StrokeProperty, "MutedTextBrush");
        close.Content = closeIcon;
        AutomationProperties.SetName(close, Loc.Get("ProcessingClose"));
        close.Click += (_, _) => window.Close();
        Grid.SetColumn(close, 2); header.Children.Add(close);
        if (draggable)
        {
            header.Background = Brushes.Transparent;
            header.MouseLeftButtonDown += (_, e) =>
            {
                if (close.IsMouseOver || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
                    return;
                e.Handled = true;
                window.DragMove();
            };
        }
        layout.Children.Add(header);
        Grid.SetRow(body, 1); layout.Children.Add(body);
        var frame = new Border
        {
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = layout
        };
        frame.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        return frame;
    }

    internal static bool? ShowModal(Window window)
    {
        AdornerLayer? layer = null;
        Adorner? shade = null;
        try
        {
            if (window.Owner?.Content is UIElement content)
            {
                layer = AdornerLayer.GetAdornerLayer(content);
                if (layer is not null)
                {
                    shade = new DimAdorner(content) { IsHitTestVisible = false };
                    layer.Add(shade);
                }
            }
            return window.ShowDialog();
        }
        finally
        {
            if (layer is not null && shade is not null) layer.Remove(shade);
        }
    }

    internal static void ShowCommunityPreviewCreated(Window owner) =>
        Show(owner, Loc.Get("CommunityPreviewCreated"), Loc.Get("CommunityPreviewTitle"),
            MessageBoxButton.OK, MessageBoxImage.Information);

    internal static MessageBoxResult Show(Window? owner, string message, string title,
        MessageBoxButton buttons, MessageBoxImage image)
    {
        var kind = image == MessageBoxImage.Error ? "error" : image == MessageBoxImage.Warning ? "warning" :
            title == Loc.Get("RestoreSuccessTitle") || title == Loc.Get("CommunityShareReadyTitle") ? "success" : "info";
        var discard = buttons == MessageBoxButton.YesNo && title == Loc.Get("UnsavedChangesTitle");
        var reset = buttons == MessageBoxButton.YesNo && title == Loc.Get("DialogResetPaletteTitle");
        var result = buttons == MessageBoxButton.OK ? MessageBoxResult.OK :
            buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.Cancel;
        var window = Create(owner, title, 540);
        var body = new Grid { Margin = new Thickness(22, 0, 22, 22) };
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // Texte sélectionnable pour les détails d'erreur.
        var messageBox = new TextBox
        {
            Text = message, IsReadOnly = true, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, FontSize = 14,
            Padding = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Min(420, Math.Max(100, SystemParameters.WorkArea.Height - 230))
        };
        messageBox.SetResourceReference(TextBox.ForegroundProperty, "MutedTextBrush");
        body.Children.Add(messageBox);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,20,0,0) };
        Grid.SetRow(actions,1); body.Children.Add(actions);
        Button Add(string text, MessageBoxResult value, string style, bool defaultAction = false, bool cancelAction = false)
        {
            var button = Action(text, style);
            button.Margin = new Thickness(6,4,0,0);
            button.IsDefault = defaultAction;
            if (cancelAction) window.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                result = value;
                window.Close();
            };
            button.Click += (_, _) => { result = value; window.Close(); };
            actions.Children.Add(button);
            return button;
        }
        Button focus;
        if (buttons == MessageBoxButton.OK)
            focus = Add(Loc.Get("ProcessingClose"), MessageBoxResult.OK, "DialogPrimary", true, true);
        else if (buttons == MessageBoxButton.OKCancel)
        {
            focus = Add(Loc.Get("ProcessingCancel"), MessageBoxResult.Cancel, "DialogSecondary", true, true);
            Add(Loc.Get("DialogContinue"), MessageBoxResult.OK, "DialogPrimary");
        }
        else if (buttons == MessageBoxButton.YesNo)
        {
            focus = Add(Loc.Get(discard || reset ? "ProcessingCancel" : "DialogNo"), MessageBoxResult.No, "DialogSecondary", true, true);
            Add(Loc.Get(discard ? "DialogDiscard" : reset ? "DialogReset" : "DialogYes"), MessageBoxResult.Yes, discard || reset ? "DialogDanger" : "DialogPrimary");
        }
        else
        {
            focus = Add(Loc.Get("ProcessingCancel"), MessageBoxResult.Cancel, "DialogSecondary", true, true);
            Add(Loc.Get("DialogNo"), MessageBoxResult.No, "DialogSecondary");
            Add(Loc.Get("DialogYes"), MessageBoxResult.Yes, "DialogPrimary");
        }
        window.Content = Frame(window, title, body, kind);
        window.Loaded += (_, _) => focus.Focus();
        ShowModal(window);
        return result;
    }

    private sealed class DimAdorner(UIElement element) : Adorner(element)
    {
        protected override void OnRender(DrawingContext drawingContext)
        {
            drawingContext.DrawRectangle(Paint("#800C0C0C"), null, new Rect(AdornedElement.RenderSize));
        }
    }
}
