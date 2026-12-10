using TaskManagement.Domain.Tasks;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.Application.Tasks;

public sealed record TaskDetail(Guid Id, Guid UserId, string Title, string? Description, DateTimeOffset DueDateUtc,
    TaskPriority Priority, TaskStatus Status, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, byte[] RowVersion);

public interface ITaskStore
{
    Task<TaskPage> ListAsync(Guid userId, TaskListQuery query, CancellationToken cancellationToken);
    Task<TaskDetail?> FindDetailAsync(Guid taskId, Guid userId, CancellationToken cancellationToken);
    Task<TaskItem?> FindForEditAsync(Guid taskId, Guid userId, CancellationToken cancellationToken);
    Task<TaskDetail> AddAsync(TaskItem task, CancellationToken cancellationToken);
    Task<TaskDetail> UpdateAsync(TaskItem task, byte[] originalVersion, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid taskId, Guid userId, CancellationToken cancellationToken);
}
