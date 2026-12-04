namespace WeatherStation.Observations.Application;

internal sealed record JournalImportReport(int Added, int Duplicates, bool Cancelled, IReadOnlyList<string> Errors);

internal readonly record struct JournalImportProgress(int Processed, int? Total);
