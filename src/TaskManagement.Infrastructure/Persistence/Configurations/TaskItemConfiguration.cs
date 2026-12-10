using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskManagement.Domain.Tasks;
using TaskManagement.Domain.Users;

namespace TaskManagement.Infrastructure.Persistence.Configurations;

internal sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        builder.ToTable("Tasks");
        builder.HasKey(task => task.Id);
        builder.Property(task => task.Id).ValueGeneratedNever();
        builder.Property(task => task.OwnerId).IsRequired().HasColumnName("UserId");
        builder.Property(task => task.Title).IsRequired().HasMaxLength(TaskItem.MaxTitleLength);
        builder.Property(task => task.Description).HasMaxLength(TaskItem.MaxDescriptionLength);
        builder.Property(task => task.DueDateUtc).IsRequired().HasPrecision(7);
        builder.Property(task => task.Priority).IsRequired().HasConversion<int>();
        builder.Property(task => task.Status).IsRequired().HasConversion<int>();
        builder.Property(task => task.CreatedAtUtc).IsRequired().HasPrecision(7);
        builder.Property(task => task.UpdatedAtUtc).IsRequired().HasPrecision(7);
        builder.Property(task => task.RowVersion).IsRequired().IsRowVersion();

        builder.HasOne<User>().WithMany().HasForeignKey(task => task.OwnerId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(task => new { task.OwnerId, task.Status, task.DueDateUtc });
        builder.HasIndex(task => new { task.OwnerId, task.DueDateUtc });
    }
}
