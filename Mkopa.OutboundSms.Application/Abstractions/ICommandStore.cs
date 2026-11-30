using Mkopa.OutboundSms.Contracts.Events;
using Mkopa.OutboundSms.Application.Models;

namespace Mkopa.OutboundSms.Application.Abstractions
{
    public interface ICommandStore
    {
        /// <summary>
        /// Atomically reserves the ID for the first attempt, or returns its current state.
        /// Reservations must survive failures and must not expire automatically.
        /// </summary>
        Task<CommandClaim> TryAcquireAsync(Guid commandId, CancellationToken cancellationToken);

        /// <summary>
        /// Atomically claims <paramref name="attempt"/> (2 or more) only if the previous attempt ended in a scheduled
        /// retry; otherwise returns the current state unchanged. Throws if the ID was never reserved.
        /// </summary>
        Task<CommandClaim> TryBeginRetryAsync(Guid commandId, int attempt, CancellationToken cancellationToken);

        /// <summary>
        /// Durably records that <paramref name="attempt"/>, which the caller holds, ended in a scheduled retry.
        /// Store implementations must impose their own operation timeout.
        /// </summary>
        Task MarkRetryScheduledAsync(Guid commandId, int attempt, CancellationToken cancellationToken);

        /// <summary>
        /// Durably records an immutable final outcome before returning.
        /// A failed or ambiguous write must leave the reservation in place.
        /// Store implementations must impose their own operation timeout.
        /// </summary>
        Task SaveOutcomeAsync(SmsSubmissionOutcome outcome, CancellationToken cancellationToken);
    }
}
