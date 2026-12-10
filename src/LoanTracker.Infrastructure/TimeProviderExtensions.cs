namespace LoanTracker.Infrastructure;

public static class TimeProviderExtensions
{
    /// <summary>The business date coverage is evaluated for, in the server's local time zone.</summary>
    public static DateOnly Today(this TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        return DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
    }
}
