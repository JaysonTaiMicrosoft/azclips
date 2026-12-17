// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text;
using Azclips.Perf.Tool.Model;
using Azclips.Perf.Tool.Report;
using static Azclips.Perf.Tool.Tests.TestRuns;

namespace Azclips.Perf.Tool.Tests;

public class HtmlPartsTests
{
    private static readonly IReadOnlyList<Field<RunRecord>> s_nameOnly = [new("Name", r => r.Name)];

    [Fact]
    public void AppendFieldRows_RendersOneCellPerColumn()
    {
        var html = new StringBuilder();

        HtmlParts.AppendFieldRows<RunRecord>(html, s_nameOnly, [Run("only", [])]);

        Assert.Equal("<tr><th>Name</th><td>only</td></tr>", html.ToString().TrimEnd());
    }

    [Fact]
    public void AppendFieldRows_MarksAMissingColumnAsNotInThisRun()
    {
        var html = new StringBuilder();

        HtmlParts.AppendFieldRows<RunRecord>(html, s_nameOnly, [Run("before", []), null]);

        Assert.Equal("<tr><th>Name</th><td>before</td><td>Not in this run</td></tr>", html.ToString().TrimEnd());
    }

    [Fact]
    public void RunFields_IncludeTheHostExitCode()
    {
        var html = new StringBuilder();

        HtmlParts.AppendFieldRows<RunRecord>(html, HtmlParts.RunFields, [Run("after", []) with { HostExitCode = 1 }]);

        Assert.Contains("<tr><th>Host exit code</th><td>1</td></tr>", html.ToString());
    }
}
