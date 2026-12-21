using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FocusPomodoro.Core.Config;

namespace FocusPomodoro.Core.Services;

public class UrlBloqueadaDto
{
    public int id { get; set; }
    public string dominio { get; set; } = string.Empty;
    public bool activo { get; set; }
}

public class UrlsBloqueadasApiResponse
{
    public bool success { get; set; }
    public string? message { get; set; }
    public List<UrlBloqueadaDto>? result { get; set; }
}

public class UrlBlockingService
{
    private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly HashSet<string> ProtectedDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "127.0.0.1",
        "softwarelion.pe"
    };

    private static readonly string HostsFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers",
        "etc",
        "hosts"
    );

    private const string BlockHeader = "# --- FocusPomodoro Block Start ---";
    private const string BlockFooter = "# --- FocusPomodoro Block End ---";

    public async Task<List<string>?> FetchFromServerAsync(string codigoPC)
    {
        if (string.IsNullOrWhiteSpace(codigoPC))
            return null;

        try
        {
            var url = ApiConfig.BuildApiUrl($"/urls-bloqueadas/{Uri.EscapeDataString(codigoPC.Trim().ToUpperInvariant())}");
            var response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync();
            var parsed = JsonSerializer.Deserialize<UrlsBloqueadasApiResponse>(json);
            if (parsed == null || !parsed.success || parsed.result == null)
                return null;

            return parsed.result
                .Where(u => u.activo && !string.IsNullOrWhiteSpace(u.dominio))
                .Select(u => u.dominio.Trim())
                .ToList();
        }
        catch
        {
            return null;
        }
    }

    public async Task SyncToServerAsync(string codigoPC, string blockedUrlsText)
    {
        if (string.IsNullOrWhiteSpace(codigoPC))
            return;

        try
        {
            var dominios = (blockedUrlsText ?? string.Empty)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(NormalizeDomain)
                .Where(d => !string.IsNullOrEmpty(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var url = ApiConfig.BuildApiUrl($"/urls-bloqueadas/{Uri.EscapeDataString(codigoPC.Trim().ToUpperInvariant())}");
            var payload = JsonSerializer.Serialize(new { dominios });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            await _httpClient.PutAsync(url, content);
        }
        catch
        {
            // Keep offline cache if server is unreachable
        }
    }

    public void BlockUrls(string blockedUrlsText)
    {
        if (string.IsNullOrWhiteSpace(blockedUrlsText))
        {
            UnblockUrls();
            return;
        }

        var urls = blockedUrlsText
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(u => u.Trim())
            .Where(u => !string.IsNullOrEmpty(u))
            .ToList();

        if (urls.Count == 0)
        {
            UnblockUrls();
            return;
        }

        string content = ReadHostsFile();
        content = RemoveBlockSection(content);

        var sb = new StringBuilder(content);
        if (!content.EndsWith(Environment.NewLine) && content.Length > 0)
        {
            sb.AppendLine();
        }

        sb.AppendLine(BlockHeader);
        foreach (var url in urls)
        {
            var domain = NormalizeDomain(url);
            if (!string.IsNullOrEmpty(domain))
            {
                sb.AppendLine($"0.0.0.0 {domain}");
                sb.AppendLine($"0.0.0.0 www.{domain}");
                sb.AppendLine($"::1 {domain}");
                sb.AppendLine($"::1 www.{domain}");
            }
        }
        sb.AppendLine(BlockFooter);

        WriteHostsFile(sb.ToString());
        FlushDns();
    }

    public void UnblockUrls()
    {
        try
        {
            if (!File.Exists(HostsFilePath))
                return;

            string content = ReadHostsFile();
            string newContent = RemoveBlockSection(content);

            if (content != newContent)
            {
                WriteHostsFile(newContent);
                FlushDns();
            }
        }
        catch (Exception ex)
        {
            ServicioTiempoReal.Instance.Log($"[UrlBlockingService] Error al desbloquear URLs en hosts: {ex.Message}");
        }
    }

    private string ReadHostsFile()
    {
        if (!File.Exists(HostsFilePath))
            return string.Empty;

        return File.ReadAllText(HostsFilePath);
    }

    private void WriteHostsFile(string content)
    {
        File.WriteAllText(HostsFilePath, content);
    }

    private string RemoveBlockSection(string content)
    {
        int startIndex = content.IndexOf(BlockHeader);
        if (startIndex == -1)
            return content;

        int endIndex = content.IndexOf(BlockFooter, startIndex);
        if (endIndex == -1)
        {
            return content.Substring(0, startIndex);
        }

        string before = content.Substring(0, startIndex);
        string after = content.Substring(endIndex + BlockFooter.Length);

        after = after.TrimStart('\r', '\n');

        return before + after;
    }

    private string NormalizeDomain(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        string domain = url.Trim();

        if (domain.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            domain = domain.Substring(7);
        else if (domain.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            domain = domain.Substring(8);

        int slashIndex = domain.IndexOf('/');
        if (slashIndex != -1)
            domain = domain.Substring(0, slashIndex);

        if (domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            domain = domain.Substring(4);

        domain = domain.Trim().ToLowerInvariant();
        if (ProtectedDomains.Contains(domain))
            return string.Empty;

        return domain;
    }

    private void FlushDns()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "ipconfig",
                Arguments = "/flushdns",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            Process.Start(psi)?.WaitForExit();
        }
        catch { }
    }
}
