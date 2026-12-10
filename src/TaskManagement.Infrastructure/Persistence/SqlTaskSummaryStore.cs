using Microsoft.EntityFrameworkCore;
using TaskManagement.Application.Tasks;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.Infrastructure.Persistence;

internal sealed class SqlTaskSummaryStore(ApplicationDbContext context) : ITaskSummaryStore
{
    public async Task<TaskSummary> GetAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.Tasks.AsNoTracking()
            .Where(task => task.OwnerId == userId)
            .GroupBy(_ => 1)
            .Select(tasks => new TaskSummary(
                tasks.Count(),
                tasks.Count(task => task.Status == TaskStatus.Pending),
                tasks.Count(task => task.Status == TaskStatus.InProgress),
                tasks.Count(task => task.Status == TaskStatus.Completed),
                tasks.Count(task => task.Status != TaskStatus.Completed && task.DueDateUtc < now)))
            .SingleOrDefaultAsync(cancellationToken)
        ?? new TaskSummary(0, 0, 0, 0, 0);
}
