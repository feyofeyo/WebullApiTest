namespace WebullApiTest.Data;

/// <summary>Vela diaria con precios ajustados por splits y dividendos.</summary>
public sealed record DailyBar(string Symbol, DateOnly Date, decimal Open, decimal High, decimal Low, decimal Close, long Volume)
{
    /// <summary>Precios positivos y coherentes entre sí.</summary>
    public bool IsValid => Low > 0 && Low <= Math.Min(Open, Close) && High >= Math.Max(Open, Close) && Volume >= 0;
}

/// <summary>Acción o ETF. Los ETF de referencia no tienen sector ni valor de mercado.</summary>
public sealed record Stock(string Symbol, string Name, string? SectorId = null, string? SectorName = null, decimal? MarketValue = null);

public sealed record Sector(string Id, string Name);

/// <summary>Página de un listado. <paramref name="NextKey"/> es null en la última.</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextKey);
