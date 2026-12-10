using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace TaskManagement.IntegrationTests.Problems;

public sealed class ApiProblemTests(ProblemApiFactory factory) : IClassFixture<ProblemApiFactory>
{
    private const string ProbePath = "/api/_test/problems";
    private const string ProblemJson = "application/problem+json";

    [Theory]
    [InlineData(ProblemJson)]
    [InlineData("text/html")]
    public async Task Unexpected_failure_returns_a_generic_problem_and_logs_the_exception(string accept)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Accept.ParseAdd(accept);
        using var response = await client.GetAsync($"{ProbePath}/unexpected");

        var problem = await ReadProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal("An unexpected error occurred.", problem.GetProperty("detail").GetString());
        var body = problem.GetRawText();
        Assert.DoesNotContain(ProblemProbeController.FailureMessage, body);
        Assert.DoesNotContain(ProblemProbeController.FakeConnectionString, body);
        Assert.DoesNotContain("fake-test-secret", body);
        Assert.DoesNotContain(nameof(InvalidOperationException), body);
        Assert.DoesNotContain(nameof(ProblemProbeController), body);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);

        var traceId = problem.GetProperty("traceId").GetString()!;
        Assert.Contains(factory.Failures, log =>
            log.Exception is InvalidOperationException &&
            log.Exception.Message.Contains(ProblemProbeController.FailureMessage, StringComparison.Ordinal) &&
            log.Message.Contains(traceId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Malformed_json_returns_a_validation_problem()
    {
        using var client = factory.CreateClient();
        using var requestBody = new StringContent("""{"priority": }""", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync($"{ProbePath}/validate", requestBody);

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty("$.priority").EnumerateArray());
    }

    [Fact]
    public async Task An_invalid_field_returns_errors_using_its_json_name()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        using var response = await client.PostAsJsonAsync($"{ProbePath}/validate", new { priority = 42 });

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty("priority").EnumerateArray());
    }

    [Fact]
    public async Task An_application_validation_failure_returns_field_errors()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"{ProbePath}/validation");

        var problem = await ReadProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("A title is required.", problem.GetProperty("errors").GetProperty("title")[0].GetString());
    }

    [Theory]
    [InlineData(ProbePath + "/missing", HttpStatusCode.NotFound)]
    [InlineData(ProbePath + "/conflict", HttpStatusCode.Conflict)]
    [InlineData("/api/no-such-route", HttpStatusCode.NotFound)]
    public async Task A_problem_preserves_the_http_status(string path, HttpStatusCode expectedStatus)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);

        await ReadProblemAsync(response, expectedStatus);
    }

    [Fact]
    public async Task The_probe_is_absent_without_the_test_factory_override()
    {
        using var normalFactory = new WebApplicationFactory<Program>();
        using var client = normalFactory.CreateClient();
        using var response = await client.GetAsync($"{ProbePath}/unexpected");

        await ReadProblemAsync(response, HttpStatusCode.NotFound);
    }

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        return problem;
    }
}
