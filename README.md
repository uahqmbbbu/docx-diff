docx-diff 使用 C# / .NET 10，Windows 和 Linux x64 发行包自带运行时
Windows PowerShell 运行 .\docx-diff.exe "原稿.docx" "改稿.docx" --out 第一轮
WSL 运行 ./dist/linux-x64/docx-diff examples/before.docx examples/after.docx --out examples/review
默认覆盖 report/index.html 和 report/diff.json，报告包含文档原文
报告支持左右对照和统一差异（- 原稿、+ 改稿），宽度不超过 680px 时默认统一差异
--json 仅向标准输出写 JSON，合用 --out 时也写报告
Agent 读取 changes 中的 category、operation、beforeAnchor、afterAnchor、beforeText、afterText
JSON 1.2 支持 split、merge 操作，beforeParts 和 afterParts 保留各段原文、位置和样式
拆合段与移动并改写归入 structure，move 可同时改变文字，需检查 beforeText 和 afterText
普通正文相邻 2–6 段支持拆合段识别，confidence 为去除段落边界后的文字相似度，非统计概率
退出码 0 未发现差异，1 发现差异，2 出错
beforeInfo 和 afterInfo 提供 formatting、equations、citations、revisions、comment 和 table
formatting 的 start、length 按归一化段落内的 UTF-16 代码单元计，起点为 0
citationChange 区分 reference（标识或定位变化）、display（仅显示变化）、unknown（未解析）
表格增删行列的 cellChanges 保留各节点记录，位置按物理单元格计算
HTML 嵌入 PNG、JPEG、GIF 和 WebP，每图不超过 6 MiB，每个输入最多 16 MiB，JSON 只保留图片摘要
公式按 OMML 结构转线性记法，批注引用正文最多 512 个 UTF-16 代码单元
src/ 命令行与离线 HTML 报告，已看状态只在当前页面有效
vendor/DocRefract.Core 基于 https://github.com/jinyounghub/docrefract/tree/v0.2.4 的 DOCX 比较核心
licenses/ 第三方许可
./build.sh 用项目 .tools/sdk 或 PATH 内的 .NET 10 SDK 构建，打包需要 zip 和 tar
./test.sh 使用 jq 验证 Linux 发行版
./test-complex.sh 验证拆段、合段、移动改写和易误配用例，依赖 zip 和 jq
./test-word.sh 验证格式、公式、引用域、图片、表格和协作记录，依赖 unzip、zip 和 jq
./test-history.sh 读取本地 testdata/paper-history，需 Node.js、jq、unzip，生成 report/history/index.html
历史回归依赖本地私有样稿，公开仓库与发行包均不含该数据
仅空白分片或改字造成的区间偏移不计为格式变化
改写中的重复文字按附近上下文和出现次序定位格式移动，重复次数改变且上下文无法区分时可能漏报
HTML 折叠重复的格式和布局变化，同一处的文字与格式、图片与尺寸记录合为一张卡，JSON 保留逐条记录
