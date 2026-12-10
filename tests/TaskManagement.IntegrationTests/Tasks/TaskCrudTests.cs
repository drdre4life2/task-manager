using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using TaskManagement.Application.Auth;
using Xunit;

namespace TaskManagement.IntegrationTests.Tasks;

public sealed class TaskCrudTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private const string TasksPath = "/api/tasks";

    [Fact]
    public async Task Create_returns_a_detail_url_and_the_generated_version_with_the_deadline_in_utc()
    {
        using var client = fixture.CreateClient();
        var userId = await SignInAsync(client);
        var dueDate = fixture.Clock.GetUtcNow().AddDays(1).ToOffset(TimeSpan.FromHours(5.5));

        using var response = await client.PostAsJsonAsync(TasksPath, new
        {
            title = "  Plan the release  ",
            description = "Prepare the checklist.",
            dueDateUtc = dueDate,
            priority = "High"
        });
        var created = await ReadTaskAsync(response, HttpStatusCode.Created);

        Assert.Equal(userId, created.UserId);
        Assert.Equal("Plan the release", created.Title);
        Assert.Equal("Prepare the checklist.", created.Description);
        Assert.Equal(dueDate.ToUniversalTime(), created.DueDateUtc);
        Assert.Equal(TimeSpan.Zero, created.DueDateUtc.Offset);
        Assert.Equal("High", created.Priority);
        Assert.Equal("Pending", created.Status);
        Assert.Equal(8, Convert.FromBase64String(created.RowVersion).Length);
        var location = Assert.IsType<Uri>(response.Headers.Location);
        Assert.Equal(TaskPath(created.Id), location.AbsolutePath);

        using var detail = await client.GetAsync(location);
        Assert.Equal(created, await ReadTaskAsync(detail, HttpStatusCode.OK));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-base64")]
    [InlineData("AQIDBA==")]
    public async Task Update_requires_a_well_formed_eight_byte_row_version(string? rowVersion)
    {
        using var client = fixture.CreateClient();
        await SignInAsync(client);
        var task = await CreateAsync(client);
        var payload = new Dictionary<string, object?>
        {
            ["title"] = "Unaccepted edit",
            ["dueDateUtc"] = task.DueDateUtc,
            ["priority"] = "Medium",
            ["status"] = "Pending"
        };
        if (rowVersion is not null)
        {
            payload["rowVersion"] = rowVersion;
        }

        using var response = await client.PutAsJsonAsync(TaskPath(task.Id), payload);
        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty("rowVersion").EnumerateArray());

        using var detail = await client.GetAsync(TaskPath(task.Id));
        Assert.Equal(task, await ReadTaskAsync(detail, HttpStatusCode.OK));
    }

    [Fact]
    public async Task Stale_save_returns_a_conflict_and_retry_with_fresh_version_succeeds()
    {
        using var clientA = fixture.CreateClient();
        using var clientB = fixture.CreateClient();
        await SignInAsync(clientA);
        clientB.DefaultRequestHeaders.Authorization = clientA.DefaultRequestHeaders.Authorization;
        var task = await CreateAsync(clientA);
        var path = TaskPath(task.Id);

        using var initialA = await clientA.GetAsync(path);
        using var initialB = await clientB.GetAsync(path);
        var readA = await ReadTaskAsync(initialA, HttpStatusCode.OK);
        var readB = await ReadTaskAsync(initialB, HttpStatusCode.OK);
        Assert.Equal(readA.RowVersion, readB.RowVersion);

        using var savedA = await clientA.PutAsJsonAsync(path, Edit(readA, "Saved by A"));
        var winningTask = await ReadTaskAsync(savedA, HttpStatusCode.OK);
        Assert.NotEqual(readA.RowVersion, winningTask.RowVersion);
        Assert.Equal("Saved by A", winningTask.Title);

        using var rejected = await clientB.PutAsJsonAsync(path, Edit(readB, "Stale edit by B"));
        await ReadProblemAsync(rejected, HttpStatusCode.Conflict);
        using var readAfterConflict = await clientB.GetAsync(path);
        var fresh = await ReadTaskAsync(readAfterConflict, HttpStatusCode.OK);
        Assert.Equal(winningTask, fresh);

        using var retried = await clientB.PutAsJsonAsync(path, Edit(fresh, "Fresh edit by B"));
        var final = await ReadTaskAsync(retried, HttpStatusCode.OK);
        Assert.Equal("Fresh edit by B", final.Title);
        Assert.Equal("Edited description", final.Description);
        Assert.Equal("High", final.Priority);
        Assert.Equal("InProgress", final.Status);
        Assert.Equal(task.CreatedAtUtc, final.CreatedAtUtc);
        Assert.NotEqual(fresh.RowVersion, final.RowVersion);
    }

    [Fact]
    public async Task Delete_removes_the_owned_task_and_subsequent_requests_return_not_found()
    {
        using var client = fixture.CreateClient();
        await SignInAsync(client);
        var task = await CreateAsync(client);
        var path = TaskPath(task.Id);

        using var deleted = await client.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await deleted.Content.ReadAsStringAsync());
        using var fetch = await client.GetAsync(path);
        using var repeated = await client.DeleteAsync(path);
        await ReadProblemAsync(fetch, HttpStatusCode.NotFound);
        await ReadProblemAsync(repeated, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Foreign_ids_and_forged_owner_input_cannot_change_task_scope()
    {
        using var clientA = fixture.CreateClient();
        using var clientB = fixture.CreateClient();
        var ownerA = await SignInAsync(clientA);
        var ownerB = await SignInAsync(clientB);
        var taskB = await CreateAsync(clientB);
        Assert.Equal(ownerB, taskB.UserId);

        var forgedQuery = $"?userId={ownerB}";
        var foreignPath = TaskPath(taskB.Id) + forgedQuery;
        var missingPath = TaskPath(Guid.NewGuid()) + forgedQuery;
        using var foreignGet = await clientA.GetAsync(foreignPath);
        using var missingGet = await clientA.GetAsync(missingPath);
        await AssertEquivalentNotFoundProblemsAsync(foreignGet, missingGet);

        var foreignEdit = Edit(taskB, "Forbidden edit", ownerB);
        using var foreignPut = await clientA.PutAsJsonAsync(foreignPath, foreignEdit);
        using var missingPut = await clientA.PutAsJsonAsync(missingPath, foreignEdit);
        await AssertEquivalentNotFoundProblemsAsync(foreignPut, missingPut);

        using var foreignDelete = await clientA.DeleteAsync(foreignPath);
        using var missingDelete = await clientA.DeleteAsync(missingPath);
        await AssertEquivalentNotFoundProblemsAsync(foreignDelete, missingDelete);

        using var spoofedCreate = await clientA.PostAsJsonAsync(TasksPath + forgedQuery, new
        {
            title = "Created by A",
            dueDateUtc = taskB.DueDateUtc,
            priority = "Low",
            userId = ownerB
        });
        var taskA = await ReadTaskAsync(spoofedCreate, HttpStatusCode.Created);
        Assert.Equal(ownerA, taskA.UserId);
        using var spoofedEdit = await clientA.PutAsJsonAsync(TaskPath(taskA.Id) + forgedQuery,
            Edit(taskA, "Still owned by A", ownerB));
        var editedTaskA = await ReadTaskAsync(spoofedEdit, HttpStatusCode.OK);
        Assert.Equal(ownerA, editedTaskA.UserId);

        using var taskAViewedByB = await clientB.GetAsync(TaskPath(taskA.Id));
        await ReadProblemAsync(taskAViewedByB, HttpStatusCode.NotFound);
        using var taskBViewedByB = await clientB.GetAsync(TaskPath(taskB.Id));
        Assert.Equal(taskB, await ReadTaskAsync(taskBViewedByB, HttpStatusCode.OK));
    }

    private async Task<TaskResponse> CreateAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync(TasksPath, new
        {
            title = "Original task",
            dueDateUtc = fixture.Clock.GetUtcNow().AddDays(1),
            priority = "Medium"
        });
        return await ReadTaskAsync(response, HttpStatusCode.Created);
    }

    private static async Task<Guid> SignInAsync(HttpClient client)
    {
        var email = $"task-crud-{Guid.NewGuid():N}@example.com";
        const string password = "A task-specific integration test password";
        using var registration = await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Task CRUD User",
            email,
            password
        });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var user = await registration.Content.ReadFromJsonAsync<JsonElement>();

        using var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var access = await login.Content.ReadFromJsonAsync<IssuedAccessToken>();
        Assert.NotNull(access);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access.AccessToken);
        return user.GetProperty("id").GetGuid();
    }

    private static string TaskPath(Guid id) => $"{TasksPath}/{id}";

    private static object Edit(TaskResponse original, string title, Guid? userId = null) => new
    {
        title,
        description = "Edited description",
        dueDateUtc = original.DueDateUtc,
        priority = "High",
        status = "InProgress",
        original.RowVersion,
        userId
    };

    private static async Task<TaskResponse> ReadTaskAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        var task = await response.Content.ReadFromJsonAsync<TaskResponse>();
        return Assert.IsType<TaskResponse>(task);
    }

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        return problem;
    }

    private static async Task AssertEquivalentNotFoundProblemsAsync(HttpResponseMessage first, HttpResponseMessage second)
    {
        var firstProblem = await ReadProblemAsync(first, HttpStatusCode.NotFound);
        var secondProblem = await ReadProblemAsync(second, HttpStatusCode.NotFound);
        Assert.Equal(PublicProblemFields(firstProblem), PublicProblemFields(secondProblem));
    }

    private static string[] PublicProblemFields(JsonElement problem) => problem.EnumerateObject()
        .Where(property => property.Name != "traceId")
        .OrderBy(property => property.Name, StringComparer.Ordinal)
        .Select(property => property.ToString())
        .ToArray();

    private sealed record TaskResponse(Guid Id, Guid UserId, string Title, string? Description, DateTimeOffset DueDateUtc,
        string Priority, string Status, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, string RowVersion);
}
