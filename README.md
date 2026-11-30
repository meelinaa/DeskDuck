# 🦆 DeskDuck

> A desktop duck for Windows that shows notifications from RabbitMQ, watches your system and answers questions with a local language model.

[![CI](https://github.com/meelinaa/DeskDuck/actions/workflows/ci.yml/badge.svg)](https://github.com/meelinaa/DeskDuck/actions/workflows/ci.yml)

<div align="center">
  <img src="docs/images/walking.gif" alt="The duck walks across the desktop" />
</div>

DeskDuck is a transparent overlay for Windows. The duck walks across the desktop and shows messages in a speech bubble. Any program can send such a message through RabbitMQ. DeskDuck itself reports low battery, high processor or memory load, and the weather. A chat window uses a language model that Ollama runs on your own computer. The user interface is in German.

## Contents

- [Features](#features)
- [How it works](#how-it-works)
- [Technical details](#technical-details)
- [Getting started](#getting-started)
- [Configuration](#configuration)
- [Tests](#tests)
- [Troubleshooting](#troubleshooting)
- [Why this project](#why-this-project)

## Features

**Every notification can be read.** Each message stays visible for 30 seconds or until you close it. Until then, RabbitMQ holds back the next one, so messages do not replace each other. Notifications can contain a web link.

![A notification in the speech bubble](docs/images/notification.gif)

**Warnings without repetition.** A warning about battery, processor or memory is sent once. The value has to recover clearly before the next one. If the broker is not available, the warning is sent again later. There is no battery warning while charging.

**Private chat.** The chat uses a local Ollama model. Replies appear while they are being written and can be stopped at any time.

![The chat window](docs/images/chat.png)

**Stays out of the way.** Only the duck, the speech bubble and the optional coordinates react to the mouse. All other clicks reach the windows behind the overlay. You can drag the duck to another monitor, where it stays within the visible area and off the taskbar. `Ctrl + Alt + Shift + D` brings it back to the center of the main monitor.

**Settings without a restart.** Changes to the movement, the warnings and the weather apply as soon as they are saved.

| Movement | System monitor | Weather |
|---|---|---|
| ![Movement settings](docs/images/settings-movement.png) | ![System monitor settings](docs/images/settings-monitor.png) | ![Weather settings](docs/images/settings-weather.png) |

## How it works

DeskDuck uses ports and adapters. `DeskDuck.Core` contains the logic and defines interfaces for everything outside it. The other two projects implement these interfaces. `DeskDuck.Core` knows neither Windows nor RabbitMQ nor Ollama.

```mermaid
graph LR
    subgraph Desktop["DeskDuck.Desktop"]
        UI["WinUI windows"]
        Metrics["Windows metrics"]
    end
    subgraph Core["DeskDuck.Core"]
        Logic["View models, movement,<br/>alert rules"]
        Ports(["Interfaces"])
    end
    subgraph Infrastructure["DeskDuck.Infrastructure"]
        Adapters["Adapters"]
    end

    UI --> Logic
    Logic --> Ports
    Metrics -.implements.-> Ports
    Adapters -.implements.-> Ports
    Adapters <--> RabbitMQ[(RabbitMQ)]
    Adapters --> Ollama[(Ollama)]
    Adapters --> Weather[(OpenWeatherMap)]
```

[docs/architecture.md](docs/architecture.md) describes the message format, the path of a notification, threads, and startup. The reasons for the most important decisions are in [docs/adr](docs/adr).

### Repository

```text
├── src/
│   ├── DeskDuck.Core/            Logic and interfaces (net11.0)
│   ├── DeskDuck.Infrastructure/  RabbitMQ, Ollama, weather, settings file (net11.0)
│   └── DeskDuck.Desktop/         WinUI, Windows APIs, composition root
├── tests/
│   ├── DeskDuck.Core.UnitTests/
│   ├── DeskDuck.Infrastructure.UnitTests/
│   ├── DeskDuck.ArchitectureTests/   Checks the dependencies between the projects
│   ├── DeskDuck.IntegrationTests/    Uses a real RabbitMQ in a container
│   └── DeskDuck.TestSupport/         Shared test helpers
├── deploy/rabbitmq/              Docker Compose file for the broker
├── docs/                         Architecture, decisions, images
├── eng/                          Scripts for local use and CI
├── Directory.Build.props         Shared build settings
└── Directory.Packages.props      All package versions in one place
```

Within each project, files are grouped by feature, for example Chat, Movement or Weather.

## Technical details

| Area | Technology |
|---|---|
| Platform | .NET 11 with C# 15, WinUI 3 (Windows App SDK) |
| User interface pattern | MVVM with CommunityToolkit.Mvvm |
| Services | Microsoft.Extensions.Hosting, dependency injection, validated options |
| Messaging | RabbitMQ.Client 7, RabbitMQ 3.13 in Docker Compose |
| Language model | Ollama with OllamaSharp |
| HTTP | `IHttpClientFactory`; retries for the weather with Microsoft.Extensions.Http.Resilience |
| Movement | State machine with Stateless |
| Windows API | Source-generated calls (`LibraryImport`) |
| Logging | Serilog, one file per day |
| Tests | xUnit v3, Moq, `FakeTimeProvider`, Testcontainers |

Some design decisions:

- **Reliable messaging.** The publisher waits for a confirmation from the broker. The consumer connects again when the connection, only the channel, or only its subscription ends. The wait between attempts grows from 5 to 60 seconds.
- **Safe handling of messages.** Messages that cannot be read are rejected and do not block the queue. Only `http` and `https` links are offered, so a message cannot start a program.
- **Known problems are part of the result.** The chat and the weather return known problems as C# 15 union types. Each text for the user is chosen in a switch expression over a closed hierarchy, so a case without a text does not compile.
- **Safe settings.** Saving changes only the displayed values and replaces the file in one step. If the existing file cannot be read, nothing is overwritten.
- **Changes while running.** `LiveOptions<T>` ignores reloads without a real change and keeps the last valid values after an invalid edit.
- **Testable time.** Movement, display times and intervals use `TimeProvider`. The tests advance the clock themselves instead of waiting.
- **No passwords or keys in logs.** Options leave out passwords and API keys when they are written as text. An architecture test checks this for every options type.

## Getting started

### Requirements

| Requirement | Purpose |
|---|---|
| Windows 10 (1809) or later | Runs the app |
| [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) | Builds and runs the app |
| [Windows App Runtime 2](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads), 2.7.0 or later | Runs the app outside Visual Studio |
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) | RabbitMQ and the integration tests |
| [Ollama](https://ollama.com/) | Only for the chat |

### Start

```powershell
git clone https://github.com/meelinaa/DeskDuck.git
cd DeskDuck

# Start RabbitMQ
docker compose -f deploy/rabbitmq/docker-compose.yml up -d

# Optional: download a model for the chat
ollama pull llama3.2

# Start DeskDuck
dotnet run --project src/DeskDuck.Desktop
```

In Visual Studio, set `DeskDuck.Desktop` as the startup project. Visual Studio then installs the app as an MSIX package. The [reason for these two ways](docs/adr/0004-unpackaged-command-line-builds.md) is described in an ADR.

Right-click the duck to open the chat or the settings, or to close DeskDuck.

### Send your own notification

1. Open the RabbitMQ management interface at <http://localhost:15672> (user and password: `deskduck`).
2. Open the queue `deskduck.notifications`. DeskDuck creates it when it starts.
3. Publish this message:

```json
{ "source": "Build server", "severity": "Success", "text": "Build 42 is ready", "link": "https://example.com/builds/42" }
```

## Configuration

Later sources override earlier ones:

1. `appsettings.json` next to the application (defaults)
2. `%LocalAppData%\DeskDuck\appsettings.json` (your settings, created at the first start)
3. .NET user secrets
4. Environment variables that start with `DESKDUCK_`

Invalid values are reported in a message box at startup. The variable `DESKDUCK_DATA_DIR` changes the folder for settings and logs, for example for a test run.

| Setting | Default | Meaning |
|---|---|---|
| `RabbitMQ:HostName`, `RabbitMQ:Port` | `localhost`, `5672` | Address of the broker |
| `RabbitMQ:UserName`, `RabbitMQ:Password` | `deskduck` | Login for the local container |
| `RabbitMQ:QueueName` | `deskduck.notifications` | Queue for notifications |
| `Ollama:Url`, `Ollama:Model` | `http://localhost:11434`, `llama3.2:latest` | Ollama service and preselected model |
| `Ollama:Prompt` | see `appsettings.json` | Personality of the duck |
| `Duck:Speed` | `1.5` | Pixels per step, 0.1 to 50 |
| `Duck:MinWaitSeconds`, `Duck:MaxWaitSeconds` | `5`, `30` | Waiting time between two walks |
| `Publishers:SystemMonitor:CheckIntervalSeconds` | `10` | Time between two system checks |
| `Publishers:Weather:ApiKey` | empty | OpenWeatherMap key. Without it, no weather is requested. |
| `Publishers:Weather:OverrideCity` | `Berlin` | City for the weather |

### Passwords and API keys

Use user secrets or environment variables to keep them out of the settings files:

```powershell
dotnet user-secrets set "RabbitMQ:Password" "your-password" --project src/DeskDuck.Desktop

$env:DESKDUCK_Publishers__Weather__ApiKey = "your-key"
```

An API key entered in the settings window is stored there as plain text.

The default RabbitMQ password is public, so the container can only be reached from your own computer. To change the password, copy `deploy/rabbitmq/.env.example` to `.env`. RabbitMQ only uses the new password when it creates new data.

## Tests

More than 300 automated tests cover the logic, the adapters and the dependencies between the projects. The integration tests start RabbitMQ in a container. Without Docker, they are skipped and reported as skipped.

```powershell
# All tests
dotnet test DeskDuck.slnx

# All tests with a coverage report in artifacts/coverage/index.html
./eng/Test-Coverage.ps1
```

On every push to `master` and on every pull request, CI checks:

- build without warnings, code formatting and known vulnerabilities in packages
- unit and architecture tests on Windows
- all tests on Linux with a real RabbitMQ; here, a missing Docker is an error
- test coverage of `DeskDuck.Core` and `DeskDuck.Infrastructure`: at least 90 % of the lines and 85 % of the branches

`DeskDuck.Desktop` has no automated tests, so it contains as little logic as possible.

## Troubleshooting

| Problem | Solution |
|---|---|
| The duck reports that RabbitMQ is not available | Start Docker Desktop and the container. DeskDuck connects again on its own. |
| Port 5672 is already in use | Set `RABBITMQ_PORT` in `deploy/rabbitmq/.env` and use the same value for `RabbitMQ:Port`. |
| There are no weather notifications | Enter an OpenWeatherMap key. If the key is rejected or the city is unknown, the duck says so. New keys can take some time to become active. |
| The chat shows "Offline" | Start Ollama and open the chat again. |
| The hotkey does not work | Another program may be using it. In that case, the log contains a warning. |
| Something else | The log files are in `%LocalAppData%\DeskDuck\logs`. |

## Why this project

- **Layers that are checked automatically.** Core and Infrastructure do not target Windows, so Windows APIs are not available there. Architecture tests check the remaining dependencies. → *Ports and adapters, dependency inversion*
- **Messaging with failures in mind.** Publisher confirms, acknowledgement after display, rejected messages and reconnecting are tested against a real broker. → *Reliable messaging, integration tests*
- **Correct concurrent code.** One lock protects the movement, and events are raised outside it. A test calls the controller from another thread during an event. → *Concurrency, testability*
- **Windows development.** Overlay, click-through areas, hotkey, several monitors and display scaling use source-generated API calls. → *Windows API, WinUI*
- **Automated quality checks.** Warnings fail the build. CI checks formatting, vulnerable packages and test coverage. → *CI/CD, maintainability*

## License

This project is provided for portfolio and demonstration purposes.
