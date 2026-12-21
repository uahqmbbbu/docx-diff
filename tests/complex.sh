#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="$PWD/.tools/bundle"
tool=${1:-dist/linux-x64/docx-diff}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/word"
make_doc(){
  local name=$1
  shift
  cp examples/before.docx "$tmp/$name.docx"
  {
    echo '<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>'
    for para in "$@"; do
      if [[ $para == TABLE ]]; then
        echo '<w:tbl><w:tr><w:tc><w:p><w:r><w:t>表格</w:t></w:r></w:p></w:tc></w:tr></w:tbl>'
      else
        printf '<w:p><w:r><w:t>%s</w:t></w:r></w:p>' "$para"
      fi
    done
    echo '</w:body></w:document>'
  } > "$tmp/word/document.xml"
  (cd "$tmp" && zip -q "$name.docx" word/document.xml)
}
compare(){
  local status=0
  "$tool" "$tmp/$1.docx" "$tmp/$2.docx" --out "$tmp/report" --json > "$tmp/result" || status=$?
  test "$status" = 1
  jq -c '.changes[]|[.operation,.beforeText,.afterText,.confidence]' "$tmp/result"
}
check(){ jq -e "$1" "$tmp/result" >/dev/null; }
make_doc 初稿 '实验样品分为两组。每组记录三次。' '第一节结束' '首先清洗。' '随后干燥。' '第二节结束' '全部测量均在恒温条件下独立完成三次。' '附录一' '附录二' '附录三'
make_doc 复稿 '实验样品分为两组。' '每组记录五次。' '第一节结束' '首先清洗。随后干燥。' '第二节结束' '附录一' '附录二' '附录三' '全部测量均在恒温条件下独立完成四次。'
compare 初稿 复稿
check '[.changes[].operation]==["split","merge","move"] and (.changes[0].afterParts|length)==2 and .changes[1].beforeParts[1].anchor=="body/p[0004]" and .changes[2].confidence<1'
grep -q '移动并改写' "$tmp/report/index.html"
grep -q '¶' "$tmp/report/index.html"
if [[ ${2:-} == --example ]]; then
  mkdir -p examples/complex
  cp "$tmp/report/"* examples/complex/
  cp "$tmp/初稿.docx" "$tmp/复稿.docx" examples/complex/
fi
compare 复稿 初稿
check '[.changes[].operation]==["merge","split","move"]'
make_doc A '第一步。第二步。第三步。'
make_doc B '第一步。' '第二步。' '第三步。'
compare A B
check '.summary.total==1 and (.changes[0].afterParts|length)==3'
make_doc A '这是需要在明天上午提交的第一份报告。' '接下来提交第二份报告。'
make_doc B '这是需要在明天下午提交的第一份报告。' '备注' '接下来提交第二份材料。'
compare A B
check '[.changes[].operation]==["replace","insert","replace"] and .changes[1].afterText=="备注"'
make_doc A '上半部分下半部分' TABLE
make_doc B '上半部分' TABLE '下半部分'
compare A B
check 'all(.changes[]; .operation!="split")'
make_doc A '重复出现的文字需要逐一核实。' '重复出现的文字需要逐一核实。' '固定一' '固定二' '固定三' '固定四'
make_doc B '固定一' '固定二' '固定三' '固定四' '重复出现的文字需要逐一核对。'
compare A B
check 'all(.changes[]; .operation!="move")'
