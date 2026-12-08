using System.Runtime.Serialization;

namespace Sample.Connectors;

[DataContract]
public enum ConnectorKind
{
    [EnumMember]
    Mail = 0,

    [EnumMember]
    Calendar = 1,

    [EnumMember]
    Storage = 2,
}
