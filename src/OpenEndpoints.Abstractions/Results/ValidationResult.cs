using System.Diagnostics.CodeAnalysis;
using OpenEndpoints.Abstractions.Enums;

namespace OpenEndpoints.Abstractions.Results;

[SuppressMessage(
    "Usage",
    "CA2225:Operator overloads have named alternates",
    Justification = "The union declaration synthesizes one implicit conversion per case; a case is built by assignment, not by a named method."
)]
public readonly union ValidationResult(ValidationOutcome, ValidationError) { }
