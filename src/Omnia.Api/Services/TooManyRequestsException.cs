namespace Omnia.Api.Services;

public sealed class TooManyRequestsException(TimeSpan retryAfter)
    : Exception("Too many failed sign-in attempts. Try again later.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
