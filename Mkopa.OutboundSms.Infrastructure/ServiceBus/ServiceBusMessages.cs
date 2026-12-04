using Azure.Messaging.ServiceBus;
using Mkopa.OutboundSms.Contracts.Commands;
using Mkopa.OutboundSms.Contracts.Events;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mkopa.OutboundSms.Infrastructure.ServiceBus
{
    /// <summary>
    /// Maps commands and events to and from Service Bus messages.
    /// </summary>
    /// <remarks>The subject is the payload type name, so a consumer can route without reading the body. The retry attempt
    /// travels as an application property, keeping it out of the command contract. Messages about one command share a
    /// session, so a session-enabled entity hands them to one receiver at a time, in order.</remarks>
    public static class ServiceBusMessages
    {
        public const string AttemptProperty = "retry-attempt";

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

        /// <summary>
        /// Creates the message for one attempt of a command.
        /// </summary>
        /// <remarks>Each attempt has its own message ID, so broker duplicate detection drops a repeated schedule of a
        /// retry without dropping the next attempt.</remarks>
        public static ServiceBusMessage FromCommand(SendSms command, int attempt = 1)
        {
            var message = Create(command, command.CommandId.ToString(), command.CommandId);
            if (attempt > 1)
            {
                message.MessageId = $"{command.CommandId}:{attempt}";
                message.ApplicationProperties[AttemptProperty] = attempt;
            }

            return message;
        }

        /// <summary>
        /// Creates an event message; an outcome is keyed by its event ID, so republishing it is idempotent.
        /// </summary>
        public static ServiceBusMessage FromEvent<TEvent>(TEvent @event) => @event is SmsSubmissionOutcome outcome
            ? Create(outcome, outcome.EventId.ToString(), outcome.CommandId)
            : Create(@event, messageId: Guid.NewGuid().ToString(), commandId: null);

        public static T ReadBody<T>(ServiceBusReceivedMessage message) =>
            message.Body.ToObjectFromJson<T>(Json) ?? throw new FormatException($"The {typeof(T).Name} body is empty.");

        /// <summary>
        /// Reads the attempt a delivery represents; client messages carry no attempt and are the first.
        /// </summary>
        public static int ReadAttempt(ServiceBusReceivedMessage message)
        {
            if (!message.ApplicationProperties.TryGetValue(AttemptProperty, out var value))
            {
                return 1;
            }

            return int.TryParse(value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var attempt) && attempt >= 1
                ? attempt
                : throw new FormatException($"{AttemptProperty} must be at least 1.");
        }

        private static ServiceBusMessage Create<T>(T body, string? messageId, Guid? commandId) =>
            new(BinaryData.FromObjectAsJson(body, Json))
            {
                MessageId = messageId,
                CorrelationId = commandId?.ToString(),
                SessionId = commandId?.ToString(),
                Subject = typeof(T).Name,
                ContentType = "application/json"
            };
    }
}
