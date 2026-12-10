using TaskManagement.Domain.Tasks;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.Application.Tasks;

public enum TaskSortBy { DueDate, Priority, CreatedAt }
public enum TaskSortOrder { Asc, Desc }

public sealed record TaskListQuery(string? Search, TaskStatus? Status, TaskPriority? Priority,
    TaskSortBy SortBy, TaskSortOrder SortOrder, int Page, int PageSize)
{
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 100;
    public const int MaxSearchLength = 200;
}

public sealed record TaskListItem(Guid Id, string Title, DateTimeOffset DueDateUtc, TaskPriority Priority,
    TaskStatus Status, DateTimeOffset CreatedAtUtc);

public sealed record TaskPage(IReadOnlyList<TaskListItem> Items, int Page, int PageSize, int TotalCount, int TotalPages);
