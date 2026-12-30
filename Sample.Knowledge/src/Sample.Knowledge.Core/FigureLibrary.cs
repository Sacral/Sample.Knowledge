using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Sample.Knowledge.Core;

public sealed record ImageReference(string ImageId, string Alt, string Sha256, string MimeType = "image/png");

// Only published references can address content. The client never supplies a file name.
public sealed class FigureLibrary(string root)
{
    const int MaxBytes = 2 * 1024 * 1024;
    readonly Dictionary<string, (string Source, ImageReference Ref)> entries = new();
    static readonly Regex Inline = new(@"^!\[([^\[\]\r\n]{1,120})\]\(\.\./assets/([a-z0-9-]+\.png)\)$");
    public static string Location(string state) =>
        Environment.GetEnvironmentVariable("SHOP_IMAGE_DIR") ?? Path.Combine(state, "images");

    static byte[] ReadFile(string dir, string file)
    {
        var info = new FileInfo(Path.Combine(dir, file));
        if (!info.Exists || info.Length is <= 0 or > MaxBytes ||
            File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint) ||
            info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Invalid or missing illustration.");
        using var stream = info.OpenRead();
        byte[] data = new byte[checked((int)info.Length)];
        stream.ReadExactly(data);
        return data;
    }

    static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    // The small Markdown dialect requires a standalone image line in a prose chunk.
    public Section Attach(Section section)
    {
        if (!section.Text.Contains("![")) return section;
        var text = new List<string>();
        var refs = new List<ImageReference>();
        foreach (string line in section.Text.Split('\n'))
        {
            if (!line.Contains("![")) { text.Add(line); continue; }
            var m = Inline.Match(line.Trim());
            if (!m.Success || string.IsNullOrWhiteSpace(m.Groups[1].Value) || refs.Count >= 4 ||
                section.Path.Count(c => c == '/') != 1)
                throw new InvalidDataException($"Bad image declaration at {section.Key}");
            string alt = m.Groups[1].Value, name = m.Groups[2].Value;
            var data = ReadFile(Path.Combine(root, "assets"), name);
            if (data.Length < 33 || data[0] != 0x89 || !data.AsSpan(1, 7).SequenceEqual("PNG\r\n\u001a\n"u8) ||
                !data.AsSpan(12, 4).SequenceEqual("IHDR"u8) ||
                BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(16)) is 0 or > 4096 ||
                BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(20)) is 0 or > 4096 ||
                !data.AsSpan(data.Length - 8, 4).SequenceEqual("IEND"u8))
                throw new InvalidDataException($"Expected a bounded PNG at {section.Key}");
            if (section.Meta.State != "Current") continue;
            string sha = Digest(data);
            string id = "img-" + Catalog.Hash($"{section.Key}|{refs.Count}|{name}|{sha}")[..32].ToLowerInvariant();
            var reference = new ImageReference(id, alt, sha);
            entries.Add(id, (name, reference));
            refs.Add(reference);
        }
        if (!text.Any(t => !string.IsNullOrWhiteSpace(t)))
            throw new InvalidDataException($"Keep each figure with the text it explains at {section.Key}");
        return section with { Text = string.Join('\n', text), Images = refs.ToArray() };
    }

    // A complete, verified object set must exist before the edition pointer can move.
    public void Publish(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var (file, reference) in entries.Values)
        {
            string name = reference.Sha256 + ".png";
            var path = Path.Combine(directory, name);
            if (File.Exists(path) && Digest(ReadFile(directory, name)) == reference.Sha256) continue;
            var bytes = ReadFile(Path.Combine(root, "assets"), file);
            if (Digest(bytes) != reference.Sha256) throw new InvalidDataException("Image changed during ingestion.");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                if (Digest(ReadFile(directory, Path.GetFileName(temp))) != reference.Sha256)
                    throw new InvalidDataException("Image copy failed verification.");
                File.Move(temp, path, true);
            }
            finally { File.Delete(temp); }
        }
    }

    internal byte[] Read(ImageReference reference, string? directory)
    {
        var data = directory == null
            ? ReadFile(Path.Combine(root, "assets"), entries[reference.ImageId].Source)
            : ReadFile(directory, reference.Sha256 + ".png");
        if (Digest(data) != reference.Sha256) throw new InvalidDataException("Image unavailable.");
        return data;
    }

    public string LegacySvg(Header header)
    {
        if (header.State != "Current" || header.Image == null ||
            !Regex.IsMatch(header.Image, @"\Aassets/[a-z0-9-]+\.svg\z"))
            throw new InvalidDataException("Diagram unavailable.");
        return System.Text.Encoding.UTF8.GetString(ReadFile(Path.Combine(root, "assets"), Path.GetFileName(header.Image)));
    }
}

public sealed record RetrievedFigure(Section Source, ImageReference Reference, byte[] Bytes);

public sealed class ImageReader(Catalog catalog, string? state = null, string? directory = null, string? model = null)
{
    public RetrievedFigure Get(string imageId, Scope scope)
    {
        if (state != null)
        {
            var edition = Edition.Read(state);
            if (edition == null || edition.Model != model || edition.Revision != catalog.Revision || directory == null)
                throw new InvalidDataException("Image unavailable.");
        }
        if (scope.Component != null) scope = scope with { Component = catalog.Resolve(scope.Component).Id };
        foreach (var section in catalog.Docs.SelectMany(d => d.Sections).Where(scope.Allows))
        {
            if (section.Meta.State != "Current") continue;
            foreach (var reference in section.Images)
                if (reference.ImageId == imageId)
                    return new(section, reference, catalog.Figures.Read(reference, directory));
        }
        throw new InvalidDataException("Image unavailable.");
    }
}
