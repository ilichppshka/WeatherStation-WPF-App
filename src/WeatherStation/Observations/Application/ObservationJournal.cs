using WeatherStation.Observations.Domain;

namespace WeatherStation.Observations.Application;

internal sealed class ObservationJournal(IObservationStore store)
{
    public Task<IReadOnlyList<string>> ListTagsAsync(CancellationToken cancellationToken = default) =>
        store.ListTagsAsync(cancellationToken);

    public Task AddManualAsync(ObservationDraft draft, CancellationToken cancellationToken = default) =>
        AddAsync(ObservationSource.Manual, draft, cancellationToken);

    public Task SaveWeatherAsync(int cityId, DateTimeOffset observedAt, WeatherMeasurements measurements,
        CancellationToken cancellationToken = default) =>
        AddAsync(ObservationSource.OpenMeteo, new(cityId, observedAt, measurements, "", []), cancellationToken);

    public async Task EditAsync(Guid id, ObservationDraft draft, CancellationToken cancellationToken = default)
    {
        var entry = await store.FindAsync(id, cancellationToken)
            ?? throw new ObservationException("Наблюдение больше не существует.");
        var original = entry.Observation;
        var updated = original.Source == ObservationSource.OpenMeteo
            ? original.Data with { Note = draft.Note, Tags = draft.Tags }
            : draft;
        Validate(updated);
        await store.UpdateAsync(original with { Data = updated }, cancellationToken);
    }

    private Task AddAsync(ObservationSource source, ObservationDraft draft, CancellationToken cancellationToken)
    {
        Validate(draft);
        return store.InsertAsync(new Observation(Guid.NewGuid(), source, draft), cancellationToken);
    }

    private static void Validate(ObservationDraft draft)
    {
        if (draft.CityId <= 0)
        {
            throw new ObservationException("Выберите город из справочника.");
        }

        ValidateMeasurements(draft.Measurements);
    }

    internal static void ValidateMeasurements(WeatherMeasurements measurements)
    {
        var (temperature, humidity, windSpeed) = measurements;
        if (!measurements.HasValue)
        {
            throw new ObservationException("Укажите хотя бы один погодный показатель.");
        }

        if (!IsFinite(temperature) || !IsFinite(humidity) || !IsFinite(windSpeed))
        {
            throw new ObservationException("Введите конечное число для каждого заполненного показателя.");
        }

        if (humidity is < 0 or > 100)
        {
            throw new ObservationException("Влажность должна быть от 0 до 100 %.");
        }

        if (windSpeed is < 0)
        {
            throw new ObservationException("Скорость ветра должна быть неотрицательной.");
        }
    }

    private static bool IsFinite(double? value) => value is null || double.IsFinite(value.Value);
}
