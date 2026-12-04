using System.Runtime.Serialization;

namespace OpenEndpoints.Abstractions.Enums;

[DataContract]
public enum SuccessOutcome
{
    [EnumMember]
    None = 0,

    [EnumMember]
    Success = 1,

    [EnumMember]
    Value = Success,
}
