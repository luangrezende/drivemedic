using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Overtune.Desktop.ViewModels;

namespace Overtune.Desktop.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;
    private IInputElement? _focusBeforeDialog;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Watch(DataContext as MainViewModel);
    }

    private void Watch(MainViewModel? vm)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
        }
        _vm = vm;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelChanged;
        }
    }

    /// <summary>
    /// The dialog takes the keyboard when it opens (Cancel first, the safe choice) and gives it back to where it was
    /// when it closes, so keyboard and screen reader users never land behind the scrim.
    /// </summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsConfirmOpen) || _vm is null)
        {
            return;
        }
        if (_vm.IsConfirmOpen)
        {
            _focusBeforeDialog = FocusManager?.GetFocusedElement();
            Dispatcher.UIThread.Post(() => ConfirmCancel.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
        else
        {
            var back = _focusBeforeDialog;
            _focusBeforeDialog = null;
            Dispatcher.UIThread.Post(() => back?.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
    }
}
