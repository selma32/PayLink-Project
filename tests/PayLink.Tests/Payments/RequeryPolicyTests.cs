using PayLink.Api.Payments;

namespace PayLink.Tests.Payments;

// Tests the re-query retry schedule and its maximum number of attempts.
public class RequeryPolicyTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 5)]
    [InlineData(2, 15)]
    public void DelayBefore_ShouldReturnCorrectDelay(
        int attemptsDone,
        int expectedMinutes)
    {
        // Gets the delay for the specified attempt.
        var delay = RequeryPolicy.DelayBefore(attemptsDone);

        Assert.Equal(
            TimeSpan.FromMinutes(expectedMinutes),
            delay);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-1)]
    public void DelayBefore_WhenAttemptIsOutOfRange_ShouldReturnNull(
        int attemptsDone)
    {
        // No delay should be returned when retries are finished or invalid.
        var delay = RequeryPolicy.DelayBefore(attemptsDone);

        Assert.Null(delay);
    }

    [Fact]
    public void MaxAttempts_ShouldBeThree()
    {
        // Confirms that the automatic re-query process allows three attempts.
        Assert.Equal(3, RequeryPolicy.MaxAttempts);
    }
}