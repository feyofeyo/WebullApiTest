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
var indented = new JsonSerializerOptions { WriteIndented = true };

try
{
    Console.WriteLine($"GET https://{options.Host}/trading/accounts/list");
    var accountsJson = await client.GetAccountListAsync();
    using var accounts = JsonDocument.Parse(accountsJson);
    Console.WriteLine(JsonSerializer.Serialize(accounts, indented));

    // Cuenta a consultar: "Webull:AccountId" si está configurada; si no, la primera de la lista.
    var accountId = config["Webull:AccountId"] ?? FindAccountId(accounts.RootElement);
    if (string.IsNullOrEmpty(accountId))
    {
        Console.WriteLine("No se encontró ningún account_id en la lista de cuentas.");
        return 1;
    }

    Console.WriteLine();
    Console.WriteLine($"GET https://{options.Host}/trading/assets/balances/get?account_id={accountId}");
    var balanceJson = await client.GetAccountBalanceAsync(accountId, config["Webull:TotalAssetCurrency"]);
    using var balance = JsonDocument.Parse(balanceJson);
    Console.WriteLine(JsonSerializer.Serialize(balance, indented));

    Console.WriteLine();
    Console.WriteLine($"GET https://{options.Host}/trading/assets/positions/list?account_id={accountId}");
    var positionsJson = await client.GetAccountPositionsAsync(accountId);
    using var positions = JsonDocument.Parse(positionsJson);
    Console.WriteLine(JsonSerializer.Serialize(positions, indented));

    Console.WriteLine();
    Console.WriteLine($"GET https://{options.Host}/trading/orders/open-orders/list?account_id={accountId}");
    var openOrdersJson = await client.GetOpenOrdersAsync(accountId);
    using var openOrders = JsonDocument.Parse(openOrdersJson);
    Console.WriteLine(JsonSerializer.Serialize(openOrders, indented));

    // Historial de los últimos 7 días.
    var endTime = DateTimeOffset.UtcNow;
    var startTime = endTime.AddDays(-7);
    Console.WriteLine();
    Console.WriteLine($"GET https://{options.Host}/trading/orders/historical-orders/list?account_id={accountId} (últimos 7 días)");
    var historyJson = await client.GetOrderHistoryAsync(accountId, startTime, endTime);
    using var history = JsonDocument.Parse(historyJson);
    Console.WriteLine(JsonSerializer.Serialize(history, indented));
    return 0;
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Error: {ex.Message}");
    return 1;
}

// Busca el primer "account_id" en la respuesta (el formato exacto del listado no está documentado).
static string? FindAccountId(JsonElement element)
{
    switch (element.ValueKind)
    {
        case JsonValueKind.Object:
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name == "account_id" && property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                {
                    return property.Value.ToString();
                }
                if (FindAccountId(property.Value) is { } found)
                {
                    return found;
                }
            }
            break;
        case JsonValueKind.Array:
            foreach (var item in element.EnumerateArray())
            {
                if (FindAccountId(item) is { } found)
                {
                    return found;
                }
            }
            break;
    }
    return null;
}
