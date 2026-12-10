namespace TaskManagement.Application.Errors;

public sealed class ResourceNotFoundException() : Exception("The requested resource was not found.");
