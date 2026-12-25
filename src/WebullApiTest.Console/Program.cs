using System.Text.Json;

using Microsoft.Extensions.Configuration;

using WebullApiTest.Client;

// Credenciales: user-secrets ("Webull:AppKey", "Webull:AppSecret") o variables de entorno (Webull__AppKey, ...).
var config = new ConfigurationBuilder()
    .AddUserSecrets(typeof(Program).Assembly, optional: true)
    .AddEnvironmentVariables()
    .Build();

var options = new WebullOptions();
config.GetSection("Webull").Bind(options);

if (string.IsNullOrEmpty(options.AppKey) || string.IsNullOrEmpty(options.AppSecret))
{
    Console.WriteLine("Faltan credenciales. Configúralas con:");
    Console.WriteLine("  dotnet user-secrets set \"Webull:AppKey\" \"<key>\" --project src/WebullApiTest.Console");
    Console.WriteLine("  dotnet user-secrets set \"Webull:AppSecret\" \"<secret>\" --project src/WebullApiTest.Console");
    return 1;
}

using var client = new WebullClient(options);

Console.WriteLine($"GET https://{options.Host}/trading/accounts/list");
try
{
    var json = await client.GetAsync("/trading/accounts/list");
    using var doc = JsonDocument.Parse(json);
    Console.WriteLine(JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true }));
    return 0;
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Error: {ex.Message}");
    return 1;
}
