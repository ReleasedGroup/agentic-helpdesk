using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Data;

public class ApplicationUserTests
{
    private static ApplicationDbContext CreateContext()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;

        var ctx = new ApplicationDbContext(opts);
        ctx.Database.Migrate();
        return ctx;
    }

    [Fact]
    public void Can_Set_And_Query_CustomerAccountId_On_User()
    {
        using var db = CreateContext();

        var acc = new CustomerAccount { Name = "Stark Industries" };
        db.CustomerAccounts.Add(acc);
        db.SaveChanges();

        var user = new ApplicationUser
        {
            UserName = "tony",
            Email = "tony@stark.example",
            CustomerAccountId = acc.Id
        };
        db.Users.Add(user);
        db.SaveChanges();

        var loaded = db.Users.First(u => u.Id == user.Id);
        loaded.CustomerAccountId.Should().Be(acc.Id);

        // Support null (unlinked) as well
        var user2 = new ApplicationUser { UserName = "jarvis", Email = "jarvis@example", CustomerAccountId = null };
        db.Users.Add(user2);
        db.SaveChanges();

        var loaded2 = db.Users.First(u => u.Id == user2.Id);
        loaded2.CustomerAccountId.Should().BeNull();
    }
}

