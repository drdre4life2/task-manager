using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Application.Errors;

namespace TaskManagement.IntegrationTests.Problems;

[ApiController]
[Route("api/_test/problems")]
public sealed class ProblemProbeController : ControllerBase
{
    internal const string FailureMessage = "Probe failure contains private diagnostics.";
    internal const string FakeConnectionString = "Server=private-sql;Database=probe;Password=fake-test-secret";

    [HttpGet("unexpected")]
    public IActionResult Unexpected() =>
        throw new InvalidOperationException($"{FailureMessage} {FakeConnectionString}");

    [HttpPost("validate")]
    public IActionResult Validate(ProbeRequest request) => NoContent();

    [HttpGet("validation")]
    public IActionResult ValidationFailure() => throw new ApplicationValidationException(
        new Dictionary<string, string[]> { ["title"] = ["A title is required."] });

    [HttpGet("missing")]
    public IActionResult Missing() => throw new ResourceNotFoundException();

    [HttpGet("conflict")]
    public IActionResult ConflictFailure() => throw new ConcurrencyConflictException();

    [Authorize(Roles = "Administrator")]
    [HttpGet("restricted")]
    public IActionResult Restricted() => NoContent();

    public sealed class ProbeRequest
    {
        [Range(1, 3)]
        public int Priority { get; init; }
    }
}
