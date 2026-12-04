namespace Minimal.Abstractions.Exceptions;

public sealed class ConflictException(string? message = null) : Exception(message) { }
