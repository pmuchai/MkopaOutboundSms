namespace Mkopa.OutboundSms.Contracts.Commands
{
    /// <summary>
    /// Asks the SMS service to send one message to one phone number.
    /// </summary>
    /// <remarks>
    /// The service answers every command that has a <see cref="CommandId"/> with exactly one
    /// <see cref="Events.SmsSubmissionOutcome"/>, whose <see cref="Events.SmsSubmissionStatus"/> says what to do next.
    /// Sending the same <see cref="CommandId"/> again never sends another SMS; it replays the original outcome.
    /// Missing or invalid fields produce an <see cref="Events.SmsSubmissionStatus.Invalid"/> outcome.
    /// </remarks>
    public sealed class SendSms
    {
        /// <summary>
        /// Identifies this SMS and correlates its outcome. Use a new, non-empty value for every SMS, including
        /// resends. A command without one cannot be answered: it is logged and discarded with no outcome.
        /// </summary>
        public Guid CommandId { get; init; }

        /// <summary>The destination in E.164 format: <c>+</c> and up to 15 digits, for example <c>+254712345678</c>.</summary>
        public string PhoneNumber { get; init; } = string.Empty;

        /// <summary>The message body: not blank and at most 1,600 characters.</summary>
        public string MessageText { get; init; } = string.Empty;
    }
}
