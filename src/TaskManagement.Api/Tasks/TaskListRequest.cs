using System.ComponentModel.DataAnnotations;
using TaskManagement.Application.Errors;
using TaskManagement.Application.Tasks;
using TaskManagement.Domain.Tasks;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.Api.Tasks;

public sealed class TaskListRequest
{
    [StringLength(TaskListQuery.MaxSearchLength)]
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? Priority { get; init; }
    public string? SortBy { get; init; }
    public string? SortOrder { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, TaskListQuery.MaxPageSize)]
    public int PageSize { get; init; } = TaskListQuery.DefaultPageSize;

    internal TaskListQuery ToQuery()
    {
        var errors = new Dictionary<string, string[]>();
        var status = ParseChoice<TaskStatus>(Status, "status", errors, "Pending, InProgress, Completed");
        var priority = ParseChoice<TaskPriority>(Priority, "priority", errors, "Low, Medium, High");
        var sortBy = ParseChoice<TaskSortBy>(SortBy, "sortBy", errors, "dueDate, priority, createdAt");
        var sortOrder = ParseChoice<TaskSortOrder>(SortOrder, "sortOrder", errors, "asc, desc");

        if (errors.Count > 0)
        {
            throw new ApplicationValidationException(errors);
        }

        return new TaskListQuery(Search, status, priority, sortBy ?? TaskSortBy.DueDate,
            sortOrder ?? TaskSortOrder.Asc, Page, PageSize);
    }

    private static T? ParseChoice<T>(string? input, string field, Dictionary<string, string[]> errors, string choices)
        where T : struct, Enum
    {
        if (input is null)
        {
            return null;
        }

        if (Enum.TryParse<T>(input, ignoreCase: true, out var value) &&
            string.Equals(Enum.GetName(value), input, StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        errors[field] = [$"Choose one of: {choices}."];
        return null;
    }
}
