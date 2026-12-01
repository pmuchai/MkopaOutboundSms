namespace Mkopa.OutboundSms.Contracts.Events
{
    /// <summary>
    /// What happened to a <see cref="Commands.SendSms"/>, and so what the calling service should do next.
    /// </summary>
    /// <remarks>
    /// <para>Every status is final: a <see cref="Commands.SendSms.CommandId"/> never gets a second, different outcome.
    /// Sending the same <see cref="Commands.SendSms.CommandId"/> again only replays this outcome, so any resend
    /// needs a new <see cref="Commands.SendSms.CommandId"/>.</para>
    /// <para>Values are fixed and 0 is never published. Treat 0, or a value added after you built against this
    /// contract, like <see cref="Unknown"/>: do not resend automatically, and alert.</para>
    /// </remarks>
    public enum SmsSubmissionStatus
    {
        /// <summary>
        /// The provider took the SMS. This is not a delivery receipt.
        /// Caller action: none. Keep <see cref="SmsSubmissionOutcome.ProviderReference"/> to match a later
        /// delivery report.
        /// </summary>
        Accepted = 1,

        /// <summary>
        /// The command failed validation and nothing was sent; <see cref="SmsSubmissionOutcome.ErrorCode"/> names
        /// the problem.
        /// Caller action: fix the data, for example the customer's phone number, then send with a new
        /// <see cref="Commands.SendSms.CommandId"/>. Resending unchanged fails the same way.
        /// </summary>
        Invalid = 2,

        /// <summary>
        /// The provider permanently refused the SMS, for example because the number is barred, and nothing was sent.
        /// Caller action: do not resend it unchanged; it will be refused again. Flag the number or use another
        /// channel. <see cref="SmsSubmissionOutcome.ProviderErrorCode"/> helps support investigate.
        /// </summary>
        Rejected = 3,

        /// <summary>
        /// The provider definitely did not take the SMS, for example because it was throttled or unavailable, and
        /// nothing was sent.
        /// Caller action: safe to resend after a delay, with a new <see cref="Commands.SendSms.CommandId"/>.
        /// </summary>
        NotAccepted = 4,

        /// <summary>
        /// The service cannot tell whether the provider took the SMS, for example because the call timed out, so it
        /// may or may not have been sent. The service never resends it.
        /// Caller action: resend with a new <see cref="Commands.SendSms.CommandId"/> only if a duplicate SMS is
        /// acceptable, such as a one-time password. Otherwise do not resend; raise it with support, quoting the
        /// <see cref="Commands.SendSms.CommandId"/>.
        /// </summary>
        Unknown = 5
    }
}
