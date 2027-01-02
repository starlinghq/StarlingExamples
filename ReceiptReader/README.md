# ReceiptReader

Read three fictional receipts on Linux x64 CPU and inspect every value against the recognized text. The sample keeps the OCR lines, GLiNER2 suggestions and deterministic parser decisions separate. **PaddleOCR is experimental.** These three rendered slips demonstrate the API and its failure modes. They cannot establish accuracy on photographed receipts or qualify the model.

## Run

Use the .NET 10 SDK. From this directory, restore just this project. Its [NuGet configuration](NuGet.Config) uses only nuget.org. SiteReader and FeedbackRadar use their own 0.5.0 dependency graphs.

```sh
dotnet restore --locked-mode --no-http-cache --configfile NuGet.Config
dotnet build -c Release --no-restore
export RECEIPT_CACHE="${HOME}/.cache/receipt-reader"
dotnet run -c Release --no-build -- download
(cd "$RECEIPT_CACHE" && sha256sum -c -) < assets.sha256

dotnet run -c Release --no-build -- read normal
dotnet run -c Release --no-build -- read rotated
dotnet run -c Release --no-build -- read missing
```

Keep the same cache setting across commands. Only `download` fetches assets. Each `read` verifies local files by SHA-256, decodes one bundled PNG with SkiaSharp, runs PP-OCRv5 and GLiNER2, and writes JSON to stdout. Invalid commands exit 2. Missing local models, invalid JSON and inference errors exit 1. A completed read can contain unresolved fields.

The [lock](packages.lock.json) pins Starlings.Models.PaddleOcr and Starlings.Models.Gliner2 to 0.6.0, their Starling runtime siblings to 0.6.0, transitive Starlings.Tokenizers to 0.3.6, Microsoft.ML.OnnxRuntime to 1.30.0 and SkiaSharp with Linux native assets to 4.153.1. No GPU or Python inference runtime is needed.

| Apache-2.0 model | Pinned revision | Asset bytes |
| --- | --- | ---: |
| PP-OCRv5 mobile detector | `e6f4fa85f00e168c862bc462aebca69eef9b3d3d` | 4,827,421 |
| PP-OCRv5 mobile recognizer | `ed152b8b495f84de93cda5709d768548a9127622` | 16,683,127 |
| GLiNER2 base | `f9634218e53580c56edf0de97ca1a7d3f1c2354e` | 837,935,300 |

Total model cache content is 859,445,848 bytes, excluding NuGet packages and temporary files. [Checksums](assets.sha256) cover the two OCR graphs, both configurations, the entity graph and its tokenizer.

## Trace a result

On Debian 13 x64 CPU, SDK 10.0.405 and runtime 10.0.16, the normal image produced `TOTAL:7.70` on line 4. The total field was

```json
{"value":"7.70","line":4,"start":6,"end":10,"reason":null}
```

Use `lines[line].text[start..end]` to recover a value. Lines and offsets are zero-based, offsets count UTF-16 code units and the end is exclusive. GLiNER2 proposals use the same offset convention in the full `text`, which joins the raw lines with a single newline. Proposals at or above the example's 0.5 threshold are shown for comparison. They never overwrite the parser's decision.

The parser understands uppercase SHOP, DATE, ITEM and TOTAL labels followed by a colon. It accepts uppercase words, calendar dates in yyyy-MM-dd form and amounts with exactly two decimals. Each item is one description and price span. Repeated items keep their order. Ambiguous single-value labels, unsupported formats, possible split lines or recognition scores below 0.90 yield a null value with a reason. Detection scores remain visible separately. These cutoffs are demonstration choices. Even a high score can be wrong, and a completely undetected item may leave no indication it existed.

## What happened on the three fixtures

| Image | Observed OCR | Parsed result |
| --- | --- | --- |
| [Normal](fixtures/normal.png) | Lost the space after TOTAL | WILLOW KITE, 2026-02-14, TEA 3.20, CAKE 4.50, total 7.70 |
| [Rotated 9 degrees](fixtures/rotated.png) | Lost the space after SHOP | LUNAR FINCH, 2026-03-18, FIGS 5.80, MILK 2.10, total 7.90 |
| [Missing total](fixtures/missing.png) | Split MOSS COMET across lines. Read SOAP as S0AP with 0.953 recognition confidence. | Date 2026-04-07 and SALT 2.00 resolved. Shop and first item unresolved. No TOTAL label, so no amount was inferred. |

GLiNER2 also suggested `S0AP` as a product. The raw line lets a reader spot the digit substitution. The parser rejects it because this deliberately narrow grammar allows only letters in product names. An actual product name containing digits would also be rejected.

## Reproduce and test

The [fixtures](fixtures) contain original fictional text rendered with DejaVu Sans Mono on a white background, plus the exact source transcripts and [expected values](fixtures/expected.json). The images, transcripts and expectations were frozen together before inference. The app reads only the PNGs. No real merchants, customers or payment data are involved.

After building, use Python 3 for the test driver. CI runs only the first command with a 90-second timeout. The second command requires the downloaded cache.

```sh
python3 verify.py
timeout 420s python3 verify.py --replay
```

The first checks the package graph and fixture hashes, then passes the original transcripts to `parse` with synthetic scores of 1. It also tests low confidence, malformed inputs, duplicate labels and absent totals. The replay writes separate JSON files to a new temporary directory, checks every source span and feeds the recognized lines back through the same parser. It requires the expected values on normal and rotated images. On the missing slip only the split shop and first item may be unresolved in addition to the absent total. A wrong resolved value fails.

To isolate the parser from inference, pipe an array of OCR lines into the CLI. This example returns a low-confidence unresolved total.

```sh
printf '%s\n' '[{"text":"TOTAL: 7.70","confidence":0.3,"detectionScore":0.95}]' |
  dotnet run -c Release --no-build -- parse
```
