# FeedbackRadar

Which queue should handle a support ticket? This example trains an ML.NET maximum-entropy classifier on multilingual-e5-small embeddings. The three queues are billing, delivery and account access. All tickets are fictional.

## Run on Linux x64 CPU

Use .NET 10. From this directory run

```sh
dotnet restore --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build -c Release --no-restore
dotnet run -c Release --no-build -- download
dotnet run -c Release --no-build -- evaluate
```

The lock resolves Starlings.Models.E5.MLNet 0.5.0, Microsoft.ML 5.0.0 and Microsoft.ML.OnnxRuntime 1.30.0. Download verifies about 465 MiB once. Set `FEEDBACK_CACHE` for both commands to reuse an existing SiteReader model cache. Evaluation opens local assets and runs offline.

## Reading the results

Each row in [tickets.tsv](tickets.tsv) has a fixed split, a label and a message separated by tabs. The encoder uses the query prefix for every message. Only the 12 training rows enter classifier fitting. ML.NET uses seed 1. The program prints expected and predicted labels and the gap between the two highest scores for each held-out row.

Two Release runs on Debian 13 x64 with .NET 10.0.16 produced the same labels and gaps. Evaluation including model load took 3.66 s and 7.34 s on a shared four-CPU quota. Both runs had zero errors on seven test rows (billing 3/3, delivery 2/2, access 2/2).

```text
billing -> billing (gap 0.723) Why did you charge my card twice?
billing -> billing (gap 0.190) I paid for express delivery but the parcel was late. Can I get a refund?
```

## What it gets wrong

The refund request has the smallest gap. We labeled it billing because the customer wants money back, but delivery also needs to investigate. The classifier can pick only one queue and has no unknown category. A small gap can prompt human review. The scores have no calibration on real tickets, and several examples share wording with training rows. Seven correct predictions tell us very little about performance on new customers.

To test input handling, run these separately. Both should exit 1 before loading any model. The first has no data and the second has an invalid label and empty message.

```sh
dotnet run -c Release --no-build -- evaluate /dev/null
printf 'test\tbad\t\n' | dotnet run -c Release --no-build -- evaluate /dev/stdin
```

## Verify the example

After the Release build, run `bash verify.sh smoke` on Linux to check the frozen fixture, its copy in the build output and the error messages for empty, malformed and duplicate tickets. CI runs this check without model downloads.

After `download`, run `bash verify.sh replay` for the same checks plus two offline evaluations. The script checks the seven correct predictions on this fixture, compares all seven printed predictions and gaps across runs, and prints the temporary evidence directory. The measured runtime can vary. The e5 assets for this release use revision `614241f622f53c4eeff9890bdc4f31cfecc418b3`.
