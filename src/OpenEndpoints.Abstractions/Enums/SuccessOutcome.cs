using System.Runtime.Serialization;

namespace Minimal.Abstractions.Enums;

[DataContract]
public enum SuccessOutcome
{
    [EnumMember]
    Success = 1,

    [EnumMember]
    Value = Success,
}
