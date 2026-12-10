namespace TaskManagement.Application.Errors;

public sealed class ApplicationValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("Application validation failed.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
