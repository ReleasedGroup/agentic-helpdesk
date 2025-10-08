using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class NotificationsApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public NotificationsApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task List_And_Mark_Read()
    {
        using var client = _factory.CreateClient();

        // Seed a user and notifications directly in the DB
        Guid userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            userId = Guid.NewGuid();
            db.Notifications.Add(new Notification { RecipientUserId = userId, Kind = "ticket.assigned", Payload = "Ticket #1 assigned" });
            db.Notifications.Add(new Notification { RecipientUserId = userId, Kind = "ticket.updated", Payload = "Ticket #1 updated" });
            await db.SaveChangesAsync();
        }

        var list = await client.GetFromJsonAsync<List<NotificationVm>>($"/api/notifications?userId={userId}");
        list.Should().NotBeNull();
        list!.Count.Should().Be(2);
        list.All(n => n.Unread).Should().BeTrue();

        // Mark first as read
        var first = list.First();
        var resp = await client.PostAsync($"/api/notifications/{first.Id}/read?userId={userId}", null);
        resp.EnsureSuccessStatusCode();

        var list2 = await client.GetFromJsonAsync<List<NotificationVm>>($"/api/notifications?userId={userId}");
        list2!.Count.Should().Be(2);
        list2!.Count(n => n.Unread).Should().Be(1);
    }

    private record NotificationVm(Guid Id, Guid RecipientUserId, string Kind, string? Payload, bool Unread, DateTime CreatedAt);
}

