using Mkopa.OutboundSms.Application.Abstractions;
using Mkopa.OutboundSms.Application.Enums;
using Mkopa.OutboundSms.Contracts.Commands;
using Mkopa.OutboundSms.Contracts.Events;
using NSubstitute;
using System.Reflection;

namespace Mkopa.OutboundSms.Application.Tests.Subscribers
{
    /// <summary>
    /// Tests the contract from the calling service's side: every event it can receive must carry a status it can act
    /// on and an error code from the documented set.
    /// </summary>
    public sealed partial class SendSmsSubscriberTests
    {
        // The status each error code is published with. The XML docs on SmsSubmissionStatus and the README table say
        // what the caller does for each status; a new code or status must be added here, forcing that decision.
        private static readonly IReadOnlyDictionary<string, SmsSubmissionStatus> ErrorCodeStatuses =
            new Dictionary<string, SmsSubmissionStatus>
            {
                [SmsSubmissionErrorCodes.PhoneNumberRequired] = SmsSubmissionStatus.Invalid,
                [SmsSubmissionErrorCodes.PhoneNumberInvalid] = SmsSubmissionStatus.Invalid,
                [SmsSubmissionErrorCodes.MessageRequired] = SmsSubmissionStatus.Invalid,
                [SmsSubmissionErrorCodes.MessageTooLong] = SmsSubmissionStatus.Invalid,
                [SmsSubmissionErrorCodes.ValidationFailed] = SmsSubmissionStatus.Invalid,
                [SmsSubmissionErrorCodes.ProviderRejected] = SmsSubmissionStatus.Rejected,
                [SmsSubmissionErrorCodes.ProviderNotAccepted] = SmsSubmissionStatus.NotAccepted,
                [SmsSubmissionErrorCodes.ProviderOutcomeUnknown] = SmsSubmissionStatus.Unknown,
                [SmsSubmissionErrorCodes.ProviderCallFailed] = SmsSubmissionStatus.Unknown,
                [SmsSubmissionErrorCodes.ProviderCallCancelled] = SmsSubmissionStatus.Unknown,
                [SmsSubmissionErrorCodes.ProviderContractViolation] = SmsSubmissionStatus.Unknown,
                [SmsSubmissionErrorCodes.ProcessingInterrupted] = SmsSubmissionStatus.Unknown
            };

        #region Caller contract

        [Fact]
        public void ErrorCodeTable_CoversEveryContractCodeAndEveryFailureStatus()
        {
            var contractCodes = typeof(SmsSubmissionErrorCodes)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral)
                .Select(field => (string)field.GetRawConstantValue()!);
            var failureStatuses = Enum.GetValues<SmsSubmissionStatus>()
                .Where(status => status != SmsSubmissionStatus.Accepted);

            Assert.Equal(contractCodes.Order(), ErrorCodeStatuses.Keys.Order());
            Assert.Equal(failureStatuses.Order(), ErrorCodeStatuses.Values.Distinct().Order());
        }

        [Fact]
        public async Task HandleAsync_EveryValidationRule_PublishesItsOwnErrorCode()
        {
            var rules = Enum.GetValues<ValidationOutcome>()
                .Where(rule => rule is not (ValidationOutcome.None or ValidationOutcome.InvalidCommandId))
                .ToArray();

            var errorCodes = new List<string?>();
            foreach (var rule in rules)
            {
                var validator = Substitute.For<ICommandValidator>();
                validator.Validate(Arg.Any<SendSms>()).Returns(rule);
                await CreateSubscriber(validator).HandleAsync(CreateCommand(Guid.NewGuid()), default);
                errorCodes.Add(published.Last().ErrorCode);
            }

            // A rule without its own code falls back to VALIDATION_FAILED, which doesn't tell callers what to fix.
            Assert.DoesNotContain(SmsSubmissionErrorCodes.ValidationFailed, errorCodes);
            Assert.Equal(rules.Length, errorCodes.Distinct().Count());
        }

        [Fact]
        public async Task HandleAsync_ValidationRuleWithoutErrorCode_StillPublishesInvalid()
        {
            var validator = Substitute.For<ICommandValidator>();
            validator.Validate(Arg.Any<SendSms>()).Returns((ValidationOutcome)999);

            var result = await CreateSubscriber(validator).HandleAsync(command, default);

            Assert.Equal(HandlingResult.Invalid, result);
            Assert.Empty(smsProvider.ReceivedCalls());
            Assert.Equal(SmsSubmissionErrorCodes.ValidationFailed, Assert.Single(published).ErrorCode);
        }

        #endregion

        // Checked on every event any test publishes, so a change that breaks the contract fails whichever feature
        // or test it came from.
        private static void AssertHonoursCallerContract(SmsSubmissionOutcome outcome)
        {
            Assert.True(Enum.IsDefined(outcome.Status), $"Status {(int)outcome.Status} is not in the contract.");
            Assert.NotEqual(Guid.Empty, outcome.EventId);
            Assert.NotEqual(Guid.Empty, outcome.CommandId);

            if (outcome.Status == SmsSubmissionStatus.Accepted)
            {
                Assert.Null(outcome.ErrorCode);
                return;
            }

            Assert.NotNull(outcome.ErrorCode);
            Assert.True(
                ErrorCodeStatuses.TryGetValue(outcome.ErrorCode, out var codeStatus),
                $"ErrorCode {outcome.ErrorCode} is not in SmsSubmissionErrorCodes.");
            Assert.Equal(codeStatus, outcome.Status);
            Assert.False(string.IsNullOrWhiteSpace(outcome.Reason));
        }
    }
}
