using System.Windows;
using MiniMartPOS.Presentation.ViewModels;

namespace MiniMartPOS.Wpf.Windows;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
