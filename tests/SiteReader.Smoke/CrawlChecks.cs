using System.Net;
using System.Text;

internal static class CrawlChecks
{
    public static async Task RunAsync()
    {
        var failures = new List<string>();
        void Check(bool ok, string name)
        {
            if (!ok) failures.Add(name);
        }

        const string links = "<a href='/staff/'>staff</a><a href='/empty'>next</a><a href='/more'>more</a>";
        var capped = new Site(links);
        await Run(capped, 2);
        Check(capped.Paths.SequenceEqual(["/", "/empty"]), "attempt limit, excluding robots skips");

        var mixed = new Site("""
            <base href="/docs/"><div>Harbour <strong>closed.</strong><p>Central open.</p></div>
            <a href="guide">1</a><a href="guide/">2</a><a href="guide#part">3</a>
            <a href="?q=x">4</a><a href="?q=x/">5</a>
            """);
        var pages = await Run(mixed);
        Check(mixed.Paths.SequenceEqual(["/", "/docs/guide", "/docs/guide/", "/docs/?q=x", "/docs/?q=x/"]),
            "document base, trailing slash and fragment");
        Check(pages[0].Chunks.Single() == "Harbour closed. Central open.", "mixed div");
        var external = new Site("<base href='https://example.invalid/'><a href='next'>next</a>");
        await Run(external);
        Check(external.Paths.Count == 1, "external document base");

        foreach (string fault in new[] { "error", "stall" })
        {
            var site = new Site($"<p>First</p><a href='/{fault}'>bad</a><a href='/more'>more</a>");
            try
            {
                var result = await Run(site);
                Check(result.Count == 2 && result.Last().Url.EndsWith("/more"), fault);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                failures.Add($"{fault}: {ex.GetType().Name}");
            }
        }

        using (var cancel = new CancellationTokenSource())
        using (var client = new HttpClient(new Site("<p>First</p><a href='/cancel'>cancel</a>", cancel)))
        {
            try
            {
                await new Crawler(client, new CrawlerOptions(2, TimeSpan.Zero))
                    .CrawlAsync(SampleServer.DefaultUrl, Console.WriteLine, cancel.Token);
                failures.Add("caller cancellation was swallowed");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        }

        var rules = RobotsRules.Parse("""
            User-agent: *
            Disallow: /fallback
            User-agent: bot
            Disallow: /one
            Crawl-delay: 1
            User-agent: bot
            Disallow: /two/*.html$
            Crawl-delay: 2
            """, "bot");
        Check(!rules.IsAllowed("/one") && !rules.IsAllowed("/two/page.html") && rules.IsAllowed("/fallback")
            && rules.IsAllowed("/two/page.html?q") && rules.CrawlDelay == TimeSpan.FromSeconds(2), "named groups");
        var stars = RobotsRules.Parse("User-agent: *\nDisallow: /one\nUser-agent: *\nDisallow: /two", "bot");
        Check(!stars.IsAllowed("/one") && !stars.IsAllowed("/two"), "wildcard groups");
        if (failures.Count != 0) throw new InvalidDataException(string.Join(", ", failures));
        Console.WriteLine("Crawler regression checks passed.");
    }

    private static async Task<List<CrawledPage>> Run(Site site, int limit = 10)
    {
        using var client = new HttpClient(site) { Timeout = TimeSpan.FromMilliseconds(200) };
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        return await new Crawler(client, new CrawlerOptions(limit, TimeSpan.Zero))
            .CrawlAsync(SampleServer.DefaultUrl, Console.WriteLine, guard.Token);
    }

    private sealed class Site(string html, CancellationTokenSource? cancel = null) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (!SampleServer.DefaultUrl.IsBaseOf(request.RequestUri!)) throw new InvalidDataException("Off site");
            string path = request.RequestUri!.PathAndQuery;
            if (path != "/robots.txt") Paths.Add(path);
            if (path == "/cancel")
            {
                cancel!.Cancel();
                token.ThrowIfCancellationRequested();
            }
            HttpContent body = path switch
            {
                "/robots.txt" => new StringContent("User-agent: *\nDisallow: /staff/"),
                "/error" => throw new HttpRequestException("Fixture failure"),
                "/stall" => new StreamContent(new StalledStream()),
                "/empty" => new StringContent("", Encoding.UTF8, "text/html"),
                _ => new StringContent(path == "/" ? html : "<p>More</p>", Encoding.UTF8, "text/html"),
            };
            if (path == "/stall") body.Headers.ContentType = new("text/html");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        }
    }
}
