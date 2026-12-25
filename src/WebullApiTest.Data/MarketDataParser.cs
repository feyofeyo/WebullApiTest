using System.Globalization;
using System.Text.Json;

namespace WebullApiTest.Data;

/// <summary>Convierte las respuestas JSON de Webull (los números llegan como texto).</summary>
public static class MarketDataParser
{
    public static IReadOnlyList<DailyBar> ParseDailyBars(string json)
    {
        using var document = JsonDocument.Parse(json);
        var bars = new List<DailyBar>();
        foreach (var item in document.RootElement.GetProperty("result").EnumerateArray())
        {
            var symbol = item.GetProperty("symbol").GetString()!;
            foreach (var bar in item.GetProperty("result").EnumerateArray())
            {
                // "2026-12-24T05:00:00.000+0000" es la medianoche de Nueva York: la fecha UTC es la de la sesión.
                var date = DateOnly.ParseExact(bar.GetProperty("time").GetString()![..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                bars.Add(new DailyBar(
                    symbol, date, Number(bar, "open"), Number(bar, "high"), Number(bar, "low"), Number(bar, "close"),
                    (long)Number(bar, "volume")));
            }
        }
        return bars;
    }

    public static Page<Sector> ParseSectors(string json)
        => ParsePage(json, (item, _) => new Sector(item.GetProperty("id").GetString()!, item.GetProperty("name").GetString()!));

    public static Page<Stock> ParseSectorStocks(string json)
        => ParsePage(json, (item, root) => new Stock(
            item.GetProperty("symbol").GetString()!,
            item.GetProperty("name").GetString()!,
            root.GetProperty("id").GetString(),
            root.GetProperty("name").GetString(),
            item.TryGetProperty("market_value", out _) ? Number(item, "market_value") : null));

    private static Page<T> ParsePage<T>(string json, Func<JsonElement, JsonElement, T> map)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var items = root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
            ? data.EnumerateArray().Select(item => map(item, root)).ToList()
            : [];
        var key = root.TryGetProperty("pagination_key", out var next) ? next.GetString() : null;
        return new Page<T>(items, string.IsNullOrEmpty(key) ? null : key);
    }

    private static decimal Number(JsonElement element, string name)
        => decimal.Parse(element.GetProperty(name).ToString(), NumberStyles.Float, CultureInfo.InvariantCulture);
}
