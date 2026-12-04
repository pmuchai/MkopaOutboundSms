using Mkopa.OutboundSms.Contracts.Commands;

namespace Mkopa.OutboundSms.Application.Abstractions
{
    public interface IRetryScheduler
    {
        /// <summary>
        /// Durably schedules the command to be delivered to the subscriber again as <paramref name="attempt"/>
        /// once <paramref name="delay"/> has elapsed.
        /// </summary>
        /// <remarks>
        /// The full command is requeued because the store must not hold the message body. The attempt travels as
        /// message metadata, never in the command. Implementations should deduplicate on the CommandId and attempt
        /// (for example with a message ID of "{CommandId}:{attempt}"); the store also rejects duplicate attempts.
        /// </remarks>
        Task ScheduleAsync(SendSms command, int attempt, TimeSpan delay, CancellationToken cancellationToken);
    }
}
