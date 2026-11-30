# 2. Acknowledge messages after they were shown

**Status:** accepted

## Context

The overlay can show one notification at a time. The consumer limited itself to one unconfirmed message (prefetch 1) but acknowledged it immediately. RabbitMQ then delivered the next message right away. If several warnings arrived together, only the last one could be read.

## Decision

The consumer acknowledges a message after its display time of 30 seconds, or as soon as the user closes it. RabbitMQ holds back the next message until then, so the app does not need its own queue.

Related rules:

- When the app closes, the message on screen is acknowledged. It has already been seen.
- After an outage, "back online" is shown before the first waiting message. The other way round, it would replace that message right away.
- Messages that cannot be read are rejected without being queued again. Otherwise they would block the queue forever.
- Messages from the built-in publishers expire after 10 minutes.
- After a warning, a value has to move 5 percentage points past its limit before the next warning. Otherwise, a value close to its limit could fill the queue faster than it is emptied.

## Consequences

- Every notification can be read, but many messages at once take a while: ten messages need five minutes unless they are closed.
- If the connection breaks while a message is shown, RabbitMQ delivers it again ("at least once").
- The queue arguments stay unchanged, because RabbitMQ refuses to declare an existing queue with different ones. To keep rejected messages, set up a dead-letter exchange with a broker policy.
