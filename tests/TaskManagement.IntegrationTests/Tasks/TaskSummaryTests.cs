using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Application.Tasks;
using TaskManagement.Domain.Tasks;
using TaskManagement.Infrastructure.Persistence;
using Xunit;
using Xunit.Abstractions;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.IntegrationTests.Tasks;

public sealed class TaskSummaryTests(SqlServerFixture fixture, ITestOutputHelper output) : IClassFixture<SqlServerFixture>
{
    private const string Password = "task summary test password";

    [Fact]
    public async Task Summary_uses_one_owner_scoped_aggregation_and_excludes_completed_and_exact_deadline()
    {
        using var owner = fixture.CreateClient();
        using var other = fixture.CreateClient();
        var ownerId = await SignIn(owner);
        var otherId = await SignIn(other);
        var now = fixture.Clock.GetUtcNow();

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.Tasks.AddRange(
                Create(ownerId, TaskStatus.Pending, now.AddTicks(-1), now),
                Create(ownerId, TaskStatus.Pending, now, now),
                Create(ownerId, TaskStatus.Pending, now.AddMinutes(1), now),
                Create(ownerId, TaskStatus.InProgress, now.AddHours(-1), now),
                Create(ownerId, TaskStatus.InProgress, now.AddHours(1), now),
                Create(ownerId, TaskStatus.Completed, now.AddDays(-1), now),
                Create(ownerId, TaskStatus.Completed, now.AddDays(1), now),
                Create(otherId, TaskStatus.Pending, now.AddDays(-1), now),
                Create(otherId, TaskStatus.InProgress, now.AddDays(-1), now),
                Create(otherId, TaskStatus.Completed, now.AddDays(-1), now));
            await context.SaveChangesAsync();
        }

        using (var capture = fixture.SqlCommands.BeginCapture())
        {
            var summary = await GetSummary(owner, $"/api/tasks/summary?userId={otherId:D}");
            Assert.Equal(new TaskSummary(7, 3, 2, 2, 2), summary);

            var command = Assert.Single(capture.Commands);
            output.WriteLine(command.Text);
            Assert.Contains("COUNT(*)", command.Text);
            Assert.Contains("COUNT(CASE", command.Text);
            Assert.Contains("GROUP BY", command.Text);
            Assert.Contains("[UserId] =", command.Text);
            Assert.Contains("[DueDateUtc] <", command.Text);
            Assert.DoesNotContain("[Title]", command.Text);
            Assert.DoesNotContain("[Description]", command.Text);
            Assert.Contains(ownerId, command.Parameters.Values);
            Assert.Contains(now, command.Parameters.Values);
            Assert.DoesNotContain(otherId, command.Parameters.Values);
        }

        Assert.Equal(new TaskSummary(3, 1, 1, 1, 2), await GetSummary(other));
    }

    [Fact]
    public async Task Summary_returns_five_zeroes_without_tasks()
    {
        using var client = fixture.CreateClient();
        await SignIn(client);

        Assert.Equal(new TaskSummary(0, 0, 0, 0, 0), await GetSummary(client));
    }

    [Fact]
    public async Task Summary_requires_authentication()
    {
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync("/api/tasks/summary");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    private static TaskItem Create(Guid ownerId, TaskStatus status, DateTimeOffset dueAt, DateTimeOffset now)
    {
        var task = TaskItem.Create(ownerId, "Test summary task", null, dueAt, TaskPriority.Medium, now.AddDays(-2));
        task.ChangeStatus(status, now.AddMinutes(-1));
        return task;
    }

    private static async Task<Guid> SignIn(HttpClient client)
    {
        var email = $"summary-{Guid.NewGuid():N}@example.com";
        var password = Password;
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new { fullName = "Task Summary Owner", email, password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var registered = await registration.Content.ReadFromJsonAsync<JsonElement>();

        using var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var auth = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.GetProperty("accessToken").GetString());
        return registered.GetProperty("id").GetGuid();
    }

    private static async Task<TaskSummary?> GetSummary(HttpClient client, string path = "/api/tasks/summary")
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<TaskSummary>();
    }
}
