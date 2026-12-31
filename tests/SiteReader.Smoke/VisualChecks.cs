internal static class VisualChecks
{
    public static void Run(SiteIndex index)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(dir.FullName, "visual.json");
            var visual = new VisualIndex(1280, 800, [], index.Site, index.CrawledAt);
            visual.Save(path);
            if (VisualIndex.TryLoad(path, index) is null ||
                VisualIndex.TryLoad(path, index with { CrawledAt = index.CrawledAt.AddSeconds(1) }) is not null ||
                VisualIndex.TryLoad(path, index with { Site = "http://localhost:8788/" }) is not null)
                throw new InvalidDataException("Visual evidence must belong to this crawl.");
            var first = new CropStore(dir.FullName);
            string crop = first.Store([1, 2]);
            if (first.Store([1, 2]) != crop || first.Store([2, 1]) == crop || first.Files.Count != 2)
                throw new InvalidDataException("Only identical crops can share a vector.");
            var retry = new CropStore(dir.FullName);
            if (retry.Store([3, 4]) == crop || !File.ReadAllBytes(Path.Combine(dir.FullName, crop)).SequenceEqual(new byte[] { 1, 2 }))
                throw new InvalidDataException("A retry overwrote the original crop.");
            if (VisualRegion.InitialLabel("main") != "the main content")
                throw new InvalidDataException("Missing standalone main label.");
            Console.WriteLine("Visual storage checks passed.");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
