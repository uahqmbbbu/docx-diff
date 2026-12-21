# 构建、测试与发布

## 本地构建

使用 .NET 10 SDK、`zip` 和 `tar`。构建脚本优先使用仓库内的 `.tools/sdk/dotnet`，也可以使用 PATH 中的 SDK。公开测试还需要 `jq` 和 `unzip`。

```bash
./build.sh
./test.sh
```

构建产物位于 `dist/`。用仓库中的合成样稿生成示例报告，发现差异时退出码为 1。

```bash
./dist/linux-x64/docx-diff examples/before.docx examples/after.docx --out examples/review
```

## 回归测试

`./test.sh` 运行以下八组公开测试。单独运行一组时使用 `./test.sh tables` 等命令。

| 测试组 | 覆盖范围 |
| --- | --- |
| `basic` |  Linux 发行版和命令行退出码 |
| `complex` | 拆段、合段、移动改写和易误配用例 |
| `word` | 格式、公式、引用域、图片、表格和协作记录 |
| `tables` | 行列对应、增删移动、表头改名和合并单元格 |
| `styles` | 中英文字体别名、样式继承和重复格式汇总 |
| `objects` | 引用、链接、编号、图表、合并单元格、输出格式和筛选 |
| `numbering` | 多级列表、样式继承、重启和 SEQ 题注 |
| `research` | 数值、书签、整表对照和正文与 SI 的引用核查 |

`./test.sh history` 另需 Node.js 和本地私有样稿 `testdata/paper-history`，生成 `report/history/index.html`。公开仓库和发行包不包含私有样稿。

## 代码目录

- [src/Cli](../src/Cli) 处理命令行参数和文本输出。
- [src/Analysis](../src/Analysis) 处理数值、表格和引用核查。
- [src/Report](../src/Report) 包含离线 HTML 模板和报告生成代码。
- [vendor/DocRefract.Core](../vendor/DocRefract.Core) 是基于 [DocRefract v0.2.4](https://github.com/jinyounghub/docrefract/tree/v0.2.4) 修改的 DOCX 比较核心。许可见 [licenses](../licenses)。

## 发布

发布 GitHub Release 后，[工作流](../.github/workflows/release.yml) 按标签构建、运行公开测试并上传两个平台的压缩包。版本标签使用 `v1.0.0` 或 `v1.0.0-beta.5` 这样的格式。

本地构建依次采用 `RELEASE_TAG`、GitHub 标签和最近可达的版本标签，无标签时使用 `v0.0.0-dev`。

如需替换已发布的预发行版附件，以下命令使用所选分支的源码重建，原标签保持不变。执行前核对分支和目标版本。

```bash
gh workflow run release.yml --ref main -f release_tag=v1.0.0-beta.5
```
