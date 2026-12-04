namespace WeatherStation.Observations.Application;

internal interface IJournalTransferStore
{
    Task<IReadOnlyList<JournalTransferEntry>> ReadAllAsync(CancellationToken cancellationToken);
    Task<bool> ContainsAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> TryRestoreAsync(JournalTransferEntry entry, CancellationToken cancellationToken);
}
