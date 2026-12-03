using System.Text;

namespace ParaWorkspace.Desktop.Core;

public sealed class AgentAttachment
{
    public const int MaxCount = 4;
    public const int MaxFileBytes = 4 * 1024 * 1024;
    public const int MaxTextBytes = 64 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private AgentAttachment(string name, string? text, string? imageMediaType, ReadOnlyMemory<byte> image)
    {
        Name = name;
        Text = text;
        ImageMediaType = imageMediaType;
        Image = image;
    }

    public string Name { get; }
    public string? Text { get; }
    public string? ImageMediaType { get; }
    public ReadOnlyMemory<byte> Image { get; }

    public static AgentAttachment Read(string name, byte[] bytes)
    {
        name = Path.GetFileName(name);
        if (bytes.Length == 0 || bytes.Length > MaxFileBytes)
            throw new InvalidDataException("文件为空或超过 4 MB。");

        ReadOnlySpan<byte> data = bytes;
        ReadOnlySpan<byte> png = [137, 80, 78, 71, 13, 10, 26, 10];
        ReadOnlySpan<byte> jpeg = [255, 216, 255];
        var mediaType = data.StartsWith(png) ? "image/png"
            : data.StartsWith(jpeg) ? "image/jpeg"
            : data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8) ? "image/webp"
            : null;

        if (mediaType is not null)
            return new(name, null, mediaType, bytes);

        const string supportedFormats = "请选择 PNG、JPEG、WebP 图片或 UTF-8 文本文件。";
        if (Path.GetExtension(name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp" or ".pdf" or ".docx")
            throw new InvalidDataException(supportedFormats);
        if (data.Length > MaxTextBytes)
            throw new InvalidDataException("文本文件超过 64 KB。");

        string text;
        try
        {
            text = StrictUtf8.GetString(data).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException(supportedFormats, ex);
        }

        if (text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            throw new InvalidDataException(supportedFormats);

        return new(name, text, null, ReadOnlyMemory<byte>.Empty);
    }
}
