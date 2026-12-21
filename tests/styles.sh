#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
tool=${1:-dist/linux-x64/docx-diff}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
unzip -qo examples/before.docx -d "$tmp"
w=http://schemas.openxmlformats.org/wordprocessingml/2006/main
for version in original aliases changed direct mixed; do
  family=宋体; latin=黑体; ansi=微软雅黑; cs=楷体; run=仿宋; size=22; spacing=""
  if [[ $version != original ]]; then
    family=SimSun; latin=SimHei; ansi='Microsoft YaHei'; cs=KaiTi; run=FangSong
  fi
  if [[ $version == changed ]]; then family=SimHei; size=24; fi
  if [[ $version == mixed ]]; then size=24; spacing='<w:spacing w:line="360" w:lineRule="auto"/>'; fi
  if [[ $version == direct ]]; then run=FangSong_GB2312; fi
  cat > "$tmp/word/styles.xml" <<XML
<w:styles xmlns:w="$w">
<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="$latin"/></w:rPr></w:rPrDefault></w:docDefaults>
<w:style w:type="paragraph" w:styleId="Base"><w:rPr><w:rFonts w:eastAsia="$family" w:hAnsi="$ansi"/><w:sz w:val="$size"/></w:rPr></w:style>
<w:style w:type="paragraph" w:styleId="A"><w:basedOn w:val="Base"/></w:style>
<w:style w:type="paragraph" w:styleId="B"><w:basedOn w:val="A"/></w:style>
<w:style w:type="character" w:styleId="C"><w:rPr><w:rFonts w:cs="$cs"/></w:rPr></w:style>
</w:styles>
XML
  {
    echo "<w:document xmlns:w=\"$w\"><w:body>"
    for id in A B; do
      echo "<w:p><w:pPr><w:pStyle w:val=\"$id\"/>$spacing</w:pPr><w:r><w:rPr><w:rStyle w:val=\"C\"/><w:rFonts w:eastAsia=\"$run\" w:ascii=\"$latin\" w:hAnsi=\"$ansi\" w:cs=\"$cs\"/></w:rPr><w:t>段落 $id</w:t></w:r></w:p>"
    done
    echo '</w:body></w:document>'
  } > "$tmp/word/document.xml"
  (cd "$tmp" && cp "$OLDPWD/examples/before.docx" "$version.docx" && zip -q "$version.docx" word/document.xml word/styles.xml)
done
"$tool" "$tmp/original.docx" "$tmp/aliases.docx" --json | jq -e '.summary.total==0'
for version in changed direct mixed; do
  rc=0
  "$tool" "$tmp/original.docx" "$tmp/$version.docx" --out "$tmp/report" --json > "$tmp/result" || rc=$?
  test "$rc" = 1
  jq -e '.summary.format==2 and .summary.total==2' "$tmp/result"
  html="$tmp/report/index.html"
  if [[ $version == changed ]]; then
    jq -e 'all(.changes[]; (.styleChanges|length)==2 and any(.styleChanges[];.source=="继承样式 Base" and .property=="中文字体" and .before=="宋体" and .after=="SimHei"))' "$tmp/result"
    grep -q '字号　11 pt → 12 pt' "$html"
    grep -q '全部 2 处位置与原文' "$html"
    test "$(grep -o '<article id=' "$html" | wc -l)" = 1
    if grep -q '直接格式 · 中文字体' "$html"; then exit 1; fi
  elif [[ $version == mixed ]]; then
    jq -e 'all(.changes[]; any(.styleChanges[];.source=="直接格式" and .property=="行距" and .after=="1.5 倍") and any(.styleChanges[];.source=="继承样式 Base" and .property=="字号"))' "$tmp/result"
    grep -q '重复格式变化' "$html"
  else
    grep -q '直接格式 · 中文字体 仿宋' "$html"
    grep -q '中文字体 FangSong_GB2312' "$html"
  fi
done

# Direct line spacing overrides the style. An independent change must survive.
for version in base inherited real exact bold gap unknown; do
  line=240; rule=auto; direct='w:after="0"'; bold=''
  case "$version" in
    base) line=360; direct='w:line="240" w:lineRule="auto" w:after="0"' ;;
    real) line=360 ;;
    exact) rule=exact ;;
    bold) bold='<w:rPr><w:b/></w:rPr>' ;;
    gap) direct='' ;;
    unknown) line=invalid ;;
  esac
  cat > "$tmp/word/styles.xml" <<XML
<w:styles xmlns:w="$w">
<w:docDefaults><w:pPrDefault><w:pPr><w:spacing w:after="200"/></w:pPr></w:pPrDefault></w:docDefaults>
<w:style w:type="paragraph" w:styleId="Base"><w:pPr><w:spacing w:line="$line" w:lineRule="$rule"/></w:pPr></w:style>
<w:style w:type="paragraph" w:styleId="Ref"><w:basedOn w:val="Base"/></w:style>
</w:styles>
XML
  cat > "$tmp/word/document.xml" <<XML
<w:document xmlns:w="$w"><w:body>
<w:p><w:pPr><w:pStyle w:val="Ref"/><w:spacing $direct/></w:pPr><w:r>$bold<w:t>Reference A</w:t></w:r></w:p>
<w:p><w:pPr><w:pStyle w:val="Ref"/><w:spacing $direct/></w:pPr><w:r>$bold<w:t>Reference B</w:t></w:r></w:p>
</w:body></w:document>
XML
  (cd "$tmp" && cp "$OLDPWD/examples/before.docx" "$version.docx" && zip -q "$version.docx" word/document.xml word/styles.xml)
done
"$tool" "$tmp/base.docx" "$tmp/inherited.docx" --out "$tmp/report" --json > "$tmp/result"
jq -e '.summary.total==0 and (.styleOrigins|length)==2 and all(.styleOrigins[];.property=="行距" and .effective=="1 倍")' "$tmp/result"
grep -q '行距　1 倍 → 1 倍 · 2 处' "$tmp/report/index.html"
"$tool" "$tmp/base.docx" "$tmp/inherited.docx" --ignore-format --json | jq -e '.styleOrigins==null'
for version in real exact bold gap unknown; do
  rc=0
  "$tool" "$tmp/base.docx" "$tmp/$version.docx" --json > "$tmp/result" || rc=$?
  test "$rc" = 1
  jq -e '.summary.format==2' "$tmp/result"
  if [[ $version == gap ]]; then
    jq -e 'all(.changes[];any(.styleChanges[];.source=="生效格式" and .property=="段后" and .before=="0 pt" and .after=="10 pt"))' "$tmp/result"
  fi
done
echo OK
