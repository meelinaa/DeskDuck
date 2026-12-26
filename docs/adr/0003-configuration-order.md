# 3. Order of the configuration sources

**Status:** accepted. Since [ADR 7](0007-secrets-and-tls.md), secrets are encrypted in the settings file, and the file only contains values that differ from the defaults.

## Context

The README recommended .NET user secrets for passwords. They had no effect, because the project had no user secrets ID. Even with one, the user's settings file would have replaced them, because it was loaded last. The same applied to environment variables.

There was also a risk when saving. If the file could not be read, the settings window continued with default values and then overwrote the file with them. The RabbitMQ password was lost, and without it the app could not start at that time.

## Decision

Later sources win:

1. `appsettings.json` next to the application (defaults)
2. `%LocalAppData%\DeskDuck\appsettings.json` (the user's settings)
3. .NET user secrets
4. Environment variables that start with `DESKDUCK_`

The settings window reads and writes only the second file, with the first one as a fallback. It changes only the values it shows, replaces the file in one step, and writes nothing if the existing file cannot be read.

## Consequences

- Passwords do not have to be stored in a settings file.
- A value from user secrets or an environment variable also applies when the settings window shows something else. This is intended: secrets must never be copied into the file.
- No RabbitMQ password is shipped. The user chooses one for the broker and enters it in the app, see [ADR 7](0007-secrets-and-tls.md).
