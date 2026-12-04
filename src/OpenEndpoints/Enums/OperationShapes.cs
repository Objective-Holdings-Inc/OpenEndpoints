namespace OpenEndpoints.Enums;

/// <summary>The call shape of a catalog operation (OpenTransport catalog 1.0, protocol section 5).</summary>
public enum OperationShapes
{
    Unary,
    ServerStream,
    ClientStream,
    Duplex,
    Push,
}
