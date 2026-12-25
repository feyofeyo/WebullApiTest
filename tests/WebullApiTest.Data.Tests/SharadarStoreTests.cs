using Microsoft.Data.SqlClient;

namespace WebullApiTest.Data.Tests;

public sealed class SharadarStoreTests : IAsyncLifetime
{
    private const string PriceHeader = "ticker,date,open,high,low,close,volume,closeadj,closeunadj,lastupdated\n";
    private const string TickerHeader = "table,ticker,name,isdelisted,category,sector,industry\n";
    private readonly string _folder = Directory.CreateTempSubdirectory("sharadar_").FullName;
    private readonly string _database = "WebullApiTest_pruebas_" + Guid.NewGuid().ToString("N");

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        Directory.Delete(_folder, recursive: true);
        if (SqlFactAttribute.Server is { } server)
        {
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(server);
            await connection.OpenAsync();
            await using var drop = new SqlCommand(
                $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task Lee_un_zip_y_marca_como_invalidas_las_velas_incompletas()
    {
        var path = Path.Combine(_folder, "stocks.csv.zip");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        await using (var writer = new StreamWriter(zip.CreateEntry("stocks.csv").Open()))
        {
            await writer.WriteAsync(PriceHeader + "A,2020-01-02,10,12,9,11,1000.5,5.5,22,2020-01-03\nA,2020-01-03,,12,9,11,1000,5.5,22,2020-01-03\n");
        }

        var prices = await SharadarCsv.ReadPricesAsync(path).ToListAsync();
        Assert.Equal(new SharadarPrice("A", new DateOnly(2020, 1, 2), 10, 12, 9, 11, 1000.5, 5.5f, 22), prices[0]);
        Assert.Equal([true, false], prices.Select(p => p.IsValid));
    }

    [Fact]
    public void Separa_campos_con_comas_y_comillas()
        => Assert.Equal(["a", "X, \"Y\" INC", "", "b"], SharadarCsv.Split("a,\"X, \"\"Y\"\" INC\",,b"));

    [Fact]
    public async Task Falla_si_falta_una_columna()
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "stocks.csv"), "ticker,date\nA,2020-01-02\n");
        await Assert.ThrowsAsync<InvalidDataException>(async () => await SharadarCsv.ReadPricesAsync(Path.Combine(_folder, "stocks.csv")).ToListAsync());
    }

    [SqlFact]
    public async Task Importa_reemplaza_y_conserva_lo_anterior_si_falla()
    {
        var store = new SharadarStore(new SqlConnectionStringBuilder(SqlFactAttribute.Server) { InitialCatalog = _database }.ConnectionString);
        await WriteAsync("stocks.csv", PriceHeader
            + "B,2020-01-02,10,12,9,11,1000,11,11,x\nA,2020-01-03,10,12,9,11,9000000,11,11,x\nA,2020-01-02,10,12,9,10,5,10,10,x\nA,2020-01-06,10,9,9,10,5,10,10,x\n");
        await WriteAsync("funds.csv", PriceHeader + "SPY,2020-01-02,300,301,299,300,1,300,300,x\nQQQ,2020-01-02,1,1,1,1,1,1,1,x\n");
        await WriteAsync("tickers.csv", TickerHeader
            + "stocks,A,\"UNO, INC\",N,Domestic Common Stock,Technology,Software\nstocks,B,DOS,Y,ADR Common Stock,Energy,\n"
            + "stocks,P,PREFERENTE,N,Domestic Preferred Stock,Energy,\nfundamentals,A,UNO,N,Domestic Common Stock,Technology,\n"
            + "funds,SPY,SPDR,N,ETF,,\nfunds,QQQ,QQQ,N,ETF,,\n");
        await WriteAsync("actions.csv", "date,action,ticker,name,value,contraticker,contraname\n"
            + "2020-01-02,mergerto,B,DOS,12.5,A,UNO\n2020-01-02,mergerfrom,A,UNO,12.5,B,DOS\n2020-01-02,bankruptcyliquidation,C,TRES,,N/A,N/A\n");

        var expected = new SharadarImportResult(Prices: 4, InvalidPrices: 1, Tickers: 4, Actions: 3);
        Assert.Equal(expected, await store.ImportAsync(_folder));
        Assert.Equal(expected, await store.ImportAsync(_folder)); // Repetible.

        var to = new DateOnly(2020, 12, 31);
        Assert.Equal(["A", "B"], (await store.GetCommonStocksAsync()).Select(t => t.Ticker));
        Assert.Equal(["B"], await store.GetAcquiredAsync());
        Assert.Equal([2, 3], (await store.ReadPricesAsync(to, 20_000_000).ToListAsync()).Select(p => p.Date.Day)); // Solo A alcanza el volumen.
        Assert.Equal(300, Assert.Single(await store.ReadPricesAsync(SharadarStore.Benchmark, to).ToListAsync()).Close);

        await WriteAsync("stocks.csv", PriceHeader);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync(_folder));
        await WriteAsync("stocks.csv", PriceHeader + "A,2020-01-02,10,12\n");
        await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync(_folder));
        Assert.Equal(2, (await store.ReadPricesAsync(to, 20_000_000).ToListAsync()).Count);
    }

    private Task WriteAsync(string name, string text) => File.WriteAllTextAsync(Path.Combine(_folder, name), text);
}
