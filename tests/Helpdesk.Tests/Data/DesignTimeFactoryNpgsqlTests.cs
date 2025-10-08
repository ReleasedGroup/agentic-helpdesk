using FluentAssertions;
using Helpdesk.Server.Data;

namespace Helpdesk.Tests.Data;

public class DesignTimeFactoryNpgsqlTests
{
    [Fact]
    public void Factory_Uses_Npgsql_When_Postgres_ConnectionString_Is_Provided()
    {
        var key = "ConnectionStrings__Default";
        var original = Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key, "Host=localhost;Username=test;Password=test;Database=testdb;Port=5432");
            var factory = new DesignTimeFactory();
            using var ctx = factory.CreateDbContext(Array.Empty<string>());
            ctx.Database.ProviderName.Should().NotBeNull();
            ctx.Database.ProviderName!.ToLowerInvariant().Should().Contain("npgsql");
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, original);
        }
    }
}

