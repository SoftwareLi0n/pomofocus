using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using FocusPomodoro.Core.Services;

namespace FocusPomodoro;

public partial class VentanaDescanso : Window
{
    private readonly DispatcherTimer _timer;
    private readonly int _breakDurationMinutes;
    private int _remainingSeconds;
    public int RemainingSeconds => _remainingSeconds;
    private bool _isRunning;
    private readonly Action? _onBreakComplete;
    private readonly Action<int>? _onEmergencyGranted;
    private DispatcherTimer? _emergencyPollTimer;
    private readonly bool _isDrastic;
    private readonly List<Window> _blockerWindows = new();
    private readonly bool _autoStart;
    private readonly ServicioEstadoDrastico _drasticStateService = new();
    private readonly ServicioBloqueoVentana _bloqueo = new();
    private int _saveTickCounter;
#pragma warning disable CS0414
    private bool _allowClose;
#pragma warning restore CS0414

    // Progress ring constants
    private const double ArcCanvasSize = 190;
    private const double ArcStrokeThickness = 7;
    private const double ArcRadius = (ArcCanvasSize - ArcStrokeThickness) / 2.0;
    private const double ArcCenterX = ArcCanvasSize / 2.0;
    private const double ArcCenterY = ArcCanvasSize / 2.0;

    public VentanaDescanso(int breakDurationMinutes, Action? onBreakComplete = null, bool isDrastic = false, int? remainingSeconds = null, bool autoStart = false, Action<int>? onEmergencyGranted = null)
    {
        InitializeComponent();

        _breakDurationMinutes = breakDurationMinutes;
        _remainingSeconds = remainingSeconds ?? breakDurationMinutes * 60;
        _onBreakComplete = onBreakComplete;
        _onEmergencyGranted = onEmergencyGranted;
        _isDrastic = isDrastic;
        _autoStart = autoStart;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += Timer_Tick;

        UpdateTimerDisplay();

        _bloqueo.Activar(this);

        if (_isDrastic)
        {
            var state = _drasticStateService.Load();
            if (state != null && state.IsInBreak)
            {
                _remainingSeconds = state.RemainingSeconds;
                UpdateTimerDisplay();
            }
        }

        if (_autoStart)
        {
            _timer.Start();
            _isRunning = true;
            SetButtonContent("⏸", "Pausar descanso");
            StatusText.Text = "Descanso en progreso...";
            TimerText.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom("#fbbf24")!;
        }

        if (_isDrastic)
        {
            SkipBreakBtn.Visibility = Visibility.Collapsed;
            StartBreakBtn.IsEnabled = false;
            StartBreakBtn.Opacity = 0.5;
        }

        ServicioTiempoReal.Instance.TiempoOtorgadoRecibido += OnTiempoOtorgadoSocket;
        ServicioTiempoReal.Instance.EstadoConexionCambiado += OnConnectionStatusChanged;
        UpdatePcCodeBadge();
        StartPollingForGrantedTime();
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

    private void OnTiempoOtorgadoSocket(int grantedMinutes)
    {
        _emergencyPollTimer?.Stop();
        StatusText.Text = $"¡Tiempo extra concedido! ({grantedMinutes} minutos)";
        StatusText.Foreground = Brushes.LightGreen;
        Task.Delay(1500).ContinueWith(_ =>
        {
            Dispatcher.Invoke(() =>
            {
                _allowClose = true;
                _bloqueo.PermitirCierre();
                _onEmergencyGranted?.Invoke(grantedMinutes);
                Close();
            });
        });
    }

    private void StartPollingForGrantedTime()
    {
        _emergencyPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _emergencyPollTimer.Tick += async (s, args) =>
        {
            var status = await SupervisionService.Instance.CheckEmergencyStatusAsync();
            if (status != null && status.Estado.Equals("aprobado", StringComparison.OrdinalIgnoreCase))
            {
                _emergencyPollTimer.Stop();
                int grantedMinutes = status.MinutosAprobados ?? 15;
                StatusText.Text = $"¡Tiempo extra concedido! ({grantedMinutes} minutos)";
                StatusText.Foreground = Brushes.LightGreen;
                await Task.Delay(2000);

                _allowClose = true;
                _bloqueo.PermitirCierre();
                _onEmergencyGranted?.Invoke(grantedMinutes);
                Close();
            }
        };
        _emergencyPollTimer.Start();
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_remainingSeconds > 0)
        {
            _remainingSeconds--;
            UpdateTimerDisplay();

            if (_isDrastic)
            {
                _saveTickCounter++;
                if (_saveTickCounter % 5 == 0)
                {
                    var state = _drasticStateService.Load();
                    if (state != null)
                    {
                        state.RemainingSeconds = _remainingSeconds;
                        state.IsInBreak = true;
                        _drasticStateService.Save(state);
                    }
                }
            }
        }
        else
        {
            CompleteBreak();
        }
    }

    private void UpdateTimerDisplay()
    {
        var minutes = _remainingSeconds / 60;
        var seconds = _remainingSeconds % 60;
        TimerText.Text = $"{minutes:D2}:{seconds:D2}";
        UpdateProgressArc();
    }

    private void UpdateProgressArc()
    {
        int totalSeconds = _breakDurationMinutes * 60;
        if (totalSeconds == 0)
        {
            ProgressArc.Data = null;
            return;
        }

        double progress = (double)_remainingSeconds / totalSeconds;
        if (progress <= 0)
        {
            ProgressArc.Data = null;
            return;
        }

        double angle = progress * 360.0;
        if (angle >= 360.0) angle = 359.99;

        double startRad = -Math.PI / 2.0;
        double endRad = startRad + angle * Math.PI / 180.0;

        double x1 = ArcCenterX + ArcRadius * Math.Cos(startRad);
        double y1 = ArcCenterY + ArcRadius * Math.Sin(startRad);
        double x2 = ArcCenterX + ArcRadius * Math.Cos(endRad);
        double y2 = ArcCenterY + ArcRadius * Math.Sin(endRad);

        var figure = new PathFigure
        {
            StartPoint = new Point(x1, y1),
            IsClosed = false
        };
        figure.Segments.Add(new ArcSegment
        {
            Point = new Point(x2, y2),
            Size = new Size(ArcRadius, ArcRadius),
            RotationAngle = 0.0,
            IsLargeArc = angle > 180.0,
            SweepDirection = SweepDirection.Clockwise,
            IsStroked = true
        });

        var pathGeometry = new PathGeometry();
        pathGeometry.Figures.Add(figure);
        ProgressArc.Data = pathGeometry;
    }

    private void CompleteBreak()
    {
        _timer.Stop();
        _isRunning = false;

        System.Media.SystemSounds.Asterisk.Play();

        StatusText.Text = "Descanso completado!";
        TimerText.Foreground = Brushes.Cyan;
        MotivationText.Text = "Excelente! Estas listo para continuar.";

        if (_isDrastic)
        {
            _allowClose = true;
            _bloqueo.PermitirCierre();
            _onBreakComplete?.Invoke();
            Close();
        }
        else
        {
            SetButtonContent("✓", "Continuar");
            StartBreakBtn.Click -= StartBreakBtn_Click;
            StartBreakBtn.Click += (s, e) =>
            {
                _allowClose = true;
                _bloqueo.PermitirCierre();
                _onBreakComplete?.Invoke();
                Close();
            };
        }
    }

    private void SetButtonContent(string icon, string text)
    {
        StartBreakBtn.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new TextBlock { Text = icon, Margin = new Thickness(0, 0, 10, 0), FontSize = 16 },
                new TextBlock { Text = text }
            }
        };
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift))
        {
            _allowClose = true;
            _bloqueo.PermitirCierre();
            _drasticStateService.Clear();
            MessageBox.Show("Modo Desarrollo: Bloqueo Drástico Desactivado", "Soldado", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        ServicioTiempoReal.Instance.TiempoOtorgadoRecibido -= OnTiempoOtorgadoSocket;
        ServicioTiempoReal.Instance.EstadoConexionCambiado -= OnConnectionStatusChanged;
        _emergencyPollTimer?.Stop();
        _bloqueo.Dispose();
        base.OnClosed(e);
    }

    private void StartBreakBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_isRunning)
        {
            _timer.Start();
            _isRunning = true;
            SetButtonContent("⏸", "Pausar descanso");
            StatusText.Text = "Descanso en progreso...";
            TimerText.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom("#fbbf24")!;
        }
        else
        {
            _timer.Stop();
            _isRunning = false;
            SetButtonContent("▶", "Reanudar descanso");
            StatusText.Text = "Descanso pausado";
            TimerText.Foreground = Brushes.Gray;
        }
    }

    private void SkipBreakBtn_Click(object sender, RoutedEventArgs e)
    {
        _allowClose = true;
        _bloqueo.PermitirCierre();
        _onBreakComplete?.Invoke();
        Close();
    }

    private void SettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        var settingsService = new ServicioAjustes();
        var currentOpacity = settingsService.Settings.Opacity;

        var settingsWindow = new VentanaAjustes(settingsService, (s) => { }, currentOpacity)
        {
            Owner = this,
            Topmost = true
        };

        _bloqueo.PauseFocusEnforcement = true;
        settingsWindow.ShowDialog();
        _bloqueo.PauseFocusEnforcement = false;
    }
}
