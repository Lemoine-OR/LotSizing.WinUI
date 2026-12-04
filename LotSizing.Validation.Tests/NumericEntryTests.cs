using Xunit;

namespace LotSizing.Validation.Tests;

public sealed class NumericEntryTests
{
    [Theory]
    [InlineData("", true)]
    [InlineData("52", true)]
    [InlineData("5,2", false)]
    [InlineData("5.2", false)]
    [InlineData("-2", false)]
    [InlineData("+2", false)]
    [InlineData("2e1", false)]
    [InlineData("2a", false)]
    [InlineData("2\t3", false)]
    public void WholeNumberEditingRejectsNonDigits(string text, bool expected) =>
        Assert.Equal(expected, NumericEntry.IsEditable(text, decimalAllowed: false));

    [Theory]
    [InlineData("3,50", 3.5)]
    [InlineData("3.50", 3.5)]
    [InlineData("1,2e-2", 0.012)]
    public void DecimalInputUsesEitherSeparator(string text, double expected)
    {
        Assert.True(NumericEntry.TryNonNegativeDouble(text, out var value));
        Assert.Equal(expected, value, 10);
    }

    [Theory]
    [InlineData("1,2.3")]
    [InlineData("1e")]
    [InlineData("1e+")]
    [InlineData("1e999")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("1 2")]
    [InlineData("NaN")]
    public void InvalidOrIncompleteValuesCannotBeApplied(string text) =>
        Assert.False(NumericEntry.TryNonNegativeDouble(text, out _));

    [Fact]
    public void ExponentAndSignAreOnlyEditableWhereSupported()
    {
        Assert.True(NumericEntry.IsEditable("1e-", decimalAllowed: true, scientific: true));
        Assert.False(NumericEntry.IsEditable("1e-", decimalAllowed: true));
        Assert.True(NumericEntry.IsEditable("-3,5", decimalAllowed: true, signed: true));
        Assert.False(NumericEntry.IsEditable("-3,5", decimalAllowed: true));
        Assert.True(NumericEntry.TryNonNegativeDecimal("3,50", out var comma));
        Assert.True(NumericEntry.TryNonNegativeDecimal("3.50", out var dot));
        Assert.Equal(comma, dot);
    }
}
