# Development checkout

Use the repository root for builds. The current source is 1.0.0-rc.5. The public rc.4 download and its historical validation describe an earlier build.

From PowerShell 7 with the installed game assemblies and .NET SDK available, run these from the root.

```powershell
./Build.ps1
./tests/combined/Run.ps1
./tests/managed/Run.ps1
git status --short
```

The two suites cover the combined settings, module lifecycle and managed integration. They do not launch Derail Valley. The optional paint fixture uses the Unity Editor and installed Skin Manager and Passenger Jobs assemblies. See [primer checks](docs/PRIMER-HANDOVER.md) and [bogie checks](docs/BOGIE-VISIBILITY-HANDOVER.md).

Keep local research, third-party sources and old workspaces under the ignored local directory. Build outputs and raw evidence stay local. Use the tracked src and tests directories for development.

Build first and run all thirteen suites against the same DLL, including tests/Run-NativePrimerFixture.ps1 and tests/Run-NativePlatformTrackFixture.ps1. Package.ps1 validates their receipts before packaging rc.5. Package-Nexus.ps1 verifies that archive before creating the minimal install ZIP. Neither script publishes anything.
