using System.Runtime.Serialization;

namespace Sample.Connectors;

[DataContract]
public enum AccountState
{
    [EnumMember]
    Pending = 0,

    [EnumMember]
    Connected = 1,

    [EnumMember]
    Expired = 2,

    [EnumMember]
    Failed = 3,
}
