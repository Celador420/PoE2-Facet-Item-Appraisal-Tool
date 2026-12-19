# Build Facet 0.5.1

To run Facet, use the [Windows x64 ZIP](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.1/Sidekick-Facet-0.5.1-SK2026.12.6-Windows-x64.zip). These steps are for a developer rebuilding the paired app.

## Prepare a clean checkout

Use the source at **v0.5.1** and the [matching build inputs](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.0/Facet-0.5.0-build-inputs.zip) from v0.5.0. These inputs are unchanged. Verify the kit against the [v0.5.0 checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.0/SHA256SUMS.txt). The current Windows ZIP has separate [SHA-256 checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.1/SHA256SUMS.txt). Keep both the kit and the resulting working directory private.

Use Windows x64, PowerShell 7, a Microsoft-signed .NET 8 SDK with the Windows Desktop targeting pack and runtime, and 64-bit CPython 3.11 or newer from the Python Software Foundation. The portable tests also use Node.js with built-in WebSocket support, Microsoft Edge and the Microsoft C# compiler supplied with the Windows .NET Framework. Use short paths and fresh directories outside the checkout.

From the root of the checkout in PowerShell, point the first command at the downloaded kit ZIP.

```powershell
.\Restore-Inputs.ps1 -Archive "$HOME\Downloads\Facet-0.5.0-build-inputs.zip" -Destination 'D:\FacetInputs'
.\Build-Local.ps1 -Kit 'D:\FacetInputs' -Output 'D:\FacetBuild' -Portable
```

**Restore-Inputs** verifies the release kit, extracts the 161 named source, data and test files and obtains two pinned upstream archives over HTTPS. Both archives are checked before use. To use a verified offline cache instead, append `-Cache 'D:\ExistingInputs'` to the first command. The cache uses the two relative archive paths listed below.

| Upstream archive | Cache location | Verification |
| --- | --- | --- |
| [Sidekick 2026.12.6](https://github.com/Sidekick-Poe/Sidekick/releases/tag/v2026.12.6) | `Packages/Sidekick-windows-x64-Portable.zip` | [Publisher SHA-256](../Sidekick%20add-on/Verification/Publisher.json) and selected [source commit](https://github.com/Sidekick-Poe/Sidekick/commit/b98389008bd4efd3a41edd80a15b525ca73d3231) |
| [Microsoft .NET SDK 10.0.405](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json) | `Sidekick add-on/Vendor/dotnet-sdk-10.0.405-win-x64.zip` | Microsoft SHA-512 and a Microsoft signature check on the extracted SDK executable |

The [input inventory](../build-inputs.json) pins every file by SHA-256. It includes game data 1.0.0.5.2, six embedded catalogue resources, stat mappings, offline fixtures and the selected upstream source files. The patch also checks the source files against their Git blob IDs. No active installation, personal profile, game login or live listing search is needed.

## Find the output

- With `-Portable`, the verified player ZIP appears at the top of the output folder. The portable build includes a private .NET 10.0.16 Windows Desktop runtime. It runs the offline catalogue, packaging, document, extraction and paired checks in a fresh directory under **Verification**.
- Omit `-Portable` to build only the local development edition and run its integration checks. Read **Sidekick add-on/Verification/Bridge.log** and **Verification/App SHA256.txt** in the output.
- After exiting other copies, run `& 'D:\FacetBuild\App 0.4\Facet.exe' --sidekick` to launch the paired development edition. The historical **App 0.4** folder keeps older launchers working. The displayed app version is 0.5.1.
- The release checksum identifies the distributed archive. A new compilation can have a different hash. Share only the verified player ZIP. Other output directories contain test files and build tools.

## Integration map

- **Source/PairSettings.cs** and **Source/Tray.cs** control shortcuts and window lifetime.
- **Source/PairControl.cs** and **Source/LinkWire.cs** define messages between the two processes.
- **Sidekick add-on/Plugin/StatPlan.cs** and **SmartSearch.cs** choose the comparison filters and run the eligible search.
- **Sidekick add-on/Plugin/AskEvidence.cs** separates suggested prices from weaker listing ranges.
- **Build/Share** builds the portable launcher, assembles the ZIP and validates the extracted copy.
- **Build/Uninstall/Remove.cs** verifies the installed inventory before moving program files to a recovery directory.

Sidekick’s upstream [licence](../licenses/Sidekick.txt) is preserved. Review the source changes, dependencies and version pins and rerun the tests before upgrading Sidekick.
