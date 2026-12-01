namespace Mkopa.OutboundSms.Contracts.Events
{
    /// <summary>
    /// The values of <see cref="SmsSubmissionOutcome.ErrorCode"/>. Each belongs to exactly one
    /// <see cref="SmsSubmissionStatus"/>; existing values never change, but new ones may be added.
    /// </summary>
    /// <remarks>Decide what to do from the status; a code you do not recognise still comes with a known status.</remarks>
    public static class SmsSubmissionErrorCodes
    {
        /// <summary><see cref="SmsSubmissionStatus.Invalid"/>: <c>PhoneNumber</c> is missing or blank.</summary>
        public const string PhoneNumberRequired = "PHONE_NUMBER_REQUIRED";

        /// <summary><see cref="SmsSubmissionStatus.Invalid"/>: <c>PhoneNumber</c> is not in E.164 format.</summary>
        public const string PhoneNumberInvalid = "PHONE_NUMBER_INVALID";

        /// <summary><see cref="SmsSubmissionStatus.Invalid"/>: <c>MessageText</c> is missing or blank.</summary>
        public const string MessageRequired = "MESSAGE_REQUIRED";

        /// <summary><see cref="SmsSubmissionStatus.Invalid"/>: <c>MessageText</c> is longer than 1,600 characters.</summary>
        public const string MessageTooLong = "MESSAGE_TOO_LONG";

        /// <summary>
        /// <see cref="SmsSubmissionStatus.Invalid"/>: a rule without its own code failed;
        /// <see cref="SmsSubmissionOutcome.Reason"/> names it.
        /// </summary>
        public const string ValidationFailed = "VALIDATION_FAILED";

        /// <summary><see cref="SmsSubmissionStatus.Rejected"/>: the provider refused the SMS.</summary>
        public const string ProviderRejected = "PROVIDER_REJECTED";

        /// <summary><see cref="SmsSubmissionStatus.NotAccepted"/>: the provider did not take the SMS.</summary>
        public const string ProviderNotAccepted = "PROVIDER_NOT_ACCEPTED";

        /// <summary><see cref="SmsSubmissionStatus.Unknown"/>: the provider could not confirm whether it took the SMS.</summary>
        public const string ProviderOutcomeUnknown = "PROVIDER_OUTCOME_UNKNOWN";

        /// <summary><see cref="SmsSubmissionStatus.Unknown"/>: the provider call failed or timed out.</summary>
        public const string ProviderCallFailed = "PROVIDER_CALL_FAILED";

        /// <summary><see cref="SmsSubmissionStatus.Unknown"/>: the service stopped during the provider call.</summary>
        public const string ProviderCallCancelled = "PROVIDER_CALL_CANCELLED";

        /// <summary><see cref="SmsSubmissionStatus.Unknown"/>: the provider sent a response the service does not recognise.</summary>
        public const string ProviderContractViolation = "PROVIDER_CONTRACT_VIOLATION";

        /// <summary>
        /// <see cref="SmsSubmissionStatus.Unknown"/>: processing stopped after the SMS was claimed and did not finish
        /// within the in-flight timeout, so it may have reached the provider.
        /// </summary>
        public const string ProcessingInterrupted = "PROCESSING_INTERRUPTED";
    }
}
