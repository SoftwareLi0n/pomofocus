namespace FocusPomodoro.Core.Config;

public static class ApiConfig
{
#if DEBUG
    public const string ServerUrl = "http://localhost:3005";
#else
    public const string ServerUrl = "https://softwarelion.pe";
#endif
    public const string ApiBaseUrl = $"{ServerUrl}/api-soldado";
    public const string SocketPath = "/api-soldado/socket.io";

    public static string BuildApiUrl(string route)
    {
        return $"{ApiBaseUrl}/{route.TrimStart('/')}";
    }

    public static string BuildServerUrl(string route)
    {
        return $"{ServerUrl}/{route.TrimStart('/')}";
    }
}
