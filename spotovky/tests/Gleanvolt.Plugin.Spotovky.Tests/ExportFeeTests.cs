namespace Gleanvolt.Plugin.Spotovky.Tests;

public sealed class ExportFeeTests : IDisposable
{
    private readonly TestSettings _settings = new();

    public void Dispose() => _settings.Dispose();

    [Theory]
    [InlineData("0,35", 0.35)]
    [InlineData(" 0.35 ", 0.35)]
    [InlineData("0", 0)]
    [InlineData("1", 1)]
    public void ParsesFee(string text, double expected)
    {
        Assert.True(ExportFee.TryParse(text, out var fee));
        Assert.Equal((decimal)expected, fee);
    }

    [Theory]
    [InlineData("-0.1")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("1.2.3")]
    [InlineData("+0.1")]
    public void RefusesFee(string? text) => Assert.False(ExportFee.TryParse(text, out _));

    [Fact]
    public void UnsetIsZero() => Assert.Equal(0m, new ExportFee(_settings.Create()).Current);

    [Fact]
    public void NegativeSaveThrows() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExportFee(_settings.Create()).Save(-1m));

    [Fact]
    public void SavedFeeIsKept()
    {
        Assert.True(new ExportFee(_settings.Create()).Save(0.4m));

        Assert.Equal(0.4m, new ExportFee(_settings.Create()).Current);
    }

    [Fact]
    public void ConfiguredFeeIsUsed() =>
        Assert.Equal(0.25m, new ExportFee(_settings.Create(("Spotovky:ExportFee", "0.25"))).Current);

    [Fact]
    public void UnreadableConfigurationIsZero() =>
        Assert.Equal(0m, new ExportFee(_settings.Create(("Spotovky:ExportFee", "-3"))).Current);

    [Fact]
    public void ChangedOnSaveAndClear()
    {
        var fee = new ExportFee(_settings.Create());
        var raised = 0;
        fee.Changed += () => raised++;

        fee.Save(0.2m);
        fee.Clear();

        Assert.Equal(2, raised);
        Assert.Equal(0m, fee.Current);
    }
}
