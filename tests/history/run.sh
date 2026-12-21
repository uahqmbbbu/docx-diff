#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
root=testdata/paper-history
out=${1:-report/history}
mkdir -p "$out"
export out root
export tool=${TOOL:-dist/linux-x64/docx-diff}
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="$PWD/.tools/bundle"
{
  awk -F '\t' 'NR>2{print prev,$1}NR>1{prev=$1}' "$root/versions.tsv"
  for pair in 33:35 02:78; do
    a=("$root/${pair%:*}"-*); b=("$root/${pair#*:}"-*)
    echo "${a##*/} ${b##*/}"
  done
} | awk '{print $0,"main"; print $0,"si"}' | xargs -P 5 -n3 bash -c '
  set -eu
  file=paper-draft.docx
  if [[ $3 == si ]]; then file=paper-si-draft.docx; fi
  dir="$out/${1:0:2}-${2:0:2}-$3"
  mkdir -p "$dir"
  rc=0
  extra=()
  if [[ $3 == main ]]; then extra=(--si "$root/$2/paper-si-draft.docx"); fi
  "$tool" "$root/$1/$file" "$root/$2/$file" "${extra[@]}" --out "$dir" > "$dir/log" 2>&1 || rc=$?
  echo "$rc" > "$dir/status"
  if ((rc>1)); then echo "$dir error"; cat "$dir/log"; exit 1; fi
  jq -e --argjson rc "$rc" "(.summary.total==(.changes|length)) and ((.summary.total>0)==(\$rc==1))" "$dir/diff.json" >/dev/null
' _
node tests/history/index.mjs "$out"
node tests/history/text.mjs "$out"
