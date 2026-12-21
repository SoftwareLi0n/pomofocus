using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using FocusPomodoro.Core.Config;
using SocketIOClient;

namespace FocusPomodoro.Core.Services;

public class EstadoPCTransmitido
{
    public string codigoPC { get; set; } = string.Empty;
    public string nombreDispositivo { get; set; } = string.Empty;
    public bool enLinea { get; set; } = true;
    public string modo { get; set; } = "inactivo";
    public int segundosRestantes { get; set; }
    public int duracionTotalSegundos { get; set; }
    public string ultimaActualizacion { get; set; } = string.Empty;
}

public class SolicitudVinculacionMensaje
{
    public string codigoPC { get; set; } = string.Empty;
    public string movilId { get; set; } = string.Empty;
    public string nombreMovil { get; set; } = string.Empty;
}

public class OtorgarTiempoMensaje
{
    public string codigoPC { get; set; } = string.Empty;
    public string movilId { get; set; } = string.Empty;
    public string token { get; set; } = string.Empty;
    public int minutos { get; set; }
}

public class UrlsActualizadasMensaje
{
    public string codigoPC { get; set; } = string.Empty;
    public List<string> dominios { get; set; } = new();
}

public class ServicioTiempoReal
{
    private static readonly ServicioTiempoReal _instance = new ServicioTiempoReal();
    public static ServicioTiempoReal Instance => _instance;

    private SocketIOClient.SocketIO? _client;
    private readonly string _storagePath;
    
    public string CodigoPC { get; private set; } = string.Empty;
    public string NombreDispositivo { get; private set; } = Environment.MachineName;
    public string VersionApp { get; } = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.3";
    public bool Conectado => _client?.Connected ?? false;

    public event Action<int>? TiempoOtorgadoRecibido;
    public event Action<SolicitudVinculacionMensaje>? SolicitudVinculacionRecibida;
    public event Action<bool>? EstadoConexionCambiado;
    public event Action<List<string>>? UrlsBloqueadasRecibidas;

    public ServicioTiempoReal()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FocusPomodoro");
        if (!Directory.Exists(appData))
        {
            Directory.CreateDirectory(appData);
        }
        _storagePath = Path.Combine(appData, "codigo_pc.json");
        _logPath = Path.Combine(appData, "socket.log");
        CargarOCrearCodigoPC();
    }

    private readonly string _logPath;
    private readonly object _logLock = new();

    public void Log(string mensaje)
    {
        try
        {
            lock (_logLock)
            {
                File.AppendAllText(_logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {mensaje}{Environment.NewLine}");
            }
        }
        catch { }
    }

    private void CargarOCrearCodigoPC()
    {
        try
        {
            if (File.Exists(_storagePath))
            {
                var json = File.ReadAllText(_storagePath);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("CodigoPC", out var prop))
                {
                    var codigo = prop.GetString();
                    if (!string.IsNullOrWhiteSpace(codigo))
                    {
                        CodigoPC = codigo.ToUpperInvariant();
                        return;
                    }
                }
            }
        }
        catch { }

        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var randomBytes = new byte[8];
        RandomNumberGenerator.Fill(randomBytes);
        var sb = new System.Text.StringBuilder(8);
        for (int i = 0; i < 8; i++)
        {
            sb.Append(chars[randomBytes[i] % chars.Length]);
        }
        CodigoPC = sb.ToString();

        try
        {
            var json = JsonSerializer.Serialize(new { CodigoPC });
            File.WriteAllText(_storagePath, json);
        }
        catch { }
    }

    public async Task IniciarAsync()
    {
        if (_client != null) return;

        try
        {
            _client = new SocketIOClient.SocketIO(new Uri(ApiConfig.ServerUrl), new SocketIOOptions
            {
                Path = ApiConfig.SocketPath,
                Reconnection = true,
                ReconnectionAttempts = int.MaxValue
            });

            _client.OnConnected += async (sender, e) =>
            {
                Log("SocketIO Conectado. Emitiendo pc:registrar...");
                Application.Current?.Dispatcher?.BeginInvoke(() => EstadoConexionCambiado?.Invoke(true));
                await RegistrarPCAsync();
            };

            _client.OnDisconnected += (sender, e) =>
            {
                Log($"SocketIO Desconectado: {e}");
                Application.Current?.Dispatcher?.BeginInvoke(() => EstadoConexionCambiado?.Invoke(false));
            };

            _client.OnError += (sender, e) =>
            {
                Log($"SocketIO Error: {e}");
            };

            _client.On("pc:solicitud-vinculacion", async response =>
            {
                Log("Evento pc:solicitud-vinculacion recibido.");
                try
                {
                    var data = response.GetValue<SolicitudVinculacionMensaje>(0);
                    if (data != null)
                    {
                        Log($"Datos parseados: movilId={data.movilId}, nombre={data.nombreMovil}");
                        Application.Current?.Dispatcher?.Invoke(() =>
                        {
                            Log("Invocando evento SolicitudVinculacionRecibida...");
                            SolicitudVinculacionRecibida?.Invoke(data);
                        });
                    }
                    else
                    {
                        Log("Los datos parseados son null.");
                    }
                }
                catch (Exception ex)
                {
                    Log($"[Error] al procesar solicitud vinculacion: {ex.Message}\n{ex.StackTrace}");
                    Console.WriteLine($"[ServicioTiempoReal] Error al procesar solicitud vinculacion: {ex.Message}");
                }
                await Task.CompletedTask;
            });

            _client.On("pc:recibir-tiempo", async response =>
            {
                try
                {
                    var data = response.GetValue<OtorgarTiempoMensaje>(0);
                    if (data == null) return;

                    bool valido = ServicioAliados.Instance.ValidarToken(data.movilId, data.token);
                    if (valido && data.minutos > 0)
                    {
                        await _client.EmitAsync("pc:resultado-tiempo", new object[]
                        {
                            new
                            {
                                codigoPC = CodigoPC,
                                movilId = data.movilId,
                                exito = true,
                                mensaje = "Tiempo otorgado exitosamente",
                                minutosOtorgados = data.minutos
                            }
                        });

                        Application.Current?.Dispatcher?.Invoke(() =>
                        {
                            TiempoOtorgadoRecibido?.Invoke(data.minutos);
                        });
                    }
                    else
                    {
                        await _client.EmitAsync("pc:resultado-tiempo", new object[]
                        {
                            new
                            {
                                codigoPC = CodigoPC,
                                movilId = data.movilId,
                                exito = false,
                                mensaje = "Token de aliado inválido o no autorizado",
                                minutosOtorgados = 0
                            }
                        });
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ServicioTiempoReal] Error al procesar recepcion de tiempo: {ex.Message}");
                }
            });

            _client.On("pc:urls-actualizadas", async response =>
            {
                try
                {
                    var data = response.GetValue<UrlsActualizadasMensaje>(0);
                    if (data != null && data.dominios != null)
                    {
                        Log($"Evento pc:urls-actualizadas recibido ({data.dominios.Count} dominios).");
                        Application.Current?.Dispatcher?.Invoke(() =>
                        {
                            UrlsBloqueadasRecibidas?.Invoke(data.dominios);
                        });
                    }
                }
                catch (Exception ex)
                {
                    Log($"[Error] al procesar pc:urls-actualizadas: {ex.Message}");
                }
                await Task.CompletedTask;
            });

            await _client.ConnectAsync();
            IniciarWatchdogConexion();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ServicioTiempoReal] Error al conectar socket: {ex.Message}");
            IniciarWatchdogConexion();
        }
    }

    public async Task RegistrarPCAsync()
    {
        if (_client == null || !_client.Connected) return;

        try
        {
            Log($"Emitiendo pc:registrar -> Code: {CodigoPC}, Device: {NombreDispositivo}...");
            await _client.EmitAsync("pc:registrar", new object[]
            {
                new
                {
                    codigoPC = CodigoPC,
                    nombreDispositivo = NombreDispositivo,
                    versionApp = VersionApp
                }
            });
        }
        catch (Exception ex)
        {
            Log($"Error al register PC: {ex.Message}");
        }
    }

    private bool _watchdogIniciado = false;
    private readonly object _watchdogLock = new();

    private void IniciarWatchdogConexion()
    {
        lock (_watchdogLock)
        {
            if (_watchdogIniciado) return;
            _watchdogIniciado = true;
        }

        try
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged += (sender, e) =>
            {
                if (e.Mode == Microsoft.Win32.PowerModes.Resume)
                {
                    Log("Sistema reanudado de suspensión. Verificando connection socket...");
                    Task.Run(async () =>
                    {
                        await Task.Delay(3000); // Wait a que la red se estabilice
                        await ReconectarAsync();
                    });
                }
            };
        }
        catch { }

        Task.Run(async () =>
        {
            int contadorCiclos = 0;
            while (true)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(20));
                    contadorCiclos++;

                    if (_client == null || !_client.Connected)
                    {
                        Log("Watchdog connection: Socket desconectado. Intentando reconnect...");
                        await ReconectarAsync();
                    }
                    else if (contadorCiclos % 2 == 0) // Cada 40 segundos
                    {
                        // Mantener el socket vivo en nginx/NAT y fresco en el server
                        await RegistrarPCAsync();
                    }
                }
                catch (Exception ex)
                {
                    Log($"Error en ciclo de watchdog connection: {ex.Message}");
                }
            }
        });
    }

    public async Task ReconectarAsync()
    {
        try
        {
            if (_client != null)
            {
                try
                {
                    if (!_client.Connected)
                    {
                        await _client.ConnectAsync();
                    }
                }
                catch (Exception ex)
                {
                    Log($"Fallo al llamar ConnectAsync: {ex.Message}. Reinicializando cliente socket...");
                    try
                    {
                        await _client.DisconnectAsync();
                        _client.Dispose();
                    }
                    catch { }
                    _client = null;
                    await IniciarAsync();
                }
            }
            else
            {
                await IniciarAsync();
            }
        }
        catch (Exception ex)
        {
            Log($"Error general en ReconectarAsync: {ex.Message}");
        }
    }

    public async Task EnviarRespuestaVinculacionAsync(string movilId, string nombreMovil, bool aceptado)
    {
        if (_client == null || !_client.Connected) return;

        string token = string.Empty;
        if (aceptado)
        {
            token = Guid.NewGuid().ToString("N");
            ServicioAliados.Instance.AgregarOActualizarAliado(movilId, nombreMovil, token);
        }

        await _client.EmitAsync("pc:responder-vinculacion", new object[]
        {
            new
            {
                codigoPC = CodigoPC,
                movilId = movilId,
                aceptado = aceptado,
                token = token
            }
        });
    }

    public async Task EmitirEstadoAsync(string modo, int segundosRestantes, int duracionTotalSegundos)
    {
        if (_client == null || !_client.Connected) return;

        try
        {
            await _client.EmitAsync("pc:estado", new object[]
            {
                new EstadoPCTransmitido
                {
                    codigoPC = CodigoPC,
                    nombreDispositivo = NombreDispositivo,
                    enLinea = true,
                    modo = modo,
                    segundosRestantes = segundosRestantes,
                    duracionTotalSegundos = duracionTotalSegundos,
                    ultimaActualizacion = DateTime.UtcNow.ToString("o")
                }
            });
        }
        catch { }
    }
}
