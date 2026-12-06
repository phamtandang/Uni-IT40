using Avalonia.Controls;
using MiniMartPOS.Desktop.ViewModels;

namespace MiniMartPOS.Desktop.Windows;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainViewModel vm) : this()
    {
        DataContext = vm;
    }
}
