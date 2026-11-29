using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using WeatherStation.Cities.Application;

namespace WeatherStation.Cities.Infrastructure;

internal sealed partial class WikipediaCitySource(HttpClient httpClient) : ICityImportSource
{
    private static readonly Uri WikiBase = new("https://ru.wikipedia.org/wiki/");
    private const string Contact = "WeatherStation/1.0 (https://github.com/ilichppshka/WeatherStation-WPF-App)";

    public IReadOnlyList<CityImportPage> Pages { get; } =
    [
        new("Московская область", "Городские_населённые_пункты_Московской_области"),
        new("Республика Татарстан", "Городские_населённые_пункты_Татарстана")
    ];

    public async Task<CitySourceResult> LoadAsync(CityImportPage page, CancellationToken cancellationToken)
    {
        try
        {
            var uri = new Uri(WikiBase, Uri.EscapeDataString(page.Article));
            using var response = await GetAsync(uri, cancellationToken).ConfigureAwait(false);
            var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var entries = ReadCityTable(html);
            var titles = entries.Select(entry => entry.Title).OfType<string>().Distinct(StringComparer.Ordinal);
            var coordinates = await LoadCoordinatesAsync(titles, cancellationToken).ConfigureAwait(false);

            var cities = new List<CityCandidate>();
            var skipped = new List<string>();
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Title is { } title && coordinates.TryGetValue(title, out var point))
                {
                    cities.Add(new CityCandidate(entry.Name, page.Region, point.Latitude, point.Longitude));
                }
                else
                {
                    skipped.Add($"{entry.Name} — нет однозначных координат.");
                }
            }

            return new CitySourceResult(cities, skipped);
        }
        catch (HttpRequestException exception)
        {
            throw new CityImportSourceException($"Не удалось загрузить данные Википедии. {exception.Message}", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new CityImportSourceException("Википедия не ответила вовремя.", exception);
        }
        catch (JsonException exception)
        {
            throw new CityImportSourceException("MediaWiki вернул координаты в неизвестном формате.", exception);
        }
    }

    private async Task<HttpResponseMessage> GetAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd(Contact);
        var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            using (response)
            {
                response.EnsureSuccessStatusCode();
            }
        }

        return response;
    }

    private static IReadOnlyList<WikiCity> ReadCityTable(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);
        var section = (IEnumerable<HtmlNode>?)document.DocumentNode.SelectNodes("//h2 | //h3 | //table") ?? [];
        var tables = section.SkipWhile(node => node.Id != "Города" && node.SelectSingleNode("./*[@id='Города']") is null)
            .Skip(1).TakeWhile(node => node.Name == "table");
        foreach (var table in tables)
        {
            var rows = table.SelectNodes("./tr | ./thead/tr | ./tbody/tr");
            var headers = rows?.FirstOrDefault()?.SelectNodes("./th | ./td");
            if (rows is null || headers is null)
            {
                continue;
            }

            var column = Array.FindIndex(headers.Select(ReadText).ToArray(), label =>
                label.Equals("город", StringComparison.OrdinalIgnoreCase)
                || label.Equals("название на русском", StringComparison.OrdinalIgnoreCase));
            if (column < 0)
            {
                continue;
            }

            var entries = new List<WikiCity>();
            foreach (var row in rows.Skip(1))
            {
                var cells = row.SelectNodes("./th | ./td");
                if (cells is null || column >= cells.Count)
                {
                    continue;
                }

                var cell = cells[column];
                var links = (IEnumerable<HtmlNode>?)cell.SelectNodes(".//a[@href]") ?? [];
                var link = links.FirstOrDefault(element => GetArticleTitle(element) is not null);
                var name = ReadText(link ?? cell);
                if (name.Length > 0)
                {
                    entries.Add(new WikiCity(name, link is null ? null : GetArticleTitle(link)));
                }
            }

            if (entries.Count > 0)
            {
                return entries;
            }
        }

        throw new CityImportSourceException("В разделе «Города» не найдена таблица с названиями городов.");
    }

    private static string ReadText(HtmlNode element) => Whitespace().Replace(HtmlEntity.DeEntitize(
        string.Join(' ', element.Descendants().Where(node => node.NodeType == HtmlNodeType.Text)
            .Select(node => node.InnerText))), " ").Trim();

    private static string? GetArticleTitle(HtmlNode link)
    {
        var href = HtmlEntity.DeEntitize(link.GetAttributeValue("href", ""));
        if (!Uri.TryCreate(WikiBase, href, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.Host != WikiBase.Host || !uri.AbsolutePath.StartsWith("/wiki/", StringComparison.Ordinal))
        {
            return null;
        }

        var title = Uri.UnescapeDataString(uri.AbsolutePath["/wiki/".Length..]).Replace('_', ' ');
        return title.Length == 0 || title.Contains(':') ? null : title;
    }

    private async Task<Dictionary<string, Point>> LoadCoordinatesAsync(IEnumerable<string> titles, CancellationToken cancellationToken)
    {
        var matches = new Dictionary<string, Point>(StringComparer.Ordinal);
        foreach (var batch in titles.Chunk(20))
        {
            var baseUrl = "https://ru.wikipedia.org/w/api.php?action=query&prop=coordinates&coprimary=primary&colimit=50"
                + $"&redirects=1&format=json&formatversion=2&titles={Uri.EscapeDataString(string.Join('|', batch))}";
            var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            var points = new Dictionary<string, HashSet<Point>>(StringComparer.Ordinal);
            var continuation = "";
            do
            {
                using var response = await GetAsync(new Uri(baseUrl + continuation), cancellationToken).ConfigureAwait(false);
                var result = await response.Content.ReadFromJsonAsync<CoordinateResponse>(cancellationToken).ConfigureAwait(false);
                if (result?.Query is not { } query)
                {
                    throw new CityImportSourceException(result?.Error?.Info ?? "MediaWiki не вернул результаты поиска координат.");
                }

                foreach (var alias in (query.Normalized ?? []).Concat(query.Redirects ?? []))
                {
                    aliases[alias.From] = alias.To;
                }

                foreach (var article in query.Pages ?? [])
                {
                    if (!points.TryGetValue(article.Title, out var coordinates))
                    {
                        coordinates = [];
                        points.Add(article.Title, coordinates);
                    }

                    foreach (var point in article.Coordinates ?? [])
                    {
                        if (point is { Primary: true, Globe: "earth", Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 })
                        {
                            coordinates.Add(new Point(point.Latitude.Value, point.Longitude.Value));
                        }
                    }
                }

                continuation = result.Continue is { Count: > 0 } next
                    ? "&" + string.Join('&', next.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"))
                    : "";
            }
            while (continuation.Length > 0);

            foreach (var title in batch)
            {
                var page = title;
                for (var index = 0; index < aliases.Count && aliases.TryGetValue(page, out var alias); index++)
                {
                    page = alias;
                }

                if (points.TryGetValue(page, out var candidates) && candidates.Count == 1)
                {
                    matches.Add(title, candidates.Single());
                }
            }
        }

        return matches;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private sealed record WikiCity(string Name, string? Title);
    private sealed record Point(double Latitude, double Longitude);
    private sealed record CoordinateResponse(CoordinateQuery? Query, Dictionary<string, string>? Continue, ApiError? Error);
    private sealed record ApiError(string Info);
    private sealed record CoordinateQuery(Article[]? Pages, Alias[]? Normalized, Alias[]? Redirects);
    private sealed record Alias(string From, string To);
    private sealed record Article(string Title, Coordinate[]? Coordinates);
    private sealed record Coordinate(
        [property: JsonPropertyName("lat")] double? Latitude,
        [property: JsonPropertyName("lon")] double? Longitude,
        bool Primary,
        string? Globe);
}
