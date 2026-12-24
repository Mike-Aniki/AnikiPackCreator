using AnikiVisualPackCreator.Models;
using System.Windows;
using System.Windows.Controls;
using CheckBox = System.Windows.Controls.CheckBox;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator;

internal static class VisualPackImageTargetsDialog
{
    internal static (VisualPackAssetState[] Targets, bool CopyCrop)? Choose(
        Window owner, VisualPackAssetState source, IEnumerable<VisualPackAssetState> candidates)
    {
        var title = Loc.Get("VisualApplyImageToViews");
        var window = CreatorDialog.Create(owner, title, 500);
        var body = new Grid { Margin = new Thickness(22, 0, 22, 22) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        body.Children.Add(new TextBlock
        {
            Text = Loc.Format("VisualApplyImageSource", source.DisplayName),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var views = new StackPanel();
        var scroll = new ScrollViewer
        {
            Content = views,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Min(380, SystemParameters.WorkArea.Height * 0.48)
        };
        Grid.SetRow(scroll, 1);
        body.Children.Add(scroll);

        var choices = new List<(VisualPackAssetState Asset, CheckBox Box)>();
        foreach (var asset in candidates)
        {
            var box = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = asset.IsReady ? Loc.Format("VisualApplyImageFilledView", asset.DisplayName) : asset.DisplayName,
                    TextWrapping = TextWrapping.Wrap
                },
                Foreground = window.Foreground,
                Margin = new Thickness(0, 3, 10, 3)
            };
            views.Children.Add(box);
            choices.Add((asset, box));
        }

        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        Grid.SetRow(footer, 2);
        body.Children.Add(footer);
        var crop = new CheckBox
        {
            Content = new TextBlock { Text = Loc.Get("VisualApplyImageCopyCrop"), TextWrapping = TextWrapping.Wrap },
            Foreground = window.Foreground
        };
        footer.Children.Add(crop);
        var warning = new TextBlock
        {
            Text = Loc.Get("VisualApplyImageReplaceWarning"),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 8, 0, 0)
        };
        warning.SetResourceReference(TextBlock.ForegroundProperty, "WarningTextBrush");
        footer.Children.Add(warning);
        var actions = new WrapPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        footer.Children.Add(actions);
        var cancel = CreatorDialog.Action(Loc.Get("ProcessingCancel"));
        cancel.IsCancel = true;
        var apply = CreatorDialog.Action(Loc.Get("ColorStudioApply"), "DialogPrimary");
        apply.IsDefault = true;
        apply.IsEnabled = false;
        apply.Margin = new Thickness(8, 0, 0, 0);
        apply.Click += (_, _) => window.DialogResult = true;
        actions.Children.Add(cancel);
        actions.Children.Add(apply);

        void UpdateSelection(object sender, RoutedEventArgs args)
        {
            apply.IsEnabled = choices.Any(choice => choice.Box.IsChecked == true);
            warning.Visibility = choices.Any(choice => choice.Box.IsChecked == true && choice.Asset.IsReady)
                ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var (_, box) in choices)
        {
            box.Checked += UpdateSelection;
            box.Unchecked += UpdateSelection;
        }

        window.Content = CreatorDialog.Frame(window, title, body);
        window.Loaded += (_, _) => choices.FirstOrDefault().Box?.Focus();
        if (CreatorDialog.ShowModal(window) != true) return null;

        return (choices.Where(choice => choice.Box.IsChecked == true).Select(choice => choice.Asset).ToArray(),
            crop.IsChecked == true);
    }
}
