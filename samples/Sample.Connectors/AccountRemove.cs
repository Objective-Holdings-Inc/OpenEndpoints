using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The client asks to remove an account.")]
[DataContract]
public sealed record AccountRemove : AccountStreamMessage
{
    [DataMember]
    public required Guid AccountId { get; init; }
}
