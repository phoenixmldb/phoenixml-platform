using System;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Phoenixml.Editor.Status;
using Xunit;

namespace Phoenixml.Editor.Tests.Status;

public class LastActionStatusTests
{
    [Fact]
    public void NotifySetsMessageAndRaisesChanged()
    {
        var status = new LastActionStatus(autoClearAfter: TimeSpan.FromMilliseconds(500));
        var changes = 0;
        status.Changed += () => changes++;

        status.Notify("hello");

        Assert.Equal("hello", status.Message);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void NotifyReplacesPriorMessage()
    {
        var status = new LastActionStatus(TimeSpan.FromMilliseconds(500));
        status.Notify("a");
        status.Notify("b");

        Assert.Equal("b", status.Message);
    }

    // The clear is posted to the UI thread, so the test must run on it and pump the dispatcher.
    [AvaloniaFact]
    public async Task MessageClearsAfterTTL()
    {
        var status = new LastActionStatus(TimeSpan.FromMilliseconds(50));
        var cleared = false;
        status.Changed += () =>
        {
            if (status.Message is null) cleared = true;
        };

        status.Notify("flash");
        for (var i = 0; i < 200 && !cleared; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(25, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        Assert.True(cleared);

        Assert.Null(status.Message);
    }
}
