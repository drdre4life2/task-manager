using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Application.Auth;
using TaskManagement.Application.Tasks;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IAuthStore, SqlAuthStore>();
        services.AddScoped<ITaskStore, SqlTaskStore>();
        services.AddScoped<ITaskSummaryStore, SqlTaskSummaryStore>();
        return services;
    }
}
