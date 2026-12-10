namespace Gleanvolt.Plugin.Spotovky.Tests;

/// <summary>The import fee: its own setting beside the export fee, with the same rules.</summary>
public sealed class ImportFeeTests : IDisposable
{
    private readonly TestSettings _settings = new();

    public void Dispose() => _settings.Dispose();

    [Fact]
    public void UnsetIsZero() => Assert.Equal(0m, new ImportFee(_settings.Create()).Current);

    [Fact]
    public void ConfiguredFeeIsUsed() =>
        Assert.Equal(0.45m, new ImportFee(_settings.Create(("Spotovky:ImportFee", "0.45"))).Current);

    [Fact]
    public void SavedApartFromTheExportFee()
    {
        Assert.True(new ImportFee(_settings.Create()).Save(0.5m));

        Assert.Equal(0.5m, new ImportFee(_settings.Create()).Current);
        Assert.Equal(0m, new ExportFee(_settings.Create()).Current);
    }
}
