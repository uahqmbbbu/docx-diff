#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="$PWD/.tools/bundle"
tool=dist/linux-x64/docx-diff
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
old=examples/before.docx
new=examples/after.docx
"$tool" "$old" "$old" --json > "$tmp/same"
jq -e '.summary.total==0' "$tmp/same"
code=0
"$tool" "$old" "$new" --json --out "$tmp" > "$tmp/stdout" || code=$?
test "$code" = 1
cmp "$tmp/stdout" "$tmp/diff.json"
jq -e '.summary.total==5 and any(.changes[]; .afterAnchor=="comment[0001]/p[0001]" and .afterText=="已确认")' "$tmp/diff.json"
grep -q '<ins>五</ins>' "$tmp/index.html"
grep -q '<del>stable</del>' "$tmp/index.html"
grep -q 'data-view="unified"' "$tmp/index.html"
grep -q 'aria-label="原稿">-</b>' "$tmp/index.html"
grep -q 'aria-label="改稿">+</b>' "$tmp/index.html"
code=0
"$tool" "$old" "$tmp/missing.docx" --json 2>"$tmp/error" || code=$?
test "$code" = 2
echo 'OK'
