using Azure.Messaging.ServiceBus;
using Mkopa.OutboundSms.Application.Abstractions;
using Mkopa.OutboundSms.Contracts.Commands;

namespace Mkopa.OutboundSms.Infrastructure.ServiceBus
{
    /// <summary>
    /// Schedules a retry as a delayed message on the command queue, so no process has to stay up for the delay.
    /// </summary>
    public sealed class ServiceBusRetryScheduler(ServiceBusSender sender) : IRetryScheduler
    {
        public Task ScheduleAsync(SendSms command, int attempt, TimeSpan delay, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(command);
            // Attempt 1 would reuse the client's message ID, which duplicate detection drops.
            ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 2);
            ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);

            return sender.ScheduleMessageAsync(
                ServiceBusMessages.FromCommand(command, attempt), DateTimeOffset.UtcNow + delay, cancellationToken);
        }
    }
}
