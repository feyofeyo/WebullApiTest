namespace WebullApiTest.Backtest;

/// <summary>Valor de la cuenta al cierre de cada sesión, empezando en 1, y rendimiento neto de las operaciones cerradas.</summary>
public sealed record PortfolioResult(IReadOnlyList<double> Equity, IReadOnlyList<double> Trades)
{
    public double TotalReturn => Equity[^1] - 1;

    /// <summary>Mayor caída desde un máximo, en negativo.</summary>
    public double MaxDrawdown => Drawdown(Equity);

    internal static double Drawdown(IEnumerable<double> values)
    {
        double peak = 0, worst = 0;
        foreach (var value in values)
        {
            peak = Math.Max(peak, value);
            worst = Math.Min(worst, (value / peak) - 1);
        }
        return worst;
    }
}

public static class Portfolio
{
    private sealed record Position(PriceSeries Series, Trade Trade, double Shares)
    {
        public double LastPrice { get; set; } = Trade.EntryPrice;
    }

    /// <summary>
    /// Simula la cuenta desde el cierre de <paramref name="from"/> hasta el de <paramref name="to"/>. El dinero sin usar queda
    /// en efectivo sin intereses o, con <paramref name="idleInBenchmark"/>, en SPY.
    /// </summary>
    public static PortfolioResult Run(ReboundStrategy strategy, int from, int to, double cost, bool idleInBenchmark)
    {
        var options = strategy.Options;
        var benchmark = strategy.History.Benchmark;
        double cash = 1;
        var positions = new List<Position>();
        var equity = new List<double> { 1 };
        var trades = new List<double>();
        for (var i = from + 1; i <= to; i++)
        {
            if (idleInBenchmark)
            {
                cash *= benchmark[i].Open / benchmark[i - 1].Close;
            }
            // Las posiciones que cerraron en la sesión anterior ya dejaron su lugar libre.
            foreach (var signal in strategy.Signals(i - 1))
            {
                if (positions.Count >= options.MaxPositions)
                {
                    break;
                }
                if (positions.Any(p => p.Series == signal.Series)
                    || positions.Count(p => p.Series.Sector == signal.Series.Sector) >= options.MaxPerSector
                    || strategy.Simulate(signal.Series, i - 1) is not { } trade)
                {
                    continue;
                }
                var amount = Math.Min(options.PositionSize * equity[^1], cash);
                if (amount <= 0)
                {
                    break;
                }
                cash -= amount;
                positions.Add(new Position(signal.Series, trade, amount / trade.EntryPrice));
            }
            if (idleInBenchmark)
            {
                cash *= benchmark[i].Close / benchmark[i].Open;
            }

            foreach (var position in positions)
            {
                if (position.Trade.Exit == i)
                {
                    cash += position.Shares * (position.Trade.ExitPrice - (cost * position.Trade.EntryPrice));
                    trades.Add(position.Trade.GrossReturn - cost);
                }
                else if (position.Series.HasBar(i))
                {
                    position.LastPrice = position.Series.Close(i);
                }
            }
            positions.RemoveAll(p => p.Trade.Exit == i);
            equity.Add(cash + positions.Sum(p => p.Shares * p.LastPrice));
        }
        return new PortfolioResult(equity, trades);
    }

    /// <summary>Comprar SPY al cierre de <paramref name="from"/> y mantenerlo.</summary>
    public static PortfolioResult BuyAndHold(MarketHistory history, int from, int to)
        => new([.. Enumerable.Range(from, to - from + 1).Select(i => history.Benchmark[i].Close / history.Benchmark[from].Close)], []);
}
