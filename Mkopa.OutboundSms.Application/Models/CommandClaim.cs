using Mkopa.OutboundSms.Contracts.Events;

namespace Mkopa.OutboundSms.Application.Models
{
    /// <summary>
    /// Represents the result of attempting to claim a command attempt, and the command's state if the claim failed.
    /// </summary>
    /// <param name="Acquired">true if the caller now holds the attempt and may submit it; otherwise, false.</param>
    /// <param name="Outcome">The final SMS submission outcome, if the command has completed.</param>
    /// <param name="Attempt">The latest attempt recorded for the command.</param>
    /// <param name="RetryScheduled">true if the latest attempt ended in a scheduled retry.</param>
    public sealed record CommandClaim(
         bool Acquired,
         SmsSubmissionOutcome? Outcome = null,
         int Attempt = 1,
         bool RetryScheduled = false);
}
