using TaskManagement.Domain.Tasks;
using Xunit;
using TaskStatus = TaskManagement.Domain.Tasks.TaskStatus;

namespace TaskManagement.UnitTests.Domain;

public sealed class TaskItemTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Deadline = CreatedAt.AddHours(1);
    private static readonly Guid OwnerId = Guid.Parse("2bfdb1ad-efab-4657-bf7c-e2ba08271c88");

    [Fact]
    public void Create_accepts_a_200_character_trimmed_title_and_2000_character_description()
    {
        var title = new string('a', 200);
        var description = new string('b', 2_000);

        var task = TaskItem.Create(OwnerId, $" {title}\t", description, Deadline, TaskPriority.Medium, CreatedAt);

        Assert.NotEqual(Guid.Empty, task.Id);
        Assert.Equal(OwnerId, task.OwnerId);
        Assert.Equal(title, task.Title);
        Assert.Equal(description, task.Description);
        Assert.Equal(Deadline, task.DueDateUtc);
        Assert.Equal(TaskPriority.Medium, task.Priority);
        Assert.Equal(TaskStatus.Pending, task.Status);
        Assert.Equal(CreatedAt, task.CreatedAtUtc);
        Assert.Equal(CreatedAt, task.UpdatedAtUtc);
        Assert.Empty(task.RowVersion);
    }

    [Fact]
    public void Create_rejects_a_201_character_title()
    {
        Assert.Throws<ArgumentException>("title",
            () => TaskItem.Create(OwnerId, new string('a', 201), null, Deadline, TaskPriority.Low, CreatedAt));
    }

    [Fact]
    public void Create_rejects_a_2001_character_description()
    {
        Assert.Throws<ArgumentException>("description",
            () => TaskItem.Create(OwnerId, "Title", new string('a', 2_001), Deadline, TaskPriority.Low, CreatedAt));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    public void Create_rejects_a_blank_title(string title)
    {
        Assert.Throws<ArgumentException>("title",
            () => TaskItem.Create(OwnerId, title, null, Deadline, TaskPriority.Low, CreatedAt));
    }

    [Fact]
    public void Create_rejects_a_missing_due_date()
    {
        Assert.Throws<ArgumentNullException>("dueDate",
            () => TaskItem.Create(OwnerId, "Title", null, null, TaskPriority.Low, CreatedAt));
    }

    [Fact]
    public void Create_rejects_a_due_instant_one_tick_before_now()
    {
        var dueDate = CreatedAt.AddTicks(-1).ToOffset(TimeSpan.FromHours(8));

        Assert.Throws<ArgumentOutOfRangeException>("dueDate",
            () => TaskItem.Create(OwnerId, "Title", null, dueDate, TaskPriority.Low, CreatedAt));
    }

    [Fact]
    public void Create_accepts_equal_instants_with_different_offsets_and_stores_utc()
    {
        var dueDate = CreatedAt.ToOffset(TimeSpan.FromHours(-7));
        var now = CreatedAt.ToOffset(TimeSpan.FromHours(5.5));

        var task = TaskItem.Create(OwnerId, "Title", null, dueDate, TaskPriority.Low, now);

        Assert.Equal(CreatedAt, task.DueDateUtc);
        Assert.Equal(TimeSpan.Zero, task.DueDateUtc.Offset);
        Assert.Equal(CreatedAt, task.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, task.CreatedAtUtc.Offset);
        Assert.Equal(CreatedAt, task.UpdatedAtUtc);
        Assert.Equal(TimeSpan.Zero, task.UpdatedAtUtc.Offset);
        Assert.False(task.IsOverdue(now));
    }

    [Fact]
    public void Priorities_sort_from_low_to_high_by_number()
    {
        Assert.True((int)TaskPriority.Low < (int)TaskPriority.Medium);
        Assert.True((int)TaskPriority.Medium < (int)TaskPriority.High);
    }

    [Fact]
    public void Create_rejects_an_undefined_priority()
    {
        Assert.Throws<ArgumentOutOfRangeException>("priority",
            () => TaskItem.Create(OwnerId, "Title", null, Deadline, (TaskPriority)99, CreatedAt));
    }

    [Fact]
    public void Edit_can_keep_an_overdue_deadline_and_preserves_identity_and_creation_time()
    {
        var task = CreateTask();
        var originalId = task.Id;
        var rowVersion = task.RowVersion;
        var now = Deadline.AddDays(1).ToOffset(TimeSpan.FromHours(-4));
        var dueDate = Deadline.ToOffset(TimeSpan.FromHours(3));

        task.Edit(" Revised title ", "Updated description", dueDate, TaskPriority.High, TaskStatus.InProgress, now);

        Assert.Equal(originalId, task.Id);
        Assert.Equal(OwnerId, task.OwnerId);
        Assert.Equal(CreatedAt, task.CreatedAtUtc);
        Assert.Same(rowVersion, task.RowVersion);
        Assert.Equal("Revised title", task.Title);
        Assert.Equal("Updated description", task.Description);
        Assert.Equal(Deadline, task.DueDateUtc);
        Assert.Equal(TimeSpan.Zero, task.DueDateUtc.Offset);
        Assert.Equal(TaskPriority.High, task.Priority);
        Assert.Equal(TaskStatus.InProgress, task.Status);
        Assert.Equal(now, task.UpdatedAtUtc);
        Assert.Equal(TimeSpan.Zero, task.UpdatedAtUtc.Offset);
        Assert.True(task.IsOverdue(now));
    }

    [Fact]
    public void Edit_can_set_a_different_due_date_that_is_already_past()
    {
        var task = CreateTask();
        var newDeadline = Deadline.AddHours(1);
        var now = newDeadline.AddTicks(1);

        task.Edit(task.Title, null, newDeadline, task.Priority, task.Status, now);

        Assert.Equal(newDeadline, task.DueDateUtc);
        Assert.Equal(now, task.UpdatedAtUtc);
        Assert.True(task.IsOverdue(now));
    }

    [Theory]
    [InlineData("title")]
    [InlineData("description")]
    [InlineData("dueDate")]
    [InlineData("priority")]
    [InlineData("status")]
    public void Edit_rejects_invalid_values_without_mutating_the_task(string parameter)
    {
        var task = CreateTask();
        var title = parameter == "title" ? new string('a', 201) : "Revised title";
        var description = parameter == "description" ? new string('b', 2_001) : "Revised description";
        var dueDate = parameter == "dueDate" ? (DateTimeOffset?)null : Deadline.AddDays(1);
        var priority = parameter == "priority" ? (TaskPriority)99 : TaskPriority.High;
        var status = parameter == "status" ? (TaskStatus)99 : TaskStatus.Completed;

        var error = Assert.ThrowsAny<ArgumentException>(
            () => task.Edit(title, description, dueDate, priority, status, Deadline));

        Assert.Equal(parameter, error.ParamName);
        Assert.Equal("Original title", task.Title);
        Assert.Null(task.Description);
        Assert.Equal(Deadline, task.DueDateUtc);
        Assert.Equal(TaskPriority.Low, task.Priority);
        Assert.Equal(TaskStatus.Pending, task.Status);
        Assert.Equal(CreatedAt, task.UpdatedAtUtc);
    }

    [Fact]
    public void ChangeStatus_completes_and_reopens_a_task()
    {
        var task = CreateTask();

        task.ChangeStatus(TaskStatus.Completed, Deadline);

        Assert.Equal(TaskStatus.Completed, task.Status);
        Assert.Equal(Deadline, task.UpdatedAtUtc);

        var reopenedAt = Deadline.AddMinutes(1);
        task.ChangeStatus(TaskStatus.Pending, reopenedAt);

        Assert.Equal(TaskStatus.Pending, task.Status);
        Assert.Equal(reopenedAt, task.UpdatedAtUtc);
        Assert.True(task.IsOverdue(reopenedAt));
    }

    [Fact]
    public void ChangeStatus_rejects_an_undefined_status_without_mutating_the_task()
    {
        var task = CreateTask();

        Assert.Throws<ArgumentOutOfRangeException>("status", () => task.ChangeStatus((TaskStatus)99, Deadline));
        Assert.Equal(TaskStatus.Pending, task.Status);
        Assert.Equal(CreatedAt, task.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void IsOverdue_starts_one_tick_after_the_deadline(long ticksFromDeadline, bool expected)
    {
        var task = CreateTask();
        var now = Deadline.AddTicks(ticksFromDeadline);

        Assert.Equal(expected, task.IsOverdue(now));
    }

    [Fact]
    public void IsOverdue_is_false_for_a_completed_task_past_its_deadline()
    {
        var task = CreateTask();
        var now = Deadline.AddTicks(1);
        task.ChangeStatus(TaskStatus.Completed, now);

        Assert.False(task.IsOverdue(now));
    }

    private static TaskItem CreateTask() =>
        TaskItem.Create(OwnerId, "Original title", null, Deadline, TaskPriority.Low, CreatedAt);
}
