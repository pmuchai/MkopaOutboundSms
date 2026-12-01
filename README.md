# M-KOPA Outbound SMS Command Subscriber

## Overview

This solution implements `SendSmsSubscriber`, the Command Subscriber for the `SendSms` command. It validates the command, submits it to the SMS provider at most once per `CommandId`, and publishes exactly one `SmsSubmissionOutcome` per `CommandId`. Duplicate deliveries never reach the provider again; they republish the recorded event.

All infrastructure sits behind interfaces in `Abstractions/`: `ICommandStore` (key-value store), `ISmsProvider` (external HTTP API) and `IEventPublisher` (pub-sub channel). The subscriber atomically reserves the `CommandId` before calling the provider, and saves the outcome before publishing it. The first saved outcome wins, so a late or concurrent attempt can never publish a different one. The store holds only the outcome, never the message body. Tests replace every dependency with substitutes or an in-memory store, so no real queue, store or HTTP call is involved. `Mkopa.OutboundSms.Contracts` contains only what calling services reference: the command, the event and its error codes.

## Caller contract

Every event a calling team can receive tells them what to do next, and the contract itself says so: the same guidance is in the XML docs on `SmsSubmissionStatus`, so it shows in their IDE.

| Status | What happened | Caller action | `ErrorCode` |
|---|---|---|---|
| `Accepted` | The provider took the SMS (not a delivery receipt). | None. Keep `ProviderReference` to match delivery reports. | null |
| `Invalid` | Validation failed; nothing was sent. | Fix the data, then send with a new `CommandId`. Resending unchanged fails again. | `PHONE_NUMBER_REQUIRED`, `PHONE_NUMBER_INVALID`, `MESSAGE_REQUIRED`, `MESSAGE_TOO_LONG`, `VALIDATION_FAILED` (a new rule without its own code yet) |
| `Rejected` | The provider permanently refused it; nothing was sent. | Don't resend unchanged. Flag the number or use another channel. | `PROVIDER_REJECTED` |
| `NotAccepted` | The provider definitely didn't take it (for example throttled or unavailable); nothing was sent. | Safe to resend after a delay, with a new `CommandId`. | `PROVIDER_NOT_ACCEPTED` |
| `Unknown` | It may or may not have been sent; the service never resends it. | Resend with a new `CommandId` only if a duplicate SMS is acceptable (for example an OTP). Otherwise raise it with support, quoting the `CommandId`. | `PROVIDER_OUTCOME_UNKNOWN`, `PROVIDER_CALL_FAILED`, `PROVIDER_CALL_CANCELLED`, `PROVIDER_CONTRACT_VIOLATION`, `PROCESSING_INTERRUPTED` |

These rules hold for every outcome:

- **Final and single:** a `CommandId` gets exactly one outcome, and it never changes. Resending the same `CommandId` replays that outcome, so any resend needs a new `CommandId`.
- **Branch on `Status`, then `ErrorCode`:** error codes are the service's own `SmsSubmissionErrorCodes` constants. The provider's raw code travels in `ProviderErrorCode`, and `Reason` is free text. Both are for support only, so a provider change can't break callers.
- **At least once, identical copies:** every copy of an outcome is identical, including `EventId`, so handle events idempotently by `CommandId`.
- **Never silent:** if processing stops after reserving the command, a later delivery publishes `Unknown` with `PROCESSING_INTERRUPTED` once `InFlightTimeout` (default 15 minutes) has passed, instead of leaving the caller waiting. The provider is not called again.
- **Forward compatible:** status values are fixed and start at 1. Treat 0, or a value you don't recognise, like `Unknown`.
- **One exception:** a command with an empty `CommandId` gets no event, since there is nothing to correlate it with. It is logged and dropped.

## Assumptions

- Phone numbers must be E.164 (`+` and up to 15 digits); messages are non-blank and at most 1,600 characters.
- Calling services send identical bodies for the same `CommandId`, as the archetype requires.
- The host redelivers an `Unresolved` command after `InFlightTimeout`, for example by abandoning it with a delay, before its max delivery count dead-letters it. `InFlightTimeout` exceeds the longest provider call plus the store write.

## Known limitations

- **No internal retries:** `NotAccepted` goes back to the caller to resend. Retrying internally first would be a later change that keeps this contract.
- **Interrupted commands resolve late, as `Unknown`:** the caller only hears after `InFlightTimeout`, and only if the host redelivers the command. Provider delivery reports or reconciliation could later find the real result. A slow attempt that finishes after the timeout logs its discarded result (event 1008) to support that.
- **No real infrastructure:** there is no host, store, provider or broker adapter yet.

## Regression safety

Each guard below stops a different way that a new change, written by a person or by AI, could break existing callers or behaviour.

| Guard | What it stops |
|---|---|
| Compiler settings: nullable reference types, `required` event members, XML docs required on the contract, and warnings as errors (`Directory.Build.props`) | Null and missing-field mistakes, and contract members shipped without caller guidance. |
| Public contract snapshot (`Contract/PublicContractTests.cs` against `PublicContract.approved.txt`) | Any rename, removal, or type, value or nullability change to what callers compile against or deserialize. A mismatch writes `PublicContract.received.txt` and lists the removed (breaking) and added lines. |
| `CODEOWNERS` on the Contracts project and `*.approved.txt` | Updating the snapshot to make the test pass without an owner's review. |
| Caller-contract checks on every event published in every test | A new path that publishes a status without a valid error code, with a code from another status, or without a reason. |
| Error-code table test | A new error code or status added without deciding which status it belongs to. |
| Behaviour tests for each guarantee: at-most-once submission, a single final outcome, replay, partial failures, cancellation, and the timeout boundary | A new feature breaking an existing guarantee. |
| Mutation testing with Stryker.NET (CI fails below 85%; the current score is 89%) | Tests that still pass but no longer catch bugs, for example weakened or deleted assertions. |
| CI on every pull request (`.github/workflows/ci.yml`) | Merging while any of the above fails. |

With AI writing some of the code, nothing callers see can change unnoticed: it needs a diff to the approved snapshot, which CODEOWNERS routes to human review. Tests can't be quietly weakened either, because the mutation score would drop. I review contract and snapshot diffs line by line, and treat a test edited in the same change as the code it covers as a requirement change that needs justifying.

## Build and test (.NET 10 SDK or newer)

There is no runnable host; the subscriber is exercised through its unit tests.

```powershell
dotnet build
dotnet test

# Mutation testing (about a minute)
dotnet tool restore
cd Mkopa.OutboundSms.Application.Tests
dotnet stryker
```

## AI assistance

After reviewing the requirements, I used GitHub Copilot in VS Code to discuss design tradeoffs, draft structured code tests, and refine documentation. I experimented by simulating concurrent duplicates, redeliveries and failures, and running coverage to find untested paths. I simplified its suggestions (validation, idempotency, provider error handling) and kept only what the unit tests proved.