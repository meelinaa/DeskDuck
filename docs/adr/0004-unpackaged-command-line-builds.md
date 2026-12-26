# 4. Builds with and without a package

**Status:** accepted

## Context

A WinUI app can run as an MSIX package or without one. The build has to match how the app is started:

- Without a package, the app has to load the Windows App Runtime itself.
- With a package, Windows loads it, and the build adds code that relies on the package.

An app built as a package but started without one ends immediately with `REGDB_E_CLASSNOTREG`. This happened with `dotnet run`, and later with the Visual Studio profile "DeskDuck (Unpackaged)", which starts the `.exe` directly.

## Decision

[PackageType.targets](../../src/DeskDuck.Desktop/PackageType.targets) sets `WindowsPackageType`:

| Build | Result |
|---|---|
| Command line | No package. `-p:WindowsPackageType=MSIX` builds one. |
| Visual Studio, profile "DeskDuck (Unpackaged)" | No package |
| Visual Studio, profile "DeskDuck (Package)" | Package |

Visual Studio stores the chosen profile in `DeskDuck.Desktop.csproj.user`. MSBuild only loads that file after the project file, so the decision cannot be made in the project file itself. The project loads `PackageType.targets` through `CustomBeforeMicrosoftCommonTargets`, after the user file and before the targets of the Windows App SDK. The MSIX tools use the same property, so the file also loads theirs.

## Consequences

- `dotnet run` works with the .NET SDK and the Windows App Runtime.
- Both profiles in Visual Studio work. Tests evaluate the project for every profile in `launchSettings.json`.
- Windows can redirect the settings folder of packaged apps. The two variants may therefore use different settings.
- There are two ways to start the app, and both have to keep working.
