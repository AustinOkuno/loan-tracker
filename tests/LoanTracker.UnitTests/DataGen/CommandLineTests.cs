using LoanTracker.DataGen;

namespace LoanTracker.UnitTests.DataGen;

public class CommandLineTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public void Parse_AllOptions()
    {
        var result = CommandLine.Parse(
            ["--lender", "hcfcu", "--rows", "100000", "--error-rate", "0.05", "--seed", "7", "--as-of", "2026-12-01", "--out", "out/dir", "--messy"],
            Today);

        var options = Assert.IsType<LoanTracker.DataGen.Model.GeneratorOptions>(result.Options);
        Assert.Equal(["HCFCU"], options.Lenders);
        Assert.Equal(100_000, options.Rows);
        Assert.Equal(0.05, options.ErrorRate);
        Assert.Equal(7, options.Seed);
        Assert.Equal(new DateOnly(2026, 12, 1), options.AsOf);
        Assert.Equal("out/dir", options.OutputDirectory);
        Assert.True(options.Messy);
    }

    [Fact]
    public void Parse_Defaults_UseAllLendersAndToday()
    {
        var options = CommandLine.Parse([], Today).Options!;

        Assert.Equal(["ACB", "HCFCU", "GCS"], options.Lenders);
        Assert.Equal(Today, options.AsOf);
        Assert.Equal(42, options.Seed);
        Assert.False(options.Messy);
    }

    [Theory]
    [InlineData("--lender", "BOA")]
    [InlineData("--rows", "-1")]
    [InlineData("--error-rate", "1.5")]
    [InlineData("--as-of", "12/01/2026")]
    [InlineData("--seed", "abc")]
    [InlineData("--bogus", "1")]
    public void Parse_RejectsBadInput(string name, string value)
    {
        var result = CommandLine.Parse([name, value], Today);

        Assert.Null(result.Options);
        Assert.False(string.IsNullOrEmpty(result.Error));
    }

    [Fact]
    public void Parse_MissingValue_IsAnError()
    {
        Assert.Null(CommandLine.Parse(["--rows"], Today).Options);
    }

    [Fact]
    public void Parse_Help()
    {
        Assert.True(CommandLine.Parse(["--help"], Today).ShowHelp);
    }
}
