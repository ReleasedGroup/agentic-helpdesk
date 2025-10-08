using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Data;

public class CustomerAccountDaoTests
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
    public async Task Create_And_Query_By_Id_And_Name()
    {
        using var db = CreateContext();
        var dao = new CustomerAccountDao(db);

        var created = await dao.CreateAsync("Acme Corp", externalRef: "ACME-001");
        created.Id.Should().NotBe(Guid.Empty);
        created.Name.Should().Be("Acme Corp");
        created.Status.Should().Be("Active");

        var byId = await dao.GetByIdAsync(created.Id);
        byId.Should().NotBeNull();
        byId!.Name.Should().Be("Acme Corp");

        var byName = await dao.FindByNameAsync("Acme Corp");
        byName.Should().NotBeNull();
        byName!.Id.Should().Be(created.Id);
    }

    [Fact]
    public async Task Search_Filters_And_Paginates()
    {
        using var db = CreateContext();
        var dao = new CustomerAccountDao(db);

        // Seed
        await dao.CreateAsync("Beta");
        await dao.CreateAsync("Gamma");
        await dao.CreateAsync("Acme");
        await dao.CreateAsync("Acme North");

        var all = await dao.SearchAsync(null);
        all.Should().HaveCount(4);

        var filtered = await dao.SearchAsync("Acme");
        filtered.Should().HaveCount(2);

        var page1 = await dao.SearchAsync(null, page: 1, pageSize: 2);
        var page2 = await dao.SearchAsync(null, page: 2, pageSize: 2);
        page1.Should().HaveCount(2);
        page2.Should().HaveCount(2);
        page1.Select(a => a.Id).Intersect(page2.Select(a => a.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateStatus_Changes_Status()
    {
        using var db = CreateContext();
        var dao = new CustomerAccountDao(db);
        var acc = await dao.CreateAsync("Contoso");

        await dao.UpdateStatusAsync(acc.Id, "Disabled");
        var reloaded = await dao.GetByIdAsync(acc.Id);
        reloaded!.Status.Should().Be("Disabled");
    }

    [Fact]
    public async Task Name_Index_Configured_And_Allows_Duplicates()
    {
        using var db = CreateContext();
        var index = db.Model.FindEntityType(typeof(CustomerAccount))!
            .GetIndexes()
            .FirstOrDefault(i => i.Properties.Any(p => p.Name == nameof(CustomerAccount.Name)));
        index.Should().NotBeNull("Name index should be configured on CustomerAccount");

        // Ensure duplicates are allowed (non-unique index)
        db.CustomerAccounts.Add(new CustomerAccount { Name = "Dup" });
        db.CustomerAccounts.Add(new CustomerAccount { Name = "Dup" });
        await db.SaveChangesAsync();
        db.CustomerAccounts.Count(a => a.Name == "Dup").Should().Be(2);
    }
}

