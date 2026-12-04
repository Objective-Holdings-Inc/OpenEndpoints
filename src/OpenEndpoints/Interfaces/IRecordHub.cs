namespace OpenEndpoints.Interfaces;

/// <summary>A record hub: the abstract record with a uuid id and bidirectional streamed updates.</summary>
/// <typeparam name="TRecord">The record type; its catalog name is <c>record.type</c>.</typeparam>
/// <typeparam name="TPatch">The patch type; its catalog name is <c>record.patch</c>.</typeparam>
public interface IRecordHub<TRecord, TPatch> : IHub
    where TRecord : class
    where TPatch : class;
