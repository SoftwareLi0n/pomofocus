using System;
using System.Windows;
using System.Windows.Media;
using FocusPomodoro.Core.Services;

namespace FocusPomodoro.Features.Bloqueo;

/// <summary>
/// Ventana de bloqueo para fuera de horario de trabajo.
/// Usa ServicioBloqueoVentana para prevenir que el usuario la cierre.
/// </summary>
public partial class VentanaBloqueo : Window
{
    private readonly ServicioBloqueoVentana _bloqueo = new();

    public VentanaBloqueo(TimeSpan workStartTime)
    {
        InitializeComponent();

        SubtitleText.Text = $"Vuelve a las {workStartTime:hh\\:mm}";
        UpdatePcCodeBadge();
        ServicioTiempoReal.Instance.EstadoConexionCambiado += OnConnectionStatusChanged;

        Loaded += (_, _) => _bloqueo.Activar(this);
    }

    private void OnConnectionStatusChanged(bool isConnected)
    {
        Dispatcher.Invoke(UpdatePcCodeBadge);
    }

    private void UpdatePcCodeBadge()
    {
        var code = ServicioTiempoReal.Instance.CodigoPC;
        PcCodeText.Text = string.IsNullOrWhiteSpace(code) ? "---" : code;
        ConnectionDot.Fill = ServicioTiempoReal.Instance.Conectado
            ? new SolidColorBrush(Color.FromRgb(16, 185, 129))
            : new SolidColorBrush(Color.FromRgb(245, 158, 11));
    }

    /// <summary>
    /// Cierra la ventana de forma legítima (cuando vuelve el horario laboral).
    /// </summary>
    public void CerrarLegitimamente()
    {
        _bloqueo.PermitirCierre();
        _bloqueo.Dispose();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        ServicioTiempoReal.Instance.EstadoConexionCambiado -= OnConnectionStatusChanged;
        _bloqueo.Dispose();
        base.OnClosed(e);
    }
}
