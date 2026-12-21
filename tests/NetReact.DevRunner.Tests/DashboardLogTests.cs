using NetReact.DevRunner.Cli;
using Spectre.Console;

namespace NetReact.DevRunner.Tests;

public class DashboardLogTests
{
    [Fact]
    public void FilterMatchesExistingAndIncomingLinesAndClearsBackToLive()
    {
        var log = new DashboardLog();
        log.Resize(80);
        log.Append("startup", Style.Plain);
        log.Append("Request FAILED", Style.Plain);
        log.Filter("fail");
        log.Append("ignored", Style.Plain);
        log.Append("failed again", Style.Plain);
        Assert.Equal(new[] { "Request FAILED", "failed again" }, log.VisibleRows(10).Select(row => row.Text));
        log.Resize(8);
        log.Filter("");
        Assert.True(log.IsFollowing);
        Assert.Contains(log.VisibleRows(20), row => row.Text == "startup");
    }
}
