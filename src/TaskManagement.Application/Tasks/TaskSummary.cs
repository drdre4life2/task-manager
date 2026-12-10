namespace TaskManagement.Application.Tasks;

public sealed record TaskSummary(int Total, int Pending, int InProgress, int Completed, int Overdue);

public interface ITaskSummaryStore
{
    Task<TaskSummary> GetAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class TaskSummaryService(ITaskSummaryStore store, TimeProvider clock)
{
    public Task<TaskSummary> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return store.GetAsync(userId, now, cancellationToken);
    }
}
