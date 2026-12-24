using System.Windows;
using System.Windows.Input;

namespace AnikiVisualPackCreator;

public sealed record PackChecklistEntry(string Label, bool Ready, string Error, Action Navigate) : ICommand
{
    bool ICommand.CanExecute(object? parameter) => !Ready;

    void ICommand.Execute(object? parameter)
    {
        if (!Ready) Navigate();
    }

    event EventHandler? ICommand.CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    internal static void FocusField(FrameworkElement? element)
    {
        element?.BringIntoView();
        element?.Focus();
    }
}
