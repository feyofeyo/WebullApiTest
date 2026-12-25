using WebullApiTest.Data;

namespace WebullApiTest.Backtest;

/// <summary>
/// Agrupa los sectores de Webull, más finos, en los 11 con los que se probó la Estrategia 1. Así el seguimiento no necesita los datos de
/// Sharadar, que se borran al terminar la licencia.
/// </summary>
public static class WebullSectors
{
    private const string Materials = "Basic Materials", Communication = "Communication Services", Cyclical = "Consumer Cyclical",
        Defensive = "Consumer Defensive", Energy = "Energy", Financial = "Financial Services", Health = "Healthcare",
        Industrials = "Industrials", RealEstate = "Real Estate", Technology = "Technology", Utilities = "Utilities";

    private static readonly Dictionary<string, string> Groups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Aerospace & Defense"] = Industrials,
        ["Automobiles & Auto Parts"] = Cyclical,
        ["Banking Services"] = Financial,
        ["Beverages"] = Defensive,
        ["Biotechnology & Medical Research"] = Health,
        ["Chemicals"] = Materials,
        ["Coal"] = Energy,
        ["Collective Investments"] = Financial,
        ["Communications & Networking"] = Technology,
        ["Computers, Phones & Household Electronics"] = Technology,
        ["Construction & Engineering"] = Industrials,
        ["Construction Materials"] = Materials,
        ["Consumer Goods Conglomerates"] = Industrials,
        ["Containers & Packaging"] = Cyclical,
        ["Diversified Industrial Goods Wholesale"] = Industrials,
        ["Diversified Retail"] = Cyclical,
        ["Electric Utilities & IPPs"] = Utilities,
        ["Electronic Equipment & Parts"] = Technology,
        ["Financial Technology (Fintech) & Infrastructure"] = Financial,
        ["Food & Drug Retailing"] = Defensive,
        ["Food & Tobacco"] = Defensive,
        ["Freight & Logistics Services"] = Industrials,
        ["Healthcare Equipment & Supplies"] = Health,
        ["Healthcare Providers & Services"] = Health,
        ["Homebuilding & Construction Supplies"] = Industrials,
        ["Hotels & Entertainment Services"] = Cyclical,
        ["Household Goods"] = Cyclical,
        ["Insurance"] = Financial,
        ["Integrated Hardware & Software"] = Technology,
        ["Investment Banking & Investment Services"] = Financial,
        ["Investment Holding Companies"] = Financial,
        ["Leisure Products"] = Cyclical,
        ["Machinery, Tools, Heavy Vehicles, Trains & Ships"] = Industrials,
        ["Media & Publishing"] = Communication,
        ["Metals & Mining"] = Materials,
        ["Miscellaneous Educational Service Providers"] = Defensive,
        ["Multiline Utilities"] = Utilities,
        ["Natural Gas Utilities"] = Utilities,
        ["Office Equipment"] = Industrials,
        ["Oil & Gas"] = Energy,
        ["Oil & Gas Related Equipment and Services"] = Energy,
        ["Paper & Forest Products"] = Materials,
        ["Passenger Transportation Services"] = Industrials,
        ["Personal & Household Products & Services"] = Defensive,
        ["Pharmaceuticals"] = Health,
        ["Professional & Business Education"] = Defensive,
        ["Professional & Commercial Services"] = Industrials,
        ["Real Estate Operations"] = RealEstate,
        ["Renewable Energy"] = Technology,
        ["Residential & Commercial REITs"] = RealEstate,
        ["School, College & University"] = Defensive,
        ["Semiconductors & Semiconductor Equipment"] = Technology,
        ["Software & IT Services"] = Technology,
        ["Specialty Retailers"] = Cyclical,
        ["Telecommunications Services"] = Communication,
        ["Textiles & Apparel"] = Cyclical,
        ["Transport Infrastructure"] = Industrials,
        ["Uranium"] = Energy,
        ["Water & Related Utilities"] = Utilities,
    };

    /// <summary>Empresas grandes cuyo sector de Webull no corresponde a su grupo.</summary>
    private static readonly Dictionary<string, string> Exceptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GOOGL"] = Communication,
        ["GOOG"] = Communication,
        ["META"] = Communication,
        ["NFLX"] = Communication,
        ["SPOT"] = Communication,
        ["BABA"] = Cyclical,
        ["COST"] = Defensive,
        ["V"] = Financial,
        ["MA"] = Financial,
        ["BRK A"] = Financial,
        ["BRK B"] = Financial,
        ["SPCX"] = Industrials,
    };

    /// <summary>Grupo de la acción. Null si no tiene sector (los ETF) o si el sector es nuevo.</summary>
    public static string? Find(Stock stock)
        => Exceptions.TryGetValue(stock.Symbol, out var group)
            || (stock.SectorName is not null && Groups.TryGetValue(stock.SectorName, out group)) ? group : null;
}
