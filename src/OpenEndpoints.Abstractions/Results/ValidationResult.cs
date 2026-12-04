using Minimal.Abstractions.Enums;
using Minimal.Abstractions.Errors;

namespace Minimal.Abstractions.Results;

public readonly union ValidationResult(ValidationOutcome, ValidationError)
{
}