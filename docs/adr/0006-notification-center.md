# 6. Notifications without RabbitMQ

**Status:** accepted. Replaces parts of [ADR 2](0002-acknowledge-after-display.md).

## Context

Every notification went through RabbitMQ, also those of the app itself. A warning about a low battery was sent to the broker, only to be received by the same app again. Without Docker and the container, even this warning was missing. People who only wanted the warnings and the weather had to run a broker for it.

## Decision

The `NotificationCenter` in Core is the only place that decides what is visible. All sources use it directly:

- the app itself: warnings, weather, reminders, focus timer, problems
- other programs on this computer, through [local requests](0010-local-requests.md)
- other programs through RabbitMQ

It shows one notification at a time and keeps the others in the app. These rules apply to all sources:

| Rule | Effect |
|---|---|
| Sender is muted | The notification is only written to the history. This also applies to the important messages of the app, because the user chose it. |
| "Do not disturb" is on | The notification is only written to the history, also if it was already waiting when "do not disturb" started. Afterwards, one notification tells how many were missed. |
| Sender is important, or it is a battery warning, a reminder or the focus timer | The notification comes first, also during "do not disturb". |

The severity alone does not make a notification important. Otherwise, any program could ignore "do not disturb". Other programs also cannot use the names of the app's senders: such a name gets " (external)".

RabbitMQ is now optional and only used for messages from other programs. [ADR 2](0002-acknowledge-after-display.md) still applies to them: the consumer receives one message at a time and acknowledges it after it was shown, closed or written to the history.

**"Close all"** also includes the messages that are still in the queue. The consumer asks the broker for their number **before** it acknowledges the current message, and writes this many messages to the history without showing them. Counted later, a new message could be skipped by mistake.

**A missing broker** is only reported if RabbitMQ is in use: after there was a connection at least once, or after the settings were changed. Otherwise, everybody without RabbitMQ would get a warning at every start. Wrong settings, such as a wrong password or certificate, are always reported.

## Consequences

- Everything except for messages from other computers works without Docker.
- Notifications of the app itself that are waiting are lost when the app closes. Reminders are different: they are stored and shown again at the next start. Warnings are repeated if the problem still exists.
- The history is stored on the computer, with at most 200 notifications.
