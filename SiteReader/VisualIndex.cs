using System.Security.Cryptography;
using System.Text.Json;

internal sealed class CropStore(string directory)
{
    private readonly Dictionary<string, string> files = [];
    public string RunId { get; } = Guid.NewGuid().ToString("N");
    public IReadOnlyCollection<string> Files => files.Values;

    public string Store(byte[] png)
    {
        string digest = Convert.ToHexString(SHA256.HashData(png));
        if (files.TryGetValue(digest, out string? crop)) return crop;
        crop = $"{RunId}-crop{files.Count + 1:D3}.png";
        File.WriteAllBytes(Path.Combine(directory, crop), png);
        files.Add(digest, crop);
        return crop;
    }
}

internal sealed record VisualRegion(string Tag, string Role, int SourceOrder, double X, double Y, double Width, double Height,
    bool AboveFold, string Text, string Crop, float[] Vector, string Label)
{
    public static string InitialLabel(string tag) => tag == "main" ? "the main content" : "";
}

internal sealed record VisualPage(string Url, string Screenshot, float[] Vector, List<VisualRegion> Regions);

internal sealed record VisualIndex(int ViewportWidth, int ViewportHeight, List<VisualPage> Pages,
    string Site, DateTimeOffset CrawledAt)
{
    public static VisualIndex? TryLoad(string path, SiteIndex index)
    {
        if (!File.Exists(path)) return null;
        var saved = JsonSerializer.Deserialize<VisualIndex>(File.ReadAllText(path));
        return saved?.Site == index.Site && saved.CrawledAt == index.CrawledAt ? saved : null;
    }

    public void Save(string path)
    {
        string staging = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(staging, JsonSerializer.Serialize(this));
            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            File.Delete(staging);
        }
    }
}
