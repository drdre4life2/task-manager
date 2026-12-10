using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TaskManagement.IntegrationTests;

internal sealed record CapturedSqlCommand(string Text, IReadOnlyDictionary<string, object?> Parameters);

internal sealed class SqlCommandCapture : DbCommandInterceptor
{
    private CaptureScope? _activeCapture;

    public CaptureScope BeginCapture()
    {
        var capture = new CaptureScope(this);
        if (Interlocked.CompareExchange(ref _activeCapture, capture, null) is not null)
        {
            throw new InvalidOperationException("This fixture already has an active SQL capture.");
        }

        return capture;
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Volatile.Read(ref _activeCapture)?.Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Volatile.Read(ref _activeCapture)?.Record(command);
        return new ValueTask<InterceptionResult<DbDataReader>>(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Volatile.Read(ref _activeCapture)?.Record(command);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Volatile.Read(ref _activeCapture)?.Record(command);
        return new ValueTask<InterceptionResult<object>>(result);
    }

    internal sealed class CaptureScope(SqlCommandCapture interceptor) : IDisposable
    {
        private readonly ConcurrentQueue<CapturedSqlCommand> _commands = new();

        public IReadOnlyList<CapturedSqlCommand> Commands => _commands.ToArray();

        internal void Record(DbCommand command) =>
            _commands.Enqueue(new CapturedSqlCommand(command.CommandText,
                command.Parameters.Cast<DbParameter>().ToDictionary(parameter => parameter.ParameterName,
                    parameter => parameter.Value)));

        public void Dispose() => Interlocked.CompareExchange(ref interceptor._activeCapture, null, this);
    }
}
