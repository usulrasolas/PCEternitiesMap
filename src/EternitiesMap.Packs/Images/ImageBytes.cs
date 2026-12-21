namespace EternitiesMap.Packs.Images;

/// <summary>Shared limits and signature checks for downloaded images (client and disk cache).</summary>
internal static class ImageBytes
{
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>".jpg" or ".png" from the leading signature, or null when the bytes are neither.</summary>
    public static string? ExtensionFor(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
        if (b.Length >= 4 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return ".png";
        return null;
    }
}
