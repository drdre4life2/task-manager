using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Api.Auth;
using TaskManagement.Application.Auth;
using TaskManagement.Application.Tasks;

namespace TaskManagement.Api.Tasks;

[ApiController]
[Authorize]
[Route("api/tasks/summary")]
public sealed class TaskSummaryController(TaskSummaryService summaries) : ControllerBase
{
    [HttpGet]
    public Task<TaskSummary> Get(CancellationToken cancellationToken)
    {
        var userId = AuthenticatedUser.GetId(User) ?? throw new AuthenticationFailedException();
        return summaries.GetAsync(userId, cancellationToken);
    }
}
