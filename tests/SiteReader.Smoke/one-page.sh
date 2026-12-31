#!/usr/bin/env bash
# Opt-in after the Release build and text model download. Use only the bundled sample.
set -euo pipefail
cd "$(dirname "$0")/../../SiteReader"
work=$(mktemp -d)
echo "One-page evidence in $work"
args=(--index "$work")
if [[ -n ${SITEREADER_CACHE:-} ]]; then args+=(--cache "$SITEREADER_CACHE"); fi
run() {
  timeout -k 10s 5m dotnet bin/Release/net10.0/SiteReader.dll "$@" "${args[@]}"
}
run crawl sample --max-pages 1
run map | tee "$work/map.txt"
grep -F 'http://localhost:8787/: 1 pages in 1 sections' "$work/map.txt"
