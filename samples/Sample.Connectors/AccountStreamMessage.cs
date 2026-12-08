using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("What either side sends on the stream: both directions carry this union.")]
[DataContract]
[KnownType(typeof(AccountAuthorize))]
[KnownType(typeof(AccountConnect))]
[KnownType(typeof(AccountOpen))]
[KnownType(typeof(AccountRefused))]
[KnownType(typeof(AccountRemove))]
[KnownType(typeof(AccountSnapshot))]
public abstract record AccountStreamMessage;
