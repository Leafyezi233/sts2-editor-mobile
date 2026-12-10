using System.Text.Json;

namespace STS2EditorMobile;

// Failure is never an empty document. Writers stage on the same filesystem before replacing.
internal static class SafeJsonFile
{
    internal static T Load<T>(string path, Func<T> empty, JsonSerializerOptions options, Action<T> validate)
    {
        string json;
        try { json = File.ReadAllText(path); }
        catch (FileNotFoundException) { return empty(); }
        catch (DirectoryNotFoundException) { return empty(); }
        var value = JsonSerializer.Deserialize<T>(json, options);
        if (value == null) throw new InvalidDataException("文件内容为 null，已停止操作以保护原文件：" + path);
        validate(value);
        return value;
    }

    internal static void Save<T>(string path, T value, JsonSerializerOptions options, Action<T> validate)
    {
        validate(value);
        // Refuse to overwrite unreadable/corrupt data, even if caller did not load it first.
        Load(path, () => value, options, validate);
        var json = JsonSerializer.Serialize(value, options);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 1024, true))
                    writer.Write(json);
                stream.Flush(true);
            }
            // Keep the previous complete file. If backup fails, leave the original untouched.
            if (File.Exists(path)) File.Copy(path, path + ".bak", true);
            File.Move(temp, path, true);
        }
        finally { try { File.Delete(temp); } catch { /* Original error must survive cleanup. */ } }
    }

    internal static string SavedDescription(string previous, string original, string edited) =>
        !string.IsNullOrWhiteSpace(edited) && edited != original ? edited : previous;
}
