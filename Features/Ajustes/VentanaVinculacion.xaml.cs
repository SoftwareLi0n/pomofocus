using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FocusPomodoro.Core.Services;

namespace FocusPomodoro.Features.Ajustes;

public partial class VentanaVinculacion : Window
{
    public VentanaVinculacion(double currentOpacity = 0.92)
    {
        InitializeComponent();
        ApplyOpacity(Math.Max(currentOpacity, 0.88));
        RefreshData();

        ServicioTiempoReal.Instance.EstadoConexionCambiado += OnConnectionStatusChanged;
        ServicioAliados.Instance.AliadosCambiados += OnAlliesChanged;
    }

    private void ApplyOpacity(double opacity)
    {
        var alpha = (byte)(Math.Clamp(opacity, 0.5, 1.0) * 255);
        MainBorder.Background = new SolidColorBrush(Color.FromArgb(alpha, 26, 26, 46));
    }

    private void RefreshData()
    {
        var code = ServicioTiempoReal.Instance.CodigoPC;
        LinkCodeTextBox.Text = string.IsNullOrWhiteSpace(code) ? "Cargando..." : code;
        UpdateConnectionStatus(ServicioTiempoReal.Instance.Conectado);
        RefreshAlliesList();
    }

    private void OnConnectionStatusChanged(bool isConnected)
    {
        Dispatcher.Invoke(() => UpdateConnectionStatus(isConnected));
    }

    private void OnAlliesChanged()
    {
        Dispatcher.Invoke(RefreshAlliesList);
    }

    private void UpdateConnectionStatus(bool isConnected)
    {
        if (isConnected)
        {
            ConnectionStatusText.Text = "● Conectado al servidor";
            ConnectionStatusText.Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        }
        else
        {
            ConnectionStatusText.Text = "○ Conectando al servidor...";
            ConnectionStatusText.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        }
    }

    private void RefreshAlliesList()
    {
        var allies = ServicioAliados.Instance.Aliados;
        AlliesHeaderText.Text = $"Supervisores vinculados ({allies.Count})";
        AlliesListPanel.Children.Clear();

        if (allies.Count == 0)
        {
            AlliesListPanel.Children.Add(new TextBlock
            {
                Text = "Ningún supervisor vinculado aún.",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(102, 102, 102)),
                FontStyle = FontStyles.Italic
            });
            return;
        }

        foreach (var ally in allies)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 2, 0, 2)
            };
            row.Children.Add(new TextBlock
            {
                Text = "●",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            row.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(ally.NombreMovil) ? "Dispositivo móvil" : ally.NombreMovil,
                FontSize = 12,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            });
            AlliesListPanel.Children.Add(row);
        }
    }

    private async void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        var code = ServicioTiempoReal.Instance.CodigoPC;
        if (string.IsNullOrWhiteSpace(code)) return;

        try
        {
            Clipboard.SetText(code);
            CopyBtn.Content = "¡Copiado!";
            CopyBtn.Background = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            await Task.Delay(1800);
            CopyBtn.Content = "Copiar";
            CopyBtn.Background = new SolidColorBrush(Color.FromRgb(63, 63, 90));
        }
        catch { }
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
        catch { }
    }

    protected override void OnClosed(EventArgs e)
    {
        ServicioTiempoReal.Instance.EstadoConexionCambiado -= OnConnectionStatusChanged;
        ServicioAliados.Instance.AliadosCambiados -= OnAlliesChanged;
        base.OnClosed(e);
    }
}
