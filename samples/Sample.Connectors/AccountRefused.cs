using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The server refused a request of the client and keeps the stream.")]
[DataContract]
public sealed record AccountRefused : AccountStreamMessage
{
    [DataMember]
    public Guid? AccountId { get; init; }

    [DataMember]
    public required string Reason { get; init; }
}
