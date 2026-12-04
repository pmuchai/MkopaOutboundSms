namespace Mkopa.OutboundSms.Application.Models
{
    /// <summary>
    /// Transport metadata for one delivery of a command, read by the host from the message headers.
    /// </summary>
    /// <remarks>Kept out of the command contract: client services never set it. The subscriber writes the next attempt
    /// when it schedules a retry and reads it back when that retry is delivered.</remarks>
    /// <param name="Attempt">The 1-based provider submission attempt this delivery represents.</param>
    public sealed record DeliveryContext(int Attempt)
    {
        /// <summary>A delivery from a client service, which carries no retry metadata.</summary>
        public static DeliveryContext FirstDelivery { get; } = new(1);
    }
}
