using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Application;

internal interface IObservationStore
{
    Task<IReadOnlyList<JournalEntry>> ListAsync(ObservationFilter filter, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ListTagsAsync(CancellationToken cancellationToken = default);
    Task<JournalEntry?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task InsertAsync(Observation observation, CancellationToken cancellationToken = default);
    Task UpdateAsync(Observation observation, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

internal sealed record JournalEntry(Observation Observation, string CityName, string Region);

internal sealed class ObservationException(string message, Exception? innerException = null) : Exception(message, innerException);
