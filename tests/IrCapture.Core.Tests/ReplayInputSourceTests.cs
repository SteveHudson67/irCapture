using IrCapture.Core.Input;

namespace IrCapture.Core.Tests;

public class ReplayInputSourceTests
{
    [Fact]
    public void Replays_lines_in_order_skips_comments_and_pauses_at_blank_lines()
    {
        using var source = new ReplayInputSource(
            new[] { "# a comment", "A", "B", "", "C" },
            blankLinePause: TimeSpan.FromMilliseconds(60),
            lineDelay: TimeSpan.Zero);

        var received = new List<(string Line, DateTime At)>();
        using var finished = new ManualResetEventSlim();
        source.LineReceived += line =>
        {
            lock (received)
            {
                received.Add((line, DateTime.UtcNow));
            }

            if (line == "C")
            {
                finished.Set();
            }
        };

        source.Open();

        Assert.True(finished.Wait(TimeSpan.FromSeconds(5)));
        lock (received)
        {
            Assert.Equal(new[] { "A", "B", "C" }, received.Select(r => r.Line).ToArray());
            Assert.True(received[2].At - received[1].At >= TimeSpan.FromMilliseconds(40));
        }
    }

    [Fact]
    public void Reads_a_file_and_stops_being_open_when_it_ends()
    {
        var path = Path.Combine(Path.GetTempPath(), "IrCaptureReplay-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllLines(path, new[] { "one", "two" });

        try
        {
            using var source = ReplayInputSource.FromFile(path, lineDelay: TimeSpan.Zero);
            var lines = new List<string>();
            source.LineReceived += line =>
            {
                lock (lines)
                {
                    lines.Add(line);
                }
            };

            source.Open();

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (source.IsOpen && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(10);
            }

            Assert.False(source.IsOpen);
            lock (lines)
            {
                Assert.Equal(new[] { "one", "two" }, lines.ToArray());
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
