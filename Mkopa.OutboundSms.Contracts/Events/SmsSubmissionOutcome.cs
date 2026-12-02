namespace Mkopa.OutboundSms.Contracts.Events
{
    /// <summary>
    /// The final result of one <see cref="Commands.SendSms"/>, published once its submission to the provider is decided.
    /// </summary>
    /// <remarks>
    /// <para>Act on <see cref="Status"/>, whose values document the caller action; <see cref="ErrorCode"/> says why.</para>
    /// <para>Each <see cref="CommandId"/> has exactly one outcome, and it never changes. Delivery is at least once, and
    /// every copy is identical, including <see cref="EventId"/>, so handle the event idempotently by
    /// <see cref="CommandId"/>.</para>
    /// <para>The outcome normally follows within seconds. If processing stops part-way, it follows a later delivery
    /// of the command once the service's in-flight timeout has passed, as <see cref="SmsSubmissionStatus.Unknown"/>
    /// with <see cref="SmsSubmissionErrorCodes.ProcessingInterrupted"/>.</para>
    /// </remarks>
    public sealed class SmsSubmissionOutcome
    {
        /// <summary>Identifies this event. Every copy of the same outcome has the same value.</summary>
        public required Guid EventId { get; init; }

        /// <summary>The <see cref="Commands.SendSms.CommandId"/> this outcome answers.</summary>
        public required Guid CommandId { get; init; }

        /// <summary>What happened, and so what the caller should do. Never 0.</summary>
        public required SmsSubmissionStatus Status { get; init; }

        /// <summary>When the service decided the outcome.</summary>
        public required DateTimeOffset OccurredAt { get; init; }

        /// <summary>The provider's ID for the message, when it returned one. Use it to match a later delivery report.</summary>
        public string? ProviderReference { get; init; }

        /// <summary>
        /// Why the SMS was not accepted: one of <see cref="SmsSubmissionErrorCodes"/>. Null only when
        /// <see cref="Status"/> is <see cref="SmsSubmissionStatus.Accepted"/>.
        /// </summary>
        public string? ErrorCode { get; init; }

        /// <summary>
        /// The provider's own error code, when it returned one. Its values belong to the provider and can change
        /// with it, so use it for support only and do not branch on it.
        /// </summary>
        public string? ProviderErrorCode { get; init; }

        /// <summary>A human-readable explanation for logs and support. Do not branch on it.</summary>
        public string? Reason { get; init; }
    }
}
