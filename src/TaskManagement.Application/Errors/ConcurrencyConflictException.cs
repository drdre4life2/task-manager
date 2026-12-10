namespace TaskManagement.Application.Errors;

public sealed class ConcurrencyConflictException(Exception? innerException = null)
    : Exception("The resource was modified by another request.", innerException);
