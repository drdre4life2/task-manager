using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskManagement.Api.Auth;
using TaskManagement.Infrastructure.Persistence;
using TaskManagement.IntegrationTests.Problems;
using Testcontainers.MsSql;
using Xunit;

namespace TaskManagement.IntegrationTests;

public sealed class SqlServerFixture : IAsyncLifetime
{
    internal const string TestIssuer = "TaskManagement.Tests";
    internal const string TestAudience = "TaskManagement.TestClient";
    internal const string TestSigningKey = "integration-only-signing-key-material-at-least-32-bytes";
    private const string SqlServerImage = "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04";
    private MsSqlContainer? _container;
    private WebApplicationFactory<Program>? _factory;

    public IServiceProvider Services =>
        _factory?.Services ?? throw new InvalidOperationException("The SQL Server fixture has not been initialized.");

    internal TestClock Clock { get; } = new();

    internal SqlCommandCapture SqlCommands { get; } = new();

    internal HttpClient CreateClient() =>
        (_factory ?? throw new InvalidOperationException("The SQL Server fixture has not been initialized."))
        .CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false
        });

    public async Task InitializeAsync()
    {
        _container = new MsSqlBuilder(SqlServerImage)
            .WithDatabase($"TaskManagementIntegration_{Guid.NewGuid():N}")
            .WithPassword($"Test!{Guid.NewGuid():N}")
            .Build();
        await _container.StartAsync();

        var connectionString = _container.GetConnectionString();
        _factory = new SqlServerApplicationFactory(connectionString, Clock, SqlCommands);

        await using var scope = Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedConnection = new SqlConnectionStringBuilder(connectionString);
        var actualConnection = new SqlConnectionStringBuilder(context.Database.GetConnectionString());
        if (actualConnection.DataSource != expectedConnection.DataSource ||
            actualConnection.InitialCatalog != expectedConnection.InitialCatalog)
        {
            throw new InvalidOperationException("The integration database must be the fixture's SQL Server container.");
        }

        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (_factory is not null)
            {
                await _factory.DisposeAsync();
            }
        }
        finally
        {
            if (_container is not null)
            {
                await _container.DisposeAsync();
            }
        }
    }

    internal sealed class TestClock : TimeProvider
    {
        private long _ticks = DateTimeOffset.UtcNow.UtcTicks;

        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

        public void Advance(TimeSpan duration) => Interlocked.Add(ref _ticks, duration.Ticks);
    }

    private sealed class SqlServerApplicationFactory(string connectionString, TestClock clock, SqlCommandCapture sqlCommands)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Frontend:Origin"] = "https://localhost:3000" }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString)
                    .AddInterceptors(sqlCommands));
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.PostConfigure<AuthJwtOptions>(options =>
                {
                    options.Issuer = TestIssuer;
                    options.Audience = TestAudience;
                    options.SigningKey = TestSigningKey;
                });
                services.AddControllers().AddApplicationPart(typeof(ProblemProbeController).Assembly);
            });
        }
    }
}
