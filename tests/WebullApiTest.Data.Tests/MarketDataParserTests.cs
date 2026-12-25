namespace WebullApiTest.Data.Tests;

public class MarketDataParserTests
{
    [Fact]
    public void ParseDailyBars_lee_varios_simbolos()
    {
        const string json = """
            {"result":[
              {"symbol":"AAPL","result":[{"time":"2026-12-24T05:00:00.000+0000","open":"343.5","close":"345.67","high":"345.83","low":"342.6005","volume":"12929927"}]},
              {"symbol":"KO","result":[{"time":"2026-07-01T04:00:00.000+0000","open":"70","close":"71","high":"72","low":"69","volume":"5"}]}]}
            """;

        var bars = MarketDataParser.ParseDailyBars(json);

        Assert.Equal(
            [
                new DailyBar("AAPL", new DateOnly(2026, 12, 24), 343.5m, 345.83m, 342.6005m, 345.67m, 12929927),
                new DailyBar("KO", new DateOnly(2026, 7, 1), 70m, 72m, 69m, 71m, 5),
            ], bars);
    }

    [Fact]
    public void ParseSectorStocks_toma_el_sector_y_la_pagina_siguiente()
    {
        const string json = """
            {"id":"7324","name":"Software","data":[{"symbol":"MSFT","name":"Microsoft","market_value":"3500000000.00"},{"symbol":"X","name":"Sin valor"}],"pagination_key":"abc"}
            """;

        var page = MarketDataParser.ParseSectorStocks(json);

        Assert.Equal([new Stock("MSFT", "Microsoft", "7324", "Software", 3500000000m), new Stock("X", "Sin valor", "7324", "Software")], page.Items);
        Assert.Equal("abc", page.NextKey);
    }

    [Theory]
    [InlineData(10, 12, 9, 11, true)]
    [InlineData(10, 10.5, 9, 11, false)]
    [InlineData(10, 12, 10.5, 11, false)]
    [InlineData(0, 0, 0, 0, false)]
    public void IsValid_detecta_precios_incoherentes(double open, double high, double low, double close, bool expected)
        => Assert.Equal(expected, new DailyBar("A", default, (decimal)open, (decimal)high, (decimal)low, (decimal)close, 1).IsValid);
}
