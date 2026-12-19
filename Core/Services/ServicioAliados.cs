using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FocusPomodoro.Core.Services;

public class AliadoMovil
{
    public string MovilId { get; set; } = string.Empty;
    public string NombreMovil { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTime FechaVinculacion { get; set; } = DateTime.UtcNow;
}

public class ServicioAliados
{
    private static ServicioAliados? _instance;
    public static ServicioAliados Instance => _instance ??= new ServicioAliados();

    private readonly string _storagePath;
    private readonly List<AliadoMovil> _aliados = new();

    public IReadOnlyList<AliadoMovil> Aliados => _aliados.AsReadOnly();
    public event Action? AliadosCambiados;

    public ServicioAliados()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FocusPomodoro");
        if (!Directory.Exists(appData))
        {
            Directory.CreateDirectory(appData);
        }
        _storagePath = Path.Combine(appData, "aliados.json");
        Cargar();
    }

    public static string GenerarHashToken(string token)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes);
    }

    public void AgregarOActualizarAliado(string movilId, string nombreMovil, string token)
    {
        var hash = GenerarHashToken(token);
        var existente = _aliados.Find(a => a.MovilId.Equals(movilId, StringComparison.OrdinalIgnoreCase));
        if (existente != null)
        {
            existente.NombreMovil = nombreMovil;
            existente.TokenHash = hash;
            existente.FechaVinculacion = DateTime.UtcNow;
        }
        else
        {
            _aliados.Add(new AliadoMovil
            {
                MovilId = movilId,
                NombreMovil = nombreMovil,
                TokenHash = hash,
                FechaVinculacion = DateTime.UtcNow
            });
        }
        Guardar();
        AliadosCambiados?.Invoke();
    }

    public bool ValidarToken(string movilId, string token)
    {
        if (string.IsNullOrWhiteSpace(movilId) || string.IsNullOrWhiteSpace(token))
            return false;

        var aliado = _aliados.Find(a => a.MovilId.Equals(movilId, StringComparison.OrdinalIgnoreCase));
        if (aliado == null) return false;

        var hashEntrante = GenerarHashToken(token);
        return string.Equals(aliado.TokenHash, hashEntrante, StringComparison.OrdinalIgnoreCase);
    }

    public void EliminarAliado(string movilId)
    {
        _aliados.RemoveAll(a => a.MovilId.Equals(movilId, StringComparison.OrdinalIgnoreCase));
        Guardar();
        AliadosCambiados?.Invoke();
    }

    private void Cargar()
    {
        try
        {
            if (File.Exists(_storagePath))
            {
                var json = File.ReadAllText(_storagePath);
                var lista = JsonSerializer.Deserialize<List<AliadoMovil>>(json);
                if (lista != null)
                {
                    _aliados.Clear();
                    _aliados.AddRange(lista);
                }
            }
        }
        catch { }
    }

    private void Guardar()
    {
        try
        {
            var json = JsonSerializer.Serialize(_aliados, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_storagePath, json);
        }
        catch { }
    }
}
