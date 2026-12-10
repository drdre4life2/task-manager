namespace TaskManagement.Application.Auth;

public sealed class DuplicateEmailException(Exception innerException)
    : Exception("An account already exists for this email address.", innerException);

public sealed class AuthenticationFailedException() : Exception("Authentication failed.");
