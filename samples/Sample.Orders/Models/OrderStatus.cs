using System.Text.Json.Serialization;

namespace Sample.Orders.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OrderStatus
{
    Open = 0,
    Closed = 1,
}
