# Local Secrets Management

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Setup](#setup)
- [How It Works](#how-it-works)
- [Deployed Environments](#deployed-environments)
- [Troubleshooting](#troubleshooting)
- [References](#references)

---

## Overview

No secret is committed: `appsettings.json` holds `set-via-environment` placeholders for the database name, user and password and the MIS/ASM app credentials. On your machine the real values live in one git-ignored file, `.env` at the repo root, built from the committed template [`.env.example`](../../.env.example). Deployed environments get them from Vault as environment variables.

## Setup

```bash
cp .env.example .env
```

Replace every `set-via-environment` value. `.env` is git-ignored (`.gitignore`) and excluded from the Docker build context (`.dockerignore`). Never share it over email or chat, and never put production secrets in it.

## How It Works

The one file serves everything local:

| Who | Reads | Rule |
| --- | --- | --- |
| The API (`dotnet run`, F5) | `.env`, nearest one from the working directory up to the repo root (the folder with `GSS.slnx`) | `Program` loads it with DotEnv.Net (`Api/Helpers/LocalEnvFile`) before the configuration is built and logs `Loaded local settings from ...`. Variables already set in the environment win. Under a test host it is never loaded. |
| Docker Compose | `.env` (Compose reads it natively) | `compose.yaml` takes only the `SsoV2Service`/`MisService`/`AsmService` keys and the optional `SQLSERVER_PASSWORD` and `*_HOST_PORT` keys; it stops naming any missing service key. Its database, cache and telemetry settings are fixed in `compose.yaml`. |
| Integration tests | `INTEGRATION_TEST_DB_*` environment variables only | Not read from `.env`; defaults come from `tests/GSS.IntegrationTests/appsettings.Testing.json`. |

Each reader ignores keys it does not use.

Precedence for the API: command line > environment variables (shell, IDE launch profile, Vault) > `.env` > `appsettings.json`.

Keys are configuration paths with `__` for `:`, so `DbConnectionSettings__Read__Password` sets `DbConnectionSettings:Read:Password`. Any `appsettings.json` key can be overridden this way. A `#` in a value is part of the value (inline comments are off).

The NuGet build token never goes in this file: export `NUGET_AUTH_TOKEN` in your shell.

## Deployed Environments

QA, UAT and Production have no `.env`. The deploy pipeline reads the secrets from Vault and injects them as environment variables. The Docker image never contains the file.

## Troubleshooting

| Symptom | Cause | Fix |
| --- | --- | --- |
| No `Loaded local settings from ...` line at startup | No `.env` between the working directory and the repo root | Create it at the repo root |
| Startup fails connecting to the database, or MIS/ASM calls are rejected | A value is still `set-via-environment` | Set it in `.env` |
| A value in `.env` is ignored | The same variable is set in your shell or IDE launch profile, which wins | `unset` it, or change it there |
| `docker compose up` stops: `set SsoV2Service__Url in .env` | `.env` is missing or incomplete | `cp .env.example .env` and fill it in |
| A changed value does not apply | The API reads `.env` once, at startup | Restart the API |

## References

- [Docker Compose](docker-compose.md)
- [Configuration in ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/)
