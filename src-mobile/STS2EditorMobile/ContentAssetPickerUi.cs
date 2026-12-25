#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using STS2EditorMobile.Content;

namespace STS2EditorMobile;

// Mobile-friendly local PNG asset picker (no desktop FileDialog).
// Scans user://sts2-content-editor/assets/ and keeps package.Assets synchronized with active references.
internal static class ContentAssetPickerUi
{
    internal const string AssetsVirtualDir = "user://sts2-content-editor/assets";

    internal static string AssetsDirectory()
    {
        string path = ProjectSettings.GlobalizePath(AssetsVirtualDir);
        try { Directory.CreateDirectory(path); } catch { }
        return path;
    }

    internal sealed class AssetSelectionState
    {
        public string? AssetId { get; private set; }
        public AssetEntryDefinition? Entry { get; private set; }
        private readonly Label _statusLabel;
        private readonly TextureRect _previewRect;
        private readonly string _usage;

        public AssetSelectionState(string usage, Label statusLabel, TextureRect previewRect)
        {
            _usage = usage;
            _statusLabel = statusLabel;
            _previewRect = previewRect;
        }

        public void Set(string? assetId, IReadOnlyList<AssetEntryDefinition>? knownAssets)
        {
            AssetId = string.IsNullOrWhiteSpace(assetId) ? null : assetId;
            Entry = AssetId == null ? null : knownAssets?.FirstOrDefault(a => string.Equals(a.AssetId, AssetId, StringComparison.Ordinal));
            RefreshVisual();
        }

        public void SetEntry(AssetEntryDefinition? entry)
        {
            Entry = entry;
            AssetId = entry?.AssetId;
            RefreshVisual();
        }

        public void RefreshVisual()
        {
            if (AssetId == null)
            {
                _statusLabel.Text = "当前素材：使用游戏默认占位图";
                _previewRect.Texture = null;
                _previewRect.Visible = false;
                return;
            }
            string file = Entry?.FileName ?? "(已绑定)";
            _statusLabel.Text = $"当前素材：{file} [{AssetId}]";
            if (Entry != null)
            {
                var tex = TryLoadPreviewTexture(Path.Combine(AssetsDirectory(), Entry.FileName));
                _previewRect.Texture = tex;
                _previewRect.Visible = tex != null;
            }
            else
            {
                _previewRect.Texture = null;
                _previewRect.Visible = false;
            }
        }

        public string Usage => _usage;
    }

    internal static AssetSelectionState AddPickerSection(
        CanvasLayer parentLayer,
        VBoxContainer host,
        string sectionTitle,
        string usage,
        string? initialAssetId,
        IReadOnlyList<AssetEntryDefinition> initialAssets)
    {
        var section = ContentUiLayout.Section(host, sectionTitle);
        var status = new Label
        {
            Name = $"asset_status_{usage}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        section.AddChild(status);

        int previewSide = ContentUiLayout.Pixels(112);
        var preview = new TextureRect
        {
            Name = $"asset_preview_{usage}",
            CustomMinimumSize = new Vector2(previewSide, previewSide),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Visible = false
        };
        section.AddChild(preview);

        var state = new AssetSelectionState(usage, status, preview);
        state.Set(initialAssetId, initialAssets);

        var row = new HBoxContainer();
        section.AddChild(row);
        row.AddChild(ContentUiLayout.CompactButton("选择本地 PNG", () =>
            OpenPicker(parentLayer, usage, chosen => state.SetEntry(chosen))));
        row.AddChild(ContentUiLayout.CompactButton("恢复默认图", () => state.SetEntry(null)));
        return state;
    }

    internal static void ApplyToPackage(ContentPackage package, AssetSelectionState state)
    {
        if (state.Entry != null)
        {
            package.SchemaVersion = ContentPackage.CurrentSchemaVersion;
            int byId = package.Assets.FindIndex(a => string.Equals(a.AssetId, state.Entry.AssetId, StringComparison.Ordinal));
            if (byId >= 0) package.Assets[byId] = CloneEntry(state.Entry);
            else
            {
                // Keep unique FileName invariant if the same PNG was previously registered under another ID.
                package.Assets.RemoveAll(a => string.Equals(a.FileName, state.Entry.FileName, StringComparison.Ordinal));
                package.Assets.Add(CloneEntry(state.Entry));
            }
        }
        PruneUnusedAssets(package);
    }

    internal static void PruneUnusedAssets(ContentPackage package)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in package.Cards) if (!string.IsNullOrWhiteSpace(c.CustomArtAssetId)) used.Add(c.CustomArtAssetId);
        foreach (var r in package.Relics) if (!string.IsNullOrWhiteSpace(r.CustomArtAssetId)) used.Add(r.CustomArtAssetId);
        foreach (var e in package.Events) if (!string.IsNullOrWhiteSpace(e.CustomArtAssetId)) used.Add(e.CustomArtAssetId);
        package.Assets.RemoveAll(a => a == null || !used.Contains(a.AssetId));
    }

    private static AssetEntryDefinition CloneEntry(AssetEntryDefinition source) => new()
    {
        AssetId = source.AssetId,
        FileName = source.FileName,
        Usage = source.Usage,
        Sha256 = source.Sha256
    };

    private static Texture2D? TryLoadPreviewTexture(string fullPath)
    {
        try
        {
            if (!File.Exists(fullPath)) return null;
            var attrs = File.GetAttributes(fullPath);
            if ((attrs & FileAttributes.ReparsePoint) != 0) return null;
            var info = new FileInfo(fullPath);
            if (info.Length > PngAssetGuard.MaxFileBytes) return null;
            byte[] bytes = File.ReadAllBytes(fullPath);
            PngAssetGuard.ValidatePngBytes(bytes, out _, out _);
            var image = new Godot.Image();
            if (image.LoadPngFromBuffer(bytes) != Error.Ok) return null;
            return ImageTexture.CreateFromImage(image);
        }
        catch { return null; }
    }

    internal static void OpenPicker(CanvasLayer parentLayer, string usage, Action<AssetEntryDefinition?> onSelected)
    {
        var layer = ContentAuthoringUi.Screen(parentLayer, 175);
        layer.Name = "AssetPickerScreen";
        var notice = ContentAuthoringUi.Notice();
        void Close() { ContentUiLayout.HideSoftKeyboard(); layer.QueueFree(); }
        var body = ContentUiLayout.CreateBody(layer, "选择本地 PNG 素材", Close, notice);

        string dir = AssetsDirectory();
        body.AddChild(new Label
        {
            Text = $"扫描目录：{AssetsVirtualDir}/\n实际路径：{dir}\n要求：文件名仅限小写字母/数字/下划线/短横线且以 .png 结尾；≤512KB；≤1024×1024。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        });

        var list = new VBoxContainer { Name = "asset_picker_list" };
        var topRow = new HBoxContainer();
        body.AddChild(topRow);
        void Refresh()
        {
            foreach (var child in list.GetChildren()) { list.RemoveChild(child); child.QueueFree(); }
            Directory.CreateDirectory(dir);
            int validCount = 0;
            int skippedCount = 0;
            string? firstSkipReason = null;

            string[] files;
            try { files = Directory.GetFiles(dir, "*.png", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.Ordinal).ToArray(); }
            catch (Exception ex)
            {
                notice.Text = "无法读取素材目录：" + ex.Message;
                return;
            }

            foreach (var fullPath in files)
            {
                string fileName = Path.GetFileName(fullPath);
                if (!PngAssetGuard.IsValidFileName(fileName))
                {
                    skippedCount++;
                    firstSkipReason ??= $"{fileName}（文件名不合法，仅允许小写字母/数字/_/-）";
                    continue;
                }
                try
                {
                    var attrs = File.GetAttributes(fullPath);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                    {
                        skippedCount++;
                        firstSkipReason ??= $"{fileName}（不支持符号链接）";
                        continue;
                    }
                    var info = new FileInfo(fullPath);
                    if (info.Length > PngAssetGuard.MaxFileBytes)
                    {
                        skippedCount++;
                        firstSkipReason ??= $"{fileName}（超过 512KB）";
                        continue;
                    }
                    byte[] bytes = File.ReadAllBytes(fullPath);
                    PngAssetGuard.ValidatePngBytes(bytes, out int w, out int h);
                    var image = new Godot.Image();
                    var err = image.LoadPngFromBuffer(bytes);
                    if (err != Error.Ok)
                    {
                        skippedCount++;
                        firstSkipReason ??= $"{fileName}（Godot 解码失败：{err}）";
                        continue;
                    }
                    var tex = ImageTexture.CreateFromImage(image);
                    string sha = PngAssetGuard.ComputeSha256Hex(bytes);
                    string assetId = PngAssetGuard.DeriveAssetId(fileName, usage);
                    var entry = new AssetEntryDefinition
                    {
                        AssetId = assetId,
                        FileName = fileName,
                        Usage = usage,
                        Sha256 = sha
                    };

                    var card = ContentUiLayout.Section(list, $"{fileName}（{w}×{h} · {Math.Max(1, bytes.Length / 1024)} KB）");
                    int side = ContentUiLayout.Pixels(96);
                    card.AddChild(new TextureRect
                    {
                        Texture = tex,
                        CustomMinimumSize = new Vector2(side, side),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                    });
                    card.AddChild(ContentUiLayout.ActionButton("选择此素材", () =>
                    {
                        Close();
                        onSelected(entry);
                    }));
                    validCount++;
                }
                catch (Exception ex)
                {
                    skippedCount++;
                    firstSkipReason ??= $"{fileName}（{ex.Message}）";
                }
            }

            if (validCount == 0)
            {
                list.AddChild(new Label
                {
                    Text = "当前目录还没有可用的 PNG 素材。把合法 .png 文件复制到上方目录后点击「刷新列表」。",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                });
            }
            notice.Text = skippedCount > 0
                ? $"已发现 {validCount} 个可用素材；已跳过 {skippedCount} 个不合规文件（例如：{firstSkipReason}）。"
                : $"已发现 {validCount} 个可用素材。";
        }

        topRow.AddChild(ContentUiLayout.CompactButton("刷新列表", Refresh));
        topRow.AddChild(ContentUiLayout.CompactButton("清除素材", () =>
        {
            Close();
            onSelected(null);
        }));
        body.AddChild(list);
        body.AddChild(ContentUiLayout.ActionButton("返回编辑", Close));
        Refresh();
    }
}
