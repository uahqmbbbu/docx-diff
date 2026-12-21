using DocRefract.Core.Model;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocRefract.Core;

Console.OutputEncoding = new UTF8Encoding(false);
const string usage = """
    docx-diff 原稿.docx 改稿.docx [--out 目录] [--json | --unified | --markdown]
    docx-diff 正文.docx --references [--si 补充材料.docx] [--json]
    --numbers 数值变化  --bookmarks 书签变化  --si 联查改稿和补充材料
    --references 仅输出改稿引用核查结果，发现疑点返回 1
    --stat 仅统计，--check 仅检查提取警告，可组合并加 --json
    --only content,format,layout,structure,media,visual  选择类别
    --ignore-format  --ignore-layout  --section 标题关键词  --context 段数(0–100)
    默认写 report/index.html 和 diff.json，覆盖同名报告。标准输出模式加 --out 可同时写报告。
    --version 显示版本。筛选后按入选记录决定退出码。
    退出码 0 无差异，1 有差异，2 出错。
    """;
var assembly = Assembly.GetExecutingAssembly();
var version = "v" + assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
if (args is ["--version"]) { Console.WriteLine($"docx-diff {version} · JSON {DiffReport.CurrentSchemaVersion}"); return 0; }
if (args is ["--help"] or ["-h"] or [])
{
    Console.WriteLine(usage);
    return args.Length == 0 ? 2 : 0;
}

try
{
    if (args.Length < 2) throw new ArgumentException(usage);
    if(args[1].StartsWith("--") && args.Contains("--references")) args=[args[0],..args];
    var options=new AgentOptions(args);
    var report=options.Select(new ComparisonService().Compare(args[0],args[1]));
    report=report with { Engine=report.Engine with { ToolVersion=version } };
    string? output=options.Output;
    bool stdout=options.Stdout;
    var serializer=new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        WriteIndented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };
    string? json=null;
    string FullJson()=>json??=JsonSerializer.Serialize(report,serializer);
    if (!stdout || output != null)
    {
        var folder = Directory.CreateDirectory(output ?? "report").FullName;
        using var reader = new StreamReader(assembly.GetManifestResourceStream(
            assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Report.html")))!);
        using var before = new Preview(args[0]);
        using var after = new Preview(args[1]);
        var html = Review.Render(report, reader.ReadToEnd(),before,after);
        WriteFile(Path.Combine(folder, "diff.json"), FullJson() + "\n");
        WriteFile(Path.Combine(folder, "index.html"), html);
        if (!stdout)
        {
            Console.WriteLine($"发现 {report.Changes.Count} 处差异");
            Console.WriteLine(Path.Combine(folder, "index.html"));
            Console.WriteLine(Path.Combine(folder, "diff.json"));
            foreach (var warning in report.Warnings) Console.Error.WriteLine(warning);
        }
    }
    if (options.Mode=="--json")
    {
        if(options.References) Console.WriteLine(JsonSerializer.Serialize(new {report.SchemaVersion,report.SupplementName,report.Coverage,report.ReferenceIssues,report.Warnings},serializer));
        else if (!options.Check && !options.Stat) Console.Write(FullJson()+"\n");
        else if(options.Check) Console.WriteLine(JsonSerializer.Serialize(new {report.SchemaVersion,report.Filter,report.Summary,report.Coverage,report.ReferenceIssues,report.Warnings},serializer));
        else Console.WriteLine(JsonSerializer.Serialize(new {report.SchemaVersion,report.Filter,report.Summary,report.Warnings},serializer));
    }
    else if (stdout) AgentText.Print(report,options);
    if(options.References) return report.ReferenceIssues.Count>0 ? 1 : 0;
    return report.Changes.Count == 0 ? 0 : 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"docx-diff: {ex.Message}");
    return 2;
}

static void WriteFile(string path, string text)
{
    var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
    finally { File.Delete(temp); }
}
