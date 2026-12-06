using System.Windows;
using MiniMartPOS.Wpf.ViewModels;

namespace MiniMartPOS.Wpf.Windows;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
