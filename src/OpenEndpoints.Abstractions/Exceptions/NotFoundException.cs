namespace Minimal.Abstractions.Exceptions;

public class NotFoundException(string? message = null) : Exception(message) { }
