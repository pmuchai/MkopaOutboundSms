namespace Mkopa.OutboundSms.Application.Constants
{
    /// <summary>
    /// Provides the human-readable reasons published with SMS submission outcomes.
    /// </summary>
    /// <remarks>Error codes are part of the contract: see <c>SmsSubmissionErrorCodes</c>.</remarks>
    internal static class SmsSubmissionOutcomeConstants
    {
        public const string PhoneNumberRequiredReason = "PhoneNumber is required.";
        public const string PhoneNumberInvalidReason = "PhoneNumber must be in E.164 format, for example +254712345678.";
        public const string MessageRequiredReason = "MessageText is required.";
        public const string MessageTooLongReason = "MessageText must be at most 1,600 characters.";
        public const string ProviderRejectedReason = "Provider rejected request.";
        public const string ProviderNotAcceptedReason = "Provider did not accept request.";
        public const string ProviderOutcomeUnknownReason = "Provider acceptance could not be established.";
        public const string ProcessingInterruptedReason =
            "Processing stopped after the request was claimed, so it may have reached the provider.";
    }
}
