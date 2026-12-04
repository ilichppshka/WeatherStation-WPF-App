using WeatherStation.Cities.Application;
using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Application;

internal sealed record JournalTransferEntry(Guid Id, CityCandidate City, DateTimeOffset ObservedAt, ObservationSource Source,
    WeatherMeasurements Measurements, string Note, IReadOnlyList<string> Tags);

internal sealed class JournalFileException(string message, Exception? innerException = null) : Exception(message, innerException);
