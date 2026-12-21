#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
tool=${1:-dist/linux-x64/docx-diff}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/word/_rels" "$tmp/word/media"
unzip -qo examples/before.docx -d "$tmp"
cd "$tmp"
sed -i 's|</Types>|<Default Extension="png" ContentType="image/png"/><Override PartName="/word/commentsExtended.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.commentsExtended+xml"/></Types>|' '[Content_Types].xml'
sed -i 's|</Relationships>|<Relationship Id="img" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="media/plot.png"/><Relationship Id="ext" Type="http://schemas.microsoft.com/office/2011/relationships/commentsExtended" Target="commentsExtended.xml"/></Relationships>|' word/_rels/document.xml.rels
w=http://schemas.openxmlformats.org/wordprocessingml/2006/main
cat > word/commentsExtended.xml <<'XML'
<w15:commentsEx xmlns:w15="http://schemas.microsoft.com/office/word/2012/wordml"><w15:commentEx w15:paraId="00000011"/><w15:commentEx w15:paraId="00000022" w15:paraIdParent="00000011"/></w15:commentsEx>
XML
row(){
  echo '<w:tr>'
  for value in "$@"; do
    echo "<w:tc><w:p><w:r><w:t>$value</w:t></w:r></w:p></w:tc>"
  done
  echo '</w:tr>'
}
for version in old new; do
  if [[ $version == old ]]; then
    style=''; math='<m:f><m:num><m:r><m:t>x</m:t></m:r></m:num><m:den><m:r><m:t>2</m:t></m:r></m:den></m:f>'
    num=1; rec=123; reply=''; rev='<w:r><w:t>待确认</w:t></w:r>'
    png='iVBORw0KGgoAAAANSUhEUgAAAPAAAABoCAIAAABAAurrAAACBUlEQVR4nO3csY1UURQFwYmAgJGWCBD+GqSyaSEkDDIYa1ac25TU/n+6p+z/+PX7j5Tp8c9fIL0woJUKaKUCWqmAViqglQpopQJaqYBWKqCVCmilAlqpgFYqoJUKaKUCWqmAViqglQpopQJaqYBWKqCVCmilAlqpgNYn9u394+U9/yLQ+sSAViqglQpopQJaqYBWKqCVCui5A+nWXkADndoLaKBTewENdGovoIFO7QU00Km9gAY6tRfQQKf2Ahro1F5AA53aC2igU3sBnQK9dh+g5w50q7X7AD13oFut3QfouQPdau0+QM8d6FZr9wF67kC3WrsP0HMHutXafYCeO9Ct1u4D9NyBbrV2H6DnDnSrtfsAPXegW63dB+i5A91q7T5Azx3oVmv3AXruQM/78uPryyvdB+i5AwF96z1AAw000ECvvgdooIEGGujV9wAN9P8E2oGAvvUeoIFO7QU00Km9gAY6tRfQQKf2Ahro1F5AA53aC2igU3sBDXRqL6CBTu0FNNCpvYAGOrUX0ECn9gIa6NReQAOd2gtooFN7AQ10ai+ggU7tBTTQqb2ABjq1F9BAp/YCGujUXkADndoLaKBTewENdGovoIFO7QU00Km9gAY6tRfQQKf2Ahro1F5AA53aC2igU3s93r7/lDId+4O/9DyglQpopQJaqYBWKqCVCmil+gsV2+24eK/08QAAAABJRU5ErkJggg=='
  else
    style='<w:rPr><w:b/><w:i/><w:vertAlign w:val="subscript"/></w:rPr>'
    math='<m:sSup><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup>'
    num=2; rec=456
    reply='<w:comment w:id="1" w:author="王" w:date="2026-10-02T10:00:00Z"><w:p w14:paraId="00000022"><w:r><w:t>已核对</w:t></w:r></w:p></w:comment>'
    rev='<w:del w:id="4" w:author="陈" w:date="2026-10-02T12:00:00Z"><w:r><w:delText>待确认</w:delText></w:r></w:del><w:ins w:id="5" w:author="陈"><w:r><w:t>已确认</w:t></w:r></w:ins>'
    png='iVBORw0KGgoAAAANSUhEUgAAAPAAAABoCAIAAABAAurrAAACEklEQVR4nO3csWmcURBG0a3ABRvkCoRzB2pFbQmDA3XwHMzCzrscuPnOvu/E/+Pr7z8p0+PlF0hPDGilAlqpgFYqoJUKaKUCWqmAViqglQpopQJaqYAe9eP3z6f38j91dUCPAnpbQI8CeltAjwJ6W0CPAnpbQI8CeltAjwJ6W0CPAnpbQI8CeltAjwJ6W0CPAnpbQI8CeltAjwJ6W0CPAvrcrz+fT+/8i0CPAvoc0JcF9DmgLwvoc0BfFtDngL4soM8BfVlAnwP6soA+B/S6BzoH9La9gAY6tRfQQKf2Ahro1F5AA53aC2igU3sBDXRqL6CBTu0FNNCpvYAGOrUX0ECn9gI6BXrb+wC97oGAvuseoIEGGmigt94DNNBAAw301nuABhpooIHeeg/QQAMNNNBb7wEaaKCBBnrrPUADDTTQQG+9B2iggQYa6K33AA000EADvfUeoIEGGmigt97zH9AeCOi77gEa6NReQAOd2gtooFN7AQ10ai+ggU7tBTTQqb2ABjq1F9BAp/YCGujUXkADndoLaKBTewENdGovoIFO7QU00Km9gAY6tRfQQKf2Ahro1F5AA53aC2igU3sBDXRqL6CBTu0FNNCpvYAGOrUX0ECn9gIa6NReQAOd2gtooFN7AQ10ai+ggU7tBTTQqb2ABjq11+Pt/UPKdNkX/KVzQCsV0EoFtFIBrVRAKxXQSvUNOofj6YSAl+kAAAAASUVORK5CYII='
  fi
  echo "$png" | base64 -d > word/media/plot.png
  cat > word/comments.xml <<XML
<w:comments xmlns:w="$w" xmlns:w14="http://schemas.microsoft.com/office/word/2010/wordml">
<w:comment w:id="0" w:author="李"><w:p w14:paraId="00000011"><w:r><w:t>请核对</w:t></w:r></w:p></w:comment>$reply</w:comments>
XML
  cat > word/document.xml <<XML
<w:document xmlns:w="$w" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><w:body>
<w:p><w:r><w:t>H</w:t></w:r><w:r>$style<w:t>2</w:t></w:r><w:r><w:t>O</w:t></w:r></w:p>
<w:p><m:oMath>$math</m:oMath></w:p>
<w:p><w:r><w:fldChar w:fldCharType="begin"/></w:r><w:r><w:instrText> ADDIN ZOTERO_ITEM CSL_CITATION </w:instrText></w:r><w:r><w:instrText>{"citationItems":[{"id":42}]}</w:instrText></w:r><w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>[$num]</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r></w:p>
<w:p><w:fldSimple w:instr="ADDIN EN.CITE &lt;EndNote&gt;&lt;Cite&gt;&lt;RecNum&gt;$rec&lt;/RecNum&gt;&lt;/Cite&gt;&lt;/EndNote&gt;"><w:r><w:t>[9]</w:t></w:r></w:fldSimple></w:p>
<w:p><w:r><w:drawing><a:blip r:embed="img"/></w:drawing></w:r></w:p>
<w:tbl><w:tblPr/><w:tblGrid/>
XML
  if [[ $version == old ]]; then
    { row 项目 数值; row 甲 11; row 乙 22; } >> word/document.xml
  else
    { row 项目 单位 数值; row 甲 米 11; row 乙 米 22; } >> word/document.xml
  fi
  echo '</w:tbl><w:tbl><w:tblPr/><w:tblGrid/>' >> word/document.xml
  row A 1 >> word/document.xml
  if [[ $version == new ]]; then row B 2 >> word/document.xml; fi
  row C 3 >> word/document.xml
  cat >> word/document.xml <<XML
</w:tbl><w:p><w:commentRangeStart w:id="0"/><w:r><w:t>结果</w:t></w:r><w:commentRangeEnd w:id="0"/><w:r><w:commentReference w:id="0"/></w:r>$rev</w:p></w:body></w:document>
XML
  zip -qDr "$version.docx" word _rels docProps customXml '[Content_Types].xml'
done
cd - >/dev/null
run(){
  local rc=0
  "$tool" "$tmp/$1.docx" "$tmp/$2.docx" --out "$tmp/report" --json > "$tmp/result" || rc=$?
  test "$rc" = 1
  jq -c '.changes[]|[.category,.operation,.beforeAnchor,.afterAnchor,.afterInfo.table,.citationChange]' "$tmp/result"
}
run old new
grep -q "<mark><em><strong><sub>2</sub></strong></em></mark>" "$tmp/report/index.html"
if [[ ${2:-} == --example ]]; then
  mkdir -p examples/word
  cp "$tmp/report/"* examples/word/
  mkdir -p .tools/word-test
  cp "$tmp/"*.docx .tools/word-test/
fi
check(){ jq -e "any(.changes[];$1)" "$tmp/result" >/dev/null || { echo "$1"; exit 1; }; }
check '.afterInfo.formatting[0].text=="2" and .afterInfo.formatting[0].start==1'
check '.beforeInfo.equations[0]=="frac(x, 2)" and .afterInfo.equations[0]=="(x)^(2)"'
check '.citationChange=="reference" and .beforeText==.afterText'
check '.citationChange=="display"'
check '.afterInfo.table=="column" and (.afterAnchor|endswith("c[0002]"))'
check '.afterInfo.table=="row" and (.afterAnchor|endswith("r[0002]"))'
check '.afterInfo.comment.parentId=="0"'
check '.afterInfo.comment.quote=="结果"'
check '.afterInfo.table=="column" and (.cellChanges|length)==6'
check '.afterInfo.revisions[0].text=="待确认"'
grep -q '<mark>2</mark>' "$tmp/report/index.html"
test "$(grep -o 'data:image/png' "$tmp/report/index.html" | wc -l)" = 2
run new old
check '.beforeInfo.table=="column"'
check '.beforeInfo.table=="row"'
"$tool" "$tmp/new.docx" "$tmp/new.docx" --json | jq -e '.summary.total==0'
# Same visible glyphs, different matrix dimensions. Repeated text after collapsed spaces.
for name in horizontal vertical; do
  mid=""
  property=""
  if [[ $name == vertical ]]; then
    mid="</m:mr><m:mr>"
    property='<w:rPr><w:vertAlign w:val="superscript"/></w:rPr>'
  fi
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math"><w:body>
<w:p><m:oMath><m:m><m:mr><m:e><m:r><m:t>1</m:t></m:r></m:e>$mid<m:e><m:r><m:t>2</m:t></m:r></m:e></m:mr></m:m></m:oMath></w:p>
<w:p><w:r><w:t xml:space="preserve">2   </w:t></w:r><w:r>$property<w:t>2</w:t></w:r></w:p>
</w:body></w:document>
XML
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
run horizontal vertical
check '.beforeInfo.equations[0]=="matrix[[1, 2]]" and .afterInfo.equations[0]=="matrix[[1]; [2]]"'
check '.afterInfo.formatting[0].start==2 and .afterInfo.formatting[0].style=="上标"'
# Rewording moves the superscript. Only a changed superscript is a format change.
sup='<w:rPr><w:vertAlign w:val="superscript"/></w:rPr>'
for name in short long plain; do
  text='面积为 5 m'; property=$sup
  if [[ $name != short ]]; then text='测得面积约为 5 m'; fi
  if [[ $name == plain ]]; then property=''; fi
  echo "<w:document xmlns:w=\"$w\"><w:body><w:p><w:r><w:t>$text</w:t></w:r><w:r>$property<w:t>2</w:t></w:r></w:p></w:body></w:document>" > "$tmp/word/document.xml"
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
run short long
grep -q "m<sup>2</sup>" "$tmp/report/index.html"
jq -e '[.changes[].category]==["content"]' "$tmp/result" >/dev/null
run short plain
check '.category=="format"'
# Splitting out a space must not change the format. Moving emphasis between
# identical digits must be detected even if the surrounding sentence was edited.
for name in joined split first second revised; do
  a=$sup; b=''; suffix='。'
  case "$name" in
    joined) lead='<w:r><w:t>the area</w:t></w:r>' ;;
    split) lead='<w:r><w:t>the</w:t></w:r><w:r><w:t xml:space="preserve"> </w:t></w:r><w:r><w:t>area</w:t></w:r>' ;;
    *) lead='<w:r><w:t>面积</w:t></w:r>' ;;
  esac
  if [[ $name == second || $name == revised ]]; then a=''; b=$sup; fi
  if [[ $name == revised ]]; then suffix='，已核对。'; fi
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w"><w:body><w:p>$lead<w:r>$a<w:t>2</w:t></w:r><w:r><w:t>及</w:t></w:r><w:r>$b<w:t>2</w:t></w:r><w:r><w:t>$suffix</w:t></w:r></w:p></w:body></w:document>
XML
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
"$tool" "$tmp/joined.docx" "$tmp/split.docx" --json | jq -e '.summary.total==0'
run first second
jq -e '[.changes[].category]==["format"]' "$tmp/result"
run first revised
jq -e '[.changes[].category]==["content","format"]' "$tmp/result"
grep -q '第 5 位' "$tmp/report/index.html"
# Replacing text within an otherwise identical bold run isn't a style edit.
for name in apple peach; do
  echo "<w:document xmlns:w=\"$w\"><w:body><w:p><w:r><w:rPr><w:b/></w:rPr><w:t>$name</w:t></w:r></w:p></w:body></w:document>" > "$tmp/word/document.xml"
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
run apple peach
jq -e '[.changes[].category]==["content"]' "$tmp/result"

# Both ends and the middle change. Formatting can follow an occurrence, move
# to the other one, or shift because an extra unformatted occurrence was added.
repeat_case(){
  local name=$1 lead=$2 middle=$3 tail=$4 left=$5 right=$6
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w"><w:body><w:p>
<w:r><w:t>$lead</w:t></w:r><w:r>$left<w:t>2</w:t></w:r>
<w:r><w:t>$middle</w:t></w:r><w:r>$right<w:t>2</w:t></w:r>
<w:r><w:t>$tail</w:t></w:r>
</w:p></w:body></w:document>
XML
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
}
repeat_case initial '原始面积 A=' '，对照面积 B=' '。' "$sup" ''
repeat_case shifted '修订后面积 A=' '；重新测量面积 B=' '，取平均值。' "$sup" ''
repeat_case relocated '修订后面积 A=' '；重新测量面积 B=' '，取平均值。' '' "$sup"
repeat_case extra '共2组，修订后面积 A=' '；重新测量面积 B=' '，取平均值。' "$sup" ''
repeat_case extraMove '共2组，修订后面积 A=' '；重新测量面积 B=' '，取平均值。' '' "$sup"
repeat_case sameOffset '甲组=' '；B=' '，本轮结果详见表格。' '' "$sup"
for name in shifted extra; do
  run initial "$name"
  jq -e '[.changes[].category]==["content"]' "$tmp/result"
done
for name in relocated extraMove sameOffset; do
  run initial "$name"
  jq -e '[.changes[].category]==["content","format"]' "$tmp/result"
  grep -q 'A=<mark>2</mark>' "$tmp/report/index.html"
  grep -q 'B=<mark>2</mark>' "$tmp/report/index.html"
  if [[ ${2:-} == --example && $name == relocated ]]; then
    mkdir -p examples/repeated
    cp "$tmp/report/"* examples/repeated/
    cp "$tmp/initial.docx" "$tmp/relocated.docx" .tools/word-test/
  fi
  run "$name" initial
  jq -e '[.changes[].category]==["content","format"]' "$tmp/result"
done

# EndNote stores auxiliary data alongside the citation. Only the latter has a record ID.
for name in cited corrected broken; do
  rec=123
  if [[ $name == corrected ]]; then rec=456; fi
  if [[ $name == broken ]]; then rec=''; fi
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w"><w:body><w:p>
<w:r><w:fldChar w:fldCharType="begin"/></w:r>
<w:r><w:instrText> ADDIN  EN.CITE &lt;EndNote&gt;&lt;Cite&gt;&lt;RecNum&gt;$rec&lt;/RecNum&gt;&lt;/Cite&gt;&lt;/EndNote&gt;</w:instrText></w:r>
<w:r><w:fldChar w:fldCharType="begin"/></w:r><w:r><w:instrText> ADDIN EN.CITE.DATA </w:instrText></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r>
<w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>[3]</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r>
</w:p></w:body></w:document>
XML
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
run cited corrected
check '.citationChange=="reference" and (.afterInfo.citations|length)==1 and .afterInfo.citations[0].key=="RecNum=456"'
jq -e 'all(.warnings[];contains("文献域")|not)' "$tmp/result"
run cited broken
check '.citationChange=="unknown"'
jq -e 'any(.warnings[];contains("EndNote") and contains("body/p[0001]"))' "$tmp/result"

# Word highlights override run shading. Automatic text follows the background.
for name in colors recolored; do
  fill=112233; word=before
  if [[ $name == recolored ]]; then fill=EEF4FF; word=after; fi
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w"><w:body>
<w:p><w:r><w:rPr><w:color w:val="auto"/><w:shd w:val="clear" w:fill="$fill"/></w:rPr><w:t>底纹</w:t></w:r></w:p>
<w:p><w:r><w:t>比较 </w:t></w:r><w:r><w:rPr><w:b/><w:color w:val="A00022"/><w:highlight w:val="green"/><w:shd w:val="clear" w:fill="ABCDEF"/><w:vertAlign w:val="superscript"/></w:rPr><w:t>$word</w:t></w:r></w:p>
<w:p><w:r><w:rPr><w:color w:val="2030a0"/><w:highlight w:val="none"/></w:rPr><w:t>单色 $word</w:t></w:r></w:p>
</w:body></w:document>
XML
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
run colors recolored
check '.category=="format" and (.afterInfo.formatting[0].style | contains("底纹 EEF4FF"))'
html="$tmp/report/index.html"
grep -Fq "<mark><span class='ink' style='color:#FFFFFF;background-color:#112233'>底纹</span></mark>" "$html"
grep -Fq "<mark><span class='ink' style='color:#000000;background-color:#EEF4FF'>底纹</span></mark>" "$html"
grep -Fq "<del><span class='ink' style='color:#A00022;background-color:#00FF00'><strong><sup>before</sup></strong></span></del>" "$html"
grep -Fq "<ins><span class='ink' style='color:#A00022;background-color:#00FF00'><strong><sup>after</sup></strong></span></ins>" "$html"
grep -Fq "style='color:#2030a0'>after</span></ins>" "$html"

# Long EndNote fields store NUL-terminated UTF-8 XML in the opening marker.
for name in inline both auxiliary primary bad1 bad2; do
  rec=7; display=1-4; main=''; nested=''; inline=''
  if [[ $name == primary ]]; then rec=8; fi
  xml="<EndNote><Cite><RecNum>3</RecNum></Cite><Cite><RecNum>4</RecNum></Cite><Cite><RecNum>5</RecNum></Cite><Cite><RecNum>$rec</RecNum><Suffix>附</Suffix></Cite></EndNote>"
  data=$(printf '%s\0' "$xml" | base64)
  case "$name" in
    inline) inline=$(printf '%s' "$xml" | sed 's/</\&lt;/g;s/>/\&gt;/g'); display='[1–4]' ;;
    both) main=$data; nested=$data ;;
    primary) main=$data ;;
    auxiliary) nested=$data ;;
    bad1) main='!broken!' ;;
    bad2) main=$(printf '<EndNote>' | base64) ;;
  esac
  if [[ -n $main ]]; then main="<w:fldData>$main</w:fldData>"; fi
  if [[ -n $nested ]]; then
    nested="<w:r><w:fldChar w:fldCharType=\"begin\"><w:fldData>$nested</w:fldData></w:fldChar></w:r><w:r><w:instrText> ADDIN EN.CITE.DATA </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>"
  fi
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w"><w:body><w:p>
<w:r><w:fldChar w:fldCharType="begin">$main</w:fldChar></w:r>
<w:r><w:instrText> ADDIN EN.CITE $inline</w:instrText></w:r>$nested
<w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>$display</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r>
</w:p></w:body></w:document>
XML
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
for name in both auxiliary; do
  run inline "$name"
  check '.citationChange=="display" and (.afterInfo.citations|length)==1 and .afterInfo.citations[0].key=="RecNum=3 | RecNum=4 | RecNum=5 | RecNum=7 Suffix=附"'
  jq -e 'all(.warnings[];contains("文献域")|not)' "$tmp/result"
done
run both primary
check '.citationChange=="reference" and .beforeText==.afterText and (.afterInfo.citations[0].key|contains("RecNum=8"))'
run bad1 bad2
check '.citationChange=="unknown" and .beforeInfo.citations[0].key!=.afterInfo.citations[0].key'
jq -e 'any(.warnings[];contains("EndNote 有 1 个文献域未解析"))' "$tmp/result"

# A field result is tracked by marker position, even next to identical ordinary digits.
for name in citeOld citeNew citePlain citeBold citeMath citeLong; do
  header='See 49 and '
  number=53; second=54
  middle='<w:r><w:t> in xtb 6.7.1</w:t></w:r>'
  prop='<w:vertAlign w:val="superscript"/>'
  mathprop=$prop
  case "$name" in
    citeOld)
      number=49; second=50
      middle='<w:r><w:t> in </w:t></w:r><w:r><w:t>xtb</w:t></w:r><w:r><w:t> 6.7.1</w:t></w:r>' ;;
    citePlain) prop='' ;;
    citeBold) prop="$prop<w:b/>" ;;
    citeMath) mathprop='<w:vertAlign w:val="subscript"/>' ;;
    citeLong) number=107; second=103 ;;
  esac
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w"><w:body><w:p>
<w:r><w:t>$header</w:t></w:r>
<w:r><w:fldChar w:fldCharType="begin"/></w:r><w:r><w:instrText> ADDIN EN.CITE &lt;EndNote&gt;&lt;Cite&gt;&lt;RecNum&gt;42&lt;/RecNum&gt;&lt;/Cite&gt;&lt;/EndNote&gt;</w:instrText></w:r>
<w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:rPr>$prop</w:rPr><w:t>$number</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r>
$middle
<w:fldSimple w:instr="ADDIN EN.CITE &lt;EndNote&gt;&lt;Cite&gt;&lt;RecNum&gt;43&lt;/RecNum&gt;&lt;/Cite&gt;&lt;/EndNote&gt;"><w:r><w:rPr>$prop</w:rPr><w:t>${second:0:1}</w:t></w:r><w:r><w:rPr>$prop</w:rPr><w:t>${second:1}</w:t></w:r></w:fldSimple>
<w:r><w:t> and x</w:t></w:r><w:r><w:rPr>$mathprop</w:rPr><w:t>49</w:t></w:r>
</w:p></w:body></w:document>
XML
  (cd "$tmp" && cp old.docx "$name.docx" && zip -q "$name.docx" word/document.xml)
done
for name in citeNew citeLong; do
  run citeOld "$name"
  jq -e '.summary.content==1 and .summary.format==0 and .changes[0].citationChange=="display"' "$tmp/result"
  if grep -q '直接格式 · 上标' "$tmp/report/index.html"; then exit 1; fi
done
for name in citePlain citeBold citeMath; do
  run citeOld "$name"
  jq -e '.summary.content==1 and .summary.format==1' "$tmp/result"
done
