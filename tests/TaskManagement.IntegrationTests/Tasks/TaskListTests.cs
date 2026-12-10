using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Application.Auth;
using TaskManagement.Domain.Tasks;
using TaskManagement.Infrastructure.Persistence;
using Xunit;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.IntegrationTests.Tasks;

public sealed class TaskListTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    [Theory]
    [InlineData("status=unknown", "status")]
    [InlineData("priority=99", "priority")]
    [InlineData("sortBy=title", "sortBy")]
    [InlineData("sortOrder=1", "sortOrder")]
    [InlineData("page=0", "page")]
    [InlineData("page=2147483648", "page")]
    [InlineData("pageSize=101", "pageSize")]
    public async Task Invalid_query_returns_400_problem_details(string query, string field)
    {
        using var client = fixture.CreateClient();
        await Authorize(client);
        using var response = await client.GetAsync($"/api/tasks?{query}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.Contains(problem.GetProperty("errors").EnumerateObject(),
            entry => string.Equals(entry.Name, field, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Search_matches_mixed_case_and_treats_wildcards_as_literals_within_owner_scope()
    {
        using var first = fixture.CreateClient();
        using var second = fixture.CreateClient();
        var firstId = await Authorize(first);
        var secondId = await Authorize(second);
        await Save(
            Item(firstId, @"Alpha 100%_ready [first]\"),
            Item(firstId, "alpha 100ABready first"),
            Item(firstId, "Beta"),
            Item(secondId, @"Alpha 100%_ready [second]\"));

        Assert.Equal(3, (await List(first)).GetProperty("totalCount").GetInt32());
        Assert.Equal([@"Alpha 100%_ready [second]\"], Titles(await List(second)));
        Assert.Equal(2, (await List(first, "search=aLpHa")).GetProperty("totalCount").GetInt32());
        Assert.Equal([@"Alpha 100%_ready [first]\"], Titles(await List(first, $"search={Uri.EscapeDataString("%_")}")));
        Assert.Equal([@"Alpha 100%_ready [first]\"], Titles(await List(first, $"search={Uri.EscapeDataString(@"[first]\")}")));
        Assert.Empty(Titles(await List(first, "search=absent")));
    }

    [Fact]
    public async Task Filters_compose_with_owner_scope_and_execute_count_and_page_in_sql()
    {
        using var client = fixture.CreateClient();
        using var foreign = fixture.CreateClient();
        var owner = await Authorize(client);
        var other = await Authorize(foreign);
        await Save(
            Item(owner, "Alpha one", TaskPriority.High, TaskStatus.Completed, dueDays: 1),
            Item(owner, "Alpha two", TaskPriority.High, TaskStatus.Completed, dueDays: 2),
            Item(owner, "Alpha low", TaskPriority.Low, TaskStatus.Completed, dueDays: 3),
            Item(owner, "Alpha pending", TaskPriority.High, TaskStatus.Pending, dueDays: 4),
            Item(owner, "Other high", TaskPriority.High, TaskStatus.Completed, dueDays: 5),
            Item(other, "Alpha foreign", TaskPriority.High, TaskStatus.Completed, dueDays: 6));

        Assert.Equal(4, (await List(client, "status=Completed")).GetProperty("totalCount").GetInt32());
        Assert.Equal(4, (await List(client, "priority=High")).GetProperty("totalCount").GetInt32());
        Assert.Equal(3, (await List(client, "status=Completed&priority=High")).GetProperty("totalCount").GetInt32());

        using var capture = fixture.SqlCommands.BeginCapture();
        var filtered = await List(client, "search=ALPHA&status=Completed&priority=High&sortBy=dueDate&sortOrder=desc&page=2&pageSize=1");
        Assert.Equal(["Alpha one"], Titles(filtered));
        Assert.Equal(2, filtered.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, filtered.GetProperty("totalPages").GetInt32());
        Assert.Equal(2, capture.Commands.Count);

        var count = capture.Commands[0].Text;
        var page = capture.Commands[1].Text;
        Assert.Contains("COUNT(*)", count);
        foreach (var sql in new[] { count, page })
        {
            Assert.Contains("[UserId] =", sql);
            Assert.Contains("COLLATE Latin1_General_100_CI_AS_SC LIKE", sql);
            Assert.Contains("ESCAPE", sql);
            Assert.Contains("[Status] =", sql);
            Assert.Contains("[Priority] =", sql);
        }

        Assert.Matches(@"ORDER BY \[\w+\]\.\[DueDateUtc\] DESC, \[\w+\]\.\[Id\]", page);
        Assert.Contains("OFFSET", page);
        Assert.Contains("FETCH NEXT", page);
        Assert.DoesNotContain("[RowVersion]", page);
        Assert.DoesNotContain("[Description]", page);
        Assert.DoesNotContain("[UpdatedAtUtc]", page);
    }

    [Fact]
    public async Task Paging_keeps_equal_due_dates_stable_and_handles_partial_and_out_of_range_pages()
    {
        using var client = fixture.CreateClient();
        var owner = await Authorize(client);
        await Save(Enumerable.Range(1, 12).Select(number => Item(owner, $"Item {number}")).ToArray());

        var complete = await List(client, "pageSize=12");
        var first = await List(client);
        var last = await List(client, "page=2");
        Assert.Equal(1, first.GetProperty("page").GetInt32());
        Assert.Equal(10, first.GetProperty("pageSize").GetInt32());
        Assert.Equal(12, first.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, first.GetProperty("totalPages").GetInt32());
        Assert.Equal(10, Titles(first).Length);
        Assert.Equal(2, Titles(last).Length);
        Assert.Equal(Titles(complete), Titles(first).Concat(Titles(last)));
        Assert.Equal(Titles(first), Titles(await List(client)));

        var beyond = await List(client, "page=2147483647&pageSize=100");
        Assert.Empty(Titles(beyond));
        Assert.Equal(12, beyond.GetProperty("totalCount").GetInt32());
        var empty = await List(client, "search=not-present");
        Assert.Empty(Titles(empty));
        Assert.Equal(0, empty.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, empty.GetProperty("totalPages").GetInt32());
    }

    [Theory]
    [InlineData("priority", "asc", "Low", "Medium", "High")]
    [InlineData("priority", "desc", "High", "Medium", "Low")]
    [InlineData("dueDate", "asc", "Medium", "High", "Low")]
    [InlineData("dueDate", "desc", "Low", "High", "Medium")]
    [InlineData("createdAt", "asc", "High", "Low", "Medium")]
    [InlineData("createdAt", "desc", "Medium", "Low", "High")]
    public async Task Sorting_orders_each_supported_field(string sort, string order, string first, string middle, string last)
    {
        using var client = fixture.CreateClient();
        var owner = await Authorize(client);
        await Save(
            Item(owner, "High", TaskPriority.High, dueDays: 2, createdDaysAgo: 3),
            Item(owner, "Low", TaskPriority.Low, dueDays: 3, createdDaysAgo: 2),
            Item(owner, "Medium", TaskPriority.Medium, dueDays: 1, createdDaysAgo: 1));

        Assert.Equal([first, middle, last], Titles(await List(client, $"sortBy={sort}&sortOrder={order}")));
    }

    private async Task<Guid> Authorize(HttpClient client)
    {
        var email = $"list-{Guid.NewGuid():N}@example.test";
        const string password = "long list test password";
        using var registration = await client.PostAsJsonAsync("/api/auth/register", new { fullName = "List Owner", email, password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var user = await registration.Content.ReadFromJsonAsync<JsonElement>();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var access = await login.Content.ReadFromJsonAsync<IssuedAccessToken>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access!.AccessToken);
        return user.GetProperty("id").GetGuid();
    }

    private TaskItem Item(Guid owner, string title, TaskPriority priority = TaskPriority.Medium,
        TaskStatus status = TaskStatus.Pending, int dueDays = 1, int createdDaysAgo = 1)
    {
        var now = fixture.Clock.GetUtcNow();
        var item = TaskItem.Create(owner, title, "Not part of list responses", now.AddDays(dueDays),
            priority, now.AddDays(-createdDaysAgo));
        item.ChangeStatus(status, now);
        return item;
    }

    private async Task Save(params TaskItem[] tasks)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.AddRange(tasks);
        await context.SaveChangesAsync();
    }

    private static async Task<JsonElement> List(HttpClient client, string query = "")
    {
        using var response = await client.GetAsync($"/api/tasks?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string[] Titles(JsonElement page) => page.GetProperty("items").EnumerateArray()
        .Select(item => item.GetProperty("title").GetString()!)
        .ToArray();
}
