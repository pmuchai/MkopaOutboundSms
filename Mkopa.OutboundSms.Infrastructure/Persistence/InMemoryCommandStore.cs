using Mkopa.OutboundSms.Application.Abstractions;
using Mkopa.OutboundSms.Contracts.Events;
using Mkopa.OutboundSms.Application.Models;
using System.Collections.Concurrent;

namespace Mkopa.OutboundSms.Infrastructure.Persistence
{
    /// <summary>
    /// Stores command reservations, retry attempts and submission outcomes in memory.
    /// </summary>
    /// <remarks>For tests and single-instance demos only: state is lost on restart and not shared between instances, so
    /// production needs a durable store with the same compare-and-set semantics.</remarks>
    public sealed class InMemoryCommandStore : ICommandStore
    {
        private readonly ConcurrentDictionary<Guid, InMemoryCommandRecord> records = new();

        public Task<CommandClaim> TryAcquireAsync(
            Guid commandId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var now = DateTimeOffset.UtcNow;
            var record = new InMemoryCommandRecord(commandId, now, now);

            if (records.TryAdd(commandId, record))
            {
                return Task.FromResult(new CommandClaim(true));
            }

            return Task.FromResult(ToClaim(records[commandId]));
        }

        public Task<CommandClaim> TryBeginRetryAsync(
            Guid commandId,
            int attempt,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            while (true)
            {
                var current = GetReserved(commandId);
                if (current.Outcome is not null || !current.RetryScheduled || current.Attempt != attempt - 1)
                {
                    return Task.FromResult(ToClaim(current));
                }

                var updated = current with
                {
                    Attempt = attempt,
                    RetryScheduled = false,
                    UpdatedAt = DateTimeOffset.UtcNow
                };

                if (records.TryUpdate(commandId, updated, current))
                {
                    return Task.FromResult(new CommandClaim(true, Attempt: attempt));
                }
            }
        }

        public Task MarkRetryScheduledAsync(
            Guid commandId,
            int attempt,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            while (true)
            {
                var current = GetReserved(commandId);
                if (current.Outcome is not null || current.Attempt != attempt)
                {
                    throw new InvalidOperationException("The attempt is not in progress.");
                }

                if (current.RetryScheduled)
                {
                    return Task.CompletedTask;
                }

                var updated = current with
                {
                    RetryScheduled = true,
                    UpdatedAt = DateTimeOffset.UtcNow
                };

                if (records.TryUpdate(commandId, updated, current))
                {
                    return Task.CompletedTask;
                }
            }
        }

        public Task SaveOutcomeAsync(
            SmsSubmissionOutcome outcome,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            while (true)
            {
                var current = GetReserved(outcome.CommandId);
                if (current.Outcome is not null)
                {
                    if (current.Outcome == outcome)
                    {
                        return Task.CompletedTask;
                    }

                    throw new InvalidOperationException(
                        "The command already has a different outcome.");
                }

                if (current.RetryScheduled)
                {
                    throw new InvalidOperationException("The command has a scheduled retry.");
                }

                var updated = current with
                {
                    Outcome = outcome,
                    UpdatedAt = DateTimeOffset.UtcNow
                };

                if (records.TryUpdate(outcome.CommandId, updated, current))
                {
                    return Task.CompletedTask;
                }
            }
        }

        // Inspection helpers: read state without reserving the ID as TryAcquireAsync would.
        public bool IsReserved(Guid commandId) => records.ContainsKey(commandId);

        public SmsSubmissionOutcome? GetOutcome(Guid commandId) =>
            records.TryGetValue(commandId, out var record) ? record.Outcome : null;

        public bool IsRetryScheduled(Guid commandId, int attempt) =>
            records.TryGetValue(commandId, out var record) && record.RetryScheduled && record.Attempt == attempt;

        private InMemoryCommandRecord GetReserved(Guid commandId) =>
            records.TryGetValue(commandId, out var record)
                ? record
                : throw new InvalidOperationException("The command has not been reserved.");

        private static CommandClaim ToClaim(InMemoryCommandRecord record) =>
            new(false, record.Outcome, record.Attempt, record.RetryScheduled);

        private sealed record InMemoryCommandRecord(
            Guid CommandId,
            DateTimeOffset CreatedAt,
            DateTimeOffset UpdatedAt,
            SmsSubmissionOutcome? Outcome = null,
            int Attempt = 1,
            bool RetryScheduled = false);
    }
}