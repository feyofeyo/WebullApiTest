using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;

namespace WebullApiTest.Data;

/// <summary>Vela de Sharadar. OHLC y volumen están ajustados solo por splits; <c>CloseAdj</c>, también por dividendos y spinoffs.</summary>
public readonly record struct SharadarPrice(
    string Ticker, DateOnly Date, float Open, float High, float Low, float Close, double Volume, float CloseAdj, float CloseUnadj)
{
    /// <summary>Precios positivos y coherentes entre sí.</summary>
    public bool IsValid => Low > 0 && Low <= Math.Min(Open, Close) && High >= Math.Max(Open, Close) && Volume >= 0
        && CloseAdj > 0 && CloseUnadj > 0 && float.IsFinite(High) && float.IsFinite(CloseAdj) && float.IsFinite(CloseUnadj);
}

public sealed record SharadarTicker(string Ticker, string Name, string Category, string? Sector, string? Industry, bool IsDelisted);

public sealed record SharadarAction(DateOnly Date, string Action, string Ticker, string? ContraTicker, double? Value);

/// <summary>Lee los CSV de Sharadar, sueltos o dentro de un .zip. Las columnas se buscan por nombre.</summary>
public static class SharadarCsv
{
    public static async IAsyncEnumerable<SharadarPrice> ReadPricesAsync(string path, [EnumeratorCancellation] CancellationToken ct = default)
    {
        string[] columns = ["ticker", "date", "open", "high", "low", "close", "volume", "closeadj", "closeunadj"];
        await foreach (var f in ReadAsync(path, columns, ct).ConfigureAwait(false))
        {
            // Un precio ausente queda como NaN, así que IsValid lo rechaza.
            yield return new SharadarPrice(f[0], Date(f[1]), (float)Number(f[2]), (float)Number(f[3]), (float)Number(f[4]),
                (float)Number(f[5]), Number(f[6]), (float)Number(f[7]), (float)Number(f[8]));
        }
    }

    /// <summary>Valores de la tabla de acciones y, de la de fondos, solo los indicados.</summary>
    public static async IAsyncEnumerable<SharadarTicker> ReadTickersAsync(
        string path, IReadOnlySet<string> funds, [EnumeratorCancellation] CancellationToken ct = default)
    {
        string[] columns = ["table", "ticker", "name", "category", "sector", "industry", "isdelisted"];
        await foreach (var f in ReadAsync(path, columns, ct).ConfigureAwait(false))
        {
            if (f[0] is "stocks" or "SEP" || (f[0] is "funds" or "SFP" && funds.Contains(f[1])))
            {
                yield return new SharadarTicker(f[1], f[2], f[3], Text(f[4]), Text(f[5]), f[6] == "Y");
            }
        }
    }

    public static async IAsyncEnumerable<SharadarAction> ReadActionsAsync(string path, [EnumeratorCancellation] CancellationToken ct = default)
    {
        string[] columns = ["date", "action", "ticker", "contraticker", "value"];
        await foreach (var f in ReadAsync(path, columns, ct).ConfigureAwait(false))
        {
            var value = Number(f[4]);
            yield return new SharadarAction(Date(f[0]), f[1], f[2], Text(f[3]), double.IsFinite(value) ? value : null);
        }
    }

    private static async IAsyncEnumerable<string[]> ReadAsync(string path, string[] columns, [EnumeratorCancellation] CancellationToken ct)
    {
        using var zip = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? ZipFile.OpenRead(path) : null;
        await using var stream = zip is null
            ? File.OpenRead(path)
            : zip.Entries.Single(e => e.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)).Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var header = Split(await reader.ReadLineAsync(ct).ConfigureAwait(false) ?? "");
        var indexes = columns.Select(c => header.IndexOf(c)).ToArray();
        if (indexes.Contains(-1))
        {
            throw new InvalidDataException($"{path}: falta la columna '{columns[Array.IndexOf(indexes, -1)]}'.");
        }

        var number = 1;
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            number++;
            if (line.Length == 0)
            {
                continue;
            }
            var fields = Split(line);
            if (fields.Count != header.Count)
            {
                throw new InvalidDataException($"{path}, línea {number}: {fields.Count} campos en vez de {header.Count}.");
            }
            yield return Array.ConvertAll(indexes, i => fields[i]);
        }
    }

    internal static List<string> Split(string line)
    {
        if (!line.Contains('"'))
        {
            return [.. line.Split(',')];
        }
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (c == ',' && !quoted)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(c);
            }
        }
        fields.Add(field.ToString());
        return fields;
    }

    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static double Number(string text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;

    private static string? Text(string text) => text is "" or "N/A" ? null : text;
}
