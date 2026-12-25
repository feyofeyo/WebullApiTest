namespace WebullApiTest.Data.Tests;

/// <summary>Prueba contra un SQL Server real; se omite si no está definida la variable <c>WEBULL_TEST_SQL</c>.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SqlFactAttribute : FactAttribute
{
    public static readonly string? Server = Environment.GetEnvironmentVariable("WEBULL_TEST_SQL");

    public SqlFactAttribute()
    {
        if (Server is null)
        {
            Skip = "Define WEBULL_TEST_SQL para probar contra SQL Server.";
        }
    }
}
