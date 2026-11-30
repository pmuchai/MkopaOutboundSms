using Mkopa.OutboundSms.Application.Enums;
using Mkopa.OutboundSms.Application.Models;

namespace Mkopa.OutboundSms.Application.Abstractions
{
    public interface ICommandSubscriber<TCommand>
    {
        /// <summary>
        /// Processes one delivery of the specified command asynchronously.
        /// </summary>
        /// <param name="command">The command to process.</param>
        /// <param name="delivery">The delivery metadata, such as the attempt number, read from the message.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <returns>A task that represents the asynchronous operation and contains the command handling result.</returns>
        Task<HandlingResult> HandleAsync(TCommand command, DeliveryContext delivery, CancellationToken cancellationToken);
    }
}
