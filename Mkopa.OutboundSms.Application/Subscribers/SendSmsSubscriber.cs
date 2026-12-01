using Microsoft.Extensions.Logging;
using Mkopa.OutboundSms.Contracts.Commands;
using Mkopa.OutboundSms.Application.Constants;
using Mkopa.OutboundSms.Application.Abstractions;
using Mkopa.OutboundSms.Application.Diagnostics;
using Mkopa.OutboundSms.Application.Enums;
using Mkopa.OutboundSms.Contracts.Events;
using Mkopa.OutboundSms.Application.Models;
using System.Diagnostics;

namespace Mkopa.OutboundSms.Application.Subscribers
{
    public sealed class SendSmsSubscriber : ICommandSubscriber<SendSms>
    {
        private readonly ISmsProvider smsProvider;
        private readonly ICommandStore commandStore;
        private readonly IEventPublisher eventPublisher;
        private readonly ICommandValidator validator;
        private readonly SendSmsSubscriberOptions options;
        private readonly TimeProvider timeProvider;
        private readonly ILogger<SendSmsSubscriber> logger;

        public SendSmsSubscriber(
            ISmsProvider smsProvider,
            ICommandStore commandStore,
            IEventPublisher eventPublisher,
            ICommandValidator validator,
            SendSmsSubscriberOptions options,
            TimeProvider timeProvider,
            ILogger<SendSmsSubscriber> logger)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.InFlightTimeout, TimeSpan.Zero);
            ArgumentNullException.ThrowIfNull(timeProvider);

            this.smsProvider = smsProvider;
            this.commandStore = commandStore;
            this.eventPublisher = eventPublisher;
            this.validator = validator;
            this.options = options;
            this.timeProvider = timeProvider;
            this.logger = logger;
        }

        /// <summary>
        /// Processes an SMS command and records its processing duration.
        /// </summary>
        /// <param name="command">The SMS command to process.</param>
        /// <param name="cancellationToken">A token to observe while processing the command.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains the handling result.</returns>
        public async Task<HandlingResult> HandleAsync(SendSms command, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);
            cancellationToken.ThrowIfCancellationRequested();

            var started = Stopwatch.GetTimestamp();
            try
            {
                return await ProcessCommandAsync(command, cancellationToken);
            }
            finally
            {
                SubscriberMetrics.ProcessingDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
            }
        }

        private async Task<HandlingResult> ProcessCommandAsync(
            SendSms command, CancellationToken cancellationToken)
        {
            try
            {
                var validation = validator.Validate(command);

                if (validation == ValidationOutcome.InvalidCommandId)
                {
                    SubscriberLog.EmptyCommandIdDiscarded(logger);
                    return HandlingResult.Invalid;
                }

                // Acquire the command for processing
                var claim = await commandStore.TryAcquireAsync(command.CommandId, cancellationToken);
                if (!claim.Acquired)
                {
                    if (claim.Outcome is not null)
                    {
                        await eventPublisher.PublishAsync(claim.Outcome, cancellationToken);
                        return HandlingResult.Duplicate;
                    }

                    if (timeProvider.GetUtcNow() - claim.ReservedAt < options.InFlightTimeout)
                    {
                        SubscriberLog.CommandAlreadyBeingProcessed(logger, command.CommandId);
                        return HandlingResult.Unresolved;
                    }

                    // The attempt holding the claim has not finished in time, so it most likely stopped after
                    // claiming. It may have reached the provider: answer the caller with Unknown, never resubmit.
                    SubscriberLog.InFlightTimeoutExpired(logger, command.CommandId);
                    var interrupted = CreateOutcome(
                        command.CommandId,
                        SmsSubmissionStatus.Unknown,
                        SmsSubmissionErrorCodes.ProcessingInterrupted,
                        SmsSubmissionOutcomeConstants.ProcessingInterruptedReason);
                    return await RecordAndPublishAsync(interrupted, cancellationToken);
                }

                var outcome = validation == ValidationOutcome.None
                    ? await SubmitToProviderAsync(command, cancellationToken)
                    : CreateInvalidOutcome(command.CommandId, validation);

                return await RecordAndPublishAsync(outcome, cancellationToken);
            }
            catch (Exception ex)
            {
                SubscriberLog.ProcessingFailed(logger, command.CommandId, ex.GetType().Name);
                throw;
            }
        }

        // Preserves a possible submission result even if the caller cancelled. The first recorded outcome wins, so
        // this publishes whichever outcome the store holds: every copy of a command's event must be identical.
        private async Task<HandlingResult> RecordAndPublishAsync(
            SmsSubmissionOutcome outcome, CancellationToken cancellationToken)
        {
            var recorded = await commandStore.SaveOutcomeAsync(outcome, CancellationToken.None);
            if (recorded.EventId == outcome.EventId)
            {
                SubscriberLog.RecordedOutcome(logger, outcome.Status, outcome.CommandId, outcome.EventId);
            }
            else
            {
                SubscriberLog.OutcomeAlreadyRecorded(logger, outcome.CommandId, recorded.Status, outcome.Status);
            }

            await eventPublisher.PublishAsync(recorded, cancellationToken);
            return ToHandlingResult(recorded.Status);
        }

        /// <summary>
        /// Submits the SMS command to the provider and creates an outcome from the provider response.
        /// </summary>
        /// <remarks>Never throws once the provider has been called: a failed, cancelled or invalid provider call may
        /// still have reached the provider, so it is recorded as <see cref="SmsSubmissionStatus.Unknown"/> rather
        /// than left unresolved or retried.</remarks>
        /// <param name="command">The SMS command to submit.</param>
        /// <param name="cancellationToken">A token used to cancel the provider call.</param>
        /// <returns>The submission outcome.</returns>
        private async Task<SmsSubmissionOutcome> SubmitToProviderAsync(SendSms command, CancellationToken cancellationToken)
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
                var response = await smsProvider.SendAsync(command, cancellationToken);
                return ToOutcome(command.CommandId, response);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Caller cancellation cannot establish that the provider did not accept the request.
                return CreateUnknownOutcome(command.CommandId, SmsSubmissionErrorCodes.ProviderCallCancelled);
            }
            catch (Exception ex)
            {
                SubscriberLog.ProviderCallFailed(logger, command.CommandId, ex.GetType().Name);
                return CreateUnknownOutcome(command.CommandId, SmsSubmissionErrorCodes.ProviderCallFailed);
            }
            finally
            {
                SubscriberMetrics.ProviderDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
            }
        }

        // The published ErrorCode is always one of the service's own codes, so callers never depend on the provider's
        // vocabulary; the provider's code travels separately for support.
        private SmsSubmissionOutcome ToOutcome(Guid commandId, ProviderResult? response)
        {
            switch (response?.Status)
            {
                case ProviderResultStatus.Accepted:
                    return CreateOutcome(commandId, SmsSubmissionStatus.Accepted,
                        providerReference: response.ProviderReference);

                case ProviderResultStatus.Rejected:
                    return CreateOutcome(commandId, SmsSubmissionStatus.Rejected,
                        SmsSubmissionErrorCodes.ProviderRejected,
                        SmsSubmissionOutcomeConstants.ProviderRejectedReason,
                        response.ProviderReference,
                        response.ErrorCode);

                case ProviderResultStatus.NotAccepted:
                    return CreateOutcome(commandId, SmsSubmissionStatus.NotAccepted,
                        SmsSubmissionErrorCodes.ProviderNotAccepted,
                        SmsSubmissionOutcomeConstants.ProviderNotAcceptedReason,
                        response.ProviderReference,
                        response.ErrorCode);

                case ProviderResultStatus.Unknown:
                    return CreateUnknownOutcome(commandId,
                        SmsSubmissionErrorCodes.ProviderOutcomeUnknown,
                        response.ProviderReference,
                        response.ErrorCode);

                default:
                    SubscriberLog.ProviderContractViolation(logger, commandId);
                    return CreateUnknownOutcome(commandId, SmsSubmissionErrorCodes.ProviderContractViolation);
            }
        }

        private SmsSubmissionOutcome CreateInvalidOutcome(Guid commandId, ValidationOutcome validation)
        {
            var (errorCode, reason) = validation switch
            {
                ValidationOutcome.PhoneNumberRequired => (
                    SmsSubmissionErrorCodes.PhoneNumberRequired, SmsSubmissionOutcomeConstants.PhoneNumberRequiredReason),
                ValidationOutcome.InvalidPhoneNumber => (
                    SmsSubmissionErrorCodes.PhoneNumberInvalid, SmsSubmissionOutcomeConstants.PhoneNumberInvalidReason),
                ValidationOutcome.MessageRequired => (
                    SmsSubmissionErrorCodes.MessageRequired, SmsSubmissionOutcomeConstants.MessageRequiredReason),
                ValidationOutcome.MessageTooLong => (
                    SmsSubmissionErrorCodes.MessageTooLong, SmsSubmissionOutcomeConstants.MessageTooLongReason),

                // A rule added without its own code still tells the caller to fix the request.
                _ => (SmsSubmissionErrorCodes.ValidationFailed, validation.ToString())
            };

            return CreateOutcome(commandId, SmsSubmissionStatus.Invalid, errorCode, reason);
        }

        private SmsSubmissionOutcome CreateUnknownOutcome(
            Guid commandId, string errorCode, string? providerReference = null, string? providerErrorCode = null) =>
            CreateOutcome(commandId, SmsSubmissionStatus.Unknown, errorCode,
                SmsSubmissionOutcomeConstants.ProviderOutcomeUnknownReason, providerReference, providerErrorCode);

        private SmsSubmissionOutcome CreateOutcome(
            Guid commandId,
            SmsSubmissionStatus status,
            string? errorCode = null,
            string? reason = null,
            string? providerReference = null,
            string? providerErrorCode = null) =>
            new()
            {
                EventId = Guid.NewGuid(),
                CommandId = commandId,
                Status = status,
                OccurredAt = timeProvider.GetUtcNow(),
                ErrorCode = errorCode,
                Reason = reason,
                ProviderReference = providerReference,
                ProviderErrorCode = providerErrorCode
            };

        private static HandlingResult ToHandlingResult(SmsSubmissionStatus status) => status switch
        {
            SmsSubmissionStatus.Accepted => HandlingResult.Accepted,
            SmsSubmissionStatus.Rejected => HandlingResult.Rejected,
            SmsSubmissionStatus.NotAccepted => HandlingResult.NotAccepted,
            SmsSubmissionStatus.Invalid => HandlingResult.Invalid,
            _ => HandlingResult.Unknown
        };
    }
}
