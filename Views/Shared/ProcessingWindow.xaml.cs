using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator;

public partial class ProcessingWindow : Window
{
    [ThreadStatic]
    private static CancellationToken currentCancellation;
    [ThreadStatic]
    private static Action<string>? currentReport;
    [ThreadStatic]
    private static Action<double?, string?>? currentProgress;
    private readonly CancellationTokenSource cancellation = new();
    private bool finished;
    private bool canCancel;
    private string? outputPath;

    public ProcessingWindow()
    {
        InitializeComponent();
        MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 40);
        Width = Math.Min(540, Math.Max(280, SystemParameters.WorkArea.Width - 40));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (finished) Close();
            else RequestCancellation();
        };
    }

    internal static CancellationToken CurrentCancellation => currentCancellation;
    internal static void CheckCancellation() => currentCancellation.ThrowIfCancellationRequested();

    internal static void ReportItem(Action<string> report, string name, int step, int total)
    {
        report(Loc.Format("ProcessingItem", name, step, total));
        var completed = Math.Max(0, step - 1);
        currentProgress?.Invoke(total > 0 ? completed / (double)total : null,
            total > 0 ? Loc.Format("DialogProgressCompleted", completed, total) : null);
    }

    internal static void ReportFinalizing()
    {
        CheckCancellation();
        currentReport?.Invoke(Loc.Get("ProcessingFinalizing"));
        currentProgress?.Invoke(null, null);
    }

    internal static void ReportTimedProgress(double? progress, TimeSpan elapsed, TimeSpan? remaining, string? detail = null)
    {
        var caption = remaining is { } time
            ? Loc.Format("ProcessingTimeRemaining", FormatTime(elapsed), FormatTime(time))
            : Loc.Format("ProcessingEstimatingTime", FormatTime(elapsed));
        currentProgress?.Invoke(progress, detail is null ? caption : $"{caption}\n{detail}");
    }

    private static string FormatTime(TimeSpan time) =>
        time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.CurrentCulture);

    internal static void Run(Window owner, string title, Action<Action<string>> work,
        bool allowCancel = false)
    {
        Run<object?>(owner, title, report => { work(report); return null; }, allowCancel);
    }

    internal static T Run<T>(Window owner, string title, Func<Action<string>, T> work,
        bool allowCancel = false)
    {
        var window = new ProcessingWindow
        {
            Owner = owner,
            canCancel = allowCancel
        };
        window.Title = Loc.Get("ProcessingTitle");
        window.HeadingText.Text = title;
        window.DetailText.Text = Loc.Get("ProcessingHint");
        window.ActionButton.Visibility = allowCancel ? Visibility.Visible : Visibility.Collapsed;
        window.CloseButton.Visibility = allowCancel ? Visibility.Visible : Visibility.Collapsed;
        var token = window.cancellation.Token;
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        var started = false;

        void Report(string message)
        {
            token.ThrowIfCancellationRequested();
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!window.finished && !token.IsCancellationRequested)
                    window.DetailText.Text = message;
            }));
        }

        window.ContentRendered += async (_, _) =>
        {
            if (started) return;
            started = true;
            // STA : rendu WPF et export sans bloquer l'interface.
            var thread = new Thread(() =>
            {
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = uiCulture;
                currentCancellation = token;
                currentReport = Report;
                currentProgress = (fraction, caption) => window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (window.finished || token.IsCancellationRequested) return;
                    window.WorkProgress.IsIndeterminate = !fraction.HasValue;
                    window.ProgressText.Visibility = caption is null ? Visibility.Collapsed : Visibility.Visible;
                    window.ProgressText.Text = caption ?? string.Empty;
                    if (fraction is not { } value) return;
                    window.WorkProgress.Maximum = 1;
                    window.WorkProgress.Value = Math.Clamp(value, 0, 1);
                }));
                try
                {
                    CheckCancellation();
                    result.TrySetResult(work(Report));
                }
                catch (Exception exception)
                {
                    result.TrySetException(exception);
                }
                finally
                {
                    currentCancellation = default;
                    currentReport = null;
                    currentProgress = null;
                }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            try
            {
                thread.Start();
                await result.Task;
            }
            catch (Exception exception) { result.TrySetException(exception); }
            finally
            {
                window.finished = true;
                window.Close();
            }
        };

        try
        {
            CreatorDialog.ShowModal(window);
            return result.Task.GetAwaiter().GetResult();
        }
        finally { window.cancellation.Dispose(); }
    }

    internal static void ShowExportCompleted(Window owner, string path)
    {
        Services.RecentPackExports.Remember(path);
        var window = new ProcessingWindow { Owner = owner, finished = true, outputPath = path };
        window.Title = Loc.Get("ProcessingExported");
        window.HeadingText.Text = window.Title;
        window.DetailText.Text = Loc.Get("DialogExportReady");
        window.OutputName.Text = Path.GetFileName(path);
        window.OutputDirectory.Text = Path.GetDirectoryName(path) ?? path;
        window.OutputCard.Visibility = Visibility.Visible;
        window.IconBadge.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "SuccessSurfaceBrush");
        window.HeaderIcon.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "SuccessTextBrush");
        window.HeaderIcon.Data = Geometry.Parse("M3,12 L9,18 L21,5");
        window.WorkProgress.Visibility = Visibility.Collapsed;
        window.FolderButton.Visibility = Visibility.Visible;
        window.ActionButton.Content = Loc.Get("ProcessingClose");
        window.FolderButton.IsDefault = true;
        window.Loaded += (_, _) => window.FolderButton.Focus();
        try { CreatorDialog.ShowModal(window); }
        finally { window.cancellation.Dispose(); }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!finished)
        {
            e.Cancel = true;
            RequestCancellation();
        }
        base.OnClosing(e);
    }

    private void RequestCancellation()
    {
        if (!canCancel || cancellation.IsCancellationRequested) return;
        ActionButton.IsEnabled = false;
        CloseButton.IsEnabled = false;
        WorkProgress.IsIndeterminate = true;
        ProgressText.Visibility = Visibility.Collapsed;
        DetailText.Text = Loc.Get("ProcessingCancelling");
        cancellation.Cancel();
    }

    private void ActionClick(object sender, RoutedEventArgs e)
    {
        if (finished) Close();
        else RequestCancellation();
    }

    private void OpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(outputPath)) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe")
            {
                UseShellExecute = true,
                Arguments = $"/select,\"{outputPath}\""
            });
        }
        catch (Exception exception)
        {
            CreatorDialog.Show(this, exception.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
