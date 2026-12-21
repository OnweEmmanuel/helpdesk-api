using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Xunit;

namespace Helpdesk.Api.Tests.Integration;

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
}

public sealed class ApiFixture : IAsyncLifetime
{
    public const string AgentEmail = "agent@helpdesk.local";
    public const string AgentPassword = "Agent123!";
    public const string CustomerPassword = "Customer123!";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("helpdesk_tests")
        .WithUsername("helpdesk")
        .WithPassword("helpdesk_test")
        .Build();

    private WebApplicationFactory<Program>? _factory;

    public HttpClient Client { get; private set; } = null!;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _database.StartAsync();
        ConnectionString = _database.GetConnectionString();
        _factory = CreateFactory(ConnectionString);
        Client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
    }

    public static WebApplicationFactory<Program> CreateFactory(string connectionString, int authPermitLimit = 1000)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, configuration) =>
                {
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = connectionString,
                        ["Jwt:Key"] = "integration-test-signing-key-that-is-long-enough-1234567890",
                        ["Jwt:Issuer"] = "helpdesk-api-tests",
                        ["Jwt:Audience"] = "helpdesk-api-tests",
                        ["Jwt:ExpiryMinutes"] = "60",
                        ["Seed:AgentEmail"] = AgentEmail,
                        ["Seed:AgentPassword"] = AgentPassword,
                        ["RateLimiting:AuthPermitLimit"] = authPermitLimit.ToString(CultureInfo.InvariantCulture),
                        ["RateLimiting:AuthWindowSeconds"] = "60",
                        ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Warning"
                    });
                });
            });
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _database.DisposeAsync();
    }
}
