#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
tool=${1:-dist/linux-x64/docx-diff}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
unzip -qo examples/before.docx -d "$tmp"
w=http://schemas.openxmlformats.org/wordprocessingml/2006/main
cat >"$tmp/word/numbering.xml" <<XML
<w:numbering xmlns:w="$w"><w:abstractNum w:abstractNumId="0"><w:nsid w:val="72B2C31A"/><w:multiLevelType w:val="multilevel"/>
<w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="upperRoman"/><w:lvlText w:val="%1."/></w:lvl>
<w:lvl w:ilvl="1"><w:start w:val="1"/><w:numFmt w:val="lowerLetter"/><w:pStyle w:val="Sub"/><w:lvlText w:val="%1.%2)"/></w:lvl>
<w:lvl w:ilvl="2"><w:start w:val="1"/><w:numFmt w:val="decimalZero"/><w:lvlRestart w:val="0"/><w:lvlText w:val="%3"/></w:lvl>
<w:lvl w:ilvl="3"><w:start w:val="1"/><w:numFmt w:val="decimal"/><w:lvlRestart w:val="1"/><w:isLgl/><w:lvlText w:val="%1.%2.%4"/></w:lvl>
</w:abstractNum>
<w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num>
<w:num w:numId="2"><w:abstractNumId w:val="0"/><w:lvlOverride w:ilvl="0"><w:startOverride w:val="5"/></w:lvlOverride></w:num>
</w:numbering>
XML
cat >"$tmp/word/styles.xml" <<XML
<w:styles xmlns:w="$w"><w:style w:type="paragraph" w:styleId="Heading1"><w:name w:val="heading 1"/><w:pPr><w:outlineLvl w:val="0"/></w:pPr></w:style><w:style w:type="paragraph" w:styleId="Sub"><w:name w:val="Sub"/><w:pPr><w:numPr><w:ilvl w:val="1"/><w:numId w:val="1"/></w:numPr></w:pPr></w:style></w:styles>
XML
item(){
  echo "<w:p><w:pPr><w:numPr><w:ilvl w:val=\"$2\"/><w:numId w:val=\"$1\"/></w:numPr></w:pPr><w:r><w:t>$3</w:t></w:r></w:p>"
}
caption(){
  echo "<w:p><w:r><w:t>$1</w:t></w:r><w:fldSimple w:instr=\"SEQ $2\"><w:r><w:t>1</w:t></w:r></w:fldSimple></w:p>"
}
for version in empty old new; do
  {
    echo "<w:document xmlns:w=\"$w\"><w:body>"
    if [[ $version != empty ]]; then
      item 1 0 Introduction
      item 1 1 Alpha
      item 1 2 First
      item 1 3 Legal
      if [[ $version == new ]]; then item 1 1 Extra; fi
      echo '<w:p><w:pPr><w:pStyle w:val="Sub"/></w:pPr><w:r><w:t>Beta</w:t></w:r></w:p>'
      item 1 3 Again
      item 2 0 Override
      item 1 0 Methods
      item 1 1 Restart
      item 1 2 Continue
      item 1 3 Reset
      caption FigureA 'Figure \* ARABIC'
      if [[ $version == new ]]; then caption ExtraFigure Figure; fi
      caption FigureB 'Figure \* ARABIC'
      caption FigureC 'Figure \c'
      caption TableA 'Table \r 8'
      caption TableB Table
      echo '<w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>Results</w:t></w:r></w:p>'
      caption FigureD 'Figure \s 1'
    fi
    echo '</w:body></w:document>'
  } > "$tmp/word/document.xml"
  (cd "$tmp" && cp "$OLDPWD/examples/before.docx" "$version.docx" && zip -q "$version.docx" word/document.xml word/styles.xml word/numbering.xml)
done
compare(){
  local rc=0
  "$tool" "$tmp/$1.docx" "$tmp/$2.docx" --json --out "$tmp/report" >"$tmp/result" || rc=$?
  test "$rc" = 1
}
compare empty old
jq -e '[.changes[].afterInfo.numberLabel|select(.)]==["I.","I.a)","01","1.1.1","I.b)","1.2.2","V.","VI.","VI.a)","02","6.1.1"] and
  [.changes[].afterInfo.references[]?.computed]==["1","2","2","8","9","1"]' "$tmp/result"
compare empty new
jq -e '[.changes[].afterInfo.numberLabel|select(.)]==["I.","I.a)","01","1.1.1","I.b)","I.c)","1.3.2","V.","VI.","VI.a)","02","6.1.1"] and
  [.changes[].afterInfo.references[]?.computed]==["1","2","3","3","8","9","1"]' "$tmp/result"
compare old new
jq -e 'any(.changes[];.beforeText=="Beta" and .beforeInfo.numberLabel=="I.b)" and .afterInfo.numberLabel=="I.c)") and
  any(.changes[];.beforeText=="FigureB1" and .beforeInfo.references[0].computed=="2" and .afterInfo.references[0].computed=="3") and
  all(.changes[];.beforeText!="Override" and .beforeText!="Restart" and .beforeText!="FigureD1")' "$tmp/result"
grep -q '推算序号 I.c)' "$tmp/report/index.html"
if [[ ${2:-} == --example ]]; then
  mkdir -p examples/numbering
  cp "$tmp/report/"* "$tmp/"{old,new}.docx examples/numbering/
fi
compare new old
jq -e 'any(.changes[];.afterText=="Beta" and .afterInfo.numberLabel=="I.b)")' "$tmp/result"
echo OK
