namespace TaskManagement.Domain.Tasks;

public sealed class TaskItem
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 2_000;

    private TaskItem()
    {
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public DateTimeOffset DueDateUtc { get; private set; }
    public TaskPriority Priority { get; private set; }
    public TaskStatus Status { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static TaskItem Create(
        Guid ownerId,
        string title,
        string? description,
        DateTimeOffset? dueDate,
        TaskPriority priority,
        DateTimeOffset now)
    {
        var trimmedTitle = ValidateTitle(title);
        ValidateDescription(description);
        ValidatePriority(priority);
        var dueDateUtc = RequireDueDateUtc(dueDate);
        var nowUtc = now.ToUniversalTime();

        if (dueDateUtc < nowUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(dueDate), "Due date cannot be in the past when creating a task.");
        }

        return new TaskItem
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Title = trimmedTitle,
            Description = description,
            DueDateUtc = dueDateUtc,
            Priority = priority,
            Status = TaskStatus.Pending,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
    }

    public void Edit(
        string title,
        string? description,
        DateTimeOffset? dueDate,
        TaskPriority priority,
        TaskStatus status,
        DateTimeOffset now)
    {
        var trimmedTitle = ValidateTitle(title);
        ValidateDescription(description);
        ValidatePriority(priority);
        var dueDateUtc = RequireDueDateUtc(dueDate);

        ChangeStatus(status, now);
        Title = trimmedTitle;
        Description = description;
        DueDateUtc = dueDateUtc;
        Priority = priority;
    }

    public void ChangeStatus(TaskStatus status, DateTimeOffset now)
    {
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Status must be a defined task status.");
        }

        Status = status;
        UpdatedAtUtc = now.ToUniversalTime();
    }

    public bool IsOverdue(DateTimeOffset now) =>
        Status != TaskStatus.Completed && DueDateUtc < now;

    private static string ValidateTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var trimmedTitle = title.Trim();

        if (trimmedTitle.Length > MaxTitleLength)
        {
            throw new ArgumentException($"Title must be at most {MaxTitleLength} characters.", nameof(title));
        }

        return trimmedTitle;
    }

    private static void ValidateDescription(string? description)
    {
        if (description?.Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"Description must be at most {MaxDescriptionLength} characters.", nameof(description));
        }
    }

    private static DateTimeOffset RequireDueDateUtc(DateTimeOffset? dueDate) =>
        dueDate?.ToUniversalTime() ?? throw new ArgumentNullException(nameof(dueDate), "Due date is required.");

    private static void ValidatePriority(TaskPriority priority)
    {
        if (!Enum.IsDefined(priority))
        {
            throw new ArgumentOutOfRangeException(nameof(priority), priority, "Priority must be a defined task priority.");
        }
    }
}
