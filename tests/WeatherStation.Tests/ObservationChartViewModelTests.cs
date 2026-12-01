using Microsoft.Extensions.Time.Testing;
using WeatherStation.Observations.Application;
using WeatherStation.Observations.Domain;
using WeatherStation.Observations.Presentation;
using Xunit;

namespace WeatherStation.Tests;

public sealed class ObservationChartViewModelTests
{
    [Fact]
    public async Task ChartGuidesSelectionAndCanRetryAnEmptyPeriodAfterAReadError()
    {
        var calls = 0;
        var store = new TestObservationStore
        {
            Read = (_, _) => ++calls == 1
                ? Task.FromException<IReadOnlyList<JournalEntry>>(new ObservationException("Ошибка чтения."))
                : Task.FromResult<IReadOnlyList<JournalEntry>>([]),
        };
        var view = new ObservationChartViewModel(new(store, new FakeTimeProvider()));

        await view.ShowAsync(null);
        Assert.Equal(0, calls);
        Assert.Equal("Выберите город.", view.Status);
        Assert.Equal(7, view.Period.Value);
        Assert.Equal(ObservationMetric.Temperature, view.Metric.Value);

        await view.ShowAsync(3);
        Assert.Equal("Ошибка чтения.", view.Status);
        Assert.True(view.HasError);
        await view.ReloadCommand.ExecuteAsync(null);
        Assert.Equal(2, calls);
        Assert.False(view.HasError);
        Assert.False(view.HasPoints);
        Assert.Equal("За выбранный период нет замеров температуры.", view.Status);

        view.Metric = Assert.Single(view.MetricOptions, option => option.Value == ObservationMetric.Humidity);
        await view.Loading;
        Assert.Equal(3, calls);
        Assert.Equal("За выбранный период нет замеров влажности.", view.Status);
    }

    [Fact]
    public async Task LateResponseForAPreviousCityCannotReplaceTheCurrentChart()
    {
        var oldResponse = new TaskCompletionSource<IReadOnlyList<JournalEntry>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldToken = CancellationToken.None;
        var now = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var store = new TestObservationStore
        {
            Read = (filter, token) =>
            {
                if (filter.CityId == 3)
                {
                    oldToken = token;
                    return oldResponse.Task;
                }

                return Task.FromResult<IReadOnlyList<JournalEntry>>([Entry(5, now, 12)]);
            },
        };
        var view = new ObservationChartViewModel(new(store, new FakeTimeProvider(now)));

        var pending = view.ShowAsync(3);
        await view.ShowAsync(5);
        Assert.True(oldToken.IsCancellationRequested);
        oldResponse.SetResult([Entry(3, now, 99)]);
        await pending;

        Assert.Equal(5, view.CityId);
        var data = Assert.IsType<ObservationChartData>(view.Data);
        Assert.Equal(12, Assert.Single(data.Points).Value);
        Assert.False(view.IsLoading);
    }

    private static JournalEntry Entry(int cityId, DateTimeOffset time, double value) =>
        new(new(Guid.NewGuid(), ObservationSource.Manual, new(cityId, time, new(value, null, null), "", [])), "", "");
}
