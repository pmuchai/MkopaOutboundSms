using Azure.Messaging.ServiceBus;
using Mkopa.OutboundSms.Contracts.Commands;
using Mkopa.OutboundSms.Contracts.Events;
using Mkopa.OutboundSms.Infrastructure.ServiceBus;
using NSubstitute;

namespace Mkopa.OutboundSms.Infrastructure.Tests.ServiceBus
{
    public class ServiceBusAdapterTests
    {
        private static readonly SendSms Command = new()
        {
            CommandId = Guid.NewGuid(),
            PhoneNumber = "+254700000001",
            MessageText = "Payment received."
        };

        private readonly ServiceBusSender sender = Substitute.For<ServiceBusSender>();

        [Fact]
        public async Task ScheduleAsync_SchedulesTheNextAttemptAfterTheDelay()
        {
            var delay = TimeSpan.FromSeconds(30);
            var before = DateTimeOffset.UtcNow;

            await new ServiceBusRetryScheduler(sender).ScheduleAsync(Command, 2, delay, CancellationToken.None);

            var arguments = sender.ReceivedCalls().Single().GetArguments();
            var message = (ServiceBusMessage)arguments[0]!;
            Assert.Equal($"{Command.CommandId}:2", message.MessageId);
            Assert.Equal(Command.CommandId.ToString(), message.SessionId);
            Assert.InRange((DateTimeOffset)arguments[1]!, before + delay, DateTimeOffset.UtcNow + delay);

            var received = Receive(message);
            Assert.Equal(2, ServiceBusMessages.ReadAttempt(received));
            Assert.Equivalent(Command, ServiceBusMessages.ReadBody<SendSms>(received));
        }

        [Fact]
        public void FromCommand_FirstAttemptIsKeyedByCommandIdWithoutAnAttempt()
        {
            var message = ServiceBusMessages.FromCommand(Command);

            Assert.Equal(Command.CommandId.ToString(), message.MessageId);
            Assert.Empty(message.ApplicationProperties);
            Assert.Equal(1, ServiceBusMessages.ReadAttempt(Receive(message)));
        }

        [Theory]
        [InlineData("two")]
        [InlineData(0)]
        [InlineData(true)]
        [InlineData(2.4)]
        public void ReadAttempt_RejectsAMalformedAttempt(object attempt)
        {
            var message = ServiceBusModelFactory.ServiceBusReceivedMessage(
                properties: new Dictionary<string, object> { [ServiceBusMessages.AttemptProperty] = attempt });

            Assert.Throws<FormatException>(() => ServiceBusMessages.ReadAttempt(message));
        }

        [Fact]
        public async Task PublishAsync_SendsTheOutcomeKeyedByEventIdWithTheStatusAsText()
        {
            var outcome = new SmsSubmissionOutcome
            {
                EventId = Guid.NewGuid(),
                CommandId = Command.CommandId,
                Status = SmsSubmissionStatus.Accepted
            };

            await new ServiceBusEventPublisher(sender).PublishAsync(outcome, CancellationToken.None);

            var message = (ServiceBusMessage)sender.ReceivedCalls().Single().GetArguments()[0]!;
            Assert.Equal(outcome.EventId.ToString(), message.MessageId);
            Assert.Equal(outcome.CommandId.ToString(), message.CorrelationId);
            Assert.Equal(outcome.CommandId.ToString(), message.SessionId);
            Assert.Equal(nameof(SmsSubmissionOutcome), message.Subject);
            Assert.Contains("\"status\":\"Accepted\"", message.Body.ToString());
        }

        [Fact]
        public async Task PublishAsync_SendsOtherEventsWithGeneratedMessageId()
        {
            await new ServiceBusEventPublisher(sender).PublishAsync("event", CancellationToken.None);

            var message = (ServiceBusMessage)sender.ReceivedCalls().Single().GetArguments()[0]!;
            Assert.False(string.IsNullOrEmpty(message.MessageId));
            Assert.Null(message.CorrelationId);
            Assert.Null(message.SessionId);
        }

        private static ServiceBusReceivedMessage Receive(ServiceBusMessage message) =>
            ServiceBusModelFactory.ServiceBusReceivedMessage(body: message.Body, properties: message.ApplicationProperties);
    }
}
