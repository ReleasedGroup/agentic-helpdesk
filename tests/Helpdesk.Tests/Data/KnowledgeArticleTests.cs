using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Data;

public class KnowledgeArticleTests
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
    public void Created_Article_Has_UpdatedAt_Set()
    {
        using var db = CreateContext();
        var createdBefore = DateTime.UtcNow.AddSeconds(-5);

        var article = new KnowledgeArticle
        {
            Title = "Reset MFA",
            Content = "Steps to reset MFA for a user",
            Tags = "security,azure"
        };

        db.KnowledgeArticles.Add(article);
        db.SaveChanges();

        article.Id.Should().NotBe(Guid.Empty);
        article.UpdatedAt.Should().BeOnOrAfter(createdBefore);
        article.Published.Should().BeFalse();
    }
}
