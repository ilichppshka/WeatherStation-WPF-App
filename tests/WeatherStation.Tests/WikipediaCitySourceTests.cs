using System.Net;
using System.Net.Http;
using System.Text;
using WeatherStation.Cities.Infrastructure;
using Xunit;

namespace WeatherStation.Tests;

public sealed class WikipediaCitySourceTests
{
    private const string MoscowHtml = """
        <div class="mw-heading mw-heading2"><h2 id="Города">Города</h2></div>
        <table class="standard sortable"><tbody>
          <tr><th>№</th><th>город</th><th>город областного подчинения</th></tr>
          <tr><td>1</td><td><a href="/wiki/Коломна">Коломна</a></td><td>Коломенский</td></tr>
          <tr><td>2</td><td><a href="/wiki/Краснознаменск_(Московская_область)">Краснознаменск</a></td><td>ЗАТО</td></tr>
        </tbody></table>
        <h2 id="Посёлки_городского_типа">Посёлки городского типа</h2>
        <table><tr><th>город</th></tr><tr><td><a href="/wiki/Нахабино">Нахабино</a></td></tr></table>
        """;

    private const string TatarstanHtml = """
        <div class="mw-heading"><h2 id="Города">Города</h2></div>
        <table class="standard sortable"><tbody>
          <tr><th>№</th><th><small>название<br> на русском</small></th><th>название на татарском</th></tr>
          <tr><td>1</td><td><a href="https://ru.wikipedia.org/wiki/Казань">Казань</a></td><td>Казан</td></tr>
          <tr><td>2</td><td><a href="./Иннополис">Иннополис</a></td><td>Иннополис</td></tr>
        </tbody></table>
        <h3 id="Бывшие_города">Бывшие города</h3>
        <table><tr><th>название на русском</th></tr><tr><td><a href="/wiki/Свияжск">Свияжск</a></td></tr></table>
        """;

    [Theory]
    [InlineData(0, MoscowHtml, "Коломна", "Краснознаменск (Московская область)", "Краснознаменск")]
    [InlineData(1, TatarstanHtml, "Казань", "Иннополис", "Иннополис")]
    public async Task BatchesOnlyCitiesAndSkipsMissingCoordinates(
        int sourceIndex, string html, string city, string missingTitle, string missingCity)
    {
        var requests = new List<Uri>();
        using var http = new HttpClient(new StubHttpHandler(request =>
        {
            var uri = request.RequestUri!;
            requests.Add(uri);
            Assert.Equal("ru.wikipedia.org", uri.Host);
            Assert.Contains("WeatherStation", request.Headers.UserAgent.ToString());
            if (uri.AbsolutePath.StartsWith("/wiki/", StringComparison.Ordinal))
            {
                return Reply(html, "text/html");
            }

            Assert.Equal("/w/api.php", uri.AbsolutePath);
            var query = Uri.UnescapeDataString(uri.Query);
            Assert.Contains($"&titles={city}|{missingTitle}", query);
            Assert.Contains("coprimary=primary", query);
            Assert.DoesNotContain("Нахабино", query);
            Assert.DoesNotContain("Свияжск", query);
            return Reply($$$"""
                {"query":{"redirects":[{"from":"{{{city}}}","to":"Город"}],"pages":[{"title":"Город","coordinates":[
                  {"lat":55.5,"lon":38.2,"primary":true,"globe":"earth"},
                  {"lat":0,"lon":0,"primary":false,"globe":"earth"}]},
                  {"title":"{{{missingTitle}}}"}]}}
                """, "application/json");
        }));

        var source = new WikipediaCitySource(http);
        var page = source.Pages[sourceIndex];
        var result = await source.LoadAsync(page, TestContext.Current.CancellationToken);

        Assert.Equal(2, requests.Count);
        Assert.Contains(page.Article, Uri.UnescapeDataString(requests[0].AbsolutePath));
        var imported = Assert.Single(result.Cities);
        Assert.Equal(city, imported.Name);
        Assert.Equal(page.Region, imported.Region);
        Assert.Equal(55.5, imported.Latitude);
        Assert.Contains(missingCity, Assert.Single(result.Skipped));
    }

    private static HttpResponseMessage Reply(string content, string mediaType) =>
        new(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, mediaType) };
}
