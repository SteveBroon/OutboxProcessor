# OutboxProcessor

## About this sample

This repository is a **sample** based on an original codebase, with parts of it generated using GitHub Copilot. It is intended to illustrate how a multi-tenant transactional outbox processor can be structured in .NET. It is not a production-ready component. Review, test and harden it against your own requirements (security, scaling, observability and failure handling) before using it in a live environment.

## What it does

OutboxProcessor is a .NET background worker (`Microsoft.Extensions.Hosting`) that reads outbox messages for multiple tenants and publishes them to an HTTP event endpoint.

- **Multi-tenant scheduling:** tenants are claimed through time-limited leases, so several worker loops (and several machines) can run without processing the same tenant at once. Lease operations are intended to go through an external endpoint rather than being issued directly against the database by this worker (see [Leasing](#leasing)).
- **Parallel workers:** `Worker` starts `Scheduler:WorkerCount` loops. Each loop claims a tenant, processes a batch, and releases the lease with the number of rows handled and whether processing failed.
- **Encrypted connection strings:** tenant connection strings are decrypted with AES before use (`Security/AesConnectionStringDecryptor.cs`).
- **HTTP publishing with retries:** messages are sent to `EventEndpoint:Url` using a typed `HttpClient`, with configurable timeout, retry count and retry delay.
- **Fail-fast configuration:** options are validated at startup (`ValidateOnStart`), so invalid settings stop the host before any work begins.

## Project layout

```
OutboxProcessor/
├── Program.cs              Host setup, options validation and DI registration
├── Worker.cs               Background loops that claim, process and release tenant leases
├── Options/                SchedulerOptions, EncryptionOptions, EventEndpointOptions
├── Processing/             Tenant processing and outbox message access
├── Publishing/             IEventPublisher and HTTP implementation
├── Security/               Connection string decryption
└── Tenants/                Tenant model, leases and scheduler
sql/                        Illustrative database scripts (see Database setup)
```

## Configuration

Settings are read from `appsettings.json` (and `appsettings.Development.json`) or environment variables.

| Section | Key | Requirement |
|---|---|---|
| `Scheduler` | `WorkerCount`, `BatchSize` | Positive integers |
| `Scheduler` | `LeaseDuration`, `ClaimDuration` | At least 1 second |
| `Scheduler` | `IdleDelay` | Positive |
| `Encryption` | `Key` | Base64-encoded 32-byte (AES-256) key |
| `EventEndpoint` | `Url` | Absolute `http` or `https` URL |
| `EventEndpoint` | `Timeout` | Positive, and shorter than both `LeaseDuration` and `ClaimDuration` |
| `EventEndpoint` | `MaxRetries` | Positive |
| `EventEndpoint` | `RetryDelay` | Not negative |
| `EventEndpoint` | `ConnectTimeout` | Positive |

Do not commit real encryption keys or connection strings. Use user secrets, environment variables or a secret store instead.

## Leasing

Tenant leases are claimed and released through an external endpoint, so the worker does not need direct access to the scheduling database. The intended flow is:

1. A worker loop asks the endpoint to claim a tenant for its `worker` identifier, for a lease of `Scheduler:LeaseDuration`.
2. The endpoint returns the tenant and its worker slot, or no tenant if none is available.
3. After processing, the worker asks the endpoint to release the lease, reporting the number of events handled and whether processing failed. If the release fails, the lease expires on its own.

> **Current implementation:** `Tenants/TenantScheduler.cs` does not yet call an external endpoint. It connects directly to the `Master` connection string and runs the `dbo.schedule_claim` and `dbo.schedule_release` stored procedures. Only event publishing (`Publishing/HttpEventPublisher.cs`) uses HTTP today. Moving leasing behind the endpoint is the intended design, and the endpoint and its configuration are not yet part of this sample.

## Database setup

Illustrative schema scripts are in [sql/](./sql/). Run them as follows:

| Script | Run in | Purpose |
|---|---|---|
| [Scheduler.sql](./sql/Scheduler.sql) | The central scheduler database (the `Master` connection string) | Creates `dbo.tenant`, `dbo.tenant_schedule` and the `dbo.schedule_claim` and `dbo.schedule_release` procedures used for leasing. Also inserts 10 sample tenants. Run this first. |
| [Outbox.sql](./sql/Outbox.sql) | Each tenant database (the database in each tenant's `connection_string`) | Creates `dbo.billing_outbox`, `dbo.event_type` and the `dbo.outbox_claim` and `dbo.outbox_apply_results` procedures used for claiming and publishing events. |

The scripts are illustrative and are not production-ready. The sample tenant connection strings in the scheduler script are plain text, but the worker decrypts them with AES, so they must be encrypted with the `Encryption:Key` value before the worker can connect.

## Getting started

Prerequisites: the .NET SDK version targeted by `OutboxProcessor.csproj` (`net11.0`).

```bash
dotnet restore
dotnet build
dotnet run --project OutboxProcessor
```

To run with the Development settings, set `DOTNET_ENVIRONMENT=Development` or use the profile in `Properties/launchSettings.json`.

## Notes

- Lease timing matters: `EventEndpoint:Timeout` must be shorter than the lease and claim durations, otherwise a lease can expire while a publish call is still in flight. The startup validation enforces this.
- If releasing a lease fails, the error is logged and the lease expires on its own. Processing errors are not hidden by release failures.
