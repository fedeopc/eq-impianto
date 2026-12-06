using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using EqImpianto.Services;
using EqImpianto.ViewModels;

namespace EqImpianto;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();

        _vm = new MainViewModel();
        DataContext = _vm;
        RestorePlacement();

        _vm.PropertyChanged += OnViewModelPropertyChanged;
        SourceInitialized += (_, _) => TitleBar.Apply(this, _vm.IsDark);
        Loaded += (_, _) => _vm.Initialize();
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // I grafici leggono i colori del tema quando si disegnano: al cambio tema li ridisegniamo
        if (e.PropertyName == nameof(MainViewModel.IsDark))
        {
            Chart.InvalidateVisual();
            AlignChart.InvalidateVisual();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _vm.SaveProjectCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void RestorePlacement()
    {
        var s = _vm.Settings;
        Width = Math.Max(MinWidth, s.WindowWidth);
        Height = Math.Max(MinHeight, s.WindowHeight);
        if (double.IsFinite(s.WindowLeft) && double.IsFinite(s.WindowTop) &&
            s.WindowLeft > SystemParameters.VirtualScreenLeft - 50 &&
            s.WindowTop > SystemParameters.VirtualScreenTop - 50 &&
            s.WindowLeft < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            s.WindowTop < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = s.WindowLeft;
            Top = s.WindowTop;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        if (s.Maximized) WindowState = WindowState.Maximized;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        var s = _vm.Settings;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        s.WindowLeft = r.Left;
        s.WindowTop = r.Top;
        s.WindowWidth = r.Width;
        s.WindowHeight = r.Height;
        s.Maximized = WindowState == WindowState.Maximized;
        _vm.Dispose();
    }
}
