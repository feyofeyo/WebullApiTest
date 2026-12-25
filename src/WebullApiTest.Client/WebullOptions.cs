namespace WebullApiTest.Client;

/// <summary>Credenciales y entorno. Se leen de la sección "Webull" de la configuración.</summary>
public sealed class WebullOptions
{
    public const string SandboxHost = "api.sandbox.webull.com";
    public const string ProductionHost = "api.webull.com";

    public string AppKey { get; set; } = "";
    public string AppSecret { get; set; } = "";

    /// <summary>Host sin esquema. Por defecto el sandbox (paperTrade).</summary>
    public string Host { get; set; } = SandboxHost;

    /// <summary>Solo si la cuenta tiene 2FA activado (no aplica en sandbox).</summary>
    public string? AccessToken { get; set; }
}
