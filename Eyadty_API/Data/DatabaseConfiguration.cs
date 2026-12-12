using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace Eyadty_API.Data;

public static class DatabaseConfiguration
{
    public static bool UsesPostgres(IConfiguration configuration) =>
        (configuration["Database:Provider"] ?? "SqlServer").ToLowerInvariant() switch
        {
            "postgresql" or "postgres" or "npgsql" => true,
            "sqlserver" => false,
            _ => throw new InvalidOperationException("Database:Provider must be SqlServer or PostgreSql.")
        };

    public static string PostgresConnection(IConfiguration configuration, bool migrations = false)
    {
        var value = (migrations ? configuration.GetConnectionString("Migrations") : null)
            ?? configuration.GetConnectionString("PostgreSql")
            ?? configuration["DATABASE_URL"]
            ?? configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("Configure a PostgreSQL connection string or DATABASE_URL.");

        NpgsqlConnectionStringBuilder connection;
        if (value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(value);
            var credentials = uri.UserInfo.Split(':', 2);
            connection = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host, Port = uri.IsDefaultPort ? 5432 : uri.Port,
                Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
                Username = Uri.UnescapeDataString(credentials[0]),
                Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : "",
                SslMode = SslMode.VerifyFull,
            };
            foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=', 2);
                var name = Uri.UnescapeDataString(pair[0]);
                var setting = Uri.UnescapeDataString(pair.Length > 1 ? pair[1] : "");
                connection[name switch
                {
                    "sslmode" => "SSL Mode", "channel_binding" => "Channel Binding",
                    "connect_timeout" => "Timeout", "application_name" => "Application Name",
                    _ => name
                }] = setting;
            }
        }
        else connection = new NpgsqlConnectionStringBuilder(value);

        if (string.IsNullOrWhiteSpace(connection.Host) || string.IsNullOrWhiteSpace(connection.Database))
            throw new InvalidOperationException("PostgreSQL host and database are required.");
        if (!connection.ContainsKey("Maximum Pool Size")) connection.MaxPoolSize = 20;
        connection.Timezone = "UTC";
        connection.IncludeErrorDetail = false;
        return connection.ConnectionString;
    }
}

public sealed class PostgresDesignTimeFactory : IDesignTimeDbContextFactory<PostgresApplicationDbContext>
{
    public PostgresApplicationDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddUserSecrets("Eyadty_API").AddEnvironmentVariables().Build();
        var options = new DbContextOptionsBuilder<PostgresApplicationDbContext>()
            .UseNpgsql(DatabaseConfiguration.PostgresConnection(configuration, migrations: true)).Options;
        return new(options);
    }
}

public sealed class SqlServerDesignTimeFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddUserSecrets("Eyadty_API").AddEnvironmentVariables().Build();
        return new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(configuration.GetConnectionString("DefaultConnection")).Options);
    }
}
