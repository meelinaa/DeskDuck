# Architecture

DeskDuck consists of three projects. Dependencies only point towards `DeskDuck.Core`.

```mermaid
graph TD
    Desktop["DeskDuck.Desktop<br/>WinUI windows, Windows APIs, composition root"]
    Infrastructure["DeskDuck.Infrastructure<br/>RabbitMQ, Ollama, OpenWeatherMap, settings file"]
    Core["DeskDuck.Core<br/>view models, movement, alert rules, interfaces"]

    Desktop --> Infrastructure
    Desktop --> Core
    Infrastructure --> Core
```

| Project | Target | Responsibility |
|---|---|---|
| `DeskDuck.Core` | `net11.0` | All decisions: how the duck moves, when a warning is due, what a notification shows. It defines interfaces for everything it needs from outside. |
| `DeskDuck.Infrastructure` | `net11.0` | Implements the interfaces for the broker, the language model, the weather service and the settings file. The implementations are internal. |
| `DeskDuck.Desktop` | `net11.0-windows` | Windows and XAML, calls to the Windows API, reading battery, processor and memory. `DeskDuckHost` connects all parts. |

Two things protect these boundaries:

- **The compiler.** Core and Infrastructure do not target Windows, so Windows and WinUI APIs are not available there.
- **Architecture tests.** `DeskDuck.ArchitectureTests` compares the references of Core with a list of allowed libraries, and checks that Infrastructure does not expose its implementations.

Inside each project, files are grouped by feature (Chat, Movement, Notifications, …), not by type.

## Interfaces and implementations

| Interface in Core | Implementation | Project |
|---|---|---|
| `INotificationPublisher` | `RabbitMqNotificationPublisher` | Infrastructure |
| `IChatService` | `OllamaChatService` | Infrastructure |
| `IWeatherClient` | `OpenWeatherMapClient` | Infrastructure |
| `ISettingsRepository` | `JsonSettingsRepository` | Infrastructure |
| `ISystemMetricsProvider` | `WindowsSystemMetricsProvider` | Desktop |
| `IDuckWindowManager` | `DuckWindowManager` | Desktop |

## Results and errors

A problem that is expected, and that the user should know about, is a return value. Everything else is an exception, which is logged. Expected problems use two features of C# 15:

```csharp
public union ChatUpdate(ReplyText, ChatFailure);

public closed record class ChatFailure;
public sealed record ServiceUnavailable : ChatFailure;
public sealed record ModelNotInstalled(string Model) : ChatFailure;
// and two more
```

The adapters only report what happened. Core decides what the user reads. It uses switch expressions without a default case, so a new problem without a text does not compile. See [ADR 5](adr/0005-dotnet-11.md).

## The path of a notification

```mermaid
sequenceDiagram
    participant P as Publisher<br/>(monitor, weather, other programs)
    participant Q as RabbitMQ queue
    participant C as RabbitMqConsumerService
    participant V as MainViewModel

    P->>Q: publish
    Q-->>P: confirm
    Q->>C: deliver one message (prefetch 1)
    alt readable
        C->>V: ShowNotificationMessage
        Note over C,V: visible for 30 seconds<br/>or until it is closed
        C->>Q: acknowledge
    else not readable
        C->>Q: reject without requeue
    end
    Q->>C: deliver the next message
```

The built-in publishers confirm each message and report failures. The system monitor sends a warning again until the broker has accepted it. See [ADR 2](adr/0002-acknowledge-after-display.md).

## Message format

Any program can publish UTF-8 JSON to the queue `deskduck.notifications`. Property names are not case-sensitive, and unknown properties are ignored.

| Property | Meaning |
|---|---|
| `text` or `message` | The text. `message` wins if both are set. |
| `title` | The title. `source` is used if it is missing. |
| `source` | The program that sent the message. |
| `severity` | `Info`, `Success`, `Warning` or `Error`. Other values are shown in a neutral color. |
| `link` | An `http` or `https` address. Other links are ignored, so a message cannot start a program. |

A message needs at least a title or a text. Otherwise it is rejected.

```json
{ "source": "Build server", "severity": "Success", "text": "Build 42 is ready", "link": "https://example.com/builds/42" }
```

## Changing settings while the app is running

`LiveOptions<T>` sits between the .NET options system and the services. It solves three problems:

1. .NET reports every reload of the file, even when a section has not changed. `LiveOptions` compares values, so showing the coordinates no longer reconnects RabbitMQ.
2. After an invalid edit, reading the options throws an exception. `LiveOptions` keeps the last valid value.
3. The value and its change signal are captured together, so a change that arrives while a service is busy is not lost.

`PeriodicService<T>` builds on this and is the base class of the system monitor and the weather updates. It repeats a failed run after at most one minute.

If the settings file is changed but cannot be read, the app logs the problem and keeps its previous settings.

## Threads

- `DuckMovementController` is called by timers and by the user interface. One lock protects its state. Events are raised after the lock is released, by one thread at a time and in the order of the changes.
- `MainViewModel` is created on the user interface thread and passes notifications from other threads on to it.
- `RabbitMqNotificationPublisher` uses its channel for one message at a time, because RabbitMQ channels must not be used concurrently.

## Starting and stopping

1. A second instance ends immediately. Otherwise both would compete for the hotkey and the messages.
2. All settings are checked. Problems are shown in a message box instead of a silent crash.
3. The overlay is created **before** the services start, so it cannot miss an early notification.
4. When the overlay closes, the services are stopped first. The message on screen is acknowledged, the connections are closed and the log is written completely.
5. If a service fails unexpectedly, the app closes and explains why. Since .NET 11, stopping the host reports the error of the failed service.

## Decisions

- [1. Three projects with features inside](adr/0001-three-projects.md)
- [2. Acknowledge messages after they were shown](adr/0002-acknowledge-after-display.md)
- [3. Order of the configuration sources](adr/0003-configuration-order.md)
- [4. Command line builds without a package](adr/0004-unpackaged-command-line-builds.md)
- [5. .NET 11 and its new features](adr/0005-dotnet-11.md)
