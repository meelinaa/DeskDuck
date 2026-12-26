<div align="center">

  # 🦆 DeskDuck

  **A desktop companion for Windows. It shows notifications, warnings and reminders, helps you focus, and answers questions with a language model on your own computer.**

  [![CI](https://github.com/meelinaa/DeskDuck/actions/workflows/ci.yml/badge.svg)](https://github.com/meelinaa/DeskDuck/actions/workflows/ci.yml)
  ![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet&logoColor=white)
  ![WinUI 3](https://img.shields.io/badge/WinUI-3-0078D4)
  ![Windows 10 or later](https://img.shields.io/badge/Windows-10%2B-0078D4)
  ![RabbitMQ 3.13](https://img.shields.io/badge/RabbitMQ-3.13-FF6600?logo=rabbitmq&logoColor=white)
  ![Ollama](https://img.shields.io/badge/Ollama-local-000000?logo=ollama&logoColor=white)
  ![Docker Compose](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)

</div>

<div align="center">
  <img src="docs/images/walking.gif" alt="The duck walks across the desktop" />
</div>

DeskDuck is a transparent overlay for Windows. A duck, or one of six other animals, walks across the desktop and shows messages in a speech bubble. The messages come from the app itself, from the command line, or from other programs through RabbitMQ. **RabbitMQ is optional.** Warnings, the weather, reminders and the focus timer work without it.

The app is available in English, German, French, Spanish and Simplified Chinese.

## Contents

- [Features](#features)
- [Installation](#installation)
- [Command line](#command-line)
- [How it works](#how-it-works)
- [Technical details](#technical-details)
- [Development](#development)
- [Other programs and RabbitMQ](#other-programs-and-rabbitmq)
- [Configuration](#configuration)
- [Tests](#tests)
- [Troubleshooting](#troubleshooting)
- [Why this project](#why-this-project)

## Features

**Every notification can be read.** Notifications appear one after the other and stay visible until their time is over or you close them. "Close all" also empties the RabbitMQ queue. Nothing gets lost: the last 200 notifications are in the history.

<div align="center">
  <img src="docs/images/notification.png" width="320" alt="A notification in the speech bubble above the duck" />
</div>

**Do not disturb.** Turn it on with a switch or for a certain time. It can also turn on by itself: during a daily quiet time, for full-screen apps and presentations, or while you focus. Afterwards, the duck tells you how many notifications you missed. Each sender can have its own rule: important, muted, or with its own display time.

<div align="center">
  <img src="docs/images/notifications.png" width="420" alt="Do not disturb and the history of the notifications" />
</div>

**Focus timer and reminders.** The focus timer alternates between focus time and breaks. The duck announces each focus phase and each break, also during "do not disturb". While the timer runs, the remaining time is shown above the animal; a switch in the window turns this off. Reminders can be due once, every day, from Monday to Friday, or every week. Reminders that became due while the computer was off are shown later, together with their original time.

<div align="center">
  <img src="docs/images/timers.png" width="400" alt="The focus timer and the reminders" />
</div>

**Warnings that help.** DeskDuck reports a low battery, a full memory and a processor that has been busy for a while. Short peaks are ignored. Each problem is reported once, until the value has clearly recovered.

**Private chat.** The chat uses a local [Ollama](https://ollama.com/) model. Chats are saved on your computer and can be opened again. If you allow it, the model can look up the battery level, the system load and the weather. It can only read these values. With a local model, only the weather requests leave your computer.

<div align="center">
  <img src="docs/images/chat.png" width="420" alt="The chat window" />
</div>

**Seven animals, and your own.** Choose between two ducks, a cat, a dog, a rabbit, a penguin and a frog. You can also [add your own animals](docs/characters.md).

<div align="center">
  <img src="docs/images/characters.png" width="560" alt="The selection of the animals in the settings" />
</div>

**Mouse, touch or keyboard.** The menu opens with a right-click or a tap on the animal, from the icon in the notification area, or with a hotkey. Another hotkey brings the animal back to the center of the main monitor. Both hotkeys can be changed or turned off. All controls have names for screen readers.

**Stays out of the way.** Only the animal, the speech bubble and the optional coordinates react to the mouse. All other clicks reach the windows behind the overlay. You can drag the animal, also to another monitor, and the speech bubble moves along. It stays off the taskbar, and the speech bubble always stays completely visible.

**Careful with your data.** Passwords and API keys are encrypted with your Windows account. Connections to RabbitMQ on other computers must be encrypted, and the certificate and the name of the server are always checked. Only web links can be opened, so a message cannot start a program.

## Installation

The installer needs no administrator rights and contains everything the app needs. It can also make the [`deskduck` command](#command-line) available in the terminal. There is no public release yet. You can build the installer yourself with the .NET 11 SDK:

```powershell
./eng/Build-Installer.ps1 -Version 1.0.0                  # x64
./eng/Build-Installer.ps1 -Version 1.0.0 -Platform ARM64
```

The result is in `artifacts/installer`. The installer is not signed, so Windows SmartScreen can show a warning. [ADR 9](docs/adr/0009-installer.md) explains why, and what signing and winget would need.

In the settings, you can choose whether DeskDuck starts together with Windows. When you uninstall the app, you decide whether your data is deleted too.

## Command line

The `deskduck` command controls the running app. It needs no RabbitMQ.

```powershell
deskduck notify "Build 42 is ready" --title "CI" --severity success --link https://example.com/builds/42
deskduck dnd on --minutes 30
deskduck open timers
deskduck --help
```

| Command | Effect |
|---|---|
| `notify <text>` | Shows a notification. With `--rabbitmq`, it is sent through RabbitMQ, for example to another computer. |
| `open <window>` | Opens `chat`, `notifications`, `timers` or `settings`. |
| `dnd on`, `dnd off` | Turns "do not disturb" on or off. |
| `show` | Brings the animal back to the main monitor. |
| `exit` | Ends the app. |

The exit code is 0 after a success, 1 for a wrong call, and 2 if the request could not be carried out. The command can also be installed as a .NET tool:

```powershell
dotnet pack src/DeskDuck.Cli --output artifacts/tool
dotnet tool install --global DeskDuck.Cli --add-source artifacts/tool
```

## How it works

DeskDuck uses ports and adapters. `DeskDuck.Core` contains the logic and defines interfaces for everything outside it. It knows neither Windows nor RabbitMQ nor Ollama. Other projects implement these interfaces.

```mermaid
graph LR
    CLI["DeskDuck.Cli"]
    subgraph Desktop["DeskDuck.Desktop"]
        UI["WinUI windows"]
    end
    subgraph Core["DeskDuck.Core"]
        Logic["Notification center, timers,<br/>view models, movement"]
        Ports(["Interfaces"])
    end
    subgraph Platform["DeskDuck.Platform"]
        Windows["Hotkeys, icon, autostart,<br/>system values"]
    end
    subgraph Infrastructure["DeskDuck.Infrastructure"]
        Adapters["Adapters, files,<br/>local requests"]
    end

    UI --> Logic
    Logic --> Ports
    Windows -.implements.-> Ports
    Adapters -.implements.-> Ports
    CLI -- named pipe --> Adapters
    Adapters <-. optional .-> RabbitMQ[(RabbitMQ)]
    Adapters --> Ollama[(Ollama)]
    Adapters --> Weather[(OpenWeatherMap)]
```

[docs/architecture.md](docs/architecture.md) describes the path of a notification, the message format, security, threads, and startup. The reasons for the most important decisions are in [docs/adr](docs/adr).

### Repository

```text
├── src/
│   ├── DeskDuck.Core/            Logic, texts and interfaces (net11.0)
│   ├── DeskDuck.Infrastructure/  RabbitMQ, Ollama, weather, files, local requests (net11.0)
│   ├── DeskDuck.Platform/        Windows functions without a user interface
│   ├── DeskDuck.Desktop/         WinUI windows and composition root
│   └── DeskDuck.Cli/             The "deskduck" command (net11.0)
├── tests/
│   ├── DeskDuck.Core.UnitTests/
│   ├── DeskDuck.Infrastructure.UnitTests/
│   ├── DeskDuck.Platform.Tests/      Uses real Windows functions
│   ├── DeskDuck.Cli.Tests/
│   ├── DeskDuck.UI.Tests/            Uses the real app like a screen reader does
│   ├── DeskDuck.IntegrationTests/    Uses a real RabbitMQ in a container
│   ├── DeskDuck.ArchitectureTests/   Checks the dependencies between the projects
│   └── DeskDuck.TestSupport/         Shared test helpers
├── deploy/rabbitmq/              Docker Compose files for the broker, with and without TLS
├── docs/                         Architecture, decisions, images
├── eng/                          Installer, pictures and scripts for local use and CI
├── Directory.Build.props         Shared build settings
└── Directory.Packages.props      All package versions in one place
```

Within each project, files are grouped by feature, for example Chat, Reminders or Notifications.

## Technical details

| Area | Technology |
|---|---|
| Platform | .NET 11 with C# 15, WinUI 3 (Windows App SDK) |
| User interface pattern | MVVM with CommunityToolkit.Mvvm |
| Services | Microsoft.Extensions.Hosting, dependency injection, validated options |
| Messaging | RabbitMQ.Client 7, RabbitMQ 3.13 in Docker Compose, TLS 1.2 and 1.3 |
| Language model | Ollama with OllamaSharp |
| HTTP | `IHttpClientFactory`; retries for the weather with Microsoft.Extensions.Http.Resilience |
| Command line | System.CommandLine and named pipes |
| Movement | State machine with Stateless |
| Security | Windows data protection (DPAPI), X.509 certificates |
| Windows API | Source-generated calls (`LibraryImport`) |
| Logging | Serilog, one file per day |
| Installer | Inno Setup |
| Tests | xUnit v3, Moq, `FakeTimeProvider`, Testcontainers, FlaUI |

Some design decisions:

- **One place for all notifications.** The `NotificationCenter` decides what is visible, whether it comes from the app, the command line or RabbitMQ. Sender rules and "do not disturb" therefore apply everywhere.
- **Reliable messaging.** A message is acknowledged only after it was shown. If the connection breaks before that, the message is delivered again but not shown twice. The wait between two connection attempts grows from 5 to 60 seconds.
- **Known problems are part of the result.** The chat and the weather return known problems as C# 15 union types. Each text for the user is chosen in a switch expression over a closed hierarchy, so a case without a text does not compile.
- **Safe settings.** The settings file only contains values that differ from the defaults, so improved defaults also reach existing users. Files are replaced in one step. If the existing file cannot be read, nothing is overwritten.
- **Careful with language models.** The model only gets to know the tools that fit the question. Small models otherwise use a tool for every question. The tools can only read, and there are at most three rounds.
- **Testable time.** Movement, display times, reminders and the focus timer use `TimeProvider`. The tests advance the clock themselves, even across the start and end of daylight saving time.
- **No passwords or keys in logs.** Options leave out passwords and API keys when they are written as text. An architecture test checks this for every options type.

## Development

### Requirements

| Requirement | Purpose |
|---|---|
| Windows 10 (1809) or later | Runs the app |
| [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) | Builds and runs the app |
| [Windows App Runtime 2](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads), 2.7.0 or later | Runs the app outside Visual Studio. The installer already contains it. |
| [Ollama](https://ollama.com/) | Only for the chat |
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) | Only for RabbitMQ and the integration tests |

### Start

```powershell
git clone https://github.com/meelinaa/DeskDuck.git
cd DeskDuck

# Optional: download a model for the chat
ollama pull llama3.2

# Start DeskDuck
dotnet run --project src/DeskDuck.Desktop
```

In Visual Studio, set `DeskDuck.Desktop` as the startup project and choose a debug profile:

| Profile | What Visual Studio does |
|---|---|
| DeskDuck (Package) | Installs the app as an MSIX package and starts it |
| DeskDuck (Unpackaged) | Starts the app without a package, like `dotnet run` |

The profile also decides how the app is built. The [reasons](docs/adr/0004-unpackaged-command-line-builds.md) are described in an ADR.

## Other programs and RabbitMQ

Programs on the same computer can use the `deskduck` command. For programs on other computers, or if messages should wait while DeskDuck is closed, use RabbitMQ:

1. Copy `deploy/rabbitmq/.env.example` to `deploy/rabbitmq/.env` and choose a password. There is no default password, because other accounts on the computer could use a public one.
2. Start RabbitMQ:

   ```powershell
   docker compose -f deploy/rabbitmq/docker-compose.yml up -d
   ```

3. In DeskDuck, open Settings → Other programs and enter the same password.

DeskDuck connects on its own. If RabbitMQ has never been used, DeskDuck does not report that it is missing. While DeskDuck is closed, the queue keeps the newest 200 messages for up to three days.

To send a first message by hand:

1. Open the management interface at <http://localhost:15672> (user `deskduck` and your password).
2. Open the queue `deskduck.notifications`. DeskDuck creates it when it connects.
3. Publish this message:

```json
{ "source": "Build server", "severity": "Success", "text": "Build 42 is ready", "link": "https://example.com/builds/42" }
```

[The architecture document](docs/architecture.md#message-format) describes all properties.

### Messages from other computers

By default, RabbitMQ can only be reached from your own computer. Other computers need an encrypted connection:

1. Set a password in `deploy/rabbitmq/.env` as described above.
2. Create certificates for all names and addresses under which the other computers reach the broker:

   ```powershell
   dotnet run eng/new-broker-certificates.cs -- my-server.local 192.168.1.20
   ```

3. Start RabbitMQ with the encrypted port 5671:

   ```powershell
   docker compose -f deploy/rabbitmq/docker-compose.yml -f deploy/rabbitmq/docker-compose.tls.yml up -d
   ```

4. Copy `deploy/rabbitmq/certificates/ca.pem` to the other computers. In DeskDuck, open Settings → Other programs. Enter the server and your password, turn on TLS and enter the path of `ca.pem`. Keep `server-key.pem` secret. On Linux and macOS, only your account can read it; the container makes a copy that only RabbitMQ can read.

DeskDuck refuses unencrypted connections to other computers.

## Configuration

Most settings can be changed in the app. They apply as soon as they are saved. Later sources override earlier ones:

1. `appsettings.json` next to the application (defaults)
2. `%LocalAppData%\DeskDuck\appsettings.json` (only your changes)
3. .NET user secrets
4. Environment variables that start with `DESKDUCK_`, for example `DESKDUCK_RabbitMQ__Password`

Invalid values are explained in a message box at startup. The variable `DESKDUCK_DATA_DIR` changes the folder for all data. With it, a second DeskDuck can run next to the installed one, for example for tests.

These settings can only be changed in the file:

| Setting | Default | Meaning |
|---|---|---|
| `Ollama:Url`, `Ollama:Model` | `http://localhost:11434`, `llama3.2:latest` | Ollama service and preselected model |
| `Ollama:Prompt` | a prompt in the language of the app | Personality of the duck. An empty text turns the prompt off. |
| `Ollama:AllowUnencryptedNetwork` | `false` | Allows `http` to Ollama on another computer. Others on the network can then read the chat. `https` and this computer always work. |
| `Publishers:Weather:DefaultCity` | `Berlin` | City for the weather if none is set |
| `RabbitMQ:TlsServerName` | empty | Name in the certificate of the broker, if it differs from the host name |
| `RabbitMQ:AllowUnencryptedNetwork` | `false` | Allows connections to other computers without encryption. Others on the network can then read the password. |

### Passwords and API keys

The app encrypts them with the data protection of Windows (DPAPI). Only your Windows account on this computer can read them. Other programs that you start with the same account are not kept out. If a secret cannot be read, for example after you have copied the file to another computer, DeskDuck still starts and asks you to enter it again.

The settings file of an earlier version is updated at the first start. Its passwords and keys are then encrypted too.

## Tests

More than 1,000 automated tests cover the logic, the adapters, the Windows functions, the command line, the dependencies between the projects, and the real user interface.

```powershell
# All tests except for the user interface. Without Docker, the integration tests are skipped.
dotnet test DeskDuck.slnx

# The real app in all five languages. Windows open and close for about two minutes.
./eng/Test-UI.ps1

# Installing, updating and uninstalling
./eng/Test-Installer.ps1

# The Docker Compose files, including TLS (needs Docker)
./eng/Test-Broker.ps1

# All tests with a coverage report in artifacts/coverage/index.html
./eng/Test-Coverage.ps1
```

None of these uses or changes an installed DeskDuck, its settings or an existing broker. The tests of the user interface need neither the mouse nor the keyboard.

On every push to `master` and on every pull request, CI checks:

- build without warnings, also as an MSIX package, code formatting and known vulnerabilities in packages
- unit, platform, command line and architecture tests on Windows
- the real user interface and the installer on Windows
- all tests that do not need Windows, with a real RabbitMQ on Linux; here, a missing Docker is an error
- the Docker Compose files, including the limits of the queue and TLS
- test coverage of `DeskDuck.Core`, `DeskDuck.Infrastructure` and `DeskDuck.Cli`: at least 90 % of the lines and 85 % of the branches

All GitHub Actions use a fixed commit. A version tag such as `v1.0.0` on a commit of `master` builds and tests a release and creates a draft that a person has to publish.

## Troubleshooting

| Problem | Solution |
|---|---|
| There are no notifications | Check whether "do not disturb" is on, or whether the sender is muted. All notifications are in the history. |
| DeskDuck reports that RabbitMQ is not available | Start Docker Desktop and the container. DeskDuck connects again on its own. If you do not need RabbitMQ, turn it off under Settings → Other programs. |
| DeskDuck does not trust the certificate | Check the server name and the path of `ca.pem`. Create new certificates if the name or the address of the server has changed. |
| Port 5672 is already in use | Set `RABBITMQ_PORT` in `deploy/rabbitmq/.env` and use the same port in DeskDuck. |
| DeskDuck reports that the login to RabbitMQ failed after an update | Earlier versions used the public password `deskduck`. Choose a new one in `deploy/rabbitmq/.env`, change it in the broker with `docker exec deskduck-rabbitmq rabbitmqctl change_password deskduck <new password>`, and enter it in DeskDuck under Settings → Other programs. |
| The chat refuses an `http` address | Ollama runs on another computer, and the chat would cross the network unencrypted. Use `https`, or allow it with `Ollama:AllowUnencryptedNetwork`. |
| There are no weather notifications | Enter an OpenWeatherMap key. If the key is rejected or the city is unknown, DeskDuck says so. New keys can take some time to become active. |
| The chat shows "Offline" | Start Ollama and choose "Connect again". |
| The model does not use the battery level, the load or the weather | Mention it in your question, for example "battery" or "CPU". Not every model supports this. |
| A hotkey does not work | Another program may be using it. DeskDuck then shows a notification. Choose another one in the settings. |
| "Start with Windows" cannot be turned on | It was turned off in the Task Manager or in the Windows settings. Turn it on there. |
| Something else | The log files are in `%LocalAppData%\DeskDuck\logs`. |

## Why this project

- **Layers that are checked automatically.** Core and Infrastructure do not target Windows, so Windows APIs are not available there. Architecture tests check the remaining dependencies. → *Ports and adapters, dependency inversion*
- **Messaging with failures in mind.** Publisher confirms, acknowledgement after display, duplicates, broken connections and TLS are tested against a real broker. → *Reliable messaging, integration tests*
- **Security that can be verified.** Tests try to connect with an unknown authority, a wrong server name and a client certificate. Other tests send invalid requests to the app. → *TLS, encryption, defensive programming*
- **Correct concurrent code.** Locks protect the state, and events are raised outside them. Tests call back from other threads during an event. → *Concurrency, testability*
- **Windows development.** Overlay, click-through areas, icon, hotkeys, several monitors and display scaling use source-generated API calls. → *Windows API, WinUI, accessibility*
- **Automated delivery.** Warnings fail the build. CI checks formatting, dependencies, coverage, the real user interface, the installer and the deployment files. → *CI/CD, maintainability*

## License

This project is provided for portfolio and demonstration purposes.
