using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Helpdesk.Api.Tests.Integration;

[Collection("api")]
public sealed class HelpdeskApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ApiFixture _fixture;

    public HelpdeskApiTests(ApiFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Health_ReturnsHealthy()
    {
        var response = await _fixture.Client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Auth_RegisterLoginMe_AndFailureCases()
    {
        var email = UniqueEmail("auth");
        var id = await RegisterAsync(email);

        Assert.False(string.IsNullOrWhiteSpace(id));

        var duplicate = await _fixture.Client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = ApiFixture.CustomerPassword
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var weakPassword = await _fixture.Client.PostAsJsonAsync("/api/auth/register", new
        {
            email = UniqueEmail("weak"),
            password = "short"
        });
        Assert.Equal(HttpStatusCode.BadRequest, weakPassword.StatusCode);
        Assert.Equal("application/problem+json", weakPassword.Content.Headers.ContentType?.MediaType);

        var badLogin = await _fixture.Client.PostAsJsonAsync("/api/auth/login", new
        {
            email,
            password = "WrongPassword1!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

        var token = await LoginAsync(email, ApiFixture.CustomerPassword);

        var meWithoutToken = await _fixture.Client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, meWithoutToken.StatusCode);

        var meResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, "/api/auth/me", token));
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var me = await ReadAsync<MeResponse>(meResponse);
        Assert.Equal(email, me.Email);
        Assert.Equal(id, me.Id);
        Assert.Contains("Customer", me.Roles);
    }

    [Fact]
    public async Task Tickets_CustomerOwnershipAndRoleRules()
    {
        var ownerEmail = UniqueEmail("owner");
        var otherEmail = UniqueEmail("other");
        var ownerToken = await RegisterAndLoginAsync(ownerEmail);
        var otherToken = await RegisterAndLoginAsync(otherEmail);

        var createResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, "/api/tickets", ownerToken, new
        {
            title = "Cannot log in to portal",
            description = "I get an error every time I try to sign in."
        }));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await ReadAsync<TicketDetail>(createResponse);
        Assert.Equal("Open", created.Status);
        Assert.Equal("Medium", created.Priority);
        Assert.Empty(created.Comments);

        var otherGet = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, $"/api/tickets/{created.Id}", otherToken));
        Assert.Equal(HttpStatusCode.NotFound, otherGet.StatusCode);

        var otherComment = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, $"/api/tickets/{created.Id}/comments", otherToken, new
        {
            body = "Snooping"
        }));
        Assert.Equal(HttpStatusCode.NotFound, otherComment.StatusCode);

        var otherListResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, "/api/tickets", otherToken));
        Assert.Equal(HttpStatusCode.OK, otherListResponse.StatusCode);
        var otherList = await ReadAsync<PagedTickets>(otherListResponse);
        Assert.Equal(0, otherList.TotalCount);

        var ownerPatch = await _fixture.Client.SendAsync(Authorized(HttpMethod.Patch, $"/api/tickets/{created.Id}", ownerToken, new
        {
            status = "InProgress"
        }));
        Assert.Equal(HttpStatusCode.Forbidden, ownerPatch.StatusCode);

        var ownerComment = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, $"/api/tickets/{created.Id}/comments", ownerToken, new
        {
            body = "Adding more detail."
        }));
        Assert.Equal(HttpStatusCode.Created, ownerComment.StatusCode);

        var detailResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, $"/api/tickets/{created.Id}", ownerToken));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await ReadAsync<TicketDetail>(detailResponse);
        Assert.Single(detail.Comments);
        Assert.Equal("Adding more detail.", detail.Comments[0].Body);

        var listResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, "/api/tickets", ownerToken));
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await ReadAsync<PagedTickets>(listResponse);
        Assert.Equal(1, list.TotalCount);
        Assert.Equal(created.Id, Assert.Single(list.Items).Id);
    }

    [Fact]
    public async Task Tickets_AgentCanTriageAndClosedTicketsAreReadOnly()
    {
        var ownerToken = await RegisterAndLoginAsync(UniqueEmail("triage-owner"));
        var agentToken = await LoginAsync(ApiFixture.AgentEmail, ApiFixture.AgentPassword);

        var agentCreate = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, "/api/tickets", agentToken, new
        {
            title = "Agent should not create",
            description = "Agents cannot create tickets in this API."
        }));
        Assert.Equal(HttpStatusCode.Forbidden, agentCreate.StatusCode);

        var ticket = await CreateTicketAsync(ownerToken, "Laptop will not boot", "The laptop shows a black screen after the logo.");

        var agentListResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, "/api/tickets", agentToken));
        Assert.Equal(HttpStatusCode.OK, agentListResponse.StatusCode);
        var agentList = await ReadAsync<PagedTickets>(agentListResponse);
        Assert.Contains(agentList.Items, item => item.Id == ticket.Id);

        var patchResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Patch, $"/api/tickets/{ticket.Id}", agentToken, new
        {
            status = "InProgress",
            priority = "High"
        }));
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);
        var patched = await ReadAsync<TicketDetail>(patchResponse);
        Assert.Equal("InProgress", patched.Status);
        Assert.Equal("High", patched.Priority);

        var agentComment = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, $"/api/tickets/{ticket.Id}/comments", agentToken, new
        {
            body = "Checking the power adapter."
        }));
        Assert.Equal(HttpStatusCode.Created, agentComment.StatusCode);

        var ownerComment = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, $"/api/tickets/{ticket.Id}/comments", ownerToken, new
        {
            body = "Thanks for looking into it."
        }));
        Assert.Equal(HttpStatusCode.Created, ownerComment.StatusCode);

        var closeResponse = await _fixture.Client.SendAsync(Authorized(HttpMethod.Patch, $"/api/tickets/{ticket.Id}", agentToken, new
        {
            status = "Closed"
        }));
        Assert.Equal(HttpStatusCode.OK, closeResponse.StatusCode);
        var closed = await ReadAsync<TicketDetail>(closeResponse);
        Assert.Equal("Closed", closed.Status);

        var updateClosed = await _fixture.Client.SendAsync(Authorized(HttpMethod.Patch, $"/api/tickets/{ticket.Id}", agentToken, new
        {
            priority = "Low"
        }));
        Assert.Equal(HttpStatusCode.Conflict, updateClosed.StatusCode);

        var commentClosed = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, $"/api/tickets/{ticket.Id}/comments", ownerToken, new
        {
            body = "One more thing."
        }));
        Assert.Equal(HttpStatusCode.Conflict, commentClosed.StatusCode);

        var readClosed = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, $"/api/tickets/{ticket.Id}", ownerToken));
        Assert.Equal(HttpStatusCode.OK, readClosed.StatusCode);
    }

    [Fact]
    public async Task Tickets_ListSupportsFiltersAndPagination()
    {
        var ownerToken = await RegisterAndLoginAsync(UniqueEmail("paging"));
        var agentToken = await LoginAsync(ApiFixture.AgentEmail, ApiFixture.AgentPassword);

        var first = await CreateTicketAsync(ownerToken, "First ticket", "Description for the first ticket.");
        var second = await CreateTicketAsync(ownerToken, "Second ticket", "Description for the second ticket.");
        var third = await CreateTicketAsync(ownerToken, "Third ticket", "Description for the third ticket.");

        await PatchTicketAsync(agentToken, first.Id, "InProgress", "High");
        await PatchTicketAsync(agentToken, second.Id, "Resolved", "High");
        await PatchTicketAsync(agentToken, third.Id, "Open", "Low");

        var pageOne = await GetListAsync(ownerToken, "?page=1&pageSize=2");
        Assert.Equal(3, pageOne.TotalCount);
        Assert.Equal(2, pageOne.TotalPages);
        Assert.Equal(2, pageOne.Items.Count);

        var pageTwo = await GetListAsync(ownerToken, "?page=2&pageSize=2");
        Assert.Equal(3, pageTwo.TotalCount);
        Assert.Single(pageTwo.Items);

        var highPriority = await GetListAsync(ownerToken, "?priority=High");
        Assert.Equal(2, highPriority.TotalCount);
        Assert.All(highPriority.Items, item => Assert.Equal("High", item.Priority));

        var resolved = await GetListAsync(ownerToken, "?status=Resolved");
        var resolvedTicket = Assert.Single(resolved.Items);
        Assert.Equal(second.Id, resolvedTicket.Id);
    }

    [Fact]
    public async Task AuthEndpoints_RateLimitRepeatedAttempts()
    {
        await using var factory = ApiFixture.CreateFactory(_fixture.ConnectionString, authPermitLimit: 2);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var unauthorized = await client.PostAsJsonAsync("/api/auth/login", new
            {
                email = "nobody@example.com",
                password = "WrongPassword1!"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        }

        var limited = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "nobody@example.com",
            password = "WrongPassword1!"
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await limited.Content.ReadAsStringAsync());
        Assert.Equal(429, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Too many requests", document.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task ValidationErrors_ReturnProblemDetails()
    {
        var ownerToken = await RegisterAndLoginAsync(UniqueEmail("validation"));
        var agentToken = await LoginAsync(ApiFixture.AgentEmail, ApiFixture.AgentPassword);

        var invalidCreate = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, "/api/tickets", ownerToken, new
        {
            title = "bad",
            description = "short"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, invalidCreate.StatusCode);
        Assert.Equal("application/problem+json", invalidCreate.Content.Headers.ContentType?.MediaType);

        using (var document = JsonDocument.Parse(await invalidCreate.Content.ReadAsStringAsync()))
        {
            Assert.True(document.RootElement.TryGetProperty("errors", out var errors));
            Assert.True(errors.TryGetProperty("Title", out _));
            Assert.True(errors.TryGetProperty("Description", out _));
        }

        var ticket = await CreateTicketAsync(ownerToken, "Valid ticket title", "Valid ticket description for testing.");

        var emptyPatch = await _fixture.Client.SendAsync(Authorized(HttpMethod.Patch, $"/api/tickets/{ticket.Id}", agentToken, new { }));
        Assert.Equal(HttpStatusCode.BadRequest, emptyPatch.StatusCode);

        var invalidPageSize = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, "/api/tickets?pageSize=100", ownerToken));
        Assert.Equal(HttpStatusCode.BadRequest, invalidPageSize.StatusCode);

        var invalidStatusFilter = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, "/api/tickets?status=Nope", ownerToken));
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatusFilter.StatusCode);

        var emptyComment = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, $"/api/tickets/{ticket.Id}/comments", ownerToken, new
        {
            body = ""
        }));
        Assert.Equal(HttpStatusCode.BadRequest, emptyComment.StatusCode);
    }

    private static string UniqueEmail(string prefix)
    {
        return $"{prefix}-{Guid.NewGuid():N}@example.com";
    }

    private async Task<string> RegisterAsync(string email)
    {
        var response = await _fixture.Client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = ApiFixture.CustomerPassword
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<RegisterResult>(JsonOptions);
        return body!.Id;
    }

    private async Task<string> RegisterAndLoginAsync(string email)
    {
        await RegisterAsync(email);
        return await LoginAsync(email, ApiFixture.CustomerPassword);
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var response = await _fixture.Client.PostAsJsonAsync("/api/auth/login", new
        {
            email,
            password
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<LoginResult>(JsonOptions);
        return body!.AccessToken;
    }

    private async Task<TicketDetail> CreateTicketAsync(string token, string title, string description)
    {
        var response = await _fixture.Client.SendAsync(Authorized(HttpMethod.Post, "/api/tickets", token, new
        {
            title,
            description
        }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<TicketDetail>(response);
    }

    private async Task PatchTicketAsync(string token, Guid id, string? status, string? priority)
    {
        var response = await _fixture.Client.SendAsync(Authorized(HttpMethod.Patch, $"/api/tickets/{id}", token, new
        {
            status,
            priority
        }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<PagedTickets> GetListAsync(string token, string query)
    {
        var response = await _fixture.Client.SendAsync(Authorized(HttpMethod.Get, $"/api/tickets{query}", token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<PagedTickets>(response);
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string requestUri, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (body is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(body, JsonOptions),
                Encoding.UTF8,
                "application/json");
        }

        return request;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new InvalidOperationException($"Could not deserialize {typeof(T).Name} from '{json}'.");
    }

    private sealed record RegisterResult(string Id, string Email);

    private sealed record LoginResult(string AccessToken, DateTimeOffset ExpiresAtUtc, string TokenType);

    private sealed record MeResponse(string Id, string Email, List<string> Roles);

    private sealed record TicketSummary(
        Guid Id,
        string Title,
        string Status,
        string Priority,
        string CreatedByUserId,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc);

    private sealed record TicketDetail(
        Guid Id,
        string Title,
        string Description,
        string Status,
        string Priority,
        string CreatedByUserId,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc,
        List<CommentDto> Comments);

    private sealed record CommentDto(Guid Id, string AuthorId, string Body, DateTimeOffset CreatedAtUtc);

    private sealed record PagedTickets(
        List<TicketSummary> Items,
        int Page,
        int PageSize,
        int TotalCount,
        int TotalPages);
}
