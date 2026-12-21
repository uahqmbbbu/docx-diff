# JSON 1.5 与比较范围

[返回首页](../README.md) · [Agent 调用示例](AGENT.md)

完整结果中的 `changes` 按记录列出差异。先读 `category` 和 `operation`，再用 `beforeAnchor`、`afterAnchor` 定位两稿，对照 `beforeText`、`afterText`。

## 筛选结果

- `beforeContext` 和 `afterContext` 保存两侧的上下文。终端优先显示改稿上下文，删除时显示原稿。
- `numbers.before` 和 `numbers.after` 保留数值的写法和次序，包括科学计数法、指数及常见单位。
- `beforeBookmark` 和 `afterBookmark` 保存正文书签名称、位置、预览和摘要，忽略 `_GoBack`。

## 段落和格式

- JSON 1.5 支持 `split`、`merge` 操作，`beforeParts` 和 `afterParts` 保留各段原文、位置和样式。
- 拆合段与移动并改写归入 `structure`，`move` 可同时改变文字，需检查 `beforeText` 和 `afterText`。
- 普通正文相邻 2–6 段支持拆合段识别，`confidence` 为去除段落边界后的文字相似度，非统计概率。
- `beforeInfo` 和 `afterInfo` 提供 `formatting`、`equations`、`citations`、`revisions`、`comment` 和 `table`。
- `styleChanges` 记录直接段落格式和继承样式变化的来源、属性、原值和新值。
- `styleOrigins` 保留生效值相同的样式来源变化，不计入 `summary`，HTML 顶部按属性和来源合并显示。
- 行距、段前、段后和对齐按文档默认值、段落样式继承链和直接格式依次解析，表格、编号段落或无法确定时保留常规格式记录。
- 常见中英文字体别名按同一字体比较，`formatting` 和 `styleDescription` 保留原始名称。
- `formatting` 的 `start`、`length` 按归一化段落内的 UTF-16 代码单元计，起点为 0。
- 仅空白分片或改字造成的区间偏移不计为格式变化。
- 改写中的重复文字按附近上下文和出现次序定位格式移动，重复次数改变且上下文无法区分时可能漏报。
- HTML 折叠重复的格式和布局变化，同一处的文字与格式、图片与尺寸记录合为一张卡，JSON 保留逐条记录。

## 表格、图片和图表

- `tables` 含涉及改动的完整表格，按物理单元格展示，HTML 可从着色单元格跳转到改动。
- `cellMerge` 说明单元格跨列和横纵合并状态，表格位置仍按物理单元格计算。
- 表格增删及移动行列的 `cellChanges` 保留各节点记录，位置按物理单元格计算。
- HTML 整表对照按匹配结果对齐规则表格，表格布局变化单独折叠。
- HTML 可叠加查看成对图片与解码像素差异，大图超过 800 万像素或单边 8192 像素时缩略采样。
- HTML 嵌入 PNG、JPEG、GIF 和 WebP，每图不超过 6 MiB，每个输入最多 16 MiB，JSON 只保留图片摘要。
- `charts` 比较标准图表定义、公式、缓存数据和嵌入工作簿文件摘要，未逐单元格解析工作簿或读取外部数据源。

## 引用、编号和公式

- 已解析的引用标识和顺序一致时，按域显示范围核对格式，自动重新编号仍保留内容记录。
- `citationChange` 区分 `reference`（标识或定位变化）、`display`（仅显示变化）、`unknown`（未解析）。
- `references` 记录 `REF`、`PAGEREF`、`NOTEREF`、`STYLEREF`、`SEQ`、`LISTNUM` 和超链接的目标或域参数及显示值，不访问外部链接。
- `numbering` 保存列表规则，`numberLabel` 按文档顺序推算多级序号，支持起始值覆盖和层级重启。
- 支持十进制、两位补零、英文字母、罗马数字和常用中文数字（1–99），不支持的格式见 `warnings`。
- `SEQ` 题注的 `references[].display` 是已保存的显示值，`computed` 是推算结果，支持递增、重复、重置和按内置标题重启。
- 只读比较不刷新 Word 域，`LISTNUM` 和复杂域仍需在 Word 内核查。
- 公式按 OMML 结构转线性记法，批注引用正文最多 512 个 UTF-16 代码单元。
- `coverage` 统计书签、内部链接、题注、文字引用和未联查的 SI 引用，`--check --json` 同时返回检查结果。
- 题注识别以中英文图表标记、数字和 `S` 编号为主，公式识别支持段尾括号编号，检查结果需人工核对。
- 数值筛选也可能包括年份和引文编号，复杂公式及公式图片需另行核查。
