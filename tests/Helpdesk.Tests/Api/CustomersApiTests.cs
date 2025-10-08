using System.Net.Http.Json;
using FluentAssertions;
using Helpdesk.Server.Data;
using Helpdesk.Shared.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests.Api;

public class CustomersApiTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    public CustomersApiTests(CustomWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Create_List_AddDomain_Works()
    {
        using var client = _factory.CreateClient();

        // Create
        var createResp = await client.PostAsJsonAsync("/api/customers", new CustomerCreateRequest("Wayne Enterprises", "Active"));
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<CustomerSummary>();
        created.Should().NotBeNull();
        created!.Name.Should().Be("Wayne Enterprises");
        created.Domains.Should().BeEmpty();

        // Add domain
        var addDom = await client.PostAsJsonAsync($"/api/customers/{created.Id}/domains", new CustomerDomainCreateRequest("wayne.com"));
        addDom.EnsureSuccessStatusCode();

        // List customers should include the domain
        var list = await client.GetFromJsonAsync<List<CustomerSummary>>("/api/customers");
        list.Should().NotBeNull();
        list!.Any(c => c.Id == created.Id && c.Domains.Contains("wayne.com")).Should().BeTrue();
    }

    [Fact]
    public async Task Delete_Domain_And_Customer_Works()
    {
        using var client = _factory.CreateClient();

        // Create customer and add a domain
        var createResp = await client.PostAsJsonAsync("/api/customers", new CustomerCreateRequest("Delete Me Co", "Active"));
        createResp.EnsureSuccessStatusCode();
        var created = await createResp.Content.ReadFromJsonAsync<CustomerSummary>();
        created.Should().NotBeNull();

        var addDom = await client.PostAsJsonAsync($"/api/customers/{created!.Id}/domains", new CustomerDomainCreateRequest("deleteme.test"));
        addDom.EnsureSuccessStatusCode();

        // Get domains and delete the specific one
        var domains = await client.GetFromJsonAsync<List<CustomerDomainDto>>($"/api/customers/{created.Id}/domains");
        domains.Should().NotBeNull();
        var dom = domains!.FirstOrDefault(d => d.Domain == "deleteme.test");
        dom.Should().NotBeNull();

        var delDom = await client.DeleteAsync($"/api/customers/{created.Id}/domains/{dom!.Id}");
        delDom.EnsureSuccessStatusCode();

        // Customer should have no domains in the summary list
        var listAfter = await client.GetFromJsonAsync<List<CustomerSummary>>("/api/customers");
        listAfter!.First(c => c.Id == created.Id).Domains.Should().NotContain("deleteme.test");

        // Now delete the customer
        var delCust = await client.DeleteAsync($"/api/customers/{created.Id}");
        delCust.EnsureSuccessStatusCode();

        var listFinal = await client.GetFromJsonAsync<List<CustomerSummary>>("/api/customers");
        listFinal!.Any(c => c.Id == created.Id).Should().BeFalse();
    }
}
