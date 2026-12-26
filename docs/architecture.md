# Architecture

DeskDuck consists of five projects. All dependencies point towards `DeskDuck.Core`.

```mermaid
graph TD
    Desktop["DeskDuck.Desktop<br/>WinUI windows, composition root"]
    Cli["DeskDuck.Cli<br/>the deskduck command"]
    Infrastructure["DeskDuck.Infrastructure<br/>RabbitMQ, Ollama, weather, files, local requests"]
    Platform["DeskDuck.Platform<br/>hotkeys, icon, autostart, system values"]
    Core["DeskDuck.Core<br/>logic, texts, view models, interfaces"]

    Desktop --> Infrastructure
    Desktop --> Platform
    Desktop --> Core
    Cli --> Infrastructure
    Infrastructure --> Core
    Platform --> Core
```

| Project | Target | Responsibility |
|---|---|---|
| `DeskDuck.Core` | `net11.0` | All decisions and texts: which notification is visible, when a warning or a reminder is due, how the animal moves. It defines interfaces for everything it needs from outside. |
| `DeskDuck.Infrastructure` | `net11.0` | Implements the interfaces for the broker, the language model, the weather service and the files. It also receives and sends local requests. The implementations are internal. |
| `DeskDuck.Platform` | `net11.0-windows` | Windows functions without WinUI: hotkeys, the icon in the notification area, the menu, the automatic start, system values and the detection of full-screen apps. |
| `DeskDuck.Desktop` | `net11.0-windows` | Windows and XAML. `DeskDuckHost` connects all parts. |
| `DeskDuck.Cli` | `net11.0` | The command line. It also runs on Linux, where it can send messages through RabbitMQ. |

These boundaries are protected:

- **The compiler.** Core, Infrastructure and the command line do not target Windows, so Windows and WinUI APIs are not available there.
- **Tests.** `DeskDuck.ArchitectureTests` compares the references of Core with a list of allowed libraries. It also checks that Infrastructure does not expose its implementations. `DeskDuck.Platform.Tests` checks that the platform project does not use WinUI.

Inside each project, files are grouped by feature (Chat, Focus, Notifications, …), not by type.

## Interfaces and implementations

| Interface in Core | Implementation | Project |
|---|---|---|
| `INotificationCenter` | `NotificationCenter` | Core |
| `IDoNotDisturb` | `DoNotDisturbService` | Core |
| `IReminders` | `ReminderService` | Core |
| `IDuckMovementController` | `DuckMovementController` | Core |
| `IChatTool` | `BatteryTool`, `SystemLoadTool`, `WeatherTool` | Core |
| `INotificationPublisher` | `RabbitMqNotificationPublisher` | Infrastructure |
| `IChatService` | `OllamaChatService` | Infrastructure |
| `IWeatherClient` | `OpenWeatherMapClient` | Infrastructure |
| `ISettingsRepository` | `JsonSettingsRepository` | Infrastructure |
| `IDocumentStore<T>` | `JsonDocumentStore<T>` | Infrastructure |
| `ICharacterCatalog` | `FileCharacterCatalog` | Infrastructure |
| `ISystemMetricsProvider` | `WindowsSystemMetricsProvider` | Platform |
| `IFullScreenDetector` | `FullScreenDetector` | Platform |
| `IAutostart` | `RegistryAutostart` or, in an MSIX package, `PackageAutostart` | Platform |
| `IAppShell` | `AppShell` | Desktop |

## Results and errors

A problem that is expected, and that the user should know about, is a return value. Everything else is an exception, which is logged. Expected problems use two features of C# 15:

```csharp
public union ChatUpdate(ReplyText, ToolStarted, ChatFailure);

public closed record class ChatFailure;
public sealed record ServiceUnavailable : ChatFailure;
public sealed record ModelNotInstalled(string Model) : ChatFailure;
// and three more
```

The adapters only report what happened. Core decides what the user reads. It uses switch expressions without a default case, so a new problem without a text does not compile. The same applies to new menu entries, local requests and reasons for "do not disturb". See [ADR 5](adr/0005-dotnet-11.md).

## The path of a notification

```mermaid
graph LR
    App["App itself<br/>warnings, weather,<br/>reminders, focus timer"] --> Center
    Cli["deskduck notify"] -- named pipe --> Center
    Other["Other computers"] --> Queue[(RabbitMQ)] -- one at a time --> Center
    Center{"Notification<br/>center"} -- important or<br/>allowed --> Bubble["Speech bubble"]
    Center -- muted or<br/>do not disturb --> History["History"]
    Bubble --> History
```

`NotificationCenter` is the only place that decides what is visible. It shows one notification at a time. Important ones come first. A muted sender stays muted, also for the important messages of the app. "Do not disturb" also holds back notifications that were already waiting when it started. See [ADR 6](adr/0006-notification-center.md).

Messages from RabbitMQ are only acknowledged after they were shown, closed or written to the history:

```mermaid
sequenceDiagram
    participant Q as RabbitMQ queue
    participant C as RabbitMqConsumerService
    participant N as NotificationCenter

    Q->>C: deliver one message (prefetch 1)
    alt too long or cannot be read
        C->>Q: reject without requeue
    else already shown
        C->>Q: acknowledge
    else new
        C->>N: ShowAsync
        N-->>C: Shown, Hidden or AllDismissed
        opt AllDismissed
            C->>Q: How many are waiting?
            Note over C: This many of the next messages<br/>only go to the history.
        end
        C->>Q: acknowledge
    end
```

If showing fails unexpectedly, the message is rejected as well. Otherwise RabbitMQ would hold back all further messages, because only one may be open.

If the connection breaks before the acknowledgement, RabbitMQ delivers the message again. The consumer recognizes it by its ID. Without an ID, it compares the content, but only if RabbitMQ marks the message as redelivered. Two intended messages with the same text are therefore both shown. See [ADR 2](adr/0002-acknowledge-after-display.md).

## Message format

Any program can publish UTF-8 JSON to the queue `deskduck.notifications`. Property names are not case-sensitive, and unknown properties are ignored.

| Property | Meaning |
|---|---|
| `text` or `message` | The text. `message` wins if both are set. |
| `title` | The title. `source` is used if it is missing. |
| `source` | The program that sent the message. Users can have a separate rule for each source. |
| `severity` | `Info`, `Success`, `Warning` or `Error`. It decides the color of the title. Other values are shown in a neutral color. |
| `link` | An `http` or `https` address. Other links are ignored, so a message cannot start a program. |
| `id` | Optional. If the same source sends the same ID again, the message is not shown again. The AMQP property `message_id` works the same way. |

A message needs at least a title or a text. Otherwise it is rejected.

Messages from other programs, through RabbitMQ or the command line, are limited. RabbitMQ messages over 64 KB are rejected. `id`, `source` and `title` are cut after 200 characters, `text` and `message` after 4000. A longer `link` than 2000 characters is dropped, because a shortened link leads somewhere else. A `source` with the name of a sender of the app, for example `DeskDuck` or `Focus`, gets ` (external)`, so the message cannot look like one of the app.

```json
{ "source": "Build server", "severity": "Success", "text": "Build 42 is ready", "link": "https://example.com/builds/42" }
```

## Security

| Risk | Protection |
|---|---|
| Somebody reads the settings file, for example in a backup. | The password and the API key are encrypted with DPAPI. |
| Somebody listens on the network. | Connections to other computers need TLS. Others are refused before the password is sent. |
| Somebody pretends to be the broker. | The certificate, its purpose and the name of the server are always checked. |
| A message contains a dangerous link. | Only `http` and `https` addresses can be opened. The button names the website. Unusual letters are shown in their technical form. |
| Another user on this computer sends requests. | The named pipe has its own name in each session and only accepts the same user. It never joins a pipe that someone else created first. |
| A program sends invalid requests. | The length, types and values are checked. A stuck program is disconnected after 5 seconds. |
| A program wants to ignore "do not disturb". | Only the user can mark a sender as important. |
| A program pretends to be the app or floods the history. | The names of the app's senders get " (external)". Messages and their parts are limited in length. |
| Another account on this computer uses the broker. | There is no default password. Docker Compose needs a password of your own and refuses the earlier public one. |
| The language model is wrong or manipulated. | Its tools can only read. It only knows the tools that fit the question, with at most three rounds and three different calls per round. |
| The chat crosses the network. | `http` to Ollama only works on this computer. Another computer needs `https`, unless `Ollama:AllowUnencryptedNetwork` allows it. |
| A password ends up in the log. | Options leave out secrets when they are written as text. An architecture test checks this for every options type. |
| A manipulated DLL is next to the app. | Windows functions are only loaded from the system folder. |

Programs of the same user are not kept out. They can also read the decrypted secrets. See [ADR 7](adr/0007-secrets-and-tls.md) and [ADR 10](adr/0010-local-requests.md).

## The language model and its tools

With Ollama's tool calling, the model can ask for the battery level, the system load and the weather. Three things keep the chat reliable:

1. **The model only gets to know the tools that fit the question.** Keywords in all five languages decide that. They are whole words, so "rainbow" is not a question about the weather. The weather tool is not offered while the weather is turned off. Small models otherwise use a tool for every question. Asked for the capital of France, `llama3.2` wanted to request the weather there and answered with the raw request. Only the current question counts. With the previous one, the same happened after a question about the processor.
2. **There are at most three rounds.** After that, the model has to answer without tools. In each round, the same call is only run once, and at most three different calls are run.
3. **Models without tool support** automatically get the question again without tools.

Small models also answer in the language of their prompt. The included prompt therefore exists in every language of the app.

## Stored data

All files are in `%LocalAppData%\DeskDuck`:

| File | Content |
|---|---|
| `appsettings.json` | Settings that differ from the defaults |
| `notifications.json` | The last 200 notifications |
| `reminders.json` | Reminders |
| `chats.json` | The last 50 chats with up to 100 messages each and up to 8000 characters per message, unless saving is turned off |
| `do-not-disturb.json` | Whether the user has turned on "do not disturb", and until when |
| `broker.json` | Whether there was a connection to RabbitMQ before |
| `Characters` | [The user's own animals](characters.md) |
| `logs` | One file per day, the last 14 are kept |

Files are replaced in one step, so a crash cannot leave a half-written file behind. If one of the data files is damaged, it is kept with the ending `.broken` and the app starts with an empty one. If a data file cannot be opened, for example because a backup program is using it, its content is copied to a file with the ending `.unread` before it is replaced. If the copy fails, nothing is written. Damaged **settings** are never overwritten. At startup, they are explained in a message box. While the app is running, it keeps the last valid values.

## Changing settings while the app is running

`LiveOptions<T>` sits between the .NET options system and the services. It solves three problems:

1. .NET reports every reload of the file, even when a section has not changed. `LiveOptions` compares values, so showing the coordinates does not reconnect RabbitMQ.
2. After an invalid edit, reading the options throws an exception. `LiveOptions` keeps the last valid value.
3. The value and its change signal are captured together, so a change that arrives while a service is busy is not lost.

`PeriodicService<T>` builds on this and is the base class of the system monitor and the weather updates. It repeats a failed run after at most one minute.

## Time

Everything that depends on time uses `TimeProvider`, so the tests can control the clock. Timers stop while the computer is asleep. Reminders therefore compare the current time at least every 30 seconds instead of using one long timer. The focus timer stores the end of a phase and not the remaining time.

A repeated reminder keeps its time of day, also across daylight saving time and in another time zone. If this time does not exist on one day, the reminder returns to its usual time the next day. A single reminder keeps its moment and is shown in local time. .NET keeps the time zone of the start, so the app reloads it when Windows reports a change of the time or the time zone.

Turning off "do not disturb" during the quiet time or a full-screen application only applies to that reason. The next one, for example the quiet time that begins during a game, applies again. A check that finds no destination for the animal waits at least one second, and standing still stops the checks completely.

## Windows on the desktop

The animal and the speech bubble are two transparent windows. This way, the animal can walk up to the edges of the screen while the bubble always stays completely visible. Both are reduced to their visible parts (`OverlayRegion`), so clicks everywhere else reach the windows behind them. They never take the keyboard away from the active app. They also have no frame at all (`FramelessWindow`): otherwise Windows 11 can draw a border and rounded corners around the whole window, as it did once while Visual Studio debugged the app.

WinUI only starts the bindings of a window when the window is activated. This never happens to the speech bubble, so it starts its bindings itself.

The animal moves faster on monitors with higher scaling, so its speed looks the same everywhere.

While the focus timer runs, the window of the animal also shows the remaining time. The speech bubble is placed next to everything that is visible there, so it covers neither the time nor the coordinates.

The chat, the notifications, the timers and the settings open in the middle of the monitor with the animal. They are made smaller if they do not fit on the screen. A window that is already open stays where the user put it.

The menu of the animal, the icon in the notification area and the hotkey have the same content. It is defined once, in `AppMenu`.

## Threads

- `NotificationCenter`, `DoNotDisturbService`, `ReminderService`, `FocusTimer` and `DuckMovementController` can be used from any thread. A lock protects their state. Events are raised after the lock is released, so subscribers can safely call back.
- `DuckMovementController` raises its events by one thread at a time and in the order of the changes.
- View models pass events from other threads on to the user interface with `UiThread`.
- `RabbitMqNotificationPublisher` uses its channel for one message at a time, because RabbitMQ channels must not be used concurrently.

## Starting and stopping

1. A second instance asks the first one to bring the animal back, and then ends. Otherwise both would compete for the hotkeys and the messages.
2. The settings file of an earlier version is updated: secrets are encrypted, and copies of the defaults are removed.
3. The language is applied before anything shows a text.
4. All settings are checked. Problems are shown in a message box instead of a silent crash.
5. The windows on the desktop are created **before** the services start, so they cannot miss an early notification.
6. When the app ends, the services are stopped first. The visible RabbitMQ message is acknowledged, the connections are closed and the log is written completely.
7. If a service fails unexpectedly, the app closes and explains why. Since .NET 11, stopping the host reports the error of the failed service.

## Decisions

- [1. Three projects with features inside](adr/0001-three-projects.md)
- [2. Acknowledge messages after they were shown](adr/0002-acknowledge-after-display.md)
- [3. Order of the configuration sources](adr/0003-configuration-order.md)
- [4. Builds with and without a package](adr/0004-unpackaged-command-line-builds.md)
- [5. .NET 11 and its new features](adr/0005-dotnet-11.md)
- [6. Notifications without RabbitMQ](adr/0006-notification-center.md)
- [7. Encrypted secrets and connections](adr/0007-secrets-and-tls.md)
- [8. Texts in five languages](adr/0008-languages.md)
- [9. An installer without a certificate](adr/0009-installer.md)
- [10. Local requests through a named pipe](adr/0010-local-requests.md)
- [11. A separate project for Windows functions](adr/0011-platform-project.md)
