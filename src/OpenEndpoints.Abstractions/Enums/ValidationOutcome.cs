using System.Runtime.Serialization;

namespace OpenEndpoints.Abstractions.Enums;

[DataContract]
public enum ValidationOutcome
{
    [EnumMember]
    None = 0,

    [EnumMember]
    Success = 1,
}

public static class ValidationOutcomeExtensions
{
    extension(ValidationOutcome result)
    {
        public bool Succeeded => result == ValidationOutcome.Success;
    }

    extension(bool result)
    {
        public ValidationOutcome ValidationOutcome =>
            result
                ? ValidationOutcome.Success
                : throw new InvalidOperationException("Cannot convert false to ValidationOutcome.");
    }
}
