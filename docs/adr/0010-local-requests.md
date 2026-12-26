# 10. Local requests through a named pipe

**Status:** accepted

## Context

Scripts and other programs on the same computer should be able to show notifications without RabbitMQ. A second start of the app should also bring the first one back, and the installer has to be able to end the app.

| Option | Problem |
|---|---|
| HTTP on a local port | Every website in the browser and every user of the computer could reach the port. It would need a password, and the port could already be in use. |
| Windows messages | They are hard to secure and to test, and not suited for longer texts. |
| **Named pipe** | Not reachable from the browser. Windows checks which user connects. |

## Decision

The app listens on a named pipe. `LocalCommandClient` sends requests to it. The `deskduck` command, a second start of the app, the installer and the automated tests use this class.

- **Only the same user can connect.** The option `CurrentUserOnly` is set on both sides, and the client refuses a pipe that belongs to someone else. On Windows, this option only sets the access rules of the pipe, and Windows takes them from the first instance of a name. The app therefore creates its first instance with `FirstPipeInstance`, so it never joins a pipe that someone else has created. It also checks the user of every connection and refuses other users and programs that hide their user. The client only lets the app identify it, not act in its name.
- **Every request is checked.** It consists of a length of at most 64 KB, followed by JSON. The length is checked before anything else is read. Unknown types, windows and times are answered with an error.
- **A stuck program cannot block the others.** Requests are handled one after the other, and each one must be complete within 5 seconds.
- **There is always a pipe.** The next one is created before the current one is closed. In a gap between them, waiting requests could get lost, and another program could take the name.
- **The requests are a closed hierarchy.** A new kind of request without an action does not compile. .NET 11 also uses the hierarchy to find the types in the JSON (`InferClosedTypePolymorphism`).
- **Notifications from other programs are never important.** Only the user can allow them during "do not disturb", with a rule for the sender.
- The name contains the Windows session, because pipe names are shared by all sessions of the computer. Each signed-in user therefore has their own pipe. Each data folder also has its own name, so a test run cannot reach the installed app.

## Consequences

- Programs of the same user can show notifications and end the app. They could also do this without the pipe, for example by ending the process.
- Programs on other computers still need RabbitMQ.
