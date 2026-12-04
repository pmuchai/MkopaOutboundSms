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
        private readonly IRetryScheduler retryScheduler;
        private readonly ICommandValidator validator;
        private readonly RetryOptions retryOptions;
        private readonly ILogger<SendSmsSubscriber> logger;

        public SendSmsSubscriber(
            ISmsProvider smsProvider,
            ICommandStore commandStore,
            IEventPublisher eventPublisher,
            IRetryScheduler retryScheduler,
            ICommandValidator validator,
            RetryOptions retryOptions,
            ILogger<SendSmsSubscriber> logger)
        {
            ArgumentNullException.ThrowIfNull(retryOptions);
            ArgumentOutOfRangeException.ThrowIfLessThan(retryOptions.MaxAttempts, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(retryOptions.BaseDelay, TimeSpan.Zero);
            ArgumentOutOfRangeException.ThrowIfLessThan(retryOptions.MaxDelay, retryOptions.BaseDelay);

            this.smsProvider = smsProvider;
            this.commandStore = commandStore;
            this.eventPublisher = eventPublisher;
            this.retryScheduler = retryScheduler;
            this.validator = validator;
            this.retryOptions = retryOptions;
            this.logger = logger;
        }

        /// <summary>
        /// Processes the first delivery of an SMS command from a client service.
        /// </summary>
        public Task<HandlingResult> HandleAsync(SendSms command, CancellationToken cancellationToken) =>
            HandleAsync(command, DeliveryContext.FirstDelivery, cancellationToken);

        /// <summary>
        /// Processes one delivery of an SMS command and records its processing duration.
        /// </summary>
        /// <param name="command">The SMS command to process.</param>
        /// <param name="delivery">The attempt this delivery represents, read from the message metadata.</param>
        /// <param name="cancellationToken">A token to observe while processing the command.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains the handling result.</returns>
        public async Task<HandlingResult> HandleAsync(
            SendSms command, DeliveryContext delivery, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);
            ArgumentNullException.ThrowIfNull(delivery);
            ArgumentOutOfRangeException.ThrowIfLessThan(delivery.Attempt, 1);
            cancellationToken.ThrowIfCancellationRequested();

            var started = Stopwatch.GetTimestamp();
            try
            {
                return await ProcessCommandAsync(command, delivery.Attempt, cancellationToken);
            }
            finally
            {
                SubscriberMetrics.ProcessingDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
            }
        }

        private async Task<HandlingResult> ProcessCommandAsync(
            SendSms command, int attempt, CancellationToken cancellationToken)
        {
            try
            {
                var validation = validator.Validate(command);

                if (validation == ValidationOutcome.InvalidCommandId)
                {
                    SubscriberLog.EmptyCommandIdDiscarded(logger);
                    return HandlingResult.Invalid;
                }

                // Only one delivery can hold an attempt: the first reserves the ID, and each later attempt must
                // follow the scheduled retry of the attempt before it.
                var claim = attempt == 1
                    ? await commandStore.TryAcquireAsync(command.CommandId, cancellationToken)
                    : await commandStore.TryBeginRetryAsync(command.CommandId, attempt, cancellationToken);
                if (!claim.Acquired)
                {
                    if (claim.Outcome is not null)
                    {
                        await eventPublisher.PublishAsync(claim.Outcome, cancellationToken);
                        return HandlingResult.Duplicate;
                    }

                    if (claim.Attempt > attempt)
                    {
                        SubscriberLog.StaleDeliveryIgnored(logger, command.CommandId, attempt, claim.Attempt);
                        return HandlingResult.Stale;
                    }

                    if (claim.RetryScheduled && claim.Attempt == attempt)
                    {
                        // The retry was recorded, but a crash or broker error may have stopped it being queued.
                        // Queue it again; the broker and store discard duplicates
                        return await ScheduleNextAttemptAsync(command, attempt, cancellationToken);
                    }

                    SubscriberLog.CommandAlreadyBeingProcessed(logger, command.CommandId);
                    return HandlingResult.Unresolved;
                }

                var outcome = validation == ValidationOutcome.None
                    ? await SubmitToProviderAsync(command, cancellationToken)
                    : CreateOutcome(
                        command.CommandId,
                        SmsSubmissionStatus.Invalid,
                        SmsSubmissionOutcomeConstants.ValidationFailedErrorCode,
                        validation.ToString());

                // Only NotAccepted is retried: the provider definitely did not take the request, so resubmitting
                // cannot send the SMS twice. Unknown may have been sent and is never retried.
                if (outcome.Status == SmsSubmissionStatus.NotAccepted && attempt < retryOptions.MaxAttempts)
                {
                    return await ScheduleRetryAsync(command, attempt, cancellationToken);
                }

                // Preserve a possible submission result even if the caller cancelled.
                await commandStore.SaveOutcomeAsync(outcome, CancellationToken.None);
                SubscriberLog.RecordedOutcome(logger, outcome.Status, command.CommandId, outcome.EventId);
                await eventPublisher.PublishAsync(outcome, cancellationToken);

                return ToHandlingResult(outcome.Status);
            }
            catch (Exception ex)
            {
                SubscriberLog.ProcessingFailed(logger, command.CommandId, ex.GetType().Name);
                throw;
            }
        }

        private async Task<HandlingResult> ScheduleRetryAsync(
            SendSms command, int attempt, CancellationToken cancellationToken)
        {
            // Record the retry before scheduling it, so a redelivery after a failed schedule reschedules instead of
            // resubmitting. Like the outcome save, this ignores cancellation once the provider has answered.
            await commandStore.MarkRetryScheduledAsync(command.CommandId, attempt, CancellationToken.None);
            return await ScheduleNextAttemptAsync(command, attempt, cancellationToken);
        }

        private async Task<HandlingResult> ScheduleNextAttemptAsync(
            SendSms command, int attempt, CancellationToken cancellationToken)
        {
            var delay = GetRetryDelay(attempt);
            await retryScheduler.ScheduleAsync(command, attempt + 1, delay, cancellationToken);
            SubscriberLog.RetryScheduled(logger, command.CommandId, attempt, attempt + 1, delay);
            return HandlingResult.RetryScheduled;
        }

        // Capped exponential backoff with equal jitter: waits at least half the backoff, and spreads out retries
        // from the same outage so they don't all hit the provider at once.
        private TimeSpan GetRetryDelay(int attempt)
        {
            var backoffSeconds = Math.Min(
                retryOptions.MaxDelay.TotalSeconds,
                retryOptions.BaseDelay.TotalSeconds * Math.Pow(2, attempt - 1));
            return TimeSpan.FromSeconds(backoffSeconds / 2 + Random.Shared.NextDouble() * backoffSeconds / 2);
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
                return CreateUnknownOutcome(command.CommandId, SmsSubmissionOutcomeConstants.ProviderCallCancelledErrorCode);
            }
            catch (Exception ex)
            {
                SubscriberLog.ProviderCallFailed(logger, command.CommandId, ex.GetType().Name);
                return CreateUnknownOutcome(command.CommandId, SmsSubmissionOutcomeConstants.ProviderCallFailedErrorCode);
            }
            finally
            {
                SubscriberMetrics.ProviderDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds);
            }
        }

        private SmsSubmissionOutcome ToOutcome(Guid commandId, ProviderResult? response)
        {
            switch (response?.Status)
            {
                case ProviderResultStatus.Accepted:
                    return CreateOutcome(commandId, SmsSubmissionStatus.Accepted,
                        providerReference: response.ProviderReference);

                case ProviderResultStatus.Rejected:
                    return CreateOutcome(commandId, SmsSubmissionStatus.Rejected,
                        response.ErrorCode ?? SmsSubmissionOutcomeConstants.ProviderRejectedErrorCode,
                        SmsSubmissionOutcomeConstants.ProviderRejectedReason,
                        response.ProviderReference);

                case ProviderResultStatus.NotAccepted:
                    return CreateOutcome(commandId, SmsSubmissionStatus.NotAccepted,
                        response.ErrorCode ?? SmsSubmissionOutcomeConstants.ProviderNotAcceptedErrorCode,
                        SmsSubmissionOutcomeConstants.ProviderNotAcceptedReason,
                        response.ProviderReference);

                case ProviderResultStatus.Unknown:
                    return CreateUnknownOutcome(commandId,
                        response.ErrorCode ?? SmsSubmissionOutcomeConstants.ProviderOutcomeUnknownErrorCode,
                        response.ProviderReference);

                default:
                    SubscriberLog.ProviderContractViolation(logger, commandId);
                    return CreateUnknownOutcome(commandId, SmsSubmissionOutcomeConstants.ProviderContractViolationErrorCode);
            }
        }

        private static SmsSubmissionOutcome CreateUnknownOutcome(
            Guid commandId, string errorCode, string? providerReference = null) =>
            CreateOutcome(commandId, SmsSubmissionStatus.Unknown, errorCode,
                SmsSubmissionOutcomeConstants.ProviderOutcomeUnknownReason, providerReference);

        private static SmsSubmissionOutcome CreateOutcome(
            Guid commandId,
            SmsSubmissionStatus status,
            string? errorCode = null,
            string? reason = null,
            string? providerReference = null) =>
            new()
            {
                EventId = Guid.NewGuid(),
                CommandId = commandId,
                Status = status,
                OccurredAt = DateTimeOffset.UtcNow,
                ErrorCode = errorCode,
                Reason = reason,
                ProviderReference = providerReference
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
