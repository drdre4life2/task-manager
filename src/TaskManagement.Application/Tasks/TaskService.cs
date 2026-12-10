using TaskManagement.Application.Errors;
using TaskManagement.Domain.Tasks;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.Application.Tasks;

public sealed class TaskService(ITaskStore store, TimeProvider clock)
{
    public Task<TaskPage> ListAsync(Guid userId, TaskListQuery query, CancellationToken cancellationToken) =>
        store.ListAsync(userId, query, cancellationToken);

    public async Task<TaskDetail> CreateAsync(Guid userId, string title, string? description,
        DateTimeOffset? dueDate, TaskPriority priority, CancellationToken cancellationToken)
    {
        TaskItem task;
        try
        {
            task = TaskItem.Create(userId, title, description, dueDate, priority, clock.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            throw InvalidField(exception);
        }

        return await store.AddAsync(task, cancellationToken);
    }

    public async Task<TaskDetail> GetAsync(Guid taskId, Guid userId, CancellationToken cancellationToken) =>
        await store.FindDetailAsync(taskId, userId, cancellationToken) ?? throw new ResourceNotFoundException();

    public async Task<TaskDetail> UpdateAsync(Guid taskId, Guid userId, string title, string? description,
        DateTimeOffset? dueDate, TaskPriority priority, TaskStatus status, string? rowVersion,
        CancellationToken cancellationToken)
    {
        var originalVersion = ParseRowVersion(rowVersion);
        var task = await store.FindForEditAsync(taskId, userId, cancellationToken) ?? throw new ResourceNotFoundException();
        try
        {
            task.Edit(title, description, dueDate, priority, status, clock.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            throw InvalidField(exception);
        }

        return await store.UpdateAsync(task, originalVersion, cancellationToken);
    }

    public async Task DeleteAsync(Guid taskId, Guid userId, CancellationToken cancellationToken)
    {
        if (!await store.DeleteAsync(taskId, userId, cancellationToken))
        {
            throw new ResourceNotFoundException();
        }
    }

    private static byte[] ParseRowVersion(string? rowVersion)
    {
        Span<byte> bytes = stackalloc byte[8];
        if (rowVersion is not { Length: 12 } || !Convert.TryFromBase64String(rowVersion, bytes, out var length) ||
            length != bytes.Length || Convert.ToBase64String(bytes) != rowVersion)
        {
            throw new ApplicationValidationException(new Dictionary<string, string[]>
            {
                ["rowVersion"] = ["Supply the Base64 row version returned by the API."]
            });
        }

        return bytes.ToArray();
    }

    private static ApplicationValidationException InvalidField(ArgumentException exception) =>
        new(new Dictionary<string, string[]> { [exception.ParamName ?? "task"] = [exception.Message] });
}
