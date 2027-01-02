using System.Text.Json;
using SkiaSharp;
using Starlings.Acquisition;
using Starlings.Models.Gliner2;
using Starlings.Models.PaddleOcr;

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
var assets = new ModelAcquisitionOptions
{
    CacheDirectory = Environment.GetEnvironmentVariable("RECEIPT_CACHE"),
    Verification = CacheVerification.Sha256,
};

try
{
    switch (args)
    {
        case ["download"]:
            await PaddleOcrModelAssets.DownloadAsync(assets);
            Console.WriteLine("Verified PP-OCRv5 mobile detector and recognizer");
            await Gliner2ModelAssets.DownloadAsync(assets);
            Console.WriteLine("Verified GLiNER2 base");
            break;

        case ["parse"]:
            // Replay just the deterministic parser on a saved OCR line array.
            var input = JsonSerializer.Deserialize<Line[]>(Console.In.ReadToEnd(), json)
                ?? throw new InvalidDataException("Expected a JSON array of OCR lines.");
            Console.WriteLine(JsonSerializer.Serialize(Receipt.Parse(input), json));
            break;

        case ["read", "normal" or "rotated" or "missing"]:
            string path = Path.Combine(AppContext.BaseDirectory, "fixtures", args[1] + ".png");
            using (var engine = PaddleOcrEngine.Create(PaddleOcrModelAssets.OpenLocal(assets)))
            using (var extractor = Gliner2EntityExtractor.Create(Gliner2ModelAssets.OpenLocal(assets)))
            {
                var lines = Recognize(engine, path);
                string text = string.Join("\n", lines.Select(line => line.Text));
                // Entity hypotheses are evidence for inspection. Never use them to fill a missing label.
                var proposals = string.IsNullOrWhiteSpace(text) ? [] :
                    extractor.Extract(text, ["merchant", "date", "product", "total"], threshold: 0.5f)
                        .Entities.Select(e => new { e.Label, e.Start, e.End, e.Confidence, Value = text[e.Start..e.End] }).ToArray();
                var result = new { Fixture = args[1], Text = text, Lines = lines, Proposals = proposals, Fields = Receipt.Parse(lines) };
                Console.WriteLine(JsonSerializer.Serialize(result, json));
            }
            break;

        default:
            Console.Error.WriteLine("Usage: ReceiptReader download | read normal|rotated|missing | parse < lines.json");
            return 2;
    }
    return 0;
}
catch (Exception ex) when (ex is not OutOfMemoryException)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

static Line[] Recognize(PaddleOcrEngine engine, string path)
{
    using var codec = SKCodec.Create(path) ?? throw new InvalidDataException($"Cannot open {path}");
    using var image = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height,
        SKColorType.Rgba8888, SKAlphaType.Unpremul)) ?? throw new InvalidDataException($"Cannot decode {path}");
    var pixels = PaddleOcrImage.FromRgba32(image.Width, image.Height, image.GetPixelSpan(), image.RowBytes);
    return engine.Recognize(pixels).Select(line => new Line(line.Text, line.Confidence, line.DetectionScore)).ToArray();
}
