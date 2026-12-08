using System.Runtime.Serialization;

namespace Sample.Connectors;

[DataContract]
public sealed record AccountSummary
{
    [DataMember]
    public required long AgeMicroseconds { get; init; }

    [DataMember]
    public required Guid Id { get; init; }

    [DataMember]
    public required ConnectorKind Kind { get; init; }

    [DataMember]
    public required string Label { get; init; }

    [DataMember]
    public required AccountState State { get; init; }
}
