namespace Mkopa.OutboundSms.Application.Subscribers
{
    /// <summary>
    /// Settings for <see cref="SendSmsSubscriber"/>.
    /// </summary>
    public sealed record SendSmsSubscriberOptions
    {
        /// <summary>
        /// How long a claimed command may go without an outcome before a later delivery reports it as Unknown, so
        /// the caller is never left waiting. Must exceed the longest provider call plus the store write, or a slow
        /// but live attempt is reported as Unknown. Hosts must redeliver an <c>Unresolved</c> command after this
        /// time, for example by abandoning it with a delay, before it is dead-lettered.
        /// </summary>
        public TimeSpan InFlightTimeout { get; init; } = TimeSpan.FromMinutes(15);
    }
}
