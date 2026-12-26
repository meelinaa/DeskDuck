# 9. An installer without a certificate

**Status:** accepted

## Context

Until now, DeskDuck could only be started with the .NET SDK or Visual Studio. Other people need an installer that brings everything with it.

| Option | Result |
|---|---|
| MSIX package | Windows only installs packages that are signed with a trusted certificate. Such a certificate costs money. A certificate of our own would first have to be trusted on every computer, which needs administrator rights and lowers the security of that computer. |
| Microsoft Store | Microsoft signs the package. This needs a developer account and a review. |
| **Inno Setup** | Works without a certificate and without administrator rights. Windows SmartScreen can show a warning. |

## Decision

The installer is built with Inno Setup. The compiler comes from a NuGet package, so it does not have to be installed. The makers of Inno Setup do not publish this package themselves. The build therefore stops if one of its programs is not signed by them, and `nuget.config` only allows packages from nuget.org.

- It installs the app for the current user only, so it needs no administrator rights.
- It contains .NET and the Windows App Runtime. Nothing else has to be installed.
- The app only references the required parts of the Windows App SDK. The complete SDK also contains libraries for AI models, which made the installed app 63 MB larger.
- Before an update and before it is removed, the app is ended with `deskduck exit`. This way, it can save everything and remove its icon.
- The `deskduck` command is in its own folder, because Windows does not distinguish between `deskduck.exe` and `DeskDuck.exe`. Adding it to the `PATH` is optional.
- The installer only deletes what it has installed. When the app is removed, the user decides whether the data is deleted too. Without a question, for example during an automatic uninstallation, it is kept.
- A version tag starts the release workflow. The tag has to be on a commit of `master`. The first job runs the tests that work on Windows, including those of the user interface and the installer. Then it builds the installers for x64 and ARM64 with their checksums, and the .NET tool for the command line. This job can only read the repository.
- A second job runs no code of the project. It records where the files come from and creates the release as a draft. A changed package therefore cannot replace the installer and also confirm its origin. A person has to publish the release.

## Consequences

- The installer has about 80 MB.
- **Windows SmartScreen can show a warning**, because the installer is not signed. With a certificate, signing could be added to the release workflow.
- For **winget**, there first has to be a public release. After that, a manifest with the address and the checksum of the installer is submitted to [winget-pkgs](https://github.com/microsoft/winget-pkgs). The silent options that winget needs (`/VERYSILENT`) are tested.
- `eng/Test-Installer.ps1` tests the installation, an update while the app is running, and the uninstallation. It only runs on x64. The ARM64 installer is built but not tested.
- In Visual Studio, the debug profile decides whether the app runs as an MSIX package, see [ADR 4](0004-unpackaged-command-line-builds.md).
