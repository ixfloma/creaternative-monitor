using System;
using CreaternativeMonitor.Core;
using Xunit;

namespace CreaternativeMonitor.Core.Tests;

public class CliParserTests
{
    [Fact]
    public void Parse_Defaults()
    {
        var o = CliParser.Parse(Array.Empty<string>());
        Assert.Equal(Mode.Default, o.Mode);
        Assert.Equal(1000, o.UpdateMs);
        Assert.False(o.Fahrenheit);
        Assert.Equal(0, o.Pid);
        Assert.False(o.UseRealDevice);
    }

    [Fact]
    public void Parse_AllFlags()
    {
        var o = CliParser.Parse(new[] { "--mode", "gpu", "-u", "500", "-f", "--pid", "19", "--real" });
        Assert.Equal(Mode.Gpu, o.Mode);
        Assert.Equal(500, o.UpdateMs);
        Assert.True(o.Fahrenheit);
        Assert.Equal((ushort)19, o.Pid);
        Assert.True(o.UseRealDevice);
    }

    [Theory]
    [InlineData("99")]
    [InlineData("2001")]
    [InlineData("abc")]
    public void Parse_InvalidUpdate_Throws(string value)
    {
        Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--update", value }));
    }

    [Fact]
    public void Parse_InvalidMode_Throws()
    {
        Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--mode", "bogus" }));
    }

    [Fact]
    public void Parse_UnknownOption_Throws()
    {
        Assert.Throws<ArgumentException>(() => CliParser.Parse(new[] { "--wat" }));
    }
}
