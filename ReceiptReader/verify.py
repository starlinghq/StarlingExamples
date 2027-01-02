"""Check the built CLI. Only --replay opens the pinned model cache."""
import argparse
import hashlib
import json
import subprocess
import tempfile
from pathlib import Path

root = Path(__file__).resolve().parent
fixtures = root / "fixtures"
binary = root / "bin/Release/net10.0/ReceiptReader.dll"


def check(ok, detail):
    if not ok:
        raise ValueError(detail)


def run(*args, lines=None, code=0):
    result = subprocess.run(["dotnet", str(binary), *args], cwd=root,
                            input=json.dumps(lines), text=True, capture_output=True, timeout=120)
    check(result.returncode == code, f"{args}: exit {result.returncode} {result.stderr}")
    return json.loads(result.stdout) if code == 0 else result.stderr


def line(text, score=1):
    return {"text": text, "confidence": score, "detectionScore": 1}


def span(text, field):
    # .NET ranges are half-open UTF-16 code unit offsets.
    start, end = field["start"], field["end"]
    raw = text.encode("utf-16-le")
    check(0 <= start < end <= len(raw) // 2, field)
    check(raw[2 * start:2 * end].decode("utf-16-le") == field["value"], field)


def validate(lines, fields):
    for field in [fields["shop"], fields["date"], *fields["items"], fields["total"]]:
        if field["value"] is None:
            check(field["reason"] and field["start"] is None and field["end"] is None, field)
        else:
            check(field["reason"] is None and 0 <= field["line"] < len(lines), field)
            span(lines[field["line"]]["text"], field)
    return {key: [item["value"] for item in value] if key == "items" else value["value"]
            for key, value in fields.items()}


def smoke(expected):
    for entry in (fixtures / "SHA256SUMS").read_text().splitlines():
        digest, name = entry.split()
        for path in (fixtures / name, binary.parent / "fixtures" / name):
            check(hashlib.sha256(path.read_bytes()).hexdigest() == digest, path)
    graph = json.loads((root / "packages.lock.json").read_text())["dependencies"]["net10.0"]
    versions = {name: entry["resolved"] for name, entry in graph.items() if name.startswith("Starlings.")}
    required = {f"Starlings.{name}": "0.6.0" for name in
                ["Models.PaddleOcr", "Models.Gliner2", "Runtime.Onnx", "Acquisition", "Models.Abstractions"]}
    required["Starlings.Tokenizers"] = "0.3.6"
    check(versions == required and graph["Microsoft.ML.OnnxRuntime"]["resolved"] == "1.30.0", versions)
    for name, truth in expected.items():
        lines = [line(t) for t in (fixtures / f"{name}.txt").read_text().splitlines()]
        fields = run("parse", lines=lines)
        check(validate(lines, fields) == truth, fields)
    for key, inputs, reason in [
        ("date", [line("DATE: 2026-02-30")], "invalid format"),
        ("total", [line("TOTAL: 7.70", 0.3)], "low recognition confidence"),
        ("total", [line("TOTAL: 7.70"), line("TOTAL: 7.71")], "duplicate label"),
        ("total", [line("SUBTOTAL: 7.70")], "label absent"),
        ("shop", [line("SHOP: MOSS"), line("COMET")], "possible continuation on next line"),
        ("total", [], "label absent"),
    ]:
        fields = run("parse", lines=inputs)
        validate(inputs, fields)
        check(fields[key]["reason"] == reason, fields)
    bad = run("parse", lines=[line("ITEM: S0AP 1.25")])["items"][0]
    check(bad["reason"] == "invalid format" and bad["value"] is None, bad)
    for malformed in [[None], [{}], [line("x", -1)], [line("x", "NaN")]]:
        check("error:" in run("parse", lines=malformed, code=1), malformed)
    check("Usage:" in run("read", "../other", code=2), "unknown fixture accepted")
    print("PASS: locked graph, fixture hashes, transcripts, spans and input failures")


def replay(expected):
    evidence = Path(tempfile.mkdtemp(prefix="receipt-reader-"))
    print(f"Replay evidence in {evidence}")
    for name, truth in expected.items():
        result = run("read", name)
        (evidence / f"{name}.json").write_text(json.dumps(result, indent=2) + "\n")
        lines, fields = result["lines"], result["fields"]
        check(result["fixture"] == name and result["text"] == "\n".join(row["text"] for row in lines), name)
        check(run("parse", lines=lines) == fields, "offline parser disagrees with live result")
        for proposal in result["proposals"]:
            span(result["text"], proposal)
        check(result["proposals"], "no GLiNER2 proposals")
        values = validate(lines, fields)
        print(name, "OCR:", repr(result["text"]), "parsed:", values)
        if name == "missing":
            # Permit abstention on the observed split shop and digit substitution only.
            check(values["shop"] in (None, truth["shop"]) and values["items"][0] in (None, truth["items"][0]), values)
            check(values["items"][1:] == truth["items"][1:] and values["date"] == truth["date"], values)
            check(values["total"] is None and fields["total"]["reason"] == "label absent", values)
        else:
            check(values == truth, values)
    print("PASS: all three images, OCR evidence, entity spans and structured output")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--replay", action="store_true")
    args = parser.parse_args()
    gold = json.loads((fixtures / "expected.json").read_text())
    check(set(gold) == {"normal", "rotated", "missing"}, "fixture set changed")
    smoke(gold)
    if args.replay:
        replay(gold)
