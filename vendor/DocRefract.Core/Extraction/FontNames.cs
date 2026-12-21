namespace DocRefract.Core.Extraction;

internal static class FontNames
{
    // Only match whole family names. Keep weight, vertical and legacy variants distinct.
    private static readonly Dictionary<string,string> Families=new(StringComparer.OrdinalIgnoreCase)
    {
        ["宋体"]="SimSun", ["新宋体"]="NSimSun", ["黑体"]="SimHei",
        ["微软雅黑"]="Microsoft YaHei", ["微软雅黑 Light"]="Microsoft YaHei Light",
        ["楷体"]="KaiTi", ["仿宋"]="FangSong", ["等线"]="DengXian",
        ["楷体_GB2312"]="KaiTi_GB2312", ["仿宋_GB2312"]="FangSong_GB2312",
        ["宋體"]="SimSun", ["微軟正黑體"]="Microsoft JhengHei",
        ["細明體"]="MingLiU", ["新細明體"]="PMingLiU", ["標楷體"]="DFKai-SB"
    };

    static FontNames()
    {
        foreach(var name in Families.Values.ToArray()) Families[name]=name;
    }

    public static string? Key(string? name) =>
        name!=null && Families.TryGetValue(name,out var key) ? key : name;

    public static bool IsFamily(string attribute) => attribute is "ascii" or "eastAsia" or "hAnsi" or "cs";
}
