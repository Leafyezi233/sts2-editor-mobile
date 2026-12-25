#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using Godot;
using STS2EditorMobile.Content;

namespace Sts2ContentRuntime;

internal static class ContentAssetLoader
{
    private static readonly ConcurrentDictionary<string, Texture2D?> Cache = new(StringComparer.Ordinal);

    internal static Texture2D? LoadTexture(string? assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId)) return null;
        return Cache.GetOrAdd(assetId, DecodeTexture);
    }

    private static Texture2D? DecodeTexture(string assetId)
    {
        try
        {
            var entry = PackageData.Current.Assets.FirstOrDefault(a => string.Equals(a.AssetId, assetId, StringComparison.Ordinal));
            if (entry == null)
            {
                Console.WriteLine($"[Sts2Content {PackageData.Current.PackageId}] asset '{assetId}' not declared in Assets.");
                return null;
            }
            if (!PngAssetGuard.IsValidFileName(entry.FileName))
            {
                Console.WriteLine($"[Sts2Content {PackageData.Current.PackageId}] asset '{assetId}' has invalid filename '{entry.FileName}'.");
                return null;
            }
            using var stream = typeof(ContentAssetLoader).Assembly.GetManifestResourceStream("assets/" + entry.FileName);
            if (stream == null)
            {
                Console.WriteLine($"[Sts2Content {PackageData.Current.PackageId}] missing embedded resource 'assets/{entry.FileName}'.");
                return null;
            }
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            byte[] bytes = ms.ToArray();
            PngAssetGuard.ValidatePngBytes(bytes, out _, out _);
            string actualHash = PngAssetGuard.ComputeSha256Hex(bytes);
            if (!string.Equals(actualHash, entry.Sha256, StringComparison.Ordinal))
            {
                Console.WriteLine($"[Sts2Content {PackageData.Current.PackageId}] SHA256 mismatch for asset '{assetId}'.");
                return null;
            }
            var image = new Image();
            var error = image.LoadPngFromBuffer(bytes);
            if (error != Error.Ok)
            {
                Console.WriteLine($"[Sts2Content {PackageData.Current.PackageId}] Godot failed to decode PNG '{entry.FileName}': {error}");
                return null;
            }
            return ImageTexture.CreateFromImage(image);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Sts2Content {PackageData.Current.PackageId}] asset '{assetId}' load failed (falling back to placeholder): {ex.Message}");
            return null;
        }
    }
}
