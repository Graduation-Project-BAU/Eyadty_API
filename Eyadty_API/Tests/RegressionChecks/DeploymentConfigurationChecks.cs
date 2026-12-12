using Eyadty_API.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

internal static class DeploymentConfigurationChecks
{
    public static async Task RunAsync()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "PostgreSql",
            ["DATABASE_URL"] = "postgresql://test%40user:p%40ss%3Aword@localhost:55432/eyadty_deployment_test?sslmode=disable&channel_binding=prefer"
        }).Build();
        var parsed = new NpgsqlConnectionStringBuilder(DatabaseConfiguration.PostgresConnection(configuration));
        if (!DatabaseConfiguration.UsesPostgres(configuration) || parsed.Username != "test@user" ||
            parsed.Password != "p@ss:word" || parsed.Port != 55432 || parsed.Timezone != "UTC" || parsed.IncludeErrorDetail)
            throw new Exception("Neon URL conversion is incorrect.");
        Console.WriteLine("PASS: PostgreSQL URLs preserve encoded credentials and safe connection settings.");
        await using var postgres = new PostgresApplicationDbContext(new DbContextOptionsBuilder<PostgresApplicationDbContext>()
            .UseNpgsql(parsed.ConnectionString).Options);
        if (postgres.Database.GetMigrations().Count() != 1 || postgres.Database.HasPendingModelChanges())
            throw new Exception("PostgreSQL migration history or model is incorrect.");
        Console.WriteLine("PASS: PostgreSQL uses its own matching migration history.");
        await using var sqlServer = new SqlServerDesignTimeFactory().CreateDbContext([]);
        if (sqlServer.Database.GetMigrations().Any(name => name.Contains("InitialPostgres")) ||
            !sqlServer.Database.GetMigrations().Any() || sqlServer.Database.HasPendingModelChanges())
            throw new Exception("The existing SQL Server migration history or model changed.");
        if (!await sqlServer.Database.CanConnectAsync()) throw new Exception("Local SQL Server connection failed.");
        Console.WriteLine("PASS: original SQL Server migrations, model, and read-only database connection are preserved.");
    }
}
