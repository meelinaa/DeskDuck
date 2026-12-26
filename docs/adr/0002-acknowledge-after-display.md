# 2. Acknowledge messages after they were shown

**Status:** accepted. Since [ADR 6](0006-notification-center.md), this only applies to messages from other programs. The app shows its own notifications without RabbitMQ.

## Context

The overlay can show one notification at a time. The consumer limited itself to one unconfirmed message (prefetch 1) but acknowledged it immediately. RabbitMQ then delivered the next message right away. If several warnings arrived together, only the last one could be read.

## Decision

The consumer acknowledges a message after its display time, or as soon as the user closes it. RabbitMQ holds back the next message until then, so waiting messages stay safe if the app ends.

Related rules:

- When the app closes, the message on screen is acknowledged. It has already been seen.
- After an outage, "back online" is shown before the first waiting message. The other way round, it would replace that message right away.
- Messages that cannot be read are rejected without being queued again. Otherwise they would block the queue forever.
- Messages from the command line expire after 10 minutes. A policy in Docker Compose limits all messages to the newest 200 and to three days.
- A message that is hidden by a rule or by "do not disturb" is acknowledged as soon as it is in the history.

## Consequences

- Every notification can be read, but many messages at once take a while: with 30 seconds each, ten messages need five minutes. "Close all" moves all of them to the history.
- If the connection breaks while a message is shown, RabbitMQ delivers it again ("at least once"). The app recognizes it and does not show it twice. It forgets this when it is closed.
- The queue arguments stay unchanged, because RabbitMQ refuses to declare an existing queue with different ones. To keep rejected messages, set up a dead-letter exchange with a broker policy.
