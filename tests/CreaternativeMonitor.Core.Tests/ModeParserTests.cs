using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class ModeParserTests
{
    [Theory]
    [InlineData("auto", Mode.Auto)]
    [InlineData("cpu_freq", Mode.CpuFrequency)]
    [InlineData("cpu_fan", Mode.CpuFan)]
    [InlineData("gpu", Mode.Gpu)]
    [InlineData("psu", Mode.Psu)]
    public void Parse_KnownStrings_ReturnsMode(string input, Mode expected)
    {
        Assert.Equal(expected, ModeParser.Parse(input));
    }

    [Fact]
    public void Parse_Unknown_ReturnsNull()
    {
        Assert.Null(ModeParser.Parse("nonsense"));
    }
}
