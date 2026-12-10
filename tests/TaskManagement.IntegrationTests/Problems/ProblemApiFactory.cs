using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TaskManagement.IntegrationTests.Problems;

public sealed class ProblemApiFactory : WebApplicationFactory<Program>
{
    internal ConcurrentQueue<(string Message, Exception Exception)> Failures { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(ProblemProbeController).Assembly));
        builder.ConfigureLogging(logging => logging.AddProvider(new ExceptionLogProvider(Failures)));
    }

    private sealed class ExceptionLogProvider(ConcurrentQueue<(string, Exception)> failures) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new ExceptionLogger(failures);

        public void Dispose() { }
    }

    private sealed class ExceptionLogger(ConcurrentQueue<(string, Exception)> failures) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && exception is not null)
            {
                failures.Enqueue((formatter(state, exception), exception));
            }
        }
    }
}
