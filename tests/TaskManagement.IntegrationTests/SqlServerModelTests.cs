using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using TaskManagement.Domain.Tasks;
using TaskManagement.Infrastructure.Persistence;
using Xunit;

namespace TaskManagement.IntegrationTests;

public sealed class SqlServerModelTests
{
    [Fact]
    public void Task_row_version_is_a_generated_sql_server_concurrency_token()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer().Options;
        using var context = new ApplicationDbContext(options);

        var taskEntity = Assert.IsAssignableFrom<IEntityType>(context.Model.FindEntityType(typeof(TaskItem)));
        var rowVersion = Assert.IsAssignableFrom<IProperty>(taskEntity.FindProperty(nameof(TaskItem.RowVersion)));

        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
        Assert.Equal("rowversion", rowVersion.GetColumnType());
    }
}
