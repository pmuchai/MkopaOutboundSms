namespace Mkopa.OutboundSms.Application.Enums
{
    /// <summary>
    /// Specifies the outcome of handling a command.
    /// </summary>
    /// <remarks>Unresolved: another delivery holds the attempt, or it was interrupted before its result was recorded.
    /// RetryScheduled: the provider did not accept the request and a later attempt is scheduled; no event yet.
    /// Stale: a later attempt has already started, so this delivery was ignored.</remarks>
    public enum HandlingResult
    {
        Accepted,
        Unresolved,
        Invalid,
        Duplicate,
        Rejected,
        NotAccepted,
        Unknown,
        RetryScheduled,
        Stale
    }
}
