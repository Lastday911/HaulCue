namespace HaulCue.App;

// Decides whether new speech may be handed to NVDA.
//
// A failed or unfinished NVDA call closes the path, because speech handed over
// before it may still start. Only a cancellation that NVDA confirmed while the
// caller held the speech admission, and that began after the latest failure,
// opens it again. A message NVDA merely refused does not close the path: nothing
// was handed over that could start late.
//
// availabilityChanged receives (false, native error code) when NVDA first stops
// answering and (true, null) once it answers again. It is called under the
// state lock, so the two never arrive out of order, and must return immediately.
internal sealed class SpeechPathState(Action<bool, int?>? availabilityChanged = null)
{
    private readonly object gate = new();
    private long failures;
    private int closingFailureCode;
    private bool closed;
    private bool reportedUnavailable;

    public bool IsClosed(out int closingFailureCode)
    {
        lock (gate)
        {
            closingFailureCode = this.closingFailureCode;
            return closed;
        }
    }

    // Read before starting the cancellation that is meant to confirm.
    public long ObserveFailures()
    {
        lock (gate)
        {
            return failures;
        }
    }

    public void Close(int nativeErrorCode)
    {
        lock (gate)
        {
            failures++;
            closed = true;
            closingFailureCode = nativeErrorCode;
            ReportUnavailable(nativeErrorCode);
        }
    }

    public void ConfirmCancellation(long observedFailures)
    {
        lock (gate)
        {
            if (closed && observedFailures == failures)
            {
                closed = false;
            }

            ReportAvailable();
        }
    }

    public void MessageRefused(int nativeErrorCode)
    {
        lock (gate)
        {
            ReportUnavailable(nativeErrorCode);
        }
    }

    public void MessageAccepted()
    {
        lock (gate)
        {
            ReportAvailable();
        }
    }

    private void ReportUnavailable(int nativeErrorCode)
    {
        if (!reportedUnavailable)
        {
            reportedUnavailable = true;
            Notify(available: false, nativeErrorCode);
        }
    }

    private void ReportAvailable()
    {
        if (reportedUnavailable && !closed)
        {
            reportedUnavailable = false;
            Notify(available: true, nativeErrorCode: null);
        }
    }

    private void Notify(bool available, int? nativeErrorCode)
    {
        try
        {
            availabilityChanged?.Invoke(available, nativeErrorCode);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Diagnostics must never change the speech path.
        }
    }
}
