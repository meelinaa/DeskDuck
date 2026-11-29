# 4. Command line builds without a package

**Status:** accepted

## Context

Visual Studio installs DeskDuck as an MSIX package. `dotnet run` does not do that. It started the app without a package, and it ended immediately with `REGDB_E_CLASSNOTREG`, because nothing had loaded the Windows App Runtime.

## Decision

Builds outside Visual Studio set `WindowsPackageType` to `None`. The app then loads the installed runtime itself. Visual Studio still creates a package. On the command line, `-p:WindowsPackageType=MSIX` switches back to one.

## Consequences

- `dotnet run` works with the .NET SDK and the Windows App Runtime.
- Windows can redirect the settings folder of packaged apps. The two variants may therefore use different settings.
- There are two ways to start the app, and both have to keep working.
