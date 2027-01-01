using System.IO.Compression;
using System.Reflection;
using System.Text;
using KZip;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var work = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"KZip-Smoke-{Guid.NewGuid():N}"));
try
{

    typeof(MainForm).Assembly.GetType("KZip.Paths", true)!
        .GetField("_configDir", BindingFlags.Static | BindingFlags.NonPublic)!
        .SetValue(null, work.FullName);

    var source = work.CreateSubdirectory("项目");
    var nested = source.CreateSubdirectory("素材");
    source.CreateSubdirectory("空目录");
    const string note = "KZip 你好，世界！";
    File.WriteAllText(Path.Combine(nested.FullName, "说明.txt"), note);
    var data = new byte[1024 * 1024 + 1];
    new Random(42).NextBytes(data);
    File.WriteAllBytes(Path.Combine(source.FullName, "data.bin"), data);

    foreach (var format in new[] { OutFormat.Zip, OutFormat.Tar })
    {
        var file = Path.Combine(work.FullName, $"demo.{format.ToString().ToLowerInvariant()}");
        ArchiveService.Create(file, format, [source.FullName], 5, null, default);
        using var archive = ArchiveSession.Open(file);
        Check(archive.FoldersIn("项目").Contains("项目/素材"), "Nested folder missing");
        Check(archive.FilesIn("项目/素材").Single().Name == "说明.txt", "Filename mismatch");
        var output = work.CreateSubdirectory($"out-{format}").FullName;
        var result = archive.Extract(archive.Items, output, false, null, default);
        Check(result.Errors.Count == 0, string.Join(Environment.NewLine, result.Errors));
        Check(File.ReadAllText(Path.Combine(output, "项目", "素材", "说明.txt")) == note, "Text mismatch");
        Check(File.ReadAllBytes(Path.Combine(output, "项目", "data.bin")).SequenceEqual(data), "Data mismatch");
        if (format == OutFormat.Zip)
        {
            using var zip = ZipFile.OpenRead(file);
            Check(zip.GetEntry("项目/空目录/") != null, "Empty ZIP directory missing");
            Check(ArchiveSession.TestQuick(file), "ZIP integrity check failed");
        }
        Console.WriteLine($"{format} round trip OK");
    }

    var gz = Path.Combine(work.FullName, "data.bin.gz");
    ArchiveService.Create(gz, OutFormat.GZip, [Path.Combine(source.FullName, "data.bin")], 5, null, default);
    using (var stream = new GZipStream(File.OpenRead(gz), CompressionMode.Decompress))
    using (var decoded = new MemoryStream())
    {
        stream.CopyTo(decoded);
        Check(decoded.ToArray().SequenceEqual(data), "GZip data mismatch");
    }
    Console.WriteLine("GZip round trip OK");

    if (File.Exists(Path.Combine(AppContext.BaseDirectory, "third_party", "7zip", "7za.exe")))
    {
        var encrypted = Path.Combine(work.FullName, "protected.zip");
        var password = Guid.NewGuid().ToString("N");
        ArchiveService.Create(encrypted, OutFormat.Zip, [Path.Combine(source.FullName, "data.bin")],
            5, null, default, password: password);
        using var session = ArchiveSession.Open(encrypted, password);
        Check(session.Items.Any(i => i.IsEncrypted), "Unencrypted ZIP");
        var dest = work.CreateSubdirectory("decrypted").FullName;
        var result = session.Extract(session.Items, dest, false, null, default);
        Check(result.Errors.Count == 0 && File.ReadAllBytes(Path.Combine(dest, "data.bin")).SequenceEqual(data),
            "Encrypted ZIP data mismatch");
        Console.WriteLine("Encrypted ZIP round trip OK");
    }
    else Console.WriteLine("Encrypted ZIP skipped (optional 7za.exe missing)");

    var original = Path.Combine(work.FullName, "keep.zip");
    File.WriteAllText(original, "original");
    try
    {
        ArchiveService.Create(original, OutFormat.Zip, [source.FullName], 5, null, default, replaceExisting: false);
        throw new Exception("Existing target was accepted");
    }
    catch (IOException) { }
    Check(File.ReadAllText(original) == "original", "Existing target changed");
    Console.WriteLine("No-overwrite check OK");
}
finally
{
    work.Delete(recursive: true);
}

static void Check(bool success, string message)
{
    if (!success) throw new InvalidDataException(message);
}
