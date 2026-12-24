using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using AnikiVisualPackCreator.Models;
using AnikiVisualPackCreator.Services;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using RadioButton = System.Windows.Controls.RadioButton;

namespace AnikiVisualPackCreator;

internal static class LoginVideoAdaptationDialog
{
    internal static (TimeSpan Start, TimeSpan Duration)? ChooseOptions(
        Window owner, string path, LoginPackMediaInfo video, TimeSpan duration, Style sliderStyle,
        (TimeSpan Start, TimeSpan Duration)? retryRange = null)
    {
        var title = Loc.Get("LoginAdaptTitle");
        var window = CreatorDialog.Create(owner, title, 720);
        var body = new StackPanel { Margin = new Thickness(22, 0, 22, 22) };
        body.Children.Add(new TextBlock
        {
            Text = Loc.Format("LoginAdaptIntro", Mp4InspectorService.FormatBytes(video.FileSizeBytes),
                Mp4InspectorService.FormatBytes(Mp4InspectorService.MaxFileSizeBytes)),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });

        var modes = new UniformGrid { Rows = 1, Columns = 2 };
        body.Children.Add(modes);

        RadioButton AddMode(string label, bool selected)
        {
            var radio = new RadioButton
            {
                Content = new TextBlock { Text = Loc.Get(label), TextWrapping = TextWrapping.Wrap },
                Style = (Style)window.FindResource("LoginAdaptChoice"),
                IsChecked = selected,
                Margin = new Thickness(modes.Children.Count == 0 ? 0 : 6, 0, 0, 0)
            };
            modes.Children.Add(radio);
            return radio;
        }

        var fullMode = AddMode("LoginAdaptFullMode", true);
        var trimMode = AddMode("LoginAdaptTrimMode", false);

        var trimPanel = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
        trimPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        trimPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        body.Children.Add(trimPanel);
        var videoPreview = new Grid { ClipToBounds = true };
        trimPanel.Children.Add(new Border
        {
            BorderThickness = new Thickness(1), BorderBrush = CreatorDialog.Paint("#FF434343"), CornerRadius = new CornerRadius(7),
            Background = CreatorDialog.Paint("#FF0E0E0E"), Padding = new Thickness(4), Child = videoPreview
        });
        var player = new MediaElement
        {
            LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual,
            IsMuted = true, ScrubbingEnabled = true, Stretch = Stretch.Uniform,
            Height = Math.Min(210, SystemParameters.WorkArea.Height * 0.24)
        };
        videoPreview.Children.Add(player);
        var previewError = new TextBlock
        {
            Text = Loc.Get("LoginAdaptSourcePreviewFailed"), TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed, Margin = new Thickness(12),
            Foreground = Brushes.White,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        videoPreview.Children.Add(previewError);
        var trimControls = new StackPanel
        {
            Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        Grid.SetColumn(trimControls, 1);
        trimPanel.Children.Add(trimControls);

        (Slider Slider, System.Windows.Controls.Label Label) AddEndpoint(string label, double value)
        {
            var slider = new Slider
            {
                Minimum = 0, Maximum = duration.TotalSeconds, Value = value,
                SmallChange = 0.1, LargeChange = 1, Style = sliderStyle, Margin = new Thickness(0, 0, 0, 10)
            };
            var caption = new System.Windows.Controls.Label { Content = Loc.Get(label), Target = slider };
            trimControls.Children.Add(caption);
            trimControls.Children.Add(slider);
            return (slider, caption);
        }

        var (startSlider, startLabel) = AddEndpoint("LoginAdaptStart", retryRange?.Start.TotalSeconds ?? 0);
        var (endSlider, endLabel) = AddEndpoint("LoginAdaptEnd",
            retryRange is { } range ? (range.Start + range.Duration).TotalSeconds : duration.TotalSeconds);
        var play = CreatorDialog.Action(Loc.Get("LoginAdaptPlayClip"));
        play.IsEnabled = false;
        play.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        trimControls.Children.Add(play);

        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
        var summaryCard = new Border
        {
            Child = summary,
            CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 12, 0, 0)
        };
        summaryCard.SetResourceReference(Border.BackgroundProperty, "FieldBrush");
        body.Children.Add(summaryCard);
        var audioNote = new TextBlock
        {
            Text = Loc.Get("LoginAdaptAudioNote"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        };
        audioNote.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
        body.Children.Add(audioNote);
        var encode = AddActions(window, body, "LoginAdaptContinue");

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
        var previewReady = false;
        var start = TimeSpan.Zero;
        var length = duration;

        void StopPreview()
        {
            timer.Stop();
            if (previewReady) player.Pause();
        }

        void Seek(double seconds)
        {
            StopPreview();
            if (previewReady)
                player.Position = TimeSpan.FromSeconds(Math.Min(seconds, Math.Max(0, duration.TotalSeconds - 0.05)));
        }

        void Refresh()
        {
            var trimming = trimMode.IsChecked == true;
            startLabel.Content = Loc.Format("LoginAdaptStart", FormatTime(startSlider.Value));
            endLabel.Content = Loc.Format("LoginAdaptEnd", FormatTime(endSlider.Value));
            start = trimming ? TimeSpan.FromSeconds(startSlider.Value) : TimeSpan.Zero;
            var end = trimming ? TimeSpan.FromSeconds(endSlider.Value) : duration;
            length = end - start;
            encode.IsEnabled = length > TimeSpan.Zero;
            play.IsEnabled = previewReady && encode.IsEnabled;
            summary.Text = encode.IsEnabled
                ? Loc.Format("LoginAdaptQualitySummary", FormatTime(length.TotalSeconds))
                : Loc.Get("LoginAdaptInvalidRange");
        }

        fullMode.Checked += (_, _) => { StopPreview(); trimPanel.Visibility = Visibility.Collapsed; Refresh(); };
        trimMode.Checked += (_, _) =>
        {
            trimPanel.Visibility = Visibility.Visible;
            if (player.Source is null)
            {
                player.Source = new Uri(path, UriKind.Absolute);
                player.Play();
            }
            Refresh();
        };
        startSlider.ValueChanged += (_, _) => { Seek(startSlider.Value); Refresh(); };
        endSlider.ValueChanged += (_, _) => { Seek(endSlider.Value); Refresh(); };
        player.MediaOpened += (_, _) => { previewReady = true; Seek(startSlider.Value); Refresh(); };
        player.MediaEnded += (_, _) => StopPreview();
        player.MediaFailed += (_, _) =>
        {
            previewReady = false;
            previewError.Visibility = Visibility.Visible;
            StopPreview();
            Refresh();
        };
        play.Click += (_, _) =>
        {
            player.Position = TimeSpan.FromSeconds(startSlider.Value);
            player.Play();
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            if (player.Position.TotalSeconds >= endSlider.Value) StopPreview();
        };

        Refresh();
        var scroll = new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        window.Content = CreatorDialog.Frame(window, title, scroll, draggable: true);
        window.Loaded += (_, _) =>
        {
            if (retryRange.HasValue)
            {
                trimMode.IsChecked = true;
                startSlider.Focus();
            }
            else fullMode.Focus();
        };
        try { return CreatorDialog.ShowModal(window) == true ? (start, length) : null; }
        finally { timer.Stop(); player.Close(); player.Source = null; }
    }

    private static string FormatTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        var format = time.TotalHours >= 1 ? @"h\:mm\:ss\.f" : @"m\:ss\.f";
        return time.ToString(format, CultureInfo.CurrentCulture);
    }

    internal static bool Review(Window owner, string path, long originalBytes)
    {
        var title = Loc.Get("LoginAdaptReview");
        var window = CreatorDialog.Create(owner, title, 720);
        var body = new StackPanel { Margin = new Thickness(22, 0, 22, 22) };
        var player = new MediaElement
        {
            LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual,
            IsMuted = true, Stretch = System.Windows.Media.Stretch.Uniform,
            Height = Math.Min(360, SystemParameters.WorkArea.Height * 0.43)
        };
        body.Children.Add(new Border { Background = System.Windows.Media.Brushes.Black, Child = player });
        var size = new TextBlock
        {
            Text = Loc.Format("LoginAdaptSizeResult", Mp4InspectorService.FormatBytes(originalBytes),
                Mp4InspectorService.FormatBytes(new FileInfo(path).Length)),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
        };
        body.Children.Add(size);

        var accept = AddActions(window, body, "LoginAdaptUseVideo");
        accept.IsEnabled = false;
        player.MediaOpened += (_, _) => accept.IsEnabled = true;
        player.MediaEnded += (_, _) => { player.Position = TimeSpan.Zero; player.Play(); };
        player.MediaFailed += (_, _) =>
        {
            accept.IsEnabled = false;
            size.Text = Loc.Get("LoginAdaptReviewFailed");
        };
        window.Content = CreatorDialog.Frame(window, title, body, draggable: true);
        window.ContentRendered += (_, _) =>
        {
            player.Source = new Uri(path, UriKind.Absolute);
            player.Play();
        };
        try { return CreatorDialog.ShowModal(window) == true; }
        finally { player.Close(); player.Source = null; }
    }

    private static System.Windows.Controls.Button AddActions(Window window, StackPanel body, string actionKey)
    {
        var buttons = new WrapPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        var cancel = CreatorDialog.Action(Loc.Get("ProcessingCancel"));
        cancel.IsCancel = true;
        var confirm = CreatorDialog.Action(Loc.Get(actionKey), "DialogPrimary");
        confirm.IsDefault = true;
        confirm.Margin = new Thickness(8, 0, 0, 0);
        confirm.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        body.Children.Add(buttons);
        return confirm;
    }
}
