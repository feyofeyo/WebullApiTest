namespace WebullApiTest.Backtest;

/// <summary>
/// Regla que en cada revisión, al cierre, elige qué tener hasta la siguiente. <c>Pick</c> devuelve hasta <c>Slots</c> valores;
/// los lugares que sobran quedan en efectivo.
/// </summary>
public sealed record RotationRule(
    string Family, string Name, int Slots, IReadOnlySet<int> Reviews, int FirstSession, Func<int, IReadOnlyList<PriceSeries>> Pick);

public static class Rotation
{
    private sealed class Holding(PriceSeries series)
    {
        public PriceSeries Series { get; } = series;
        public double Shares { get; set; }
        public double Price { get; set; }
        public double Value => Shares * Price;
    }

    /// <summary>
    /// Simula la cuenta desde el cierre de <paramref name="from"/>, que debe ser una revisión, hasta el de <paramref name="to"/>.
    /// <paramref name="cost"/> es el de comprar y vender: se cobra la mitad en cada lado.
    /// </summary>
    public static PortfolioResult Run(RotationRule rule, int from, int to, double cost)
    {
        double cash = 1;
        var holdings = new List<Holding>();
        var equity = new List<double> { 1 };
        for (var i = from + 1; i <= to; i++)
        {
            foreach (var holding in holdings.Where(h => i > h.Series.Last).ToList())
            {
                cash += holding.Value * (holding.Series.LostOnDelisting ? 1 - new ReboundOptions().DelistingLoss : 1);
                holdings.Remove(holding);
            }
            if (rule.Reviews.Contains(i - 1))
            {
                cash = Rebalance(rule, holdings, rule.Pick(i - 1), i, cash, cost);
            }
            foreach (var holding in holdings.Where(h => h.Series.HasBar(i)))
            {
                holding.Price = holding.Series.Close(i);
            }
            equity.Add(cash + holdings.Sum(h => h.Value));
        }
        return new PortfolioResult(equity, []);
    }

    /// <summary>Deja la cartera en partes iguales a la apertura de la sesión y devuelve el efectivo restante.</summary>
    private static double Rebalance(
        RotationRule rule, List<Holding> holdings, IReadOnlyList<PriceSeries> targets, int session, double cash, double cost)
    {
        // Con un solo lugar no hay nada que repartir: si ya se tiene, no se opera.
        if (rule.Slots == 1 && targets.Count == 1 && holdings.Any(h => h.Series == targets[0]))
        {
            return cash;
        }
        foreach (var holding in holdings.Where(h => h.Series.HasBar(session)))
        {
            holding.Price = holding.Series.Open(session);
        }
        var suspended = holdings.Where(h => !h.Series.HasBar(session)).ToList();
        var frozen = suspended.Sum(h => h.Value);
        // Se aparta el costo máximo posible para no quedar con efectivo negativo.
        var available = (cash + holdings.Sum(h => h.Value)) * (1 - cost);
        var buyable = targets.Where(t => t.HasBar(session)).Take(rule.Slots - suspended.Count).ToList();
        var slot = Math.Min(available / rule.Slots, buyable.Count > 0 ? (available - frozen) / buyable.Count : 0);

        double traded = 0;
        foreach (var holding in holdings.Except(suspended).Where(h => !buyable.Contains(h.Series)).ToList())
        {
            traded += holding.Value;
            cash += holding.Value;
            holdings.Remove(holding);
        }
        foreach (var target in buyable)
        {
            var holding = holdings.Find(h => h.Series == target);
            if (holding is null)
            {
                holding = new Holding(target) { Price = target.Open(session) };
                holdings.Add(holding);
            }
            var change = slot - holding.Value;
            holding.Shares += change / holding.Price;
            traded += Math.Abs(change);
            cash -= change;
        }
        return cash - (traded * cost / 2);
    }
}
