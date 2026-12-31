using System.Diagnostics;
using Microsoft.ML;
using Starlings.Acquisition;
using Starlings.Models.E5;
using Starlings.Models.E5.MLNet;

try
{
    var options = new ModelAcquisitionOptions { CacheDirectory = Environment.GetEnvironmentVariable("FEEDBACK_CACHE") };
    if (args is ["download"])
    {
        await E5ModelAssets.DownloadAsync(options);
        Console.WriteLine("Verified multilingual-e5-small");
        return 0;
    }
    if (args is not (["evaluate"] or ["evaluate", _]))
        throw new ArgumentException("Usage: FeedbackRadar download | evaluate [tickets.tsv]");
    var timer = Stopwatch.StartNew();
    var path = args.Length == 2 ? args[1] : Path.Combine(AppContext.BaseDirectory, "tickets.tsv");
    var train = new List<Ticket>();
    var test = new List<Ticket>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    int line = 0;
    foreach (var row in File.ReadLines(path))
    {
        line++;
        var fields = row.Split('\t', StringSplitOptions.TrimEntries);
        if (fields.Length != 3 || fields[0] is not ("train" or "test") ||
            fields[1] is not ("billing" or "delivery" or "access") || fields[2].Length == 0 || !seen.Add(fields[2]))
            throw new InvalidDataException($"Row {line}: expected split, label and unique nonempty text separated by tabs.");
        (fields[0] == "train" ? train : test).Add(new Ticket { Category = fields[1], Text = fields[2] });
    }
    if (train.Select(x => x.Category).Distinct().Count() != 3 || test.Count == 0)
        throw new InvalidDataException("Provide training tickets for all three labels and at least one test ticket.");

    var ml = new MLContext(seed: 1);
    var training = ml.Data.LoadFromEnumerable(train);
    using var e5 = ml.Transforms.ApplyE5Embedding(E5ModelAssets.OpenLocal(options), "Features", "Text",
        new E5EmbeddingOptions { Prefix = E5TextPrefix.Query }).Fit(training);
    var pipeline = ml.Transforms.Conversion.MapValueToKey("Label", "Category")
        .Append(ml.MulticlassClassification.Trainers.LbfgsMaximumEntropy(l1Regularization: 0, l2Regularization: 0.01f))
        .Append(ml.Transforms.Conversion.MapKeyToValue("Prediction", "PredictedLabel"));
    var classifier = pipeline.Fit(ml.Data.Cache(e5.Transform(training)));
    var results = classifier.Transform(e5.Transform(ml.Data.LoadFromEnumerable(test)));
    int correct = 0;
    foreach (var row in ml.Data.CreateEnumerable<Result>(results, reuseRowObject: false))
    {
        if (row.Category == row.Prediction) correct++;
        var scores = row.Score.OrderDescending().ToArray();
        Console.WriteLine($"{row.Category} -> {row.Prediction} (gap {scores[0] - scores[1]:F3}) {row.Text}");
    }
    Console.WriteLine($"Train {train.Count}, holdout {test.Count}, accuracy {correct}/{test.Count} ({(double)correct/test.Count:P1}), errors {test.Count-correct}, elapsed {timer.Elapsed.TotalSeconds:F2} s");
    return 0;
}
catch (Exception ex) when (ex is not OutOfMemoryException)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

internal class Ticket
{
    public string Text { get; set; } = "";
    public string Category { get; set; } = "";
}

internal sealed class Result : Ticket
{
    public string Prediction { get; set; } = "";
    public float[] Score { get; set; } = [];
}
