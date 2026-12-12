using System.Buffers.Binary;

namespace TrailerLiveries;

internal sealed class Design
{
    public readonly string Id, Name, File;
    public readonly int? Rgb;

    public Design(string id, string name, int? rgb = null, string file = null)
    {
        Id = id;
        Name = name;
        Rgb = rgb;
        File = file;
    }

    public static readonly Design Sand = new("sand", "Factory sand");
    private static readonly Design[] BuiltIns = {
        Sand, new("white", "Chalk white", 0xEEECE6), new("red", "Brick red", 0xAC4238),
        new("green", "Forest green", 0x456448), new("dark", "Graphite", 0x393F46),
        new("stripes", "Sand stripes")
    };

    public static List<Design> ForSize(string directory)
    {
        var designs = new List<Design>(BuiltIns);
        if (Directory.Exists(directory))
            foreach (var file in Directory.EnumerateFiles(directory)
                .Where(f => Path.GetExtension(f).Equals(".png", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ThenBy(f => f, StringComparer.Ordinal))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                designs.Add(new Design("file/" + name, name, file: file));
            }
        return designs;
    }

    public static IEnumerable<Design> After(List<Design> designs, string current)
    {
        int start = designs.FindIndex(d => d.Id == current);
        for (int i = 1; i <= designs.Count; i++)
            yield return designs[(start + i) % designs.Count];
    }

    public byte[] ReadPng(string size)
    {
        using var stream = File == null
            ? typeof(Design).Assembly.GetManifestResourceStream($"Stripes.{size}.png")
            : System.IO.File.OpenRead(File);
        if (stream == null || stream.Length < 33 || stream.Length > 32 * 1024 * 1024)
            throw new InvalidDataException("Missing PNG or unsupported file length");
        using var reader = new BinaryReader(stream);
        var header = reader.ReadBytes(24);
        if (!header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
            BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8)) != 13 ||
            BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(12)) != 0x49484452)
            throw new InvalidDataException("Expected a PNG image");
        uint width = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(16));
        uint height = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(20));
        if (width != height || width == 0 || width > 2048)
            throw new InvalidDataException("Expected a square PNG up to 2048 × 2048");
        stream.Position = 0;
        return reader.ReadBytes(checked((int)stream.Length));
    }

    public static bool MainPanel(string size, string name) => size switch
    {
        "S" => name == "Dark_Green_Greyw/Wrap",
        "M" => name is "Material.006" or "Material.009",
        "L" => name is "Material.009" or "MAT_POSTER_LEFT_BODY",
        _ => false
    };
}
