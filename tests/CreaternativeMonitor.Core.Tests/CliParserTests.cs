using System;
using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class CliParserTests
{
    [Fact]
    public void Parse_Defaults()
    {
        var r = CliParser.Parse(Array.Empty<string>());
        Assert.Equal(Mode.Cpu, r.Config.Mode);
        Assert.Equal(1000, r.Config.UpdateMs);
        Assert.False(r.Config.Fahrenheit);
        Assert.Equal(0, r.Config.Pid);
        Assert.False(r.UseRealDevice);
    }

    [Fact]
    public void Parse_AllFlags()
    {
        var r = CliParser.Parse(new[] { "--mode", "gpu", "-u", "500", "-f", "--pid", "19", "--real" });
        Assert.Equal(Mode.Gpu, r.Config.Mode);
        Assert.Equal(500, r.Config.UpdateMs);
        Assert.True(r.Config.Fahrenheit);
        Assert.Equal((ushort)19, r.Config.Pid);
        Assert.True(r.UseRealDevice);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("2001")]
    [InlineData("abc")]
    public void Parse_InvalidUpdate_Throws(string value)
        => Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--update", value }));

    [Fact]
    public void Parse_InvalidMode_Throws()
        => Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--mode", "bogus" }));

    [Fact]
    public void Parse_UnknownOption_Throws()
        => Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--wat" }));
}
