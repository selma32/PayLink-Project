namespace PayLink.Api.Payments;

// Defines the delays and maximum number of automatic re-query attempts.
public static class RequeryPolicy
{
    private static readonly TimeSpan[] Delays =
    {
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15)
    };

    // Returns the maximum number of attempts.
    public static int MaxAttempts => Delays.Length;

    // Returns the delay for the next attempt, or null when retries are finished.
    public static TimeSpan? DelayBefore(int attemptsDone)
    {
        if (attemptsDone < 0 || attemptsDone >= Delays.Length)
            return null;

        return Delays[attemptsDone];
    }
}
