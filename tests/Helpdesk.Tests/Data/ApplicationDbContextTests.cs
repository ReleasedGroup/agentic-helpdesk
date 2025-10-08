using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Tests.Data;

public class ApplicationDbContextTests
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
    public void Can_Create_Ticket_With_Message_And_Tag()
    {
        using var db = CreateContext();

        var account = new CustomerAccount { Name = "Acme Corp" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var ticket = new Ticket
        {
            CustomerAccountId = account.Id,
            Number = 1,
            Title = "Printer not working",
            Description = "The printer is jammed"
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        var msg = new TicketMessage
        {
            TicketId = ticket.Id,
            CustomerAccountId = account.Id,
            AuthorType = MessageAuthorType.Customer,
            Body = "Please help"
        };
        db.TicketMessages.Add(msg);

        var tag = new Tag { CustomerAccountId = account.Id, Name = "hardware" };
        db.Tags.Add(tag);
        db.TicketTags.Add(new TicketTag
        {
            CustomerAccountId = account.Id,
            TicketId = ticket.Id,
            TagId = tag.Id
        });

        db.SaveChanges();

        var loaded = db.Tickets.Include(t => t.Messages).Include(t => t.Tags).First();
        loaded.Messages.Should().HaveCount(1);
        loaded.Tags.Should().HaveCount(1);
    }

    [Fact]
    public void Enforces_Ticket_Number_Uniqueness_Per_Account()
    {
        using var db = CreateContext();
        var a1 = new CustomerAccount { Name = "A1" };
        var a2 = new CustomerAccount { Name = "A2" };
        db.CustomerAccounts.AddRange(a1, a2);
        db.SaveChanges();

        db.Tickets.Add(new Ticket { CustomerAccountId = a1.Id, Number = 1, Title = "t1" });
        db.Tickets.Add(new Ticket { CustomerAccountId = a2.Id, Number = 1, Title = "t2" });
        db.SaveChanges();

        db.Tickets.Add(new Ticket { CustomerAccountId = a1.Id, Number = 1, Title = "dup" });
        Action act = () => db.SaveChanges();
        act.Should().Throw<DbUpdateException>();
    }

    [Fact]
    public void Enforces_Ticket_CustomerAccount_ForeignKey()
    {
        using var db = CreateContext();
        // Do not create a CustomerAccount; use a random GUID
        var unknownAccountId = Guid.NewGuid();
        db.Tickets.Add(new Ticket { CustomerAccountId = unknownAccountId, Number = 1, Title = "orphan" });
        Action act = () => db.SaveChanges();
        act.Should().Throw<DbUpdateException>();
    }

    [Fact]
    public void Enforces_TicketMessage_CustomerAccount_ForeignKey()
    {
        using var db = CreateContext();
        var account = new CustomerAccount { Name = "FK Test" };
        db.CustomerAccounts.Add(account);
        db.SaveChanges();

        var ticket = new Ticket { CustomerAccountId = account.Id, Number = 1, Title = "x" };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        // Create a message with a non-existent CustomerAccountId
        var orphanAccount = Guid.NewGuid();
        db.TicketMessages.Add(new TicketMessage
        {
            TicketId = ticket.Id,
            CustomerAccountId = orphanAccount,
            AuthorType = MessageAuthorType.Agent,
            Body = "hello"
        });
        Action act = () => db.SaveChanges();
        act.Should().Throw<DbUpdateException>();
    }
}
