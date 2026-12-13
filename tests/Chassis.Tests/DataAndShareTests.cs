using Chassis.Core.Data;
using Chassis.Core.Paths;
using Chassis.Core.Versioning;
using Xunit;

namespace Chassis.Tests;

[Collection("AppVersionState")]
public sealed class DataAndShareTests : IDisposable
{
    private sealed record SampleRecord(string Id, string Label, int Priority);

    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"ChassisDataTests_{Guid.NewGuid():N}");

    public void Dispose()
    {
        AppVersion.SetEntryAssemblyOverride(null);
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task JsonDataStore_PerformsCrudAndPreventsPathTraversal()
    {
        var paths = new PathService(_tempRoot);
        var store = new JsonDataStore<SampleRecord>(paths);

        var first = new SampleRecord("1", "Initial", 10);
        await store.UpsertAsync("../items", first, r => r.Id);

        var loaded = await store.LoadAllAsync("../items");
        Assert.Single(loaded);
        Assert.Equal("Initial", loaded[0].Label);
        Assert.True(File.Exists(Path.Combine(paths.DataDirectory, "items.json")));

        var updated = new SampleRecord("1", "Updated", 20);
        await store.UpsertAsync("items", updated, r => r.Id);
        loaded = await store.LoadAllAsync("items");
        Assert.Single(loaded);
        Assert.Equal("Updated", loaded[0].Label);

        await store.DeleteAsync("items", "1", r => r.Id);
        Assert.Empty(await store.LoadAllAsync("items"));
    }

    [Fact]
    public async Task PackageShareService_RoundTripsFileAndShareCode()
    {
        AppVersion.SetEntryAssemblyOverride(typeof(DataAndShareTests).Assembly);

        var share = new PackageShareService<SampleRecord>();
        var sample = new SampleRecord("item-42", "Modular Config", 5);

        var code = share.ExportToShareCode(sample);
        Assert.StartsWith("CHASSISTESTS-v1:", code);

        var decoded = share.ImportFromShareCode(code);
        Assert.Equal(sample, decoded);

        Directory.CreateDirectory(_tempRoot);
        var packPath = Path.Combine(_tempRoot, "bundle.chassispack");
        await share.ExportToFileAsync(sample, packPath);
        var imported = await share.ImportFromFileAsync(packPath);
        Assert.Equal(sample, imported);

        Assert.Throws<InvalidDataException>(() => share.ImportFromShareCode("invalid-format"));
        Assert.Throws<InvalidDataException>(() => share.ImportFromShareCode("CHASSISTESTS-v1:!!!not-base64!!!"));
        Assert.Throws<InvalidDataException>(() => share.ImportFromShareCode("CHASSISTESTS-v1:" + new string('A', 12_000_000)));
    }

    [Fact]
    public async Task JsonDataStore_QuarantinesCorruptFile_AndDisposesIdempotently()
    {
        var paths = new PathService(_tempRoot);
        using var store = new JsonDataStore<SampleRecord>(paths);

        var corruptPath = Path.Combine(paths.DataDirectory, "broken.json");
        await File.WriteAllTextAsync(corruptPath, "{ invalid json");

        var loaded = await store.LoadAllAsync("broken");
        Assert.Empty(loaded);
        Assert.False(File.Exists(corruptPath));
        Assert.NotEmpty(Directory.GetFiles(paths.DataDirectory, "broken.json.corrupt_*.bak"));

        store.Dispose();
        store.Dispose();
    }

    [Fact]
    public void PathService_SanitizeFileName_StripsInvalidAndReservedNames()
    {
        Assert.Equal("my_radio_export", PathService.SanitizeFileName("my/radio:export"));
        Assert.Equal("export", PathService.SanitizeFileName("CON"));
        Assert.Equal("fallback", PathService.SanitizeFileName("   ", "fallback"));
    }
}
