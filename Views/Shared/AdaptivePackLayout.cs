using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AnikiVisualPackCreator;

internal static class AdaptivePackLayout
{
    internal static void Attach(UserControl owner, ScrollViewer scroll, FrameworkElement steps, FrameworkElement projectName,
        FrameworkElement exportPreview, Action<bool> updateEditor,
        params (Grid Workspace, FrameworkElement[] Panels)[] workspaces)
    {
        var compact = false;
        var stacked = workspaces.Select(workspace => new StackedWorkspace(workspace.Workspace, workspace.Panels)).ToArray();
        owner.SizeChanged += (_, e) =>
        {
            var nextCompact = e.NewSize.Width < 990 || e.NewSize.Height < 620;
            if (nextCompact == compact) return;
            compact = nextCompact;

            scroll.VerticalScrollBarVisibility = compact ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            foreach (var workspace in stacked) workspace.SetCompact(compact);

            Grid.SetRow(steps, compact ? 1 : 0);
            Grid.SetColumn(steps, compact ? 0 : 1);
            Grid.SetColumnSpan(steps, compact ? 3 : 1);
            steps.Margin = compact ? new Thickness(0, 6, 0, 0) : new Thickness(0);
            projectName.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            PlaceBelow(exportPreview, compact, 2);
            Grid.SetColumnSpan(((Grid)exportPreview.Parent).Children[0], compact ? 3 : 1);
            updateEditor(compact);
        };

        EnableScrollChaining(scroll);
    }

    internal static void EnableScrollChaining(ScrollViewer scroll)
    {
        // Let scrollable lists consume the wheel until they reach an edge.
        scroll.PreviewMouseWheel += (_, e) =>
        {
            if (scroll.VerticalScrollBarVisibility != ScrollBarVisibility.Auto ||
                scroll.ScrollableHeight <= 0 || e.OriginalSource is not Visual source) return;
            for (DependencyObject? element = source; element is not null && element != scroll;
                 element = VisualTreeHelper.GetParent(element))
            {
                if (element is not ScrollViewer inner) continue;
                if (e.Delta > 0 ? inner.VerticalOffset <= 0 : inner.VerticalOffset >= inner.ScrollableHeight)
                {
                    scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta);
                    e.Handled = true;
                }
                break;
            }
        };
    }

    internal static void PlaceBelow(FrameworkElement element, bool below, int wideColumn, int compactSpan = 3)
    {
        Grid.SetRow(element, below ? 1 : 0);
        Grid.SetColumn(element, below ? 0 : wideColumn);
        Grid.SetColumnSpan(element, below ? compactSpan : 1);
        element.Margin = below ? new Thickness(0, 10, 0, 0) : new Thickness(0);
    }

    internal sealed class StackedWorkspace(Grid workspace, FrameworkElement[] panels)
    {
        private ColumnDefinition[]? wideColumns;
        private readonly (int Column, Thickness Margin)[] widePanels =
            panels.Select(panel => (Grid.GetColumn(panel), panel.Margin)).ToArray();

        internal void SetCompact(bool compact)
        {
            foreach (var splitter in workspace.Children.OfType<GridSplitter>())
                splitter.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;

            if (compact)
            {
                wideColumns = workspace.ColumnDefinitions.ToArray();
                workspace.ColumnDefinitions.Clear();
                for (var index = 0; index < panels.Length; index++)
                {
                    var panel = panels[index];
                    workspace.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Grid.SetColumn(panel, 0);
                    Grid.SetRow(panel, index);
                    if (index > 0) panel.Margin = new Thickness(0, 12, 0, 0);
                }
            }
            else
            {
                workspace.RowDefinitions.Clear();
                foreach (var column in wideColumns!) workspace.ColumnDefinitions.Add(column);
                for (var index = 0; index < panels.Length; index++)
                {
                    Grid.SetRow(panels[index], 0);
                    Grid.SetColumn(panels[index], widePanels[index].Column);
                    panels[index].Margin = widePanels[index].Margin;
                }
            }
        }
    }
}
