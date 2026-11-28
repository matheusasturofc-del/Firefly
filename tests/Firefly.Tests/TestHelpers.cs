using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace Firefly.Tests;

/// <summary>Serves in-memory files by URL so installer tests never hit the network.</summary>
public sealed class FakeHttpHandler : HttpMessageHandler
{
    public Dictionary<string, byte[]> Files { get; } = new();
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var url = request.RequestUri!.ToString();
        Requests.Add(url);
        return Task.FromResult(Files.TryGetValue(url, out var bytes)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "firefly-test-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch { /* ignore */ }
    }
}

public static class TestUtil
{
    public static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b));

    public static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(content);
            }
        }
        return ms.ToArray();
    }

    /// <summary>Creates a fake game install: root/hollow_knight_Data/Managed with vanilla files.</summary>
    public static string FakeGame(string root)
    {
        var managed = System.IO.Path.Combine(root, "hollow_knight_Data", "Managed");
        Directory.CreateDirectory(managed);
        File.WriteAllText(System.IO.Path.Combine(managed, "Assembly-CSharp.dll"), "vanilla");
        File.WriteAllText(System.IO.Path.Combine(managed, "UnityEngine.dll"), "unity");
        return managed;
    }

    public static string DataFile(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", name);
}
