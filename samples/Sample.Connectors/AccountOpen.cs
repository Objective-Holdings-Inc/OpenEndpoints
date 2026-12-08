using System.ComponentModel;
using System.Runtime.Serialization;

namespace Sample.Connectors;

[Description("The client opens the stream; the server answers with a snapshot.")]
[DataContract]
public sealed record AccountOpen : AccountStreamMessage;
