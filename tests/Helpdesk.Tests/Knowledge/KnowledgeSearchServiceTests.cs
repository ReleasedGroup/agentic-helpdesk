using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Server.Knowledge;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Knowledge;

public class KnowledgeSearchServiceTests
{
    private static ApplicationDbContext CreateContext()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conn).Options;
        var db = new ApplicationDbContext(opts);
        db.Database.Migrate();
        return db;
    }

    [Fact]
    public async Task Ranks_title_matches_higher_than_content()
    {
        using var db = CreateContext();
        var svc = new DefaultKnowledgeSearchService(db);

        var acc = new CustomerAccount { Name = "Acme" };
        db.CustomerAccounts.Add(acc);
        db.SaveChanges();

        // Article A: query term in title
        db.KnowledgeArticles.Add(new KnowledgeArticle
        {
            CustomerAccountId = acc.Id,
            Title = "Reset VPN Adapter",
            Content = "Steps to reset network adapter on Windows",
            Tags = "vpn,windows",
            Published = true
        });

        // Article B: query term only in content
        db.KnowledgeArticles.Add(new KnowledgeArticle
        {
            CustomerAccountId = acc.Id,
            Title = "Network Troubleshooting",
            Content = "When VPN fails, try rebooting the service",
            Tags = "network",
            Published = true
        });
        db.SaveChanges();

        var results = await svc.SearchAsync(acc.Id, "vpn", maxResults: 5, ct: default);
        results.Should().HaveCountGreaterThan(0);
        results.First().Title.Should().ContainEquivalentOf("VPN");
    }

    [Fact]
    public async Task Includes_customerAccountId_in_urls_for_scoped_articles()
    {
        using var db = CreateContext();
        var svc = new DefaultKnowledgeSearchService(db);

        var acc = new CustomerAccount { Name = "Umbrella" };
        db.CustomerAccounts.Add(acc);
        db.SaveChanges();

        var art = db.KnowledgeArticles.Add(new KnowledgeArticle
        {
            CustomerAccountId = acc.Id,
            Title = "VPN Help",
            Content = "Check logs",
            Published = true
        }).Entity;
        db.SaveChanges();

        var results = await svc.SearchAsync(acc.Id, "vpn", maxResults: 5, ct: default);
        results.Should().NotBeEmpty();
        results[0].Url.Should().Contain(art.Id.ToString());
        results[0].Url.Should().Contain(acc.Id.ToString());
    }
}
