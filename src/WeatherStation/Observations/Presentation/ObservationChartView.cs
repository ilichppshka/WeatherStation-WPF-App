using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using LiveChartsCore.Defaults;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.WPF;
using SkiaSharp;
using WeatherStation.Observations.Application;

namespace WeatherStation.Observations.Presentation;

internal sealed class ObservationChartView : CartesianChart
{
    private ObservationChartViewModel? _viewModel;

    public ObservationChartView()
    {
        FindingStrategy = FindingStrategy.CompareAllTakeClosest;
        AnimationsSpeed = TimeSpan.Zero;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ObservationChartViewModel viewModel)
        {
            _viewModel = viewModel;
            _viewModel.PropertyChanged += OnViewModelChanged;
            RenderChart();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_viewModel is { } viewModel)
        {
            viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel = null;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ObservationChartViewModel.Data))
        {
            RenderChart();
        }
    }

    private void RenderChart()
    {
        if (_viewModel is not { Data: { Points.Count: > 0 } data } viewModel)
        {
            Series = [];
            return;
        }

        var accent = GetColor("WeatherStationChartAccentBrush");
        var glow = GetColor("WeatherStationChartGlowBrush");
        var surface = GetColor("WeatherStationSurfaceBrush");
        var labels = GetColor("WeatherStationSecondaryTextBrush");
        var text = GetColor("WeatherStationTextBrush");
        var grid = GetColor("WeatherStationBorderBrush");
        var metric = viewModel.Metric;
        var unit = metric.Unit;
        var culture = JournalRow.Culture;
        var min = data.Points.Min(point => point.Value);
        var max = data.Points.Max(point => point.Value);
        var padding = Math.Max((max - min) * 0.18, 0.5);
        var bottom = metric.Value == ObservationMetric.Temperature ? min - padding : Math.Max(0, min - padding);
        var top = metric.Value == ObservationMetric.Humidity ? Math.Min(100, max + padding) : max + padding;

        var dayStep = viewModel.Period.Value switch
        {
            7 => 1,
            30 => 5,
            _ => 14,
        };
        XAxes = [new DateTimeAxis(TimeSpan.FromDays(1), time => LocalTime(time).ToString("dd.MM", culture))
        {
            MinLimit = data.FromUtcTicks,
            MaxLimit = data.UntilUtcTicks,
            MinStep = TimeSpan.FromDays(dayStep).Ticks,
            LabelsPaint = new SolidColorPaint(labels),
            SeparatorsPaint = null,
            TextSize = 12,
        }];
        YAxes = [new Axis
        {
            Name = unit,
            NamePaint = new SolidColorPaint(text),
            MinLimit = bottom,
            MaxLimit = top,
            Labeler = value => value.ToString("0.##", culture),
            LabelsPaint = new SolidColorPaint(labels),
            SeparatorsPaint = new SolidColorPaint(grid) { StrokeThickness = 1 },
            TextSize = 12,
        }];

        TooltipBackgroundPaint = new SolidColorPaint(surface);
        TooltipTextPaint = new SolidColorPaint(text);
        Series = [new LineSeries<DateTimePoint>
        {
            Name = metric.Label,
            Values = [.. data.Points.Select(point => new DateTimePoint(point.ObservedAt.UtcDateTime, point.Value))],
            LineSmoothness = 0,
            Pivot = bottom,
            Stroke = new SolidColorPaint(accent) { StrokeThickness = 2 },
            Fill = new LinearGradientPaint(glow, glow.WithAlpha(0), new SKPoint(0.5f, 0), new SKPoint(0.5f, 1)),
            GeometrySize = 8,
            GeometryFill = new SolidColorPaint(accent),
            GeometryStroke = new SolidColorPaint(surface) { StrokeThickness = 1.5f },
            ClippingMode = ClipMode.X,
            XToolTipLabelFormatter = point => LocalTime(point.Model!.DateTime).ToString("dd.MM.yyyy HH:mm:ss", culture),
            YToolTipLabelFormatter = point => JournalRow.FormatValue(point.Model!.Value, unit),
        }];
        DateTime LocalTime(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, data.TimeZone);
    }

    private SKColor GetColor(string key)
    {
        var color = ((SolidColorBrush)FindResource(key)).Color;
        return new(color.R, color.G, color.B, color.A);
    }
}
