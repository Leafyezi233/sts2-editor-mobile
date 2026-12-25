#nullable enable
using System.IO.Compression;
using System.Text.Json;
using STS2EditorMobile.Content;

namespace STS2EditorMobile;

internal sealed record DraftRow(string Id, string Name, string? Error, bool HasBackup);

// The session and disk already contain the candidate. UI should refresh from
// Snapshot() rather than keeping/re-applying the unsaved form action.
internal sealed class DraftSavedExportException : IOException
{
    internal DraftSavedExportException(Exception cause) : base("草稿已保存，但 ZIP 发布失败：" + cause.Message, cause) { }
}

internal sealed class ContentDraftStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string root;
    private readonly string drafts;
    private readonly Action<string, string> publishStaged;

    internal ContentDraftStore(string root) : this(root, File.Move) { }

    // Isolates the final ZIP rename for deterministic failure testing.
    internal ContentDraftStore(string root, Action<string, string> publishStaged)
    {
        this.root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        drafts = Path.Combine(this.root, "drafts");
        this.publishStaged = publishStaged ?? throw new ArgumentNullException(nameof(publishStaged));
    }

    internal ContentDraftSession New()
    {
        while (true)
        {
            var id = "pack_" + Guid.NewGuid().ToString("N");
            if (!Exists(DraftDirectory(id)))
                return new ContentDraftSession(this, new ContentPackage
                    { SchemaVersion = ContentPackage.CurrentSchemaVersion, PackageId = id, Name = "新建内容包" }, null);
        }
    }

    internal ContentDraftSession Open(string id)
    {
        var path = DraftPath(id);
        var bytes = Read(path) ?? throw new FileNotFoundException("草稿不存在：" + id, path);
        return new ContentDraftSession(this, Parse(bytes, id), bytes);
    }

    internal IReadOnlyList<DraftRow> List()
    {
        CheckPath(root);
        CheckPath(drafts);
        if (!Exists(drafts)) return Array.Empty<DraftRow>();
        var rows = new List<DraftRow>();
        foreach (var entry in Directory.EnumerateFileSystemEntries(drafts).OrderBy(p => p, StringComparer.Ordinal))
        {
            var folder = Path.GetFileName(entry);
            var id = folder.StartsWith("p-", StringComparison.Ordinal) ? folder[2..] : folder;
            var name = id;
            var hasBackup = false;
            string? error = null;
            try
            {
                if (!folder.StartsWith("p-", StringComparison.Ordinal))
                    throw new InvalidDataException("未知的草稿目录格式。");
                var path = DraftPath(id);
                var backup = Read(path + ".bak");
                if (backup != null)
                {
                    try { Parse(backup, id); hasBackup = true; }
                    catch (InvalidDataException) { /* An invalid backup is not a recovery option. */ }
                }
                var bytes = Read(path) ?? throw new InvalidDataException("草稿文件缺失。");
                name = Parse(bytes, id).Name;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                error = ex.Message;
            }
            rows.Add(new DraftRow(id, name, error, hasBackup));
        }
        return rows;
    }

    internal string? MigrateLegacy()
    {
        using var gate = AcquireWriter();
        var legacy = Read(Path.Combine(root, "draft.json"));
        if (legacy == null) return null;
        var package = Parse(legacy);
        var path = DraftPath(package.PackageId);
        // A broken current file or orphaned backup is
        // not permission to claim the ID. Keep the original legacy file untouched.
        if (Exists(path) || Exists(path + ".bak")) return package.PackageId;
        WriteDraft(path, Encode(package), null);
        return package.PackageId;
    }

    internal void RecoverBackup(string id)
    {
        using var gate = AcquireWriter();
        var path = DraftPath(id);
        var current = Read(path);
        if (current != null)
        {
            bool valid;
            try { Parse(current, id); valid = true; }
            catch (InvalidDataException) { valid = false; }
            if (valid) throw new InvalidOperationException("当前草稿有效，不会用较早的备份覆盖它。");
        }
        var backup = Read(path + ".bak") ?? throw new FileNotFoundException("没有可恢复的备份。");
        Parse(backup, id);
        if (current != null)
        {
            var snapshot = Path.Combine(Path.GetDirectoryName(path)!, "draft.corrupt-" + Guid.NewGuid().ToString("N") + ".json");
            PublishNew(snapshot, current);
        }
        var temp = Stage(path, backup);
        try { File.Move(temp, path, current != null); }
        finally { DeleteStaging(temp); }
    }

    internal string? Commit(ContentDraftSession session, ContentPackage candidate, Func<ContentPackage, byte[]>? buildZip)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        // Capture first; later UI changes or exporter mutations cannot affect bytes saved.
        var snapshot = Copy(candidate);
        if (snapshot.PackageId != session.Id)
            throw new ArgumentException("不能更改已建立的内容包 ID。");
        Validate(snapshot, allowEmpty: buildZip == null);
        var bytes = Encode(snapshot);
        using var gate = AcquireWriter();
        var path = DraftPath(session.Id);
        var current = Read(path);
        if (current != null) Parse(current, session.Id);
        if (!Same(current, session.Revision) ||
            (current == null && Exists(path + ".bak")))
            throw new InvalidOperationException("草稿已被其他会话修改或文件缺失，请重新打开后再编辑。");

        string? zipPath = null;
        string? zipTemp = null;
        try
        {
            if (buildZip != null)
            {
                var exportPackage = Copy(snapshot);
                var zip = buildZip(exportPackage);
                if (!Same(bytes, Encode(exportPackage)))
                    throw new InvalidDataException("导出器修改了草稿内容，未保存或发布。");
                CheckZip(zip);
                zipPath = Path.Combine(root, snapshot.PackageId + "_" + Guid.NewGuid().ToString("N") + ".zip");
                zipTemp = Stage(zipPath, zip);
            }

            // Preserve the previous distinct revision. An unchanged save/export
            // (including retry after publication failure) must not replace it.
            if (!Same(current, bytes)) WriteDraft(path, bytes, current);
            session.Accept(snapshot, bytes);
            if (zipPath != null)
            {
                try { publishStaged(zipTemp!, zipPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new DraftSavedExportException(ex);
                }
            }
            return zipPath;
        }
        finally { if (zipTemp != null) DeleteStaging(zipTemp); }
    }

    internal static ContentPackage Copy(ContentPackage value)
        => JsonSerializer.Deserialize<ContentPackage>(Encode(value), Json)!;

    private static byte[] Encode(ContentPackage value) => JsonSerializer.SerializeToUtf8Bytes(value, Json);

    private static ContentPackage Parse(byte[] bytes, string? expectedId = null)
    {
        try
        {
            ReadOnlySpan<byte> json = bytes;
            if (json.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) json = json[3..];
            var package = JsonSerializer.Deserialize<ContentPackage>(json, Json)
                ?? throw new InvalidDataException("草稿内容为空。");
            if (expectedId != null && package.PackageId != expectedId)
                throw new InvalidDataException("草稿的内容包 ID 与目录不一致。");
            Validate(package, allowEmpty: true);
            return package;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new InvalidDataException("草稿损坏或格式不支持：" + ex.Message, ex);
        }
    }

    private static void Validate(ContentPackage package, bool allowEmpty)
    {
        ContentPackage.RequireId(package.PackageId);
        if (allowEmpty && package.SchemaVersion is 3 or 4 &&
            package.Cards?.Count == 0 && package.Relics?.Count == 0 &&
            package.Events?.Count == 0 && package.Characters?.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(package.Name)) throw new ArgumentException("内容包名称不能为空。");
            return;
        }
        package.UpgradeToCurrent();
    }

    private string DraftDirectory(string id)
    {
        ContentPackage.RequireId(id);
        CheckPath(root);
        CheckPath(drafts);
        // Prefix keeps all existing valid package IDs (including con/aux) safe on Windows.
        var directory = Path.Combine(drafts, "p-" + id);
        CheckPath(directory);
        return directory;
    }

    private string DraftPath(string id) => Path.Combine(DraftDirectory(id), "draft.json");

    private FileStream AcquireWriter()
    {
        CheckPath(root);
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, ".draft-writer.lock");
        CheckPath(path);
        try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new IOException("无法取得草稿写入锁，请稍后重试：" + ex.Message, ex); }
    }

    private static bool Exists(string path) => Attributes(path).HasValue;

    private static FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void CheckPath(string path)
    {
        if (Attributes(path) is FileAttributes a && a.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("不支持链接形式的草稿路径：" + path);
    }

    private static byte[]? Read(string path)
    {
        CheckPath(path);
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var bytes = new MemoryStream();
            file.CopyTo(bytes);
            return bytes.ToArray();
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static bool Same(byte[]? first, byte[]? second)
        => first == null ? second == null : second != null && first.AsSpan().SequenceEqual(second);

    private static void WriteDraft(string path, byte[] bytes, byte[]? current)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temp = Stage(path, bytes);
        try
        {
            if (current == null) File.Move(temp, path);
            else
            {
                var backup = path + ".bak";
                CheckPath(backup);
                File.Replace(temp, path, backup);
            }
        }
        finally { DeleteStaging(temp); }
    }

    private static void PublishNew(string path, byte[] bytes)
    {
        var temp = Stage(path, bytes);
        try { File.Move(temp, path); }
        finally { DeleteStaging(temp); }
    }

    private static string Stage(string target, byte[] bytes)
    {
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var created = false;
        try
        {
            using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
            return temp;
        }
        catch { if (created) DeleteStaging(temp); throw; }
    }

    private static void DeleteStaging(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void CheckZip(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) throw new InvalidDataException("导出器没有返回 ZIP。");
        using var stream = new MemoryStream(bytes, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        if (archive.Entries.Count == 0) throw new InvalidDataException("导出器返回的 ZIP 为空。");
        var buffer = new byte[8192];
        foreach (var entry in archive.Entries)
        {
            using var data = entry.Open();
            long length = 0;
            int read;
            while ((read = data.Read(buffer, 0, buffer.Length)) != 0) length += read;
            if (length != entry.Length) throw new InvalidDataException("ZIP 条目长度不完整：" + entry.FullName);
        }
    }
}

internal sealed class ContentDraftSession
{
    private readonly ContentDraftStore store;
    private ContentPackage current;
    internal string Id => current.PackageId;
    internal byte[]? Revision { get; private set; }

    internal ContentDraftSession(ContentDraftStore store, ContentPackage current, byte[]? revision)
    {
        this.store = store;
        this.current = current;
        Revision = revision;
    }

    internal ContentPackage Snapshot() => ContentDraftStore.Copy(current);
    internal void Save(ContentPackage candidate) => store.Commit(this, candidate, null);
    internal string SaveAndExport(ContentPackage candidate, Func<ContentPackage, byte[]> buildZip)
    {
        ArgumentNullException.ThrowIfNull(buildZip);
        return store.Commit(this, candidate, buildZip)!;
    }

    internal void Accept(ContentPackage snapshot, byte[] revision)
    {
        current = snapshot;
        Revision = revision;
    }
}
