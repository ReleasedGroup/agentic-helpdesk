using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Data;

public class AiAgentProfileTests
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
    public void Migration_Is_Discovered_And_Applies()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conn).Options;
        using var db = new ApplicationDbContext(opts);
        var known = db.Database.GetMigrations().ToArray();
        known.Should().Contain(m => m.Contains("AddAiAgentProfile"));
        db.Database.Migrate();
        // Ensure table exists by attempting insert round-trip
        var user = new ApplicationUser { UserName = "ai1@example", Email = "ai1@example" };
        db.Users.Add(user);
        db.SaveChanges();
        db.AiAgentProfiles.Add(new AiAgentProfile { UserId = user.Id, Name = "AI Bot", IsEnabled = false });
        db.SaveChanges();
        db.AiAgentProfiles.Count().Should().Be(1);
    }

    [Fact]
    public async Task Dao_Can_Create_Read_Update_Delete()
    {
        using var db = CreateContext();
        var dao = new AiAgentProfileDao(db);

        var user = new ApplicationUser { UserName = "ai2@example", Email = "ai2@example" };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var created = await dao.CreateAsync(user.Id, name: "AI Tier1 Bot", description: "Default", isEnabled: false);
        created.Id.Should().NotBe(Guid.Empty);

        var fetched = await dao.GetByUserIdAsync(user.Id);
        fetched.Should().NotBeNull();
        fetched!.Name.Should().Be("AI Tier1 Bot");
        fetched.IsEnabled.Should().BeFalse();

        // Update
        fetched.IsEnabled = true;
        await dao.UpdateAsync(fetched);
        var fetched2 = await dao.GetByUserIdAsync(user.Id);
        fetched2!.IsEnabled.Should().BeTrue();

        // List
        var list = await dao.ListAsync();
        list.Should().ContainSingle(p => p.UserId == user.Id);

        // Delete
        await dao.DeleteAsync(user.Id);
        var afterDelete = await dao.GetByUserIdAsync(user.Id);
        afterDelete.Should().BeNull();
    }

    [Fact]
    public async Task Enforces_One_Profile_Per_User()
    {
        using var db = CreateContext();
        var dao = new AiAgentProfileDao(db);
        var user = new ApplicationUser { UserName = "ai3@example", Email = "ai3@example" };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        await dao.CreateAsync(user.Id, name: "Bot1");

        // Second create for same user should violate unique index
        Func<Task> duplicate = async () => await dao.CreateAsync(user.Id, name: "Bot2");
        await duplicate.Should().ThrowAsync<Exception>();
    }
}
