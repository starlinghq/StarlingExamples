#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../../SiteReader"
url=http://localhost:8787/visit/hours.html
check() {
  printf '[1] %s (cosine 0.841)\nAnswer: %b\n' "$url" "$1" | awk -v url="$url" -f citation.awk
}
check 'Hours [1]'
check 'Hours\nSource: [1]'
if check 'Hours [2]' || check 'No source' || check 'Hours [11]'; then
  echo 'Accepted an uncited answer' >&2
  exit 1
fi
