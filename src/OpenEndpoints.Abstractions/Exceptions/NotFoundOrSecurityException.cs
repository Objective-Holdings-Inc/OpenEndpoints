namespace Minimal.Abstractions.Exceptions;

public class NotFoundOrSecurityException(string? message = null) : Exception(message) { }
