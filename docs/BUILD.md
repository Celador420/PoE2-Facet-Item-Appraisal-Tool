# Build Facet 0.6.0

These steps are for developers rebuilding the paired app. The [published 0.5.1 ZIP](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.1/Sidekick-Facet-0.5.1-SK2026.12.6-Windows-x64.zip) is also the upgrade test input.

## Prepare a clean checkout

Use this checkout with the [existing 0.5.0 build kit](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.0/Facet-0.5.0-build-inputs.zip). Verify the kit against the [0.5.0 checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.0/SHA256SUMS.txt). The [0.5.1 checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.5.1/SHA256SUMS.txt) identify the older Windows ZIP used for upgrade tests. Keep both the kit and working directory private.

Use Windows x64, PowerShell 7, a Microsoft-signed .NET 8 SDK with the Windows Desktop targeting pack and runtime, and 64-bit CPython 3.11 or newer from the Python Software Foundation. The portable tests also use Node.js with built-in WebSocket support, Microsoft Edge and the Microsoft C# compiler supplied with the Windows .NET Framework. Use short paths and fresh directories outside the checkout.

From the root of the checkout in PowerShell, point the first command at the downloaded kit ZIP.

```powershell
.\Restore-Inputs.ps1 -Archive "$HOME\Downloads\Facet-0.5.0-build-inputs.zip" -Destination 'D:\FacetInputs'
.\Build-Local.ps1 -Kit 'D:\FacetInputs' -Output 'D:\FacetBuild' -Portable
```

**Restore-Inputs** verifies the release kit, extracts the 161 named source, data and test files and obtains two pinned upstream archives over HTTPS. Both archives are checked before use. To use a verified offline cache instead, append `-Cache 'D:\ExistingInputs'` to the first command. The cache uses the two relative archive paths listed below.

| Upstream archive | Cache location | Verification |
| --- | --- | --- |
| [Sidekick 2026.12.7](https://github.com/Sidekick-Poe/Sidekick/releases/tag/v2026.12.7) | `Packages/Sidekick-windows-x64-Portable.zip` | [Publisher SHA-256](../Sidekick%20add-on/Verification/Publisher.json) and [verified source commit](https://github.com/Sidekick-Poe/Sidekick/commit/dec0a3a53fb91aba5a35e99f4fb8b2e4755c6a77) |
| [Microsoft .NET SDK 10.0.405](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json) | `Sidekick add-on/Vendor/dotnet-sdk-10.0.405-win-x64.zip` | Microsoft SHA-512 and a Microsoft signature check on the extracted SDK executable |

The [input inventory](../build-inputs.json) pins every file by SHA-256. It includes game data 1.0.0.5.2, six embedded catalogue resources, stat mappings, offline fixtures and the selected upstream source files. The patch also checks the source files against their Git blob IDs. No active installation, personal profile, game login or live listing search is needed.

## Find the output

- With `-Portable`, **Facet-Setup-0.6.0.exe** and the verified player ZIP appear at the top of the output folder. The installer embeds the exact tested ZIP. The portable build includes a private .NET 10.0.16 Windows Desktop runtime. It runs the offline catalogue, packaging, document, extraction and paired checks in a fresh directory under **Verification**.
- Omit `-Portable` to build only the local development edition and run its integration checks. Read **Sidekick add-on/Verification/Bridge.log** and **Verification/App SHA256.txt** in the output.
- After exiting other copies, run `& 'D:\FacetBuild\App 0.4\Facet.exe' --sidekick` to launch the paired development edition. The historical **App 0.4** folder keeps older launchers working.
- The release checksums identify one build. A new compilation can have different hashes. Share only the verified player installer or ZIP. Other directories contain tests and build inputs.

## Check an upgrade

The release installer supports `--verify` to check its embedded ZIP without installing anything. For destructive-path testing the following command builds separate QA binaries and operates only on fixtures in a fresh scratch directory. The test deliberately interrupts an in-place update and verifies recovery, retention of private files and removal of the matching Start menu shortcut.

```powershell
$work = (Get-Item 'D:\FacetBuild\Verification\Share-*').FullName
& 'D:\FacetBuild\Build\Setup\Test-Setup.ps1' -Work $work -Scratch 'D:\FacetQA' -Previous 'D:\Checks\Sidekick-Facet-0.5.1-SK2026.12.6-Windows-x64.zip'
```

## Review a Sidekick release

Use the official [Windows x64 portable release](https://github.com/Sidekick-Poe/Sidekick/releases), its GitHub release JSON, the verified commit JSON for its assembly version, and the complete recursive Git tree addressed by that commit. Save all four inputs outside the checkout. The command below performs an offline review.

```powershell
python -B Build/pin_partner.py D:\Checks\release.json D:\Checks\commit.json D:\Checks\tree.json D:\Checks\Sidekick-windows-x64-Portable.zip D:\FacetInputs
```

For a compatible version, repeat with `--apply` in a working copy, review the changes, update the documentation, restore fresh inputs and repeat the complete build and installer tests. The helper checks the release digest and size, each assembly's version and commit, and every Git blob used by the Items module and generator. All 134 inputs were identical between 2026.12.6 and 2026.12.7. A difference stops the refresh for source review. The paired build reuses the publisher's Windows files and builds the modified Items module. A player upgrade only runs Setup.

See [catalogue verification](Catalogue.md) for the independent game version checks.

## Integration map

- **Source/PairSettings.cs**, **Source/SideButtons.cs** and **Source/Tray.cs** control shortcuts and window lifetime.
- **Source/GearComparison.cs** ranks useful benefits. **Source/EffectiveStats.cs** is shared with the paired module to verify combined totals.
- **Source/PairControl.cs** and **Source/LinkWire.cs** define messages between the two processes.
- **Sidekick add-on/Plugin/StatPlan.cs** and **SmartSearch.cs** choose the comparison filters and run the eligible search.
- **Sidekick add-on/Plugin/AskEvidence.cs** and **Similarity.cs** separate suggested prices from weaker listing ranges.
- **Build/Setup** compiles the offline installer and runs the upgrade checks.
- **Build/Share** builds the portable launcher, assembles the ZIP and validates the extracted copy.
- **Build/Uninstall/Remove.cs** verifies the installed inventory before moving program files to a recovery directory.

Sidekick’s upstream [licence](../licenses/Sidekick.txt) is preserved. Review the source changes, dependencies and version pins and rerun the tests before upgrading Sidekick.
