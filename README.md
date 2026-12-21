docx-diff 使用 C# / .NET 10，Windows 和 Linux x64 发行包自带运行时
Windows PowerShell 运行 .\docx-diff.exe "原稿.docx" "改稿.docx" --out 第一轮
WSL 运行 ./dist/linux-x64/docx-diff examples/before.docx examples/after.docx --out examples/review
默认覆盖 report/index.html 和 report/diff.json，报告包含文档原文
报告支持左右对照和统一差异（- 原稿、+ 改稿），宽度不超过 680px 时默认统一差异
--json 仅向标准输出写 JSON，合用 --out 时也写报告
--unified 输出带 Word 锚点的 -/+ 差异，--markdown 输出 Markdown，二者与 --json 互斥
--stat 输出分类计数，--check 输出已知提取警告，可同时使用，加 --json 得到 summary 和 warnings
--only content,media 选择顶层记录类别，可选 content、media、format、layout、structure、visual
--ignore-format 和 --ignore-layout 排除相应类别，保留其余记录的原始 ID，退出码按筛选结果计算
--section Methods 在任一版本按 Word 大纲标题关键词筛选，含子章节，无匹配标题返回 2
--context 2 输出前后各两段，范围 0–100，JSON 分别存入 beforeContext 和 afterContext
终端上下文优先使用改稿，删除时使用原稿，--out 指定的目录始终写所选范围的完整 JSON 和 HTML
--version 查看发行标签和 JSON 版本，完整 JSON 的 engine.coreVersion 保留内部引擎版本
--numbers 筛选数值、科学计数法、指数和常见单位的变化，numbers.before 和 numbers.after 保留写法及次序
--bookmarks 筛选正文书签变化，beforeBookmark 和 afterBookmark 保存名称、位置、预览及摘要，忽略 _GoBack
--numbers 和 --bookmarks 同用时取并集，可叠加 --section、--json、--unified 或 --markdown
docx-diff 正文.docx --references --si 补充材料.docx --json 只检查引用，发现疑点返回 1，无疑点返回 0
两稿比较时加 --si 补充材料.docx 联查改稿与 SI，引用疑点见 referenceIssues，常规退出码仍按改动记录计算
coverage 统计书签、内部链接、题注、文字引用和未联查的 SI 引用，--check --json 同时返回检查结果
题注识别以中英文图表标记、数字和 S 编号为主，公式识别支持段尾括号编号，检查结果需人工核对
数值筛选也可能包括年份和引文编号，复杂公式及公式图片需另行核查
tables 含涉及改动的完整表格，按物理单元格展示，HTML 可从着色单元格跳转到改动
HTML 可叠加查看成对图片与解码像素差异，大图超过 800 万像素或单边 8192 像素时缩略采样
[Agent 使用说明](docs/AGENT.md) 包含 Bash、PowerShell 调用示例、退出码和审阅流程
Agent 读取 changes 中的 category、operation、beforeAnchor、afterAnchor、beforeText、afterText
JSON 1.5 支持 split、merge 操作，beforeParts 和 afterParts 保留各段原文、位置和样式
拆合段与移动并改写归入 structure，move 可同时改变文字，需检查 beforeText 和 afterText
普通正文相邻 2–6 段支持拆合段识别，confidence 为去除段落边界后的文字相似度，非统计概率
退出码 0 未发现差异，1 发现差异，2 出错
beforeInfo 和 afterInfo 提供 formatting、equations、citations、revisions、comment 和 table
styleChanges 记录直接段落格式和继承样式变化的来源、属性、原值和新值
styleOrigins 保留生效值相同的样式来源变化，不计入 summary，HTML 顶部按属性和来源合并显示
行距、段前、段后和对齐按文档默认值、段落样式继承链和直接格式依次解析，表格、编号段落或无法确定时保留常规格式记录
常见中英文字体别名按同一字体比较，formatting 和 styleDescription 保留原始名称
formatting 的 start、length 按归一化段落内的 UTF-16 代码单元计，起点为 0
已解析的引用标识和顺序一致时，按域显示范围核对格式，自动重新编号仍保留内容记录
citationChange 区分 reference（标识或定位变化）、display（仅显示变化）、unknown（未解析）
references 记录 REF、PAGEREF、NOTEREF、STYLEREF、SEQ、LISTNUM 和超链接的目标或域参数及显示值，不访问外部链接
numbering 保存列表规则，numberLabel 按文档顺序推算多级序号，支持起始值覆盖和层级重启
支持十进制、两位补零、英文字母、罗马数字和常用中文数字（1–99），不支持的格式见 warnings
SEQ 题注的 references[].display 是已保存的显示值，computed 是推算结果，支持递增、重复、重置和按内置标题重启
只读比较不刷新 Word 域，LISTNUM 和复杂域仍需在 Word 内核查
charts 比较标准图表定义、公式、缓存数据和嵌入工作簿文件摘要，未逐单元格解析工作簿或读取外部数据源
cellMerge 说明单元格跨列和横纵合并状态，表格位置仍按物理单元格计算
表格增删及移动行列的 cellChanges 保留各节点记录，位置按物理单元格计算
HTML 整表对照按匹配结果对齐规则表格，表格布局变化单独折叠
HTML 嵌入 PNG、JPEG、GIF 和 WebP，每图不超过 6 MiB，每个输入最多 16 MiB，JSON 只保留图片摘要
公式按 OMML 结构转线性记法，批注引用正文最多 512 个 UTF-16 代码单元
src/Cli/ 命令行参数和文本输出
src/Analysis/ 数值、表格和引用核查
src/Report/ 离线 HTML 模板与报告生成，已看状态只在当前页面有效
docs/使用说明.txt 随 Windows 发行包提供的使用说明
examples/ 合成样稿与示例报告
dist/ 本地构建的 Windows 和 Linux 发行包
vendor/DocRefract.Core 基于 https://github.com/jinyounghub/docrefract/tree/v0.2.4 的 DOCX 比较核心
licenses/ 第三方许可
./build.sh 用项目 .tools/sdk 或 PATH 内的 .NET 10 SDK 构建，打包需要 zip 和 tar
./test.sh 运行 tests/ 下的七组合成测试，依赖 jq、zip 和 unzip
./test.sh basic 验证 Linux 发行版和命令行退出码
./test.sh complex 验证拆段、合段、移动改写和易误配用例，依赖 zip 和 jq
./test.sh word 验证格式、公式、引用域、图片、表格和协作记录，依赖 unzip、zip 和 jq
./test.sh tables 验证行列对应、增删移动、表头改名和合并单元格
./test.sh styles 验证中英文字体别名、样式继承和重复格式汇总
./test.sh objects 验证引用、链接、编号、图表、合并单元格、输出格式和筛选，依赖 unzip、zip 和 jq
./test.sh numbering 验证多级列表、样式继承、重启和 SEQ 题注，依赖 unzip、zip 和 jq
./test.sh research 验证数值、书签、整表对照和正文与 SI 的引用核查，依赖 unzip、zip 和 jq
./test.sh history 读取本地 testdata/paper-history，需 Node.js、jq、unzip，生成 report/history/index.html
历史回归依赖本地私有样稿，公开仓库与发行包均不含该数据
仅空白分片或改字造成的区间偏移不计为格式变化
改写中的重复文字按附近上下文和出现次序定位格式移动，重复次数改变且上下文无法区分时可能漏报
HTML 折叠重复的格式和布局变化，同一处的文字与格式、图片与尺寸记录合为一张卡，JSON 保留逐条记录
发布 GitHub Release 时使用 v主版本.次版本.修订号 或 v主版本.次版本.修订号-beta.序号，工作流按标签构建、测试并上传两个平台的包
手动重建已发布的预发行包用 gh workflow run release.yml --ref main -f release_tag=v1.0.0-beta.1，使用所选分支源码并替换该预发行版附件，标签不移动
本地 ./build.sh 优先读取 RELEASE_TAG、GitHub 标签和最近可达的版本标签，无标签时为 v0.0.0-dev
