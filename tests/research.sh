#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
tool=${1:-dist/linux-x64/docx-diff}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
unzip -qo examples/before.docx -d "$tmp"
w=http://schemas.openxmlformats.org/wordprocessingml/2006/main
p(){ echo "<w:p><w:r><w:t>$1</w:t></w:r></w:p>"; }
mark(){ echo "<w:bookmarkStart w:id=\"$1\" w:name=\"$2\"/>"; }
end(){ echo "<w:bookmarkEnd w:id=\"$1\"/>"; }
cell(){ echo "<w:tc>$(p "$1")</w:tc>"; }
for name in old new si invalid; do
  {
    echo "<w:document xmlns:w=\"$w\"><w:body>"
    if [[ $name == si ]]; then
      p 'Table S1. Sample data'
      p 'Figure S1. Signal'
    elif [[ $name == invalid ]]; then
      p 'Figure 1. Signal'
      p 'Figure 3. Second signal'
      p 'Figure 3. Duplicate'
      p 'See Figure 2 and Table S2.'
      echo '<w:p><w:fldSimple w:instr=" REF lost "><w:r><w:t>2</w:t></w:r></w:fldSimple></w:p>'
    else
      if [[ $name == old ]]; then
        force='0.015 eV/Å'; temp='300 K'; power='10⁻⁵'; rate='9.50%'; unit='2 ns'
        mark 1 target
      else
        force='0.15 eV/Å'; temp='350 K'; power='10⁻⁶'; rate='9.55%'; unit='2 ps'
      fi
      p 'Label A'
      if [[ $name == old ]]; then end 1; else mark 23 target; fi
      p 'Label B'
      if [[ $name == new ]]; then end 23; fi
      echo '<w:p><w:hyperlink w:anchor="target"><w:r><w:t>See above</w:t></w:r></w:hyperlink></w:p>'
      p "Force $force at $temp for $unit."
      p "Tolerance $power."
      p 'See Table S1 and Figure S1.'
      p 'Table 1. Results'
      echo "<w:tbl><w:tr>$(cell Method)$(cell Score)</w:tr><w:tr>$(cell A)$(cell "$rate")</w:tr></w:tbl>"
    fi
    echo '</w:body></w:document>'
  } > "$tmp/word/document.xml"
  (cd "$tmp" && cp "$OLDPWD/examples/before.docx" "$name.docx" && zip -q "$name.docx" word/document.xml)
done
run(){
  local rc=0 expected=$1
  shift
  "$tool" "$@" >"$tmp/result" || rc=$?
  test "$rc" = "$expected"
}
run 1 "$tmp/old.docx" "$tmp/new.docx" --json --si "$tmp/si.docx" --out "$tmp/report"
jq -e '.referenceIssues==[] and .coverage.internalLinks==1 and .coverage.mentions==2 and
  (.tables|length)==2 and .tables[1].rows[1][1].text=="9.55%" and (.tables[1].rows[1][1].changes|length)==1 and
  any(.changes[]; .beforeBookmark.preview=="Label A" and .afterBookmark.preview=="Label B") and
  any(.changes[]; .numbers.before==["0.015 eV/Å","300 K","2 ns"] and .numbers.after==["0.15 eV/Å","350 K","2 ps"]) and
  any(.changes[]; .numbers.after==["10⁻⁶"])' "$tmp/result"
for token in 书签 数值 整表对照 '9.55%' 'Label B'; do grep -q "$token" "$tmp/report/index.html"; done
if [[ ${2:-} == --example ]]; then
  mkdir -p examples/research
  cp "$tmp/report/"* "$tmp/"*.docx examples/research/
fi
run 1 "$tmp/old.docx" "$tmp/new.docx" --numbers --json
jq -e '.summary.total==3 and all(.changes[];.numbers!=null)' "$tmp/result"
run 1 "$tmp/old.docx" "$tmp/new.docx" --bookmarks --json
jq -e '.summary.total==1 and .changes[0].beforeBookmark.name=="target"' "$tmp/result"
run 0 "$tmp/new.docx" --references --si "$tmp/si.docx" --json
jq -e '.coverage.uncheckedSI==0 and .referenceIssues==[]' "$tmp/result"
run 1 "$tmp/invalid.docx" --references --si "$tmp/si.docx" --json
jq -e '[.referenceIssues[].kind]|sort==["duplicateLabel","gap","missingBookmark","missingLabel","missingLabel"]' "$tmp/result"
echo OK
