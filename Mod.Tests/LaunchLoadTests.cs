using System;
using System.Collections.Generic;
using RimWorldLLM;
using Xunit;

public class LaunchLoadTests
{
    static KeyValuePair<string, DateTime> S(string n, int day) => new KeyValuePair<string, DateTime>(n, new DateTime(2026, 11, day));

    [Fact]
    public void NoFlagAsksNothing()
    {
        var r = LaunchLoad.Parse(new[] { "RimWorldLinux", "-logfile", "x.log" });
        Assert.Null(r.Load);
        Assert.False(r.Unpause);
    }

    [Fact]
    public void ReadsSpacedAndEqualsForms()
    {
        var r = LaunchLoad.Parse(new[] { "RimWorldLinux", "-rimworldllm-load", "newest", "-rimworldllm-unpause" });
        Assert.Equal("newest", r.Load);
        Assert.True(r.Unpause);
        Assert.Equal("My Colony", LaunchLoad.Parse(new[] { "x", "-RimWorldLLM-Load=My Colony" }).Load);
    }

    [Fact]
    public void FlagWithoutValueAsksNothing()
    {
        Assert.Null(LaunchLoad.Parse(new[] { "x", "-rimworldllm-load" }).Load);
        var r = LaunchLoad.Parse(new[] { "x", "-rimworldllm-load", "-rimworldllm-unpause" });
        Assert.Null(r.Load);
        Assert.True(r.Unpause);
    }

    [Fact]
    public void NewestIsLatestModified()
    {
        var saves = new[] { S("Autosave-1", 3), S("Colony", 9), S("Autosave-2", 5) };
        Assert.Equal("Colony", LaunchLoad.Pick("newest", saves));
        Assert.Equal("Colony", LaunchLoad.Pick("NEWEST", saves));
        Assert.Null(LaunchLoad.Pick("newest", new KeyValuePair<string, DateTime>[0]));
    }

    [Fact]
    public void NamedSaveMatchesExactThenCaseless()
    {
        var saves = new[] { S("colony", 3), S("Colony", 1), S("Other", 9) };
        Assert.Equal("Colony", LaunchLoad.Pick("Colony", saves));
        Assert.Equal("Other", LaunchLoad.Pick("other.rws", saves));
        Assert.Null(LaunchLoad.Pick("Missing", saves));
    }
}
