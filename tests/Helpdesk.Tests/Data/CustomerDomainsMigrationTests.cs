using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Data;

public class CustomerDomainsMigrationTests
{
    [Fact]
    public void Migration_Is_Discovered_And_Applies()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conn).Options;
        using var db = new ApplicationDbContext(opts);
        var known = db.Database.GetMigrations().ToArray();
        known.Should().Contain(m => m.Contains("AddCustomerDomains"));
        db.Database.Migrate();
        // Try to insert a domain row to ensure table exists
        var acc = new CustomerAccount { Name = "TestCo" };
        db.CustomerAccounts.Add(acc);
        db.SaveChanges();
        db.CustomerDomains.Add(new CustomerDomain { CustomerAccountId = acc.Id, Domain = "testco.test" });
        db.SaveChanges();
    }
}

