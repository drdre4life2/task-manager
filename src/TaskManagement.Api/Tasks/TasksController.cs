using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Api.Auth;
using TaskManagement.Application.Auth;
using TaskManagement.Application.Tasks;
using TaskManagement.Domain.Tasks;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.Api.Tasks;

[ApiController]
[Authorize]
[Route("api/tasks")]
public sealed class TasksController(TaskService tasks) : ControllerBase
{
    private Guid UserId => AuthenticatedUser.GetId(User) ?? throw new AuthenticationFailedException();

    [HttpGet]
    public Task<TaskPage> List([FromQuery] TaskListRequest query, CancellationToken cancellationToken) =>
        tasks.ListAsync(UserId, query.ToQuery(), cancellationToken);

    [HttpPost]
    public async Task<ActionResult<TaskDetail>> Create(CreateTaskRequest request, CancellationToken cancellationToken)
    {
        var created = await tasks.CreateAsync(UserId, request.Title, request.Description, request.DueDateUtc,
            request.Priority!.Value, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet("{id:guid}")]
    public Task<TaskDetail> Get(Guid id, CancellationToken cancellationToken) =>
        tasks.GetAsync(id, UserId, cancellationToken);

    [HttpPut("{id:guid}")]
    public Task<TaskDetail> Update(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken) =>
        tasks.UpdateAsync(id, UserId, request.Title, request.Description, request.DueDateUtc, request.Priority!.Value,
            request.Status!.Value, request.RowVersion, cancellationToken);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await tasks.DeleteAsync(id, UserId, cancellationToken);
        return NoContent();
    }

    public sealed record CreateTaskRequest(string Title, string? Description, DateTimeOffset? DueDateUtc,
        [Required] TaskPriority? Priority);

    public sealed record UpdateTaskRequest(string Title, string? Description, DateTimeOffset? DueDateUtc,
        [Required] TaskPriority? Priority, [Required] TaskStatus? Status, string? RowVersion);
}
