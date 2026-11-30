using Azure.Messaging.ServiceBus;
using Mkopa.OutboundSms.Application.Abstractions;

namespace Mkopa.OutboundSms.Infrastructure.ServiceBus
{
    /// <summary>
    /// Publishes events through a Service Bus sender, normally for a topic that client services subscribe to.
    /// </summary>
    public sealed class ServiceBusEventPublisher(ServiceBusSender sender) : IEventPublisher
    {
        public Task PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(message);
            return sender.SendMessageAsync(ServiceBusMessages.FromEvent(message), cancellationToken);
        }
    }
}
