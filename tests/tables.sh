#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
tool=${1:-dist/linux-x64/docx-diff}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
unzip -qo examples/before.docx -d "$tmp"
doc(){
  local name=$1 row text span
  shift
  {
    echo '<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:tbl>'
    for row in "$@"; do
      echo '<w:tr>'
      for text in $row; do
        span=''
        if [[ $text == +* ]]; then span='<w:tcPr><w:gridSpan w:val="2"/></w:tcPr>'; fi
        echo "<w:tc>$span<w:p><w:r><w:t>${text#+}</w:t></w:r></w:p></w:tc>"
      done
      echo '</w:tr>'
    done
    echo '</w:tbl></w:body></w:document>'
  } > "$tmp/word/document.xml"
  (cd "$tmp" && cp "$OLDPWD/examples/before.docx" "$name.docx" && zip -q "$name.docx" word/document.xml)
}
compare(){
  local rc=0
  "$tool" "$tmp/$1.docx" "$tmp/$2.docx" --json --out "$tmp/$1-$2" > "$tmp/result" || rc=$?
  test "$rc" = 1
  jq -e "$3" "$tmp/result" >/dev/null || { jq -c '.changes[]|[.operation,.beforeAnchor,.afterAnchor,.afterText]' "$tmp/result"; exit 1; }
}
# Table 1: distinct surrogate data, with seven unchanged values in the renamed column.
a=('System Atoms Charge MLP/AMOEBA AMOEBA')
b=('System Atoms Charge MACE-NA/AMOEBA MACE-OFF24 AMOEBA')
for i in {1..7}; do
  a+=("sys$i 10$i -$i 0.$i 1.$i")
  b+=("sys$i 10$i -$i 0.$i 9.$i 1.$i")
done
doc old "${a[@]}"
doc new "${b[@]}"
compare old new '(.changes|length)==2 and
  (.changes[0]|.beforeText=="MLP/AMOEBA" and .afterText=="MACE-NA/AMOEBA" and .beforeAnchor==.afterAnchor) and
  (.changes[1]|.afterInfo.table=="column" and (.cellChanges|length)==16 and
  (.afterText|split("\n")|length)==8 and all(.cellChanges[];.afterAnchor|contains("/c[0005]")))'
html="$tmp/old-new/index.html"
test "$(grep -o '<article id=' "$html"|wc -l)" = 2
test "$(grep -o "class='gap'" "$html"|wc -l)" = 8
grep -q '<del>MLP</del>/AMOEBA' "$html"
compare new old 'any(.changes[];.beforeInfo.table=="column" and .operation=="delete")'
doc base 'A B C' 'a b c' '1 2 3'
doc first 'X A B C' 'x a b c' '0 1 2 3'
compare base first '(.changes|length)==1 and (.changes[0].afterAnchor|endswith("c[0001]"))'
doc cols 'C A B' 'c a b' '3 1 2'
compare base cols '(.changes|length)==1 and .changes[0].operation=="move" and .changes[0].afterInfo.table=="column"'
doc rows 'A B C' '1 2 3' 'a b c'
compare base rows '(.changes|length)==1 and .changes[0].operation=="move" and .changes[0].afterInfo.table=="row"'
doc sameA "X Y" "0 0" "1 1"
doc sameB "Y X" "0 0" "1 1"
compare sameA sameB '(.changes|length)==1 and .changes[0].operation=="move" and .changes[0].afterInfo.table=="column"'
doc merged '+AB C' 'a b c'
doc edited '+AB C' 'a b d'
compare merged edited '(.changes|length)==1 and .changes[0].afterText=="d" and .tables[0].rows[0][0].merge=="跨列 2"'
echo 'Table comparisons passed'
