#!/usr/bin/env bash
# Run after the locked Release build. Only the optional replay needs a model.
set -euo pipefail
cd "$(dirname "$0")"
case "${1:-smoke}" in
  smoke|replay) ;;
  *) echo "Usage: bash verify.sh [smoke|replay]" >&2; exit 2 ;;
esac
work=$(mktemp -d)
echo "Evidence in $work"
cmp tickets.tsv bin/Release/net10.0/tickets.tsv
echo '0f49311a32647f1656df9a74f0138394f7d1857cc10bc541d323e302bbaef6c3  tickets.tsv' | sha256sum --check

reject() {
  local code=0
  FEEDBACK_CACHE="$work/empty-cache" timeout 30s dotnet run -c Release --no-build -- evaluate "$work/$1" >"$work/$1.log" 2>&1 || code=$?
  if [[ $code != 1 ]]; then
    echo "$1 returned $code instead of 1" >&2
    exit 1
  fi
  grep -F "$2" "$work/$1.log"
}
: > "$work/empty"
printf 'test\tbad\ttext\n' > "$work/malformed"
printf 'train\tbilling\tduplicate\ntest\tdelivery\t DUPLICATE \n' > "$work/duplicate"
reject empty 'Provide training tickets'
reject malformed 'Row 1: expected split'
reject duplicate 'Row 2: expected split'
if [[ ${1:-smoke} == replay ]]; then
  for n in 1 2; do
    timeout 90s dotnet run -c Release --no-build -- evaluate | tee "$work/run$n.txt"
    grep -F 'Train 12, holdout 7, accuracy 7/7' "$work/run$n.txt"
    grep -F ' -> ' "$work/run$n.txt" > "$work/predictions$n.txt"
    test "$(wc -l < "$work/predictions$n.txt")" -eq 7
  done
  diff -u "$work/predictions1.txt" "$work/predictions2.txt"
fi
