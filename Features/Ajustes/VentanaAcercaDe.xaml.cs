using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace FocusPomodoro;

public partial class VentanaAcercaDe : Window
{
    public VentanaAcercaDe()
    {
        InitializeComponent();
        LoadApplicationInfo();
    }

    private void LoadApplicationInfo()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var productAttr = assembly.GetCustomAttribute<AssemblyProductAttribute>();
        var appName = !string.IsNullOrWhiteSpace(productAttr?.Product)
            ? productAttr.Product
            : assembly.GetName().Name ?? "Soldado";

        var version = assembly.GetName().Version;
        var versionText = version != null
            ? $"Versión {version.Major}.{version.Minor}.{version.Build}"
            : "Versión desconocida";

        AppNameText.Text = appName;
        AppVersionText.Text = versionText;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        try
        {
            DragMove();
        }
        catch
        {
        }
    }
}
