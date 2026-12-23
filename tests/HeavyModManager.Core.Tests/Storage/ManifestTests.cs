using HeavyModManager.Core.Storage;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HeavyModManager.Core.Tests.Storage;

public class ManifestTests
{
    private static readonly ManifestEntry boot = Entry("boot");
    private static readonly ManifestEntry menu = Entry("menu");

    [Fact]
    public void Entries_AnyOrder_AreSortedAndKeepTheirSpelling()
    {
        Manifest manifest = new([new("sys/main.dol", boot), new("files/mnu5.HIP", menu), new("files/Boot.HIP", boot)]);

        Assert.Equal(["files/Boot.HIP", "files/mnu5.HIP", "sys/main.dol"], manifest.Entries.Keys);
    }

    [Fact]
    public void Entries_LookupInAnotherCase_FindsTheFile()
    {
        Manifest manifest = new([new("files/boot.HIP", boot)]);

        Assert.Equal(boot, manifest.Entries["FILES/BOOT.hip"]);
    }

    [Theory]
    [InlineData("../boot.HIP")]
    [InlineData("files/CON")]
    public void Constructor_UnsafePath_ThrowsInvalidDataException(string path)
    {
        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => new Manifest([new(path, boot)]));

        Assert.Contains(path, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("files/boot.HIP", "files/boot.HIP")]
    [InlineData("files/boot.HIP", "files/BOOT.HIP")]
    [InlineData("files/boot", "files/boot/a.HIP")]
    [InlineData("files/a/b/c.HIP", "FILES/A")]
    public void Constructor_ConflictingPaths_ThrowsInvalidDataException(string first, string second) =>
        Assert.Throws<InvalidDataException>(() => new Manifest([new(first, boot), new(second, boot)]));

    [Fact]
    public void Constructor_NegativeSize_ThrowsInvalidDataException() =>
        Assert.Throws<InvalidDataException>(() => new Manifest([new("files/boot.HIP", boot with { Size = -1 })]));

    [Fact]
    public void Identity_KnownFiles_MatchesTheFixedFormat()
    {
        Manifest manifest = new([new("sys/main.dol", menu), new("files/boot.HIP", boot)]);

        string lines = $"FILES/BOOT.HIP\t{boot.Hash}\t{boot.Size}\nSYS/MAIN.DOL\t{menu.Hash}\t{menu.Size}\n";
        Assert.Equal(new ContentHash(SHA256.HashData(Encoding.UTF8.GetBytes(lines))), manifest.Identity);
    }

    [Fact]
    public void Identity_DifferentOrderAndCase_IsEqual()
    {
        Manifest manifest = new([new("files/boot.HIP", boot), new("files/mnu5.HIP", menu)]);
        Manifest respelled = new([new("FILES/MNU5.hip", menu), new("Files/Boot.hip", boot)]);

        Assert.Equal(manifest.Identity, respelled.Identity);
    }

    [Fact]
    public void Identity_DifferentPathHashOrSize_IsDifferent()
    {
        Manifest[] manifests =
        [
            new([]),
            new([new("files/boot.HIP", boot)]),
            new([new("files/boot2.HIP", boot)]),
            new([new("files/boot.HIP", boot with { Hash = menu.Hash })]),
            new([new("files/boot.HIP", boot with { Size = boot.Size + 1 })]),
        ];

        Assert.Distinct(manifests.Select(manifest => manifest.Identity));
    }

    [Fact]
    public void Serialize_Manifest_MapsPathsToHashAndSize()
    {
        Manifest manifest = new([new("files/boot.HIP", boot)]);

        string json = JsonSerializer.Serialize(manifest);

        Assert.Equal($$$"""{"files/boot.HIP":{"hash":"{{{boot.Hash}}}","size":{{{boot.Size}}}}}""", json);
    }

    [Fact]
    public void Deserialize_SerializedManifest_KeepsEntriesAndIdentity()
    {
        Manifest manifest = new([new("files/boot.HIP", boot), new("files/スポンジ.HIP", menu)]);

        Manifest read = JsonSerializer.Deserialize<Manifest>(JsonSerializer.Serialize(manifest))!;

        Assert.Equal(manifest.Entries, read.Entries);
        Assert.Equal(manifest.Identity, read.Identity);
    }

    [Theory]
    [InlineData("""{"../boot.HIP":{"hash":"HASH","size":4}}""")]
    [InlineData("""{"a":{"hash":"HASH","size":4},"a":{"hash":"HASH","size":4}}""")]
    [InlineData("""{"a":{"hash":"HASH","size":4},"A":{"hash":"HASH","size":4}}""")]
    [InlineData("""{"a":{"hash":"HASH"}}""")]
    [InlineData("""{"a":{"size":4}}""")]
    [InlineData("""{"a":{"hash":"abc","size":4}}""")]
    [InlineData("""{"a":{"hash":null,"size":4}}""")]
    [InlineData("""{"a":{"hash":"HASH","size":-4}}""")]
    [InlineData("""{"a":""")]
    [InlineData("[]")]
    public void Deserialize_DamagedManifest_ThrowsJsonException(string json)
    {
        string damaged = json.Replace("HASH", boot.Hash.ToString(), StringComparison.Ordinal);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Manifest>(damaged));
    }

    private static ManifestEntry Entry(string contents) =>
        new(new(SHA256.HashData(Encoding.UTF8.GetBytes(contents))), contents.Length);
}
