using FluentAssertions;
using Helpdesk.Server.Data;

namespace Helpdesk.Tests.Data;

public class DesignTimeFactoryTests
{
    [Fact]
    public void Factory_Uses_Sqlite_By_Default()
    {
        // Ensure ambient CI env vars don't influence the default-path assertion
        var keyA = "ConnectionStrings__Default";
        var keyB = "ConnectionStrings:Default";
        var originalA = Environment.GetEnvironmentVariable(keyA);
        var originalB = Environment.GetEnvironmentVariable(keyB);
        try
        {
            Environment.SetEnvironmentVariable(keyA, null);
            Environment.SetEnvironmentVariable(keyB, null);

            var factory = new DesignTimeFactory();
            using var ctx = factory.CreateDbContext(Array.Empty<string>());
            ctx.Database.ProviderName.Should().NotBeNull();
            ctx.Database.ProviderName!.ToLowerInvariant().Should().Contain("sqlite");
        }
        finally
        {
            Environment.SetEnvironmentVariable(keyA, originalA);
            Environment.SetEnvironmentVariable(keyB, originalB);
        }
    }
}
