using Microsoft.Data.SqlClient;

namespace WebullApiTest.Data;

internal static class SqlDatabase
{
    /// <summary>Crea la base de datos de la cadena de conexión si no existe.</summary>
    public static async Task CreateIfMissingAsync(string connectionString, CancellationToken ct)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        ArgumentException.ThrowIfNullOrWhiteSpace(database, nameof(connectionString));
        builder.InitialCatalog = "master";

        await using var master = new SqlConnection(builder.ConnectionString);
        await master.OpenAsync(ct).ConfigureAwait(false);
        await using var create = new SqlCommand(
            """
            IF DB_ID(@name) IS NULL
            BEGIN
                DECLARE @sql nvarchar(300) = N'CREATE DATABASE ' + QUOTENAME(@name);
                EXEC (@sql);
            END
            """, master);
        create.Parameters.AddWithValue("@name", database);
        await create.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
