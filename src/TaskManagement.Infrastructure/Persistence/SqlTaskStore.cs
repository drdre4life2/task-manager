using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TaskManagement.Application.Errors;
using TaskManagement.Application.Tasks;
using TaskManagement.Domain.Tasks;

namespace TaskManagement.Infrastructure.Persistence;

internal sealed class SqlTaskStore(ApplicationDbContext context) : ITaskStore
{
    private static readonly Expression<Func<TaskItem, TaskDetail>> DetailProjection =
        task => new TaskDetail(task.Id, task.OwnerId, task.Title, task.Description, task.DueDateUtc, task.Priority,
            task.Status, task.CreatedAtUtc, task.UpdatedAtUtc, task.RowVersion);

    private static readonly Func<TaskItem, TaskDetail> ToDetail = DetailProjection.Compile();

    public async Task<TaskPage> ListAsync(Guid userId, TaskListQuery query, CancellationToken cancellationToken)
    {
        var filtered = context.Tasks.AsNoTracking().Where(task => task.OwnerId == userId);
        if (query.Search is { Length: > 0 } search)
        {
            var pattern = "%" + EscapeLike(search) + "%";
            filtered = filtered.Where(task => EF.Functions.Like(
                EF.Functions.Collate(task.Title, "Latin1_General_100_CI_AS_SC"), pattern, @"\"));
        }

        if (query.Status is { } status)
        {
            filtered = filtered.Where(task => task.Status == status);
        }

        if (query.Priority is { } priority)
        {
            filtered = filtered.Where(task => task.Priority == priority);
        }

        var totalCount = await filtered.CountAsync(cancellationToken);
        var totalPages = (int)((totalCount + (long)query.PageSize - 1) / query.PageSize);
        var offset = ((long)query.Page - 1) * query.PageSize;
        if (offset >= totalCount)
        {
            return new TaskPage([], query.Page, query.PageSize, totalCount, totalPages);
        }

        var items = await Sort(filtered, query.SortBy, query.SortOrder).ThenBy(task => task.Id)
            .Skip((int)offset).Take(query.PageSize)
            .Select(task => new TaskListItem(task.Id, task.Title, task.DueDateUtc, task.Priority,
                task.Status, task.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new TaskPage(items, query.Page, query.PageSize, totalCount, totalPages);
    }

    public Task<TaskDetail?> FindDetailAsync(Guid taskId, Guid userId, CancellationToken cancellationToken) =>
        OwnedTask(taskId, userId).AsNoTracking().Select(DetailProjection).SingleOrDefaultAsync(cancellationToken);

    public Task<TaskItem?> FindForEditAsync(Guid taskId, Guid userId, CancellationToken cancellationToken) =>
        OwnedTask(taskId, userId).SingleOrDefaultAsync(cancellationToken);

    public async Task<TaskDetail> AddAsync(TaskItem task, CancellationToken cancellationToken)
    {
        context.Tasks.Add(task);
        await context.SaveChangesAsync(cancellationToken);
        return ToDetail(task);
    }

    public async Task<TaskDetail> UpdateAsync(TaskItem task, byte[] originalVersion, CancellationToken cancellationToken)
    {
        var entry = context.Entry(task);
        entry.Property(item => item.RowVersion).OriginalValue = originalVersion;
        // Check the version and obtain a fresh row version even if the submitted fields are unchanged.
        entry.Property(item => item.UpdatedAtUtc).IsModified = true;
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException(exception);
        }

        return ToDetail(task);
    }

    public async Task<bool> DeleteAsync(Guid taskId, Guid userId, CancellationToken cancellationToken) =>
        await OwnedTask(taskId, userId).ExecuteDeleteAsync(cancellationToken) == 1;

    private IQueryable<TaskItem> OwnedTask(Guid taskId, Guid userId) =>
        context.Tasks.Where(task => task.Id == taskId && task.OwnerId == userId);

    private static IOrderedQueryable<TaskItem> Sort(IQueryable<TaskItem> tasks, TaskSortBy sortBy, TaskSortOrder order) =>
        (sortBy, order) switch
        {
            (TaskSortBy.DueDate, TaskSortOrder.Asc) => tasks.OrderBy(task => task.DueDateUtc),
            (TaskSortBy.DueDate, TaskSortOrder.Desc) => tasks.OrderByDescending(task => task.DueDateUtc),
            (TaskSortBy.Priority, TaskSortOrder.Asc) => tasks.OrderBy(task => task.Priority),
            (TaskSortBy.Priority, TaskSortOrder.Desc) => tasks.OrderByDescending(task => task.Priority),
            (TaskSortBy.CreatedAt, TaskSortOrder.Asc) => tasks.OrderBy(task => task.CreatedAtUtc),
            (TaskSortBy.CreatedAt, TaskSortOrder.Desc) => tasks.OrderByDescending(task => task.CreatedAtUtc),
            _ => throw new ArgumentOutOfRangeException(nameof(sortBy), "Unknown task sort.")
        };

    private static string EscapeLike(string value) => value.Replace(@"\", @"\\", StringComparison.Ordinal)
        .Replace("%", @"\%", StringComparison.Ordinal)
        .Replace("_", @"\_", StringComparison.Ordinal)
        .Replace("[", @"\[", StringComparison.Ordinal);
}
