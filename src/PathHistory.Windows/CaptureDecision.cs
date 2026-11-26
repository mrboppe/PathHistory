namespace PathHistory.Windows;

public static class CaptureDecision
{
    public static DialogOutcome Evaluate(bool? accepted, int candidates, uint invokedAt, uint closedAt, uint? popupAt)
    {
        if (accepted == false) return DialogOutcome.Cancelled;
        if (accepted is null || candidates == 0) return DialogOutcome.Unknown;

        // WinEvents use 32-bit uptime. The subtraction is valid across tick-count wraparound.
        var closeDelay = unchecked((int)(closedAt - invokedAt));
        var interrupted = popupAt is { } popup && unchecked((int)(popup - invokedAt)) >= -250;
        return closeDelay is >= -250 and <= 1200 && !interrupted ? DialogOutcome.Confirmed : DialogOutcome.Unknown;
    }
}
