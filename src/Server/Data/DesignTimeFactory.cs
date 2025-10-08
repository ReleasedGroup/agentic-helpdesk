using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Helpdesk.Server.Data;

public class DesignTimeFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var cfg = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var cs = cfg.GetConnectionString("Default")
                 ?? cfg["ConnectionStrings__Default"]
                 ?? "DataSource=helpdesk.db";

        var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
        if (IsPostgres(cs))
            builder.UseNpgsql(cs);
        else
            builder.UseSqlite(cs);
        var opts = builder.Options;
        return new ApplicationDbContext(opts);
    }

    private static bool IsPostgres(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        var cs = connectionString.Trim();
        return cs.Contains("Host=", StringComparison.OrdinalIgnoreCase)
            || cs.Contains("Username=", StringComparison.OrdinalIgnoreCase)
            || cs.Contains("User ID=", StringComparison.OrdinalIgnoreCase)
            || cs.Contains("Port=", StringComparison.OrdinalIgnoreCase) && cs.Contains("Database=", StringComparison.OrdinalIgnoreCase)
            || cs.StartsWith("Server=", StringComparison.OrdinalIgnoreCase) && cs.Contains("Database=", StringComparison.OrdinalIgnoreCase) && cs.Contains("Username=", StringComparison.OrdinalIgnoreCase);
    }
}
