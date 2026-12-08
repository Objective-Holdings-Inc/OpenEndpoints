using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The server sends every account of the caller.")]
[DataContract]
public sealed record AccountSnapshot : AccountStreamMessage
{
    [DataMember]
    public required IReadOnlyList<AccountSummary> Accounts { get; init; }
}
