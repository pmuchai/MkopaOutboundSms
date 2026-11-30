# M-KOPA Outbound SMS Command Subscriber

## Overview

This solution implements `SendSmsSubscriber`, the Command Subscriber for the `SendSms` command. It validates the command, submits it to the SMS provider, retries with capped, jittered backoff only when the provider definitely did not accept it, and publishes one `SmsSubmissionOutcome` event describing the final result. Duplicate deliveries never reach the provider again; they republish the original event.

All infrastructure sits behind interfaces in `Abstractions/`: `ICommandStore` (key-value store), `ISmsProvider` (external HTTP API), `IEventPublisher` (pub-sub channel) and `IRetryScheduler` (delayed requeue). The subscriber atomically claims each attempt (reserving the `CommandId` for the first) before calling the provider, and saves the outcome before publishing it. A retry is recorded in the store before the full command is requeued; the attempt number travels in delivery metadata (`DeliveryContext`), never in the contract, and the store compare-and-sets it so redelivered or concurrent copies of an attempt never resubmit. The store holds only attempt state and the outcome, never the message body. Tests replace every dependency with substitutes or an in-memory store, so no real queue, store or HTTP call is involved. `Mkopa.OutboundSms.Contracts` contains only the plain command and event classes that client services would reference.

`Mkopa.OutboundSms.Infrastructure` holds the Azure Service Bus adapters and the `InMemoryCommandStore`. `ServiceBusRetryScheduler` schedules the next attempt as a delayed message with ID `{CommandId}:{attempt}` and a `retry-attempt` property; `ServiceBusEventPublisher` sends events with ID `EventId`, so broker duplicate detection drops repeats of either. Messages about one command share the session `CommandId`, and `ServiceBusMessages` maps both ways for hosts.

The event's `Status` tells the caller what to do next. `Accepted`: the provider took the request. `Invalid`: validation failed. `Rejected`: the provider permanently refused. `NotAccepted`: the provider definitely did not take it, even after `RetryOptions.MaxAttempts` attempts, so resending with a new `CommandId` is safe. `Unknown`: acceptance is uncertain (for example a timeout or provider error), so it is never retried; do not resend blindly. `ErrorCode` and `Reason` carry the detail.

## Assumptions

- Phone numbers must be E.164 (`+` and up to 15 digits); messages are non-blank and at most 1,600 characters.
- Calling services send identical bodies for the same `CommandId`, as the archetype requires.

## Known limitations

- **Demo-grade store and provider:** the only `ICommandStore` is in memory, so state is lost on restart and not shared between instances, and there is no real SMS provider adapter. Provider `Retry-After` hints are not used yet.
- **Unresolved reservations:** a crash or failed save after claiming an attempt leaves no outcome or scheduled retry, so redeliveries return `Unresolved`. Reservations never expire, to avoid double sends; callbacks or reconciliation against the provider would resolve them.
- **Duplicate events:** replays republish the original event, so consumers must deduplicate by `EventId`.
- **Empty `CommandId`:** rejected without an event, since there is nothing to correlate it with.

## Build and test (.NET 10 SDK or newer)

The unit tests need no queue. A demo host that runs the subscriber on Azure Service Bus lives in `..\MkopaOutboundClient`; see its README.

```powershell
dotnet build
dotnet test
```

## AI assistance

After reviewing the requirements, I used GitHub Copilot in VS Code to discuss design tradeoffs, draft structured code tests, and refine documentation. I experimented by simulating concurrent duplicates, redeliveries and failures, and running coverage to find untested paths. I simplified its suggestions (validation, idempotency, provider error handling) and kept only what the unit tests proved.