using WebullApiTest.Backtest;
using WebullApiTest.Data;

namespace WebullApiTest.ConsoleApp;

/// <summary>Comando <c>seguir</c>: seguimiento en simulado de la Estrategia 1 con las 50 líderes. No envía órdenes.</summary>
internal static class PaperCommand
{
    /// <summary>Operaciones cerradas que hacen falta para revisar el criterio.</summary>
    private const int TradesToDecide = 100;

    public static async Task<int> RunAsync(string connectionString)
    {
        var market = new MarketDataStore(connectionString);
        await market.InitializeAsync();
        var store = new PaperStore(connectionString);
        await store.InitializeAsync();

        var unknown = (await market.GetStocksAsync()).Where(s => s.SectorName is not null && WebullSectors.Find(s) is null)
            .Select(s => s.SectorName).Distinct().ToList();
        if (unknown.Count > 0)
        {
            Console.WriteLine($"AVISO: sectores nuevos de Webull sin grupo, sus acciones no cuentan: {string.Join("; ", unknown)}.");
        }

        var history = await HistoryLoader.FromWebullAsync(market);
        var tracking = new PaperTracking(store, new ReboundStrategy(history, PaperTracking.Rule));
        var incomplete = await tracking.UpdateAsync();
        if (incomplete is { } date)
        {
            Console.WriteLine($"AVISO: la descarga del {date:yyyy-MM-dd} está incompleta. No se guardó; vuelve a correr 'seguir'.");
        }
        if (tracking.Last < 0)
        {
            return 1;
        }
        Print(tracking);
        return incomplete is null ? 0 : 1;
    }

    private static void Print(PaperTracking tracking)
    {
        var history = tracking.Strategy.History;
        var last = tracking.Last;
        var trend = tracking.Strategy.Options.TrendSessions;
        var spy = history.Benchmark[last].Close;
        var mean = Enumerable.Range(last - trend + 1, trend).Average(i => history.Benchmark[i].Close);
        Console.WriteLine();
        Console.WriteLine("SEGUIMIENTO EN SIMULADO: Estrategia 1 con las 50 líderes");
        Console.WriteLine($"Del {PaperTracking.Start:yyyy-MM-dd} al {history.Benchmark[last].Date:yyyy-MM-dd}, {last - tracking.First} sesiones.");
        Console.WriteLine($"SPY {spy:F2}, {(spy / mean) - 1:+0.0%;-0.0%} contra su media de {trend}: "
            + (tracking.Strategy.IsWeak(last) ? "mercado DÉBIL, puede haber compras." : "mercado fuerte, no hay compras nuevas."));

        var combined = tracking.Run(Evaluation.Cost, idleInBenchmark: true);
        Console.WriteLine();
        BacktestCommands.Row("Comprar y mantener SPY", Portfolio.BuyAndHold(history, tracking.First, last));
        BacktestCommands.Row("Estrategia + SPY", combined);
        BacktestCommands.Row("Estrategia + SPY, costo 0.30%", tracking.Run(Evaluation.HighCost, idleInBenchmark: true));
        BacktestCommands.Row("Estrategia sola", tracking.Run(Evaluation.Cost, idleInBenchmark: false));

        var open = combined.Positions.Where(tracking.IsOpen).ToList();
        Console.WriteLine();
        Console.WriteLine($"Posiciones abiertas: {open.Count}");
        foreach (var p in open)
        {
            Console.WriteLine($"  {p.Series.Symbol,-6} comprada {Date(p.Trade.Entry)} a {p.Trade.EntryPrice:F2}, último {p.LastPrice:F2} "
                + $"({(p.LastPrice / p.Trade.EntryPrice) - 1:+0.0%;-0.0%}), sesión {last - p.Trade.Entry + 1} de {tracking.Strategy.Options.MaxSessions}");
        }
        var closed = combined.Positions.Where(p => !tracking.IsOpen(p)).ToList();
        Console.WriteLine($"Operaciones cerradas: {closed.Count}{(closed.Count > 20 ? " (últimas 20)" : "")}");
        foreach (var p in closed.OrderBy(p => p.Trade.Exit).TakeLast(20))
        {
            Console.WriteLine($"  {p.Series.Symbol,-6} {Date(p.Trade.Entry)} a {Date(p.Trade.Exit!.Value)}: {p.Trade.GrossReturn - Evaluation.Cost:+0.0%;-0.0%}");
        }

        var next = tracking.NextPurchases(combined.Positions);
        Console.WriteLine($"Compras simuladas en la próxima apertura: {(next.Count == 0 ? "ninguna" : "")}");
        foreach (var signal in next)
        {
            Console.WriteLine($"  {signal.Series.Symbol,-6} {signal.Series.Sector}, {signal.Relative:P1} contra su sector en 5 sesiones");
        }

        foreach (var p in combined.Positions.Where(p => p.Series.Last < last && (tracking.IsOpen(p) || p.Trade.Exit > p.Series.Last)))
        {
            Console.WriteLine($"AVISO: {p.Series.Symbol} no tiene velas desde el {Date(p.Series.Last)}. Se cuenta como salida de bolsa con 30% de pérdida; "
                + "si la compró otra empresa o cambió de símbolo, hay que corregirlo a mano.");
        }
        foreach (var signal in tracking.Missing)
        {
            Console.WriteLine($"AVISO: falta el historial de {signal.Symbol}, con señal el {signal.Date:yyyy-MM-dd}. Esa señal no cuenta.");
        }

        Console.WriteLine();
        Console.WriteLine($"Criterio: {closed.Count} de {TradesToDecide} operaciones cerradas"
            + (closed.Count < TradesToDecide ? ". Todavía no decide." : "."));
        foreach (var criterion in tracking.Evaluate()?.Criteria ?? [])
        {
            Console.WriteLine($"  [{(criterion.Passed ? "sí" : "no")}] {criterion.Name}: {criterion.Detail}");
        }

        string Date(int session) => $"{history.Benchmark[session].Date:yyyy-MM-dd}";
    }
}
