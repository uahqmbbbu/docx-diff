using System.IO.Compression;
using System.Security.Cryptography;

sealed class Preview : IDisposable
{
    private readonly ZipArchive archive;
    private long remaining = 16*1024*1024;
    public Preview(string path) => archive = ZipFile.OpenRead(path);
    public string Image(string? uri,string? hash)
    {
        if (hash==null) return "";
        if (uri != null && archive.GetEntry(uri) is {} entry &&
            entry.Length<=remaining && entry.Length<=6*1024*1024)
        {
            var bytes = new byte[entry.Length];
            using var stream = entry.Open();
            stream.ReadExactly(bytes);
            remaining-=bytes.Length;
            var type=bytes switch {
                [137,80,78,71,13,10,26,10,..] => "png",
                [255,216,255,..] => "jpeg",
                [71,73,70,56,..] => "gif",
                [82,73,70,70,_,_,_,_,87,69,66,80,..] => "webp",
                _ => null
            };
            if(type!=null && Convert.ToHexStringLower(SHA256.HashData(bytes))==hash)
                return $"<img decoding='async' alt='文档插图' src='data:image/{type};base64,{Convert.ToBase64String(bytes)}'>";
        }
        return $"<small>未嵌入预览 · SHA-256 {hash}</small>";
    }
    public void Dispose()=>archive.Dispose();
}
