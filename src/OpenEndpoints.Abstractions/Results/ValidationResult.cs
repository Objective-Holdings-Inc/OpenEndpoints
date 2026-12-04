using OpenEndpoints.Abstractions.Enums;

namespace OpenEndpoints.Abstractions.Results;

public readonly union ValidationResult(ValidationOutcome, ValidationError) { }
