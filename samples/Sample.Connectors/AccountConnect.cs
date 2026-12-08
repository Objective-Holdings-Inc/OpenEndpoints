using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The client asks to connect a new account.")]
[DataContract]
public sealed record AccountConnect : AccountStreamMessage
{
    [DataMember]
    public required ConnectorKind Kind { get; init; }

    [DataMember]
    public required string Label { get; init; }
}
