# 1. Three projects with features inside

**Status:** accepted. [ADR 11](0011-platform-project.md) adds a fourth project, and the command line is a fifth one.

## Context

The previous `DeskDuck.Core` was meant to be independent of the user interface. However, it also contained Windows API calls, the RabbitMQ client and the Ollama client. It targeted Windows, so neither the compiler nor the tests could protect the boundary. All tests needed Windows, but GitHub's Windows runners cannot start the Linux container for RabbitMQ. The integration tests therefore returned early in CI and were still reported as passed.

## Decision

- `DeskDuck.Core` contains the logic and the interfaces, and has no Windows version in its target framework.
- `DeskDuck.Infrastructure` contains the connections to external systems and has none either.
- `DeskDuck.Desktop` contains everything that needs Windows.
- Within a project, files are grouped by feature.

## Consequences

- The compiler rejects Windows APIs in Core and Infrastructure.
- The integration tests can run on Linux in CI. There, a missing Docker makes them fail.
- A test project cannot easily reference a WinUI app, so logic worth testing belongs in Core. One example is the calculation of the processor load in `CpuTimes`.
- A separate project for each feature would only add overhead at this size.
