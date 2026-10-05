using System.Windows;
using FocusPomodoro.Core.Services;

namespace FocusPomodoro.Features.Ajustes;

public partial class VentanaSolicitudVinculacion : Window
{
    private readonly SolicitudVinculacionMensaje _solicitud;

    public VentanaSolicitudVinculacion(SolicitudVinculacionMensaje solicitud)
    {
        InitializeComponent();
        _solicitud = solicitud;
        NombreMovilTxt.Text = solicitud.nombreMovil;
    }

    private async void AceptarBtn_Click(object sender, RoutedEventArgs e)
    {
        AceptarBtn.IsEnabled = false;
        RechazarBtn.IsEnabled = false;
        await ServicioTiempoReal.Instance.EnviarRespuestaVinculacionAsync(_solicitud.movilId, _solicitud.nombreMovil, true);
        Close();
    }

    private async void RechazarBtn_Click(object sender, RoutedEventArgs e)
    {
        AceptarBtn.IsEnabled = false;
        RechazarBtn.IsEnabled = false;
        await ServicioTiempoReal.Instance.EnviarRespuestaVinculacionAsync(_solicitud.movilId, _solicitud.nombreMovil, false);
        Close();
    }
}
