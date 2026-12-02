namespace Omnia.Api.Services;

public sealed class QuotaExceededException(int limit)
    : Exception($"The account reached its {limit} clip quota.")
{
    public int Limit { get; } = limit;
}
