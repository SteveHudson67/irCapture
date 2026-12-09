using IrCapture.Core.Parsing;

namespace IrCapture.Core.Capture;

/// <summary>
/// Groups frames into presses. A press ends once no frame has arrived for <c>gap</c>.
/// Time is passed in, so this class needs no timers and is trivial to test.
/// </summary>
public sealed class PressGrouper
{
    private readonly TimeSpan _gap;
    private readonly List<DecodedFrame> _distinct = new();
    private DateTime _start;
    private DateTime _last;
    private int _frameCount;

    public PressGrouper(TimeSpan gap)
    {
        if (gap <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(gap), "The press gap must be positive.");
        }

        _gap = gap;
    }

    public bool HasPending => _frameCount > 0;

    /// <summary>Adds a frame. Returns the previous press if this frame arrived after the gap had elapsed.</summary>
    public Press? Add(DecodedFrame frame, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(frame);

        Press? completed = null;
        if (HasPending && now - _last >= _gap)
        {
            completed = Close();
        }

        if (!HasPending)
        {
            _start = now;
        }

        if (!_distinct.Contains(frame))
        {
            _distinct.Add(frame);
        }

        _frameCount++;
        _last = now;
        return completed;
    }

    /// <summary>Call periodically. Returns the pending press once the gap has elapsed with no new frames.</summary>
    public Press? Poll(DateTime now) => HasPending && now - _last >= _gap ? Close() : null;

    private Press Close()
    {
        var press = new Press(_start, _last, _distinct.ToArray(), _frameCount);
        _distinct.Clear();
        _frameCount = 0;
        return press;
    }
}
