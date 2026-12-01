using Mkopa.OutboundSms.Contracts.Events;
using Mkopa.OutboundSms.Application.Models;

namespace Mkopa.OutboundSms.Application.Abstractions
{
    public interface ICommandStore
    {
        /// <summary>
        /// Atomically reserves the ID or returns its existing reservation time and outcome.
        /// Reservations must survive failures and must not expire automatically.
        /// </summary>
        Task<CommandClaim> TryAcquireAsync(Guid commandId, CancellationToken cancellationToken);

        /// <summary>
        /// Durably records the outcome unless one is already recorded, and returns the recorded outcome.
        /// The first outcome wins and never changes, so every published copy is identical.
        /// A failed or ambiguous write must leave the reservation in place.
        /// Store implementations must impose their own operation timeout.
        /// </summary>
        Task<SmsSubmissionOutcome> SaveOutcomeAsync(SmsSubmissionOutcome outcome, CancellationToken cancellationToken);
    }
}
