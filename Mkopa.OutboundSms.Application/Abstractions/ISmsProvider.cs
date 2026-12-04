using Mkopa.OutboundSms.Contracts.Commands;
using Mkopa.OutboundSms.Application.Models;

namespace Mkopa.OutboundSms.Application.Abstractions
{
    public interface ISmsProvider
    {
        /// <summary>
        /// Submits an SMS and returns a non-null result with a supported status.
        /// </summary>
        /// <remarks>
        /// Adapters classify expected transport failures as results: NotAccepted when the provider definitely did not
        /// take the request, Unknown when acceptance is uncertain. Exceptions and invalid results are treated as Unknown.
        /// Implementations should not retry: the subscriber schedules retries of NotAccepted results with backoff, so
        /// internal retries would multiply provider calls.
        /// </remarks>
        Task<ProviderResult> SendAsync(SendSms command, CancellationToken cancellationToken);
    }
}
