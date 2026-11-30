namespace Mkopa.OutboundSms.Application.Models
{
    /// <summary>
    /// Bounds the retries of submissions that the provider definitely did not accept.
    /// </summary>
    public sealed record RetryOptions
    {
        /// <summary>Provider submissions per command, including the first; 1 disables retries.</summary>
        public int MaxAttempts { get; init; } = 4;

        /// <summary>Backoff before the second attempt; it doubles for each later attempt.</summary>
        public TimeSpan BaseDelay { get; init; } = TimeSpan.FromSeconds(30);

        /// <summary>Upper bound on the backoff between two attempts.</summary>
        public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMinutes(5);
    }
}
