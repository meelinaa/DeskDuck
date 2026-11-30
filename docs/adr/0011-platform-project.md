# 11. A separate project for Windows functions

**Status:** accepted. Extends [ADR 1](0001-three-projects.md).

## Context

`DeskDuck.Desktop` contained the windows and all calls to the Windows API. A test project cannot easily reference a WinUI app, so none of this code had automated tests. With the icon in the notification area, the configurable hotkeys, the automatic start and the detection of full-screen apps, this code has grown a lot.

## Decision

- `DeskDuck.Platform` contains the Windows functions. It targets Windows but does not use WinUI. Like Infrastructure, it only knows Core.
- `DeskDuck.Platform.Tests` uses real Windows functions with invisible windows. The tests for the automatic start use their own place in the registry, so they never change the real one.
- `DeskDuck.Desktop` only contains windows, XAML and the composition root.
- `DeskDuck.UI.Tests` starts the real app and uses it through UI Automation, the interface for screen readers. The tests need neither the mouse nor the keyboard. Together with them, they check that all controls have names for screen readers.
- The UI tests only run when `DESKDUCK_UI_TESTS` is `true`. Otherwise, `dotnet test` would open windows for two minutes.

## Consequences

- Almost all code is now covered by automated tests. Not covered are the parts that need real input devices or several monitors: dragging, touch gestures, and moving between monitors with different scaling.
- A test checks that the platform project does not use WinUI.
- UI tests need a desktop and take longer, so they have their own job in CI.
