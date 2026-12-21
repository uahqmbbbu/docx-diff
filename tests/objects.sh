#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
tool=${1:-dist/linux-x64/docx-diff}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
w=http://schemas.openxmlformats.org/wordprocessingml/2006/main
r=http://schemas.openxmlformats.org/officeDocument/2006/relationships
c=http://schemas.openxmlformats.org/drawingml/2006/chart
for n in 1 2; do
  unzip -qo examples/before.docx -d "$tmp"
  mkdir -p "$tmp/word/charts"
  sed -i 's|</Types>|<Override PartName="/word/charts/chart1.xml" ContentType="application/vnd.openxmlformats-officedocument.drawingml.chart+xml"/></Types>|' "$tmp/[Content_Types].xml"
  sed -i "s|</Relationships>|<Relationship Id=\"link\" Type=\"$r/hyperlink\" Target=\"https://example.org/$n\" TargetMode=\"External\"/><Relationship Id=\"plot\" Type=\"$r/chart\" Target=\"charts/chart1.xml\"/></Relationships>|" "$tmp/word/_rels/document.xml.rels"
  cat >"$tmp/word/numbering.xml" <<XML
<w:numbering xmlns:w="$w"><w:abstractNum w:abstractNumId="0"><w:lvl w:ilvl="0"><w:start w:val="$n"/><w:numFmt w:val="decimal"/><w:lvlText w:val="%1."/></w:lvl></w:abstractNum><w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num></w:numbering>
XML
  cat >"$tmp/word/charts/chart1.xml" <<XML
<c:chartSpace xmlns:c="$c"><c:chart><c:plotArea><c:barChart><c:ser><c:val><c:numLit><c:pt idx="0"><c:v>4$n</c:v></c:pt></c:numLit></c:val></c:ser></c:barChart></c:plotArea></c:chart></c:chartSpace>
XML
  cat >"$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w" xmlns:r="$r" xmlns:c="$c" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"><w:body>
<w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>Methods</w:t></w:r></w:p>
<w:p><w:fldSimple w:instr=" REF figure$n "><w:r><w:t>Fig. 1</w:t></w:r></w:fldSimple></w:p>
<w:p><w:hyperlink r:id="link"><w:r><w:t>Link</w:t></w:r></w:hyperlink></w:p>
<w:p><w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr></w:pPr><w:r><w:t>Step</w:t></w:r></w:p>
<w:p><w:pPr><w:outlineLvl w:val="0"/></w:pPr><w:r><w:t>Results</w:t></w:r></w:p>
<w:p><w:r><w:drawing><wp:inline><a:graphic><a:graphicData uri="$c"><c:chart r:id="plot"/></a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>
<w:tbl><w:tr><w:tc><w:tcPr><w:gridSpan w:val="$n"/></w:tcPr><w:p><w:r><w:t>Cell</w:t></w:r></w:p></w:tc></w:tr></w:tbl>
</w:body></w:document>
XML
  (cd "$tmp" && zip -qr "$n.docx" '[Content_Types].xml' _rels word docProps customXml)
done
compare(){
  local expected=$1 rc=0
  shift
  "$tool" "$tmp/1.docx" "$tmp/2.docx" "$@" >"$tmp/output" || rc=$?
  test "$rc" = "$expected"
}
compare 1 --json --out "$tmp/report"
jq -e '.summary.total==5 and all(.changes[];.beforeText==.afterText) and
  any(.changes[];.afterInfo.references[0].key=="figure2") and
  any(.changes[];.afterInfo.references[0].key=="https://example.org/2") and
  any(.changes[];(.afterInfo.numbering//"")|contains("起始 2")) and
  any(.changes[];(.afterInfo.charts[0].data//"")|contains("42")) and
  any(.changes[];.afterInfo.cellMerge=="跨列 2")' "$tmp/output"
for label in 图表 交叉引用 链接 编号 跨列 figure2 'example.org/2' '<ins>42</ins>'; do
  grep -q "$label" "$tmp/report/index.html"
done
if [[ ${2:-} == --example ]]; then
  mkdir -p examples/objects
  cp "$tmp/report/"* "$tmp/"*.docx examples/objects/
fi
compare 1 --json --section methods --context 1 --out "$tmp/selected"
jq -e '.summary.total==3 and .changes[0].beforeContext.previous==["Methods"] and
  .changes[0].afterContext.next==["Link"] and .changes[0].afterContext.headings==["Methods"]' "$tmp/output"
grep -q '段落上下文' "$tmp/selected/index.html"
grep -q '已筛选' "$tmp/selected/index.html"
compare 1 --unified --section Results --ignore-layout
grep -q '^- .*41' "$tmp/output"
grep -q '^+ .*42' "$tmp/output"
! grep -q 'figure2' "$tmp/output"
compare 1 --markdown --only content --ignore-format
grep -q '^## chg-0001' "$tmp/output"
grep -q 'figure2' "$tmp/output"
compare 1 --stat --check --json --only layout
jq -e '.summary.total==1 and .summary.layout==1 and (.warnings|length)>0 and (has("changes")|not)' "$tmp/output"
compare 0 --only media --json
jq -e '.summary.total==0 and .changes==[]' "$tmp/output"
compare 2 --section non-existent 2>"$tmp/error"
compare 2 --context -1 2>"$tmp/error"
compare 2 --only typo 2>"$tmp/error"
compare 2 --markdown --json 2>"$tmp/error"
"$tool" "$tmp/1.docx" "$tmp/1.docx" --check > "$tmp/check"
grep -q 'External relationships' "$tmp/check"
# The chart cache is identical. First only the relationship ID changes,
# then only the embedded package changes.
mkdir -p "$tmp/word/charts/_rels" "$tmp/word/embeddings"
sed -i 's|</Types>|<Default Extension="xlsx" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"/></Types>|' "$tmp/[Content_Types].xml"
cp "$tmp/word/charts/chart1.xml" "$tmp/plot"
for n in 1 2 3; do
  sed "s|</c:chartSpace>|<c:externalData xmlns:r=\"$r\" r:id=\"data$n\"/></c:chartSpace>|" "$tmp/plot" > "$tmp/word/charts/chart1.xml"
  cat > "$tmp/word/charts/_rels/chart1.xml.rels" <<XML
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="data$n" Type="$r/package" Target="../embeddings/data.xlsx"/></Relationships>
XML
  if [[ $n != 2 ]]; then
    echo "<workbook><value>$n</value></workbook>" > "$tmp/workbook.xml"
    (cd "$tmp" && zip -q word/embeddings/data.xlsx workbook.xml)
  fi
  (cd "$tmp" && zip -qr "book$n.docx" '[Content_Types].xml' _rels word docProps customXml)
done
"$tool" "$tmp/book1.docx" "$tmp/book2.docx" --json > "$tmp/check"
jq -e '.summary.total==0' "$tmp/check"
rc=0
"$tool" "$tmp/book2.docx" "$tmp/book3.docx" --json > "$tmp/check" || rc=$?
test "$rc" = 1
jq -e '.summary.total==1 and (.changes[0] | .beforeInfo.charts[0].workbookHash!=.afterInfo.charts[0].workbookHash)' "$tmp/check"
echo OK
