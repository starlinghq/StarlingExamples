#!/usr/bin/env bash
# Linux CPU acceptance. Use a fresh index so prior visual results cannot leak into text retrieval.
set -euo pipefail
cd "$(dirname "$0")"
case "${1:-text}" in
  text|visual) ;;
  *) echo "Usage: bash verify.sh [text|visual]" >&2; exit 2 ;;
esac
work=$(mktemp -d)
echo "Index and evidence in $work"
args=(--index "$work")
if [[ -n ${SITEREADER_CACHE:-} ]]; then args+=(--cache "$SITEREADER_CACHE"); fi
run() {
  echo "Running $1" >&2
  timeout -k 10s 30m dotnet bin/Release/net10.0/SiteReader.dll "$@" "${args[@]}"
}
hours=http://localhost:8787/visit/hours.html
question='Can I go to the Harbour Branch on Saturday morning?'
ask() {
  run ask "$question" | tee "$work/$1.txt"
  # A retrieved URL alone does not show that the answer cited it.
  awk -v url="$hours" '
    $2 == url && $1 ~ /^\[[1-4]\]$/ { refs[$1]=1 }
    /^Answer: / { for (ref in refs) if (index($0, ref)) cited=1 }
    END { exit !cited }
  ' "$work/$1.txt" || { echo "No citation to $hours in $1 answer" >&2; exit 1; }
}
dotnet restore --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build -c Release --no-restore
run download
run crawl sample --max-pages 18
run map
ask text
if grep -q '^Banner at the top of ' "$work/text.txt"; then exit 1; fi
if [[ ${1:-text} == visual ]]; then
  if PLAYWRIGHT_BROWSERS_PATH="$work/empty" run look >"$work/missing.log" 2>&1; then
    echo 'Expected missing Chromium to fail' >&2
    exit 1
  fi
  grep -F "Executable doesn't exist" "$work/missing.log"
  run download-visual
  run look
  ask visual
  grep -Fx "Banner at the top of $hours: Harbour Branch closed for roof repairs until 30 November. Reserved items can be collected from the Central Library." "$work/visual.txt"
  run find "a map of the library branches"
fi
