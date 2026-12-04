using System.Runtime.Serialization;

namespace Sample.Chat;

[DataContract]
public sealed record Message
{
    [property: DataMember(Order = 0)]
    public Guid Id { get; init; }

    [property: DataMember(Order = 1)]
    public required string Text { get; init; }
}
