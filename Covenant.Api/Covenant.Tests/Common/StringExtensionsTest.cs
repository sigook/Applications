using Covenant.Common.Utils.Extensions;
using Xunit;

namespace Covenant.Tests.Common;

public class StringExtensionsTest
{
    [Theory]
    [InlineData("Québec", "Quebec")]
    [InlineData("Montréal", "Montreal")]
    [InlineData("Toronto", "Toronto")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void RemoveDiacritics(string value, string expected) => Assert.Equal(expected, value.RemoveDiacritics());

    [Theory]
    [InlineData("123 Main St, Montréal QC", "Montreal", true)]
    [InlineData("123 Main St, Montreal QC", "Montréal", true)]
    [InlineData("123 MAIN ST, TORONTO ON", "toronto", true)]
    [InlineData("123 Main St, Toronto ON", "Ottawa", false)]
    [InlineData("", "Toronto", false)]
    [InlineData("123 Main St", "", false)]
    [InlineData(null, "Toronto", false)]
    [InlineData("123 Main St", null, false)]
    public void ContainsNormalized(string source, string value, bool expected) => Assert.Equal(expected, source.ContainsNormalized(value));

    [Theory]
    [InlineData("operator forklift", true)]
    [InlineData("FORKLIFT montréal", true)]
    [InlineData("  1234  ", true)]
    [InlineData("forklift toronto", false)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public void MatchesSearch(string term, bool expected) =>
        Assert.Equal(expected, term.MatchesSearch("Forklift Operator", "1234", "Montreal, QC", null));

    [Theory]
    [InlineData("general labour", true)]
    [InlineData("genral labor", true)]
    [InlineData("genearl", true)]
    [InlineData("labor, general", true)]
    [InlineData("rockvile", true)]
    [InlineData("Rockville, VA", true)]
    [InlineData("2506", true)]
    [InlineData("2507", false)]
    [InlineData("ro", false)]
    [InlineData("welder", false)]
    [InlineData("general welder", false)]
    [InlineData(" , ", true)]
    [InlineData(null, true)]
    public void MatchesApproximately(string term, bool expected) =>
        Assert.Equal(expected, term.MatchesApproximately("General Labor Night", "2506", "ROCKVILLE VIRGINIA", "VA", null));
}
