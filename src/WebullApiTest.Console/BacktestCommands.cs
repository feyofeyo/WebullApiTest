using System.Diagnostics;

using WebullApiTest.Backtest;
using WebullApiTest.Data;

namespace WebullApiTest.ConsoleApp;

/// <summary>Comandos <c>importar-sharadar</c> y <c>simular</c>.</summary>
internal static class BacktestCommands
{
    // Periodos aprobados: el primero decide; el segundo se informa aparte porque de ahí salió la idea.
    private static readonly DateOnly DecisionFrom = new(1998, 1, 1);
    private static readonly DateOnly DecisionTo = new(2022, 11, 30);
    private static readonly DateOnly SeenFrom = new(2022, 12, 1);
    private static readonly DateOnly SeenTo = new(2024, 12, 31);

    public static async Task<int> ImportAsync(string connectionString, string folder)
    {
        if (!Directory.Exists(folder))
        {
            Console.WriteLine($"No existe la carpeta {folder}.");
            return 1;
        }
        var watch = Stopwatch.StartNew();
        var result = await new SharadarStore(connectionString).ImportAsync(
            folder, new Progress<string>(text => Console.WriteLine($"  {text} ({watch.Elapsed:mm\\:ss})")));
        Console.WriteLine($"Listo en {watch.Elapsed:mm\\:ss}. Velas: {result.Prices:N0} (descartadas por incoherentes: {result.InvalidPrices:N0}). "
            + $"Valores: {result.Tickers:N0}. Acciones corporativas: {result.Actions:N0}.");
        return 0;
    }

    public static async Task<int> SimulateSharadarAsync(string connectionString)
    {
        var options = new ReboundOptions();
        var history = await HistoryLoader.FromSharadarAsync(new SharadarStore(connectionString), SeenTo, options.MinDollarVolume);
        var strategy = Describe(history, options);
        var complete = history.Benchmark[0].Date.Year <= DecisionFrom.Year;

        Console.WriteLine();
        Console.WriteLine("PERIODO QUE DECIDE");
        var result = Evaluation.Run(strategy, DecisionFrom, DecisionTo);
        Print(result);
        Console.WriteLine();
        Console.WriteLine(!complete ? "Datos parciales (muestra): este resultado no cuenta como examen."
            : result is { Passed: true } ? "RESULTADO: APRUEBA" : "RESULTADO: NO APRUEBA");

        Console.WriteLine();
        Console.WriteLine("APARTE, NO DECIDE");
        Print(Evaluation.Run(strategy, SeenFrom, SeenTo));
        return 0;
    }

    /// <summary>Segunda búsqueda (docs/busqueda-2.md), solo con los años de búsqueda. No carga nada posterior.</summary>
    public static async Task<int> SearchAsync(string connectionString)
    {
        var from = new DateOnly(1999, 1, 1);
        var to = new DateOnly(2012, 12, 31);
        var store = new SharadarStore(connectionString);
        var history = await HistoryLoader.FromSharadarAsync(store, to, new ReboundOptions().MinDollarVolume);
        var search = new RotationSearch(history, await HistoryLoader.SectorFundsAsync(store, history, to));
        var results = search.Rules.Select(rule => search.Run(rule, from, to)).ToList();
        foreach (var r in results)
        {
            Console.WriteLine($"{r.Rule.Family}. {r.Rule.Name,-32} desde {history.Benchmark[r.From].Date:yyyy-MM-dd} | total {r.LowCost.TotalReturn,7:P0}, "
                + $"con 0.30% {r.HighCost.TotalReturn,7:P0} (anual {r.HighCostAnnual,6:P1}), caída {r.HighCost.MaxDrawdown,6:P1} | "
                + $"SPY {r.Benchmark.TotalReturn,5:P0}, caída {r.Benchmark.MaxDrawdown,6:P1} | {(r.BeatsBenchmark ? "gana" : "pierde")}, puntaje {r.Score:F2}");
        }
        var winner = RotationSearch.Select(results);
        Console.WriteLine(winner is null ? "Ninguna variante pasa al examen." : $"Pasa al examen: {winner.Rule.Family}. {winner.Rule.Name}");
        return 0;
    }

    /// <summary>Examen único de la variante que pasó la segunda búsqueda.</summary>
    public static async Task<int> ExamAsync(string connectionString)
    {
        var last = new DateOnly(2026, 12, 31);
        var store = new SharadarStore(connectionString);
        var history = await HistoryLoader.BenchmarkOnlyAsync(store, last);
        var funds = await HistoryLoader.SectorFundsAsync(store, history, last);
        var search = new RotationSearch(history, funds);
        var rule = search.Rules.Single(r => r.Name == "3 ETF, alza de 6 meses");

        Console.WriteLine($"EXAMEN: {rule.Family}. {rule.Name}");
        var exam = Run(new DateOnly(2012, 12, 31), new DateOnly(2022, 12, 31));
        Console.WriteLine(exam.Passed ? "RESULTADO: APRUEBA" : "RESULTADO: NO APRUEBA");
        Console.WriteLine();
        Console.WriteLine("APARTE, NO DECIDE");
        Run(new DateOnly(2022, 12, 30), last);
        return 0;

        RotationExamResult Run(DateOnly from, DateOnly to)
        {
            var result = RotationExam.Run(search, rule,
                (_, random) => [.. funds.OrderBy(_ => random.Next()).Take(rule.Slots)],
                history, from, to);
            Row("Comprar y mantener SPY", result.Result.Benchmark);
            Row("Variante, costo 0.10%", result.Result.LowCost);
            Row("Variante, costo 0.30%", result.Result.HighCost);
            Console.WriteLine($"  Al azar: mediana {result.RandomMedian:P1}, percentil 95 {result.RandomTop:P1}");
            Console.WriteLine("  " + string.Join(" | ", result.Years.Select(y => $"{y.Year}: {y.Strategy:P1} / SPY {y.Benchmark:P1}")));
            foreach (var criterion in result.Criteria)
            {
                Console.WriteLine($"  [{(criterion.Passed ? "sí" : "no")}] {criterion.Name}: {criterion.Detail}");
            }
            return result;
        }
    }

    public static async Task<int> SimulateWebullAsync(string marketData, string sharadar)
    {
        var history = await HistoryLoader.FromWebullAsync(new MarketDataStore(marketData), new SharadarStore(sharadar));
        var strategy = Describe(history, new ReboundOptions());
        Console.WriteLine("Datos de Webull: son los años de los que salió la idea, no cuentan como examen.");
        Print(Evaluation.Run(strategy, history.Benchmark[0].Date, history.Benchmark[^1].Date));
        return 0;
    }

    private static ReboundStrategy Describe(MarketHistory history, ReboundOptions options)
    {
        Console.WriteLine($"{history.Series.Count:N0} acciones, del {history.Benchmark[0].Date:yyyy-MM-dd} al {history.Benchmark[^1].Date:yyyy-MM-dd}.");
        return new ReboundStrategy(history, options);
    }

    private static void Print(EvaluationResult? result)
    {
        if (result is null)
        {
            Console.WriteLine("Sin señales en el periodo.");
            return;
        }
        Console.WriteLine($"{result.From:yyyy-MM-dd} a {result.To:yyyy-MM-dd}: {result.WeakSessions} sesiones de mercado débil, "
            + $"{result.Months.Count} meses con señales.");
        foreach (var year in result.Months.GroupBy(m => m.Year))
        {
            var signals = year.Sum(m => m.Signals);
            Console.WriteLine($"  {year.Key}: {year.Count(),2} meses, {signals,6:N0} señales, media {year.Sum(m => m.SignalReturn * m.Signals) / signals,8:P2}, "
                + $"ventaja mensual {year.Average(m => m.Edge),8:P2}");
        }
        Row("Comprar y mantener SPY", result.Benchmark);
        Row("Estrategia sola", result.Alone);
        Row("Estrategia + SPY", result.WithBenchmark);
        Row("Estrategia + SPY, costo 0.30%", result.WithBenchmarkHighCost);
        foreach (var criterion in result.Criteria)
        {
            Console.WriteLine($"  [{(criterion.Passed ? "sí" : "no")}] {criterion.Name}: {criterion.Detail}");
        }
    }

    internal static void Row(string name, PortfolioResult portfolio)
    {
        var years = (portfolio.Equity.Count - 1) / 252.0;
        var trades = portfolio.Trades.Count == 0 ? "" : $", {portfolio.Trades.Count} operaciones, media {portfolio.Trades.Average():P2}, "
            + $"ganadoras {portfolio.Trades.Count(t => t > 0) / (double)portfolio.Trades.Count:P0}, peor {portfolio.Trades.Min():P1}";
        Console.WriteLine($"  {name,-30} total {portfolio.TotalReturn,9:P1}, anual {Math.Pow(1 + portfolio.TotalReturn, 1 / years) - 1,7:P1}, "
            + $"mayor caída {portfolio.MaxDrawdown,7:P1}{trades}");
    }
}
