using System.Text.Json;

internal sealed record FoundEntity(string Label, string Text);

internal sealed record Passage(string Url, string Title, string Text, float[] Vector, List<FoundEntity> Entities);

internal sealed record SiteIndex(string Site, DateTimeOffset CrawledAt, List<Passage> Passages)
{
    public static readonly string[] EntityLabels = ["person", "organization", "location", "date", "event", "product"];

    public static SiteIndex Load(string path) =>
        File.Exists(path)
            ? JsonSerializer.Deserialize<SiteIndex>(File.ReadAllText(path)) ?? throw new InvalidDataException($"Empty index: {path}")
            : throw new FileNotFoundException($"No index at {path}; run crawl first.");

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this));
}
