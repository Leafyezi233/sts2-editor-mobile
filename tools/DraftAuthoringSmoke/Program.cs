using System.IO.Compression;
using System.Text;
using System.Text.Json;
using STS2EditorMobile;
using STS2EditorMobile.Content;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception("Failed: " + message);
}

static T Reject<T>(Action operation) where T : Exception
{
    try { operation(); }
    catch (T ex) { return ex; }
    throw new Exception("Expected " + typeof(T).Name);
}

static CardDefinition Card(string title) => new()
{
    CardId = "same_local_id", Title = title, Effects = new() { new() },
};

static EventDefinition Event(string title) => new()
{
    EventId = "quiet_event", Title = title,
    Pages = new() { new() { Text = "结束。", IsEnd = true } },
};

static byte[] Zip(ContentPackage package)
{
    using var output = new MemoryStream();
    using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
    {
        using var entry = archive.CreateEntry("content.json").Open();
        entry.Write(JsonSerializer.SerializeToUtf8Bytes(package));
    }
    return output.ToArray();
}

var root = Path.Combine(Path.GetTempPath(), "sts2-draft-smoke-" + Guid.NewGuid().ToString("N"));
try
{
    string PathFor(string id) => Path.Combine(root, "drafts", "p-" + id, "draft.json");
    var store = new ContentDraftStore(root);
    Check(store.List().Count == 0 && store.MigrateLegacy() == null, "empty root");
    var a = store.New();
    var b = store.New();
    var a0 = a.Snapshot();
    var b0 = b.Snapshot();
    Check(a0.PackageId != b0.PackageId && a0.SchemaVersion == ContentPackage.CurrentSchemaVersion && a0.Name == "新建内容包", "stable Chinese schema 5 defaults");
    Check(store.List().Count == 0, "new sessions are not yet persisted");
    a.Save(a0);
    Check(store.Open(a0.PackageId).Snapshot().Cards.Count == 0, "empty draft can be reopened");
    Reject<ArgumentException>(() => a.SaveAndExport(a0, Zip));

    a0.Name = "甲";
    a0.Cards.Add(Card("甲牌"));
    b0.Name = "乙";
    b0.Cards.Add(Card("乙牌"));
    a.Save(a0);
    b.Save(b0);
    var a2 = new ContentDraftStore(root).Open(a0.PackageId);
    var stale = store.Open(a0.PackageId);
    var bLoaded = store.Open(b0.PackageId).Snapshot();
    Check(a2.Snapshot().CardIdentity(a0.Cards[0]) != bLoaded.CardIdentity(b0.Cards[0]), "same local card ID isolated by package ID");
    Check(bLoaded.Cards[0].Title == "乙牌", "unrelated package preserved");
    a0.Cards[0].Effects[0].Amount = 123;
    var copies = a2.Snapshot();
    copies.Cards[0].Effects[0].Amount = 345;
    Check(a2.Snapshot().Cards[0].Effects[0].Amount == 6, "deep snapshots and defensive save");
    var identityChange = a2.Snapshot();
    identityChange.PackageId = b0.PackageId;
    Reject<ArgumentException>(() => a2.Save(identityChange));
    var updated = a2.Snapshot();
    updated.Name = "甲更新";
    a2.Save(updated);
    var previousA = File.ReadAllBytes(PathFor(a0.PackageId) + ".bak");
    Check(JsonSerializer.Deserialize<ContentPackage>(previousA)!.Name == "甲", "backup contains distinct prior revision");
    a2.Save(updated);
    var noChangeZip = a2.SaveAndExport(a2.Snapshot(), Zip);
    Check(File.Exists(noChangeZip) && File.ReadAllBytes(PathFor(a0.PackageId) + ".bak").SequenceEqual(previousA),
        "unchanged saves/exports leave distinct backup intact");
    File.Delete(noChangeZip);
    Reject<InvalidOperationException>(() => stale.Save(stale.Snapshot()));
    Check(store.Open(a0.PackageId).Snapshot().Name == "甲更新", "stale writer did not overwrite");
    Reject<InvalidOperationException>(() => store.RecoverBackup(a0.PackageId));
    Check(store.Open(a0.PackageId).Snapshot().Name == "甲更新", "valid current draft never rolls back");

    var currentPath = PathFor(a0.PackageId);
    var corrupt = Encoding.UTF8.GetBytes("{bad");
    File.WriteAllBytes(currentPath, corrupt);
    Reject<InvalidDataException>(() => a2.Save(updated));
    Check(File.ReadAllBytes(currentPath).SequenceEqual(corrupt), "corruption untouched by save");
    var row = store.List().Single(x => x.Id == a0.PackageId);
    Check(row.Error != null && row.HasBackup && store.List().Single(x => x.Id == b0.PackageId).Error == null, "list isolates corrupt draft and identifies valid backup");
    store.RecoverBackup(a0.PackageId);
    var damagedPath = Directory.GetFiles(Path.GetDirectoryName(currentPath)!, "draft.corrupt-*.json").Single();
    Check(File.ReadAllBytes(damagedPath).SequenceEqual(corrupt), "explicit recovery preserved bad bytes");
    var recovered = store.Open(a0.PackageId);
    Check(recovered.Snapshot().Name == "甲", "backup retained previous complete revision");
    File.Delete(currentPath);
    Check(store.List().Single(x => x.Id == a0.PackageId).HasBackup, "backup remains discoverable without primary");
    store.RecoverBackup(a0.PackageId);

    var legacyPath = Path.Combine(root, "draft.json");
    var legacyV1 = new ContentPackage { PackageId = "con", Name = "旧牌包", Cards = new() { Card("旧牌") } };
    File.WriteAllBytes(legacyPath, Encoding.UTF8.GetPreamble().Concat(JsonSerializer.SerializeToUtf8Bytes(legacyV1)).ToArray());
    var legacyBytes = File.ReadAllBytes(legacyPath);
    Check(store.MigrateLegacy() == "con" && File.Exists(PathFor("con")), "v1 reservation-safe path without changing ID");
    Check(store.Open("con").Snapshot().SchemaVersion == ContentPackage.CurrentSchemaVersion && store.Open("con").Snapshot().CardIdentity(legacyV1.Cards[0]) == "con:same_local_id", "v1 identity retained");
    var changed = store.Open("con");
    var newLegacy = changed.Snapshot();
    newLegacy.Name = "已编辑";
    changed.Save(newLegacy);
    Check(store.MigrateLegacy() == "con" && store.Open("con").Snapshot().Name == "已编辑", "migration idempotent, does not overwrite");
    Check(File.ReadAllBytes(legacyPath).SequenceEqual(legacyBytes), "legacy bytes untouched");

    var legacyV2 = new ContentPackage { SchemaVersion = 2, PackageId = "aux", Name = "旧事件包", Events = new() { Event("旧事件") } };
    File.WriteAllBytes(legacyPath, JsonSerializer.SerializeToUtf8Bytes(legacyV2));
    Check(store.MigrateLegacy() == "aux" && store.Open("aux").Snapshot().Events.Single().Title == "旧事件" &&
        store.Open("aux").Snapshot().SchemaVersion == ContentPackage.CurrentSchemaVersion, "v2 event-only migration");
    File.WriteAllText(legacyPath, "{broken");
    Reject<InvalidDataException>(() => store.MigrateLegacy());
    Check(store.Open("aux").Snapshot().Cards.Count == 0 && store.List().All(x => x.Error == null), "invalid legacy file does not block independent packages");
    Reject<ArgumentException>(() => store.Open("../escape"));
    Reject<ArgumentException>(() => store.Open("UPPER"));

    var character = store.New();
    var characterData = character.Snapshot();
    characterData.Characters.Add(new() { CharacterId = "new_character" });
    character.Save(characterData);
    Check(store.Open(characterData.PackageId).Snapshot().Characters.Count == 1, "character-only draft");
    var eventOnly = store.Open("aux");
    var eventUpdate = eventOnly.Snapshot();
    eventUpdate.Name = "顺利发布";
    var export = eventOnly.SaveAndExport(eventUpdate, immutable =>
    {
        eventUpdate.Name = "调用期间外部副本变化";
        return Zip(immutable);
    });
    using (var archive = ZipFile.OpenRead(export))
    using (var entry = archive.GetEntry("content.json")!.Open())
    {
        var exported = JsonSerializer.Deserialize<ContentPackage>(entry)!;
        Check(exported.Name == "顺利发布" && exported.Events.Count == 1 && exported.Cards.Count == 0, "valid ZIP snapshot");
    }
    Check(store.Open("aux").Snapshot().Name == "顺利发布" && eventOnly.Snapshot().Name == "顺利发布", "draft and ZIP agree");
    var badExport = eventOnly.Snapshot();
    badExport.Name = "未发布";
    Reject<IOException>(() => eventOnly.SaveAndExport(badExport, _ => throw new IOException("模拟导出失败")));
    Reject<InvalidDataException>(() => eventOnly.SaveAndExport(badExport, p => { p.Name = "变化"; return Zip(p); }));
    Reject<InvalidDataException>(() => eventOnly.SaveAndExport(badExport, _ => new byte[] { 1, 2, 3 }));
    Check(Directory.GetFiles(root, "*.zip").Length == 1 && store.Open("aux").Snapshot().Name == "顺利发布", "builder failures leave draft and ZIP untouched");

    // Block backing up an otherwise valid draft after the ZIP has already been staged.
    var backupPath = PathFor("aux") + ".bak";
    File.Delete(backupPath);
    Directory.CreateDirectory(backupPath);
    Exception? writeFailure = null;
    try { eventOnly.SaveAndExport(badExport, Zip); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { writeFailure = ex; }
    Check(writeFailure != null, "backup write failure surfaced");
    Check(Directory.GetFiles(root, "*.zip").Length == 1 && store.Open("aux").Snapshot().Name == "顺利发布" &&
        !Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).Any(), "write failure cleaned temps and published no ZIP");
    Directory.Delete(backupPath);
    eventOnly.Save(badExport);
    Check(store.Open("aux").Snapshot().Name == "未发布", "same session can retry a failed write");

    // Fail the final publication after the draft is committed. The UI can
    // refresh from the updated session, then retry without applying Add twice.
    var failPublication = true;
    var publicationStore = new ContentDraftStore(root, (staged, target) =>
    {
        if (failPublication)
        {
            // Force the actual no-overwrite rename to fail. The sentinel is
            // not a ZIP created by the store and must not be replaced.
            Directory.CreateDirectory(target);
            try { File.Move(staged, target); }
            finally { Directory.Delete(target); }
        }
        else File.Move(staged, target);
    });
    var postCommit = publicationStore.Open("aux");
    var newEvent = postCommit.Snapshot();
    newEvent.Events.Add(new EventDefinition
    {
        EventId = "unique_added_event", Title = "新事件", Pages = new() { new() { Text = "结束。", IsEnd = true } },
    });
    var publicationError = Reject<DraftSavedExportException>(() => postCommit.SaveAndExport(newEvent, Zip));
    Check(publicationError.InnerException is IOException or UnauthorizedAccessException, "rename failure preserves cause");
    Check(store.Open("aux").Snapshot().Events.Count == 2 && postCommit.Snapshot().Events.Count == 2 &&
        Directory.GetFiles(root, "*.zip").Length == 1 &&
        !Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).Any(),
        "publication failure leaves saved state and removes staged ZIP");
    var lastDistinct = File.ReadAllBytes(backupPath);
    Check(JsonSerializer.Deserialize<ContentPackage>(lastDistinct)!.Events.Count == 1,
        "failed publication preserved distinct previous draft");
    failPublication = false;
    var retried = postCommit.SaveAndExport(postCommit.Snapshot(), Zip);
    using (var archive = ZipFile.OpenRead(retried))
    using (var entry = archive.GetEntry("content.json")!.Open())
    {
        var exported = JsonSerializer.Deserialize<ContentPackage>(entry)!;
        Check(exported.Events.Count == 2 && exported.Events.Count(e => e.EventId == "unique_added_event") == 1,
            "retry from committed snapshot exports new event once");
    }
    Check(Directory.GetFiles(root, "*.zip").Length == 2 && File.ReadAllBytes(backupPath).SequenceEqual(lastDistinct),
        "retry alone publishes another ZIP without overwriting the last distinct backup");

    // Simulate the on-disk lock held by a different writer.
    using (new FileStream(Path.Combine(root, ".draft-writer.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        Reject<IOException>(() => eventOnly.Save(badExport));

    if (!OperatingSystem.IsWindows()) // CI Windows might not allow creating test symlinks.
    {
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        Directory.CreateSymbolicLink(Path.Combine(root, "drafts", "p-link"), outside);
        Reject<IOException>(() => store.Open("link"));
        Check(store.List().Single(x => x.Id == "link").Error != null && !Directory.EnumerateFileSystemEntries(outside).Any(),
            "unsafe link isolated; no writes beyond draft directory");
    }

    Console.WriteLine("Draft authoring smoke passed.");
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
}
