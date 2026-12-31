# SiteReader

Reads a website the way a new visitor would. It crawls the site, works out what its sections are about, answers questions with the page each answer came from, and, optionally, looks at the rendered pages to see what a text extractor misses: which blocks are banners, tables, maps or forms, and what appears first on screen.

Everything runs on your machine. The crawl and the optional browser step fetch the site's pages; the models never send anything anywhere.

| Step | What it uses |
| --- | --- |
| `crawl` | A polite crawler (same site only, robots.txt, one request at a time, 500 ms apart (no pause for the bundled sample server), at most 50 pages, a named user agent). Each page becomes passages; [multilingual-e5-small](https://huggingface.co/intfloat/multilingual-e5-small) embeds them and [GLiNER2](https://huggingface.co/fastino/gliner2-base-v1) pulls out people, places, organisations, dates, events and products. |
| `map` | ML.NET k-means groups the pages by what they say, not by their URLs. [Qwen3.5-0.8B](https://huggingface.co/Qwen/Qwen3.5-0.8B) writes a short overview. |
| `ask` | e5 retrieves passages; Qwen3.5 answers from them and cites them. |
| `look` (optional) | Headless Chromium renders each page at 1280x800 and splits it into the blocks a person sees. [EmbeddingGemma 2](https://huggingface.co/google/embeddinggemma-2) embeds each block's screenshot in the same space as text, which labels the block and makes it searchable. |
| `find` (optional) | Text-to-image search over those blocks. |

## Run it

Requires the .NET 10 SDK. The repository includes a small fictional website (`sample-site/`, a public library) that `crawl sample` serves on `localhost:8787`, so the output below is reproducible.

```sh
cd SiteReader
dotnet run -c Release -- download          # e5, GLiNER2, Qwen3.5: about 4.3 GB, once
dotnet run -c Release -- crawl sample      # or a URL you are allowed to crawl
dotnet run -c Release -- map
dotnet run -c Release -- ask "Can I borrow a tile cutter, and what do I need to do first?"
```

For the visual steps:

```sh
dotnet run -c Release -- download-visual   # Chromium (Playwright) and the EmbeddingGemma 2 image graphs: about 3 GB, once
dotnet run -c Release -- look
dotnet run -c Release -- find "a map of the library branches"
```

Each of those commands is its own process, so each loads its models and drops them when it exits. `explore` does the whole job in one process, the way an application would: every model loads once, the first time a step needs it, and stays loaded for the questions after it.

```sh
dotnet run -c Release -- explore sample --look
```

```text
...
Ask a question, "find <description>" to search the page blocks, "map", or an empty line to stop.
> Can I borrow a tile cutter, and what do I need to do first?
Answer: [1] Safety induction is required for the tile cutter.
(answered in 3.90 s: query embedding 16 ms, generation 3.88 s for 12 tokens, 3 tokens/s)
> find a form to sign up
  0.774  http://localhost:8787/services/membership.html  a form with text fields, 420x360 px at y=332 (above the fold)
(found in 0.04 s)
```

The output below is from a run on Linux x64 on an Intel Core i7-5820K (AVX2), on the published 0.5.0 packages.

### crawl

```text
Crawling http://localhost:8787/ (at most 50 pages, 0 ms apart)
read  / (1 passages)
read  /visit/ (1 passages)
...
skip  /staff/ (robots.txt)
...
Read 18 pages, 26 passages, 200 entity mentions. Saved site-index/index.json.
```

The bundled sample server runs inside the same process, so the crawler does not pause between its pages; any other site gets 500 ms between requests (`--delay` changes it). The timings below that mention 18 s for `crawl` were measured with the 500 ms pause.

### map

```text
http://localhost:8787/: 18 pages in 4 sections

## Printing and scanning (7 pages)
   mentions: laser cutter, tile cutter, 3D printers, Alder Point Makers group, Alder Point district
   Printing and scanning  http://localhost:8787/services/printing.html
   Maker space  http://localhost:8787/services/maker-space.html
   Membership  http://localhost:8787/services/membership.html
   Tool library  http://localhost:8787/services/tool-library.html
   Services  http://localhost:8787/services/
   Room booking  http://localhost:8787/services/room-booking.html
   Contact  http://localhost:8787/visit/contact.html

## Events (5 pages)
   ...
## Branches (4 pages)
   mentions: Central Library, Harbour Branch, Closed, Quay Street, harbour master's office
   Branches  http://localhost:8787/visit/branches.html
   Accessibility  http://localhost:8787/visit/accessibility.html
   Opening hours  http://localhost:8787/visit/hours.html
   Visit us  http://localhost:8787/visit/

## Summer reading challenge (2 pages)
   mentions: Central Library, Children, Rhyme Time for babies and toddlers, September celebration, Story hour
   ...

Overview: The website is for the Alder Point Public Library, designed to guide visitors through its diverse collections, services, and events. Visitors can browse the Maker space, access the tool library, and participate in summer reading challenges, while also finding information on branch locations, repair cafés, and local history talks.
```

Every page on a site shares its name, address and tone, so before clustering `map` subtracts the site's mean page vector and clusters what is left. Without that step, 13 of the 18 sample pages fell into one section in an earlier run.

### ask

```text
[1] http://localhost:8787/services/tool-library.html (cosine 0.872)
...
Question: Can I borrow a tile cutter, and what do I need to do first?
Answer: [1] Safety induction is required for the tile cutter.
```

```text
Question: Does the library have a café that sells coffee?
Answer: The website does not mention a café selling coffee.
```

## Why look at the pages

The hours page of the sample site has a red banner at the top: the Harbour Branch is closed for roof repairs. In the HTML it is the last element of the page; CSS moves it to the top. A text extractor reads it last, after the holiday closures, as one more sentence. A visitor reads it first.

`look` renders each page, finds its blocks (landmarks, tables, forms, figures, images, alerts, and anything with its own background or border), crops and embeds each one, and reports where the order on screen differs from the order in the HTML:

```text
Looked at 18 pages, 60 regions in 4.5 min. Saved site-index/visual.json.

http://localhost:8787/visit/hours.html
  first on screen:   a red warning alert banner (div, number 3 of 3 in the HTML): "Harbour Branch closed for roof repairs until 30 November. Reserved ..."
  first in the HTML: a table of information (table): "Central Library, Quay Street Monday to Friday 9:00 to 19:00 Saturda..."
```

`ask` uses that. Without `look`, the same question gets the timetable:

```text
Question: Can I go to the Harbour Branch on Saturday morning?
Answer: [1] Opening hours: Harbour Branch, Ferry Lane Tuesday, Thursday, Saturday: 10:00 to 14:00.
```

After `look`, a block that the layout moved to the top of a retrieved page goes into the context with each passage of that page, and is printed for you as well:

```text
Banner at the top of http://localhost:8787/visit/hours.html: Harbour Branch closed for roof repairs until 30 November. Reserved items can be collected from the Central Library.
Question: Can I go to the Harbour Branch on Saturday morning?
Answer: [1] The Harbour Branch is closed for roof repairs until 30 November.
[2] Holiday closures: All branches close from 24 December to 1 January.
[3] The Harbour Branch is on the first floor and has no lift.
[4] The Harbour Branch is located at 2 Ferry Lane, above the harbour master's office.
```

`map` adds what each section looks like (`looks like: a table of information, a map, ...`), and `find` searches the blocks by description:

```text
Looking for: a map of the library branches
  0.699  http://localhost:8787/visit/branches.html  a map, 816x381 px at y=178 (above the fold)
         crop: site-index/shots/page010-r1.png

Looking for: a notice that a branch is closed
  0.724  http://localhost:8787/visit/hours.html  a red warning alert banner, 896x74 px at y=78 (above the fold)
         crop: site-index/shots/page009-r4.png

Looking for: a form to sign up
  0.774  http://localhost:8787/services/membership.html  a form with text fields, 420x360 px at y=332 (above the fold)
         crop: site-index/shots/page006-r1.png
```

The paths above are from the original run. New screenshots use a unique prefix per run so a failed retry leaves saved crops intact. Old images can accumulate under `shots/`. Remove the entire index directory when you no longer need the results. Only visual evidence matching the current site's crawl timestamp is used. Run `look` again after each crawl or when upgrading an older index.

Labels come from comparing each block's image embedding with short descriptions ("a table of information", "a form with text fields", ...). A raw comparison favours a few generic descriptions, so each block takes the description it matches better than the site's blocks match it on average.

## On a GPU

Build with the CUDA natives and pass `--cuda` to each command. Linux x64 only; the CUDA 13 runtime and cuDNN 9 must be on the loader path, and GLiNER2 and EmbeddingGemma 2 on CUDA need `MALLOC_MMAP_THRESHOLD_=65536` in the environment the process starts with (the program warns if it is missing). `CUDA_VISIBLE_DEVICES` picks the GPU.

```sh
export MALLOC_MMAP_THRESHOLD_=65536
dotnet run -c Release -p:NativeRuntime=cuda -- crawl sample --cuda
dotnet run -c Release -p:NativeRuntime=cuda -- look --cuda
dotnet run -c Release -p:NativeRuntime=cuda -- ask "Can I go to the Harbour Branch on Saturday morning?" --cuda
```

Each command prints how long it took. On the sample site, on one machine: an Intel Core i7-5820K for the CPU column and a consumer NVIDIA GPU for the CUDA column:

| Step | CPU | CUDA |
| --- | --- | --- |
| `crawl` (18 pages) | 18.4 s | 17.0 s |
| `look` (60 regions) | 4.5 min | 41.8 s |
| `map` | 19.3 s | 12.5 s |
| `ask` | 20 to 23 s | 14 to 15 s |
| `find` | 13.8 s | 14.3 s |

The answers, block labels and `find` scores were the same on both. `look` is where the GPU matters in this table: it embeds one image per block. The other steps embed a handful of texts or generate one short answer, so most of their time is loading the models when the process starts, and `crawl` mostly waits between requests.

Each model load prints where its time went, and `ask -` reads questions from standard input so the models load once. Three questions in one process:

| Stage | CPU | CUDA |
| --- | --- | --- |
| Checking the files of e5 and Qwen3.5 (SHA-256 of 3.6 GB) | 9.4 s | 8.9 s |
| Creating the two models | 5.9 s | 4.5 s |
| Answer of 76 tokens (prompt included) | 10.5 s | 2.1 s |
| Answers of 10 to 12 tokens (prompt included) | 3.1 to 3.9 s | 0.3 to 0.4 s |

Once the models are loaded, the GPU answers four to ten times faster; a one-question `ask` mostly measures the load.

The same comparison for a whole `explore sample --look` session (crawl, look, map, three questions, two searches) in one process:

| | CPU | CUDA |
| --- | --- | --- |
| Whole session | 416 s | 71 s |
| `look` (60 regions) | 5.8 min | 0.5 min |
| Loading all four models (SHA-256 checks included) | 31 s | 29 s |
| Answers, after loading | 3.1 to 10.3 s | 0.3 to 2.0 s |
| `find`, after loading | 0.04 to 0.07 s | 0.02 to 0.03 s |

The CPU session ran while other work kept the CPU busy (load average up to 8), which is why its `look` took longer than the 4.5 minutes above.

Most of those 71 s were waiting, not computing, so `explore` now overlaps and skips work. The same session takes 26 s on CUDA (26.2 s and 26.6 s in two runs, with other work keeping the CPU at a load average near 5), with the same answers, sections, block labels and `find` scores:

- All models start loading at once on separate threads, while the crawl runs. The SHA-256 checks stay; they now run on several cores at the same time instead of one after another.
- `look` renders and screenshots the pages while EmbeddingGemma 2 is still loading, and waits for the model only when it starts embedding. Rendering waits for each page's load event instead of network idle, which waited at least 500 ms per page.
- Every selected block is captured. Byte-identical PNGs share one embedding within the run. Embedding uses batches of 8. The viewport screenshots are still saved, but no longer embedded, since nothing searched them.
- The crawler does not pause between requests to the bundled sample server, which runs inside the same process. Other sites still get 500 ms between requests unless `--delay` says otherwise. The SHA-256 check is the library's default and protects against a corrupted or altered cache. After `download` has verified the files once, `--verify size` checks only their sizes, which takes the check to zero on later runs (`ask` with three questions on CUDA: 16.7 s with SHA-256, 8.8 s with sizes only). Starling tests its CUDA profiles on an RTX 3090 only; the GPU used here is outside that contract.

## What it gets wrong

- Qwen3.5-0.8B is a small model. It sometimes lists every passage instead of answering, as in the Harbour Branch answer above, and it can be wrong; the sources are printed so you can check.
- The sections are clusters, not a site map. In the run above, Contact lands with the services pages and the home page with the events, because that is what their text is closest to.
- Block labels are right for menus, footers, tables, forms, banners and the map on the sample site, and wrong for cards: two of the three event cards were labelled as paragraphs and the third as a warning banner, and one card on the home page as a welcome banner. `ask` therefore acts only on structure (a block moved to the top, or marked `role="alert"`), never on a label alone.
- Images are embedded, not read: there is no OCR yet, so text that exists only inside an image is not in the index. EmbeddingGemma 2 appears to pick up some rendered text (the closure banner ranks first for "a notice that a branch is closed", though its colour alone could explain that), but it is not a transcript.
- `look` takes about 5 s per block on CPU. Repeated blocks (the same header and footer on every page) are embedded once; the sample site took 4.5 minutes. Use `--max-regions` to keep fewer blocks per page, or a GPU (below 1 minute on the sample site; see above).
- The crawler reads server-rendered HTML. Pages built entirely by JavaScript have no text for `crawl` and are skipped, so `look`, which visits the pages `crawl` kept, never sees them either.

## Crawling other sites

Crawl only sites you are allowed to. The crawler stays on the start URL's scheme, host and port, follows robots.txt (Allow, Disallow, wildcards and Crawl-delay for `*` or its own agent), waits between requests, and stops at `--max-pages`. The cap counts attempted page requests, including failed or empty pages. Robots exclusions and the robots file itself do not use a slot. A page has a 20-second deadline including its body. Recoverable network failures are logged and the crawl continues. Its user agent names this repository. Use the final URL. The HTTP crawler skips redirects, including for robots.txt (where it treats an unavailable file as no rules). The optional browser runs page scripts and can load third-party resources, so use it only with trusted pages. The bundled sample needs no third-party resources.

## Models and licences

| Model | Licence | Download |
| --- | --- | --- |
| multilingual-e5-small | MIT | about 0.5 GB |
| GLiNER2 base | Apache-2.0 | about 0.8 GB |
| Qwen3.5-0.8B (fp32) | Apache-2.0 | about 3 GB |
| EmbeddingGemma 2 (text and image, for `look` and `find`) | Apache-2.0, with the [Gemma Prohibited Use Policy](https://ai.google.dev/gemma/prohibited_use_policy) | about 2.9 GB |

Chromium is downloaded by Playwright's installer. The sample site is fictional; any resemblance to a real library is accidental.

## Model-free smoke

From this directory, with .NET 10 and localhost port 8787 free, run

```sh
dotnet restore ../tests/SiteReader.Smoke --locked-mode --source https://api.nuget.org/v3/index.json
dotnet run --project ../tests/SiteReader.Smoke -c Release --no-restore
```

Only AngleSharp 1.9.1 is required. This builds the same crawler, fixture server and JSON index types as SiteReader. It checks a two-page cap, restarts the server, checks all 18 public URLs exactly once and reads the hours table back from a temporary index with empty vectors and entities. Repeated links are normal. Repeated requests, off-site traffic and access to the staff area fail the test. CI also omits the hours page from the build output and expects failure. In-memory tests exercise recoverable failures, stalled reads, base URLs, robots groups, slash-sensitive links, mixed content and visual storage. Run `bash ../tests/SiteReader.Smoke/citation.sh` to check single-line and multiline citations.

After the Release build and text download, run `bash ../tests/SiteReader.Smoke/one-page.sh` for the one-page CPU map regression. This uses a separate temporary index.

## Replaying the hours check

On Linux x64 CPU from this directory with .NET 10 SDK, Bash, GNU timeout, awk, grep and a free localhost port 8787, choose one of these commands.

```sh
bash verify.sh text
bash verify.sh visual    # includes the text check
```

The script restores the published CPU packages in locked mode, builds Release and runs the CLI with a fresh temporary index. It prints the directory for inspection. Remove it after review. Set `SITEREADER_CACHE` to reuse a model cache. Downloads verify SHA-256 and each CLI command has a 30-minute limit. The script matches an answer citation to the numbered hours URL and rejects banner output before the visual pass. The visual run also checks the exact closure notice. Inspect the words of each answer separately because the model can paraphrase or misinterpret a cited passage.

If Chromium is missing, `look` exits 1 with `Executable doesn't exist`. The script reproduces this with an empty `PLAYWRIGHT_BROWSERS_PATH` before calling `download-visual` in the normal environment. Keep the same browser path across download and use. Linux also needs the shared libraries for Playwright Chromium. On a minimal image, use Playwright's Linux dependency instructions for the pinned version. During `look`, lines beginning with `look  /` trace rendering. After rendering, watch the distinct block count and batch progress, then the separate rendering, screenshot and embedding timings.

### Download inventory

Measured file bytes for the verified assets on Debian 13 x64. These totals exclude the NuGet packages, temporary files and browser.

| Model | Pinned revision | Bytes |
| --- | --- | ---: |
| multilingual-e5-small | `614241f622f53c4eeff9890bdc4f31cfecc418b3` | 487,351,240 |
| gliner2-base-v1 | `f9634218e53580c56edf0de97ca1a7d3f1c2354e` | 837,935,300 |
| Qwen3.5-0.8B fp32x | `2fc06364715b967f1860aea9cf38778875588b17` | 3,117,490,722 |
| EmbeddingGemma 2 | `914f7f89142e33e77833254d9c9b90c3cef7303b` | 2,872,083,362 |

Playwright 1.64.1 downloaded Chrome for Testing 156.0.8078.4 and its headless shell (revision 1248, 191.1 and 120 MiB) plus FFmpeg (2.2 MiB). See [the project](SiteReader.csproj) and [CPU lock](packages.lock.json) for all dependencies. The direct CPU pins are Starlings 0.5.0, AngleSharp 1.9.1, Microsoft.Playwright 1.64.1, Microsoft.ML.OnnxRuntime 1.30.0 and Microsoft.ML.OnnxRuntimeGenAI 0.17.1.

### Linux CPU replay

`bash verify.sh visual` passed on Debian 13 x64, SDK 10.0.405, runtime 10.0.16, four CPUs of quota and a 16 GiB memory limit. This is one run with a verified cache and a fresh index. The original empty-cache locked restore from NuGet.org took 27.72 s. Downloads are excluded from the following times.

| Step | Seconds | Observed result |
| --- | ---: | --- |
| crawl sample | 22.9 | 18 pages, 26 passages, 200 entity mentions |
| map | 39.6 | 4 sections |
| ask before look | 50.5 | Saturday hours, no banner |
| look | 386.0 | 60 regions, 26 distinct blocks |
| ask after look | 43.2 | Closure notice and a cited closure answer |
| find | 31.2 | Branches map first at 0.699, then two footers |

The regular hours are misleading in isolation. Both runs returned `[1] http://localhost:8787/visit/hours.html (cosine 0.841)`. The first answer lines and the visual notice matched the hours example above. The visual answer continued with extra information about holidays, access and the address. A correct citation alone cannot guarantee a useful answer.

The slowest operation was embedding the blocks (354.6 s), compared with 2.2 s for rendering and 5.1 s for 44 screenshots. A separate one-page probe with a 150-second limit timed out during visual processing. Use the progress output to distinguish this from a missing browser, which fails at launch.
