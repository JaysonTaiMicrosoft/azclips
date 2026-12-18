// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Azclips.Perf.Tool.Tests;

public class CommandLineTests
{
    [Fact]
    public void Parse_ReadsEveryOption()
    {
        var options = CommandLine.Parse(["--b", "2", "--a", "1"], "--a", "--b");

        Assert.Equal("1", options["--a"]);
        Assert.Equal("2", options["--b"]);
    }

    [Theory]
    [InlineData(new[] { "--a", "1" }, "Missing option(s): --b")]
    [InlineData(new[] { "--a", "1", "--b", "2", "--c", "3" }, "Unknown option '--c'")]
    [InlineData(new[] { "--a", "1", "--b" }, "Option '--b' needs a value")]
    public void Parse_RejectsMissingUnknownAndValuelessOptions(string[] args, string message)
    {
        var error = Assert.Throws<ArgumentException>(() => CommandLine.Parse(args, "--a", "--b"));

        Assert.Contains(message, error.Message);
    }
}
