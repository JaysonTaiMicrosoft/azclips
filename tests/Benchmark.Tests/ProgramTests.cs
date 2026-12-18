// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Benchmark.Tests;

public class ProgramTests
{
    [Theory]
    [InlineData("--list-cases")]
    [InlineData("--benchmark")]
    [InlineData("--benchmark=")]
    public void Main_MissingOptionValue_ReturnsUsageError(string option)
    {
        // Keep a missing value from launching benchmarks if parsing regresses.
        Assert.Equal(2, Program.Main(["--product", "CLI", "--list", option]));
    }

    [Fact]
    public void Main_ListCasesFollowedByList_RejectsSwitchAsFilename()
    {
        Assert.Equal(2, Program.Main(["--list-cases", "--list"]));
    }
}
