# DataRecovery by RicoDessau

**Professional Data Recovery for Windows**

DataRecovery is a Windows desktop application for inspecting storage media, locating recoverable files and restoring data to a separate destination.

> DataRecovery is a recovery utility, not a guarantee of recovery. Stop using a drive as soon as data loss is suspected. Never save recovered files back to the source device.

## Capabilities

- Read-oriented physical disk access and disk imaging
- File-system analysis for NTFS, FAT, exFAT and EXT
- Quick scans for deleted file-system entries
- Deep scans using file signatures
- Lost partition discovery for MBR and GPT
- File validation, duplicate detection and recovery reports
- Scan sessions and structured logs

Feature availability depends on the source media, file system, damage and scan method. SSD TRIM, overwriting, encryption and physical failure can make recovery impossible.

## Safety first

1. Stop writing to the affected storage device.
2. Select the affected device as the **source**.
3. Review all safety warnings before scanning.
4. Recover files only to a different physical device.
5. For a failing or physically damaged drive, power it down and consider a professional recovery service.

The application is designed to open source media read-only. This is not a substitute for a hardware write blocker and does not guarantee that every driver, controller or device behaves safely. Do not use the software on evidence-critical or irreplaceable media without a verified image and an appropriate forensic workflow.

## Requirements

- Windows 10 or Windows 11, x64
- Administrator rights for direct physical-disk access
- .NET 10 Desktop Runtime for framework-dependent builds (self-contained release bundles include the runtime)

## Build

```powershell
dotnet restore DataRecovery.slnx
dotnet build DataRecovery.slnx -c Release --no-restore
dotnet test tests/DataRecovery.Tests/DataRecovery.Tests.csproj -c Release
dotnet publish src/DataRecovery.App/DataRecovery.App.csproj -c Release -r win-x64 --self-contained true -o publish
```

## Project layout

- `src/DataRecovery.App` — WPF desktop application
- `src/DataRecovery.Core` — domain models, safety rules and abstractions
- `src/DataRecovery.Storage` — disk enumeration and block access
- `src/DataRecovery.FileSystems` — file-system readers and analyzers
- `src/DataRecovery.Recovery` — scanning, imaging, reconstruction and restore
- `src/DataRecovery.Infrastructure` — logging and infrastructure
- `tests/DataRecovery.Tests` — automated tests

## Release

GitHub Actions builds and tests the solution on pushes and pull requests. The Windows x64 publish workflow produces a self-contained release artifact.

## Disclaimer

DataRecovery is provided as-is. Always maintain a separate backup. The author is not responsible for data loss resulting from use or misuse of the software.
