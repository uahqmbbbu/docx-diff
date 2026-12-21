using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocRefract.Core;

Console.OutputEncoding = new UTF8Encoding(false);
const string usage = """
    docx-diff 原稿.docx 改稿.docx [--out 目录] [--json]
    默认将 index.html 和 diff.json 写入 report 目录，覆盖同名报告。
    --json 仅向标准输出写 JSON。与 --out 合用时同时写入报告。
    退出码 0 无差异，1 有差异，2 出错。
    """;
if (args is ["--help"] or ["-h"] or [])
{
    Console.WriteLine(usage);
    return args.Length == 0 ? 2 : 0;
}

try
{
    if (args.Length < 2) throw new ArgumentException(usage);
    string? output = null;
    bool stdout = false;
    for (var i = 2; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--json": stdout = true; break;
            case "--out" when i + 1 < args.Length && !args[i+1].StartsWith("--"):
                output = args[++i]; break;
            default: throw new ArgumentException(usage);
        }
    }
    var report = new ComparisonService().Compare(args[0], args[1]).Report;
    var json = JsonSerializer.Serialize(report, new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        WriteIndented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    });
    if (!stdout || output != null)
    {
        var folder = Directory.CreateDirectory(output ?? "report").FullName;
        var assembly = Assembly.GetExecutingAssembly();
        using var reader = new StreamReader(assembly.GetManifestResourceStream(
            assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Report.html")))!);
        using var before = new Preview(args[0]);
        using var after = new Preview(args[1]);
        var html = Review.Render(report, reader.ReadToEnd(),before,after);
        WriteFile(Path.Combine(folder, "diff.json"), json + "\n");
        WriteFile(Path.Combine(folder, "index.html"), html);
        if (!stdout)
        {
            Console.WriteLine($"发现 {report.Changes.Count} 处差异");
            Console.WriteLine(Path.Combine(folder, "index.html"));
            Console.WriteLine(Path.Combine(folder, "diff.json"));
            foreach (var warning in report.Warnings) Console.Error.WriteLine(warning);
        }
    }
    if (stdout) Console.Write(json + "\n");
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
