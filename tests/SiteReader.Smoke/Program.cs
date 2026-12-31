await CrawlChecks.RunAsync();

string[] expected =
[
    "/", "/visit/", "/services/", "/events/", "/kids/",
    "/visit/hours.html", "/visit/contact.html", "/visit/branches.html", "/visit/accessibility.html",
    "/services/membership.html", "/services/tool-library.html", "/services/maker-space.html",
    "/services/printing.html", "/services/room-booking.html", "/events/repair-cafe.html",
    "/events/book-club.html", "/events/history-talks.html", "/kids/summer-challenge.html"
];

var root = Path.Combine(AppContext.BaseDirectory, "sample-site");
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

async Task<List<CrawledPage>> Crawl(int limit)
{
    using var server = new SampleServer(root, SampleServer.DefaultUrl.Port);
    using var http = new HttpClient(new FixtureOnlyHandler());
    http.DefaultRequestHeaders.UserAgent.ParseAdd(Crawler.UserAgent);
    var crawler = new Crawler(http, new CrawlerOptions(limit, TimeSpan.Zero));
    return await crawler.CrawlAsync(server.Url, Console.WriteLine, timeout.Token);
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidDataException(message);
}

// Rebinding the same port also checks disposal. Leave room for unexpected pages on the second run.
Require((await Crawl(2)).Count == 2, "Page cap failed");
var pages = await Crawl(expected.Length + 2);
var actual = pages.Select(p => p.Url).ToArray();
var urls = expected.Select(path => new Uri(SampleServer.DefaultUrl, path).ToString());
Require(actual.Order().SequenceEqual(urls.Order()), "Missing, duplicate or unexpected page: " + string.Join(", ", actual));

var index = new SiteIndex(SampleServer.DefaultUrl.ToString(), DateTimeOffset.UtcNow,
    [.. pages.SelectMany(p => p.Chunks.Select(c => new Passage(p.Url, p.Title, c, [], [])))]);
VisualChecks.Run(index);
var path = Path.GetTempFileName();
try
{
    index.Save(path);
    var saved = SiteIndex.Load(path);
    Require(saved.Passages.Count == index.Passages.Count && saved.Passages.Any(p =>
        p.Url == "http://localhost:8787/visit/hours.html" &&
        p.Text.Contains("Harbour Branch, Ferry Lane Tuesday, Thursday, Saturday: 10:00 to 14:00")),
        "Hours table missing from saved passages");
    Console.WriteLine($"Smoke passed: {pages.Count} pages, {saved.Passages.Count} passages.");
}
finally
{
    File.Delete(path);
}

internal sealed class FixtureOnlyHandler() : DelegatingHandler(new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseProxy = false,
})
{
    private readonly HashSet<Uri> requests = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var uri = request.RequestUri!;
        if (!SampleServer.DefaultUrl.IsBaseOf(uri) || uri.AbsolutePath.StartsWith("/staff/") || !requests.Add(uri))
            throw new InvalidDataException($"Unexpected request: {uri}");
        return base.SendAsync(request, token);
    }
}
