# Build Facet 0.9.5

These steps are for developers rebuilding the paired app. Test upgrades from the **immediately preceding version only**. For 0.9.5 use the [0.9.4 Windows ZIP](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.9.4/Sidekick-Facet-0.9.4-SK2026.12.9-Windows-x64.zip). The test verifies its SHA-256 before use.

## Prepare a clean checkout

Download [Source-Facet-0.9.5-build-inputs.zip](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.9.5/Source-Facet-0.9.5-build-inputs.zip) and compare it with the [published checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.9.5/Verification-SHA256SUMS.txt). The expected SHA-256 is pinned in [Restore-Inputs.ps1](../Restore-Inputs.ps1). The previous [public 0.9.4 checksums](https://github.com/Celador420/PoE2-Facet-Item-Appraisal-Tool/releases/download/v0.9.4/Verification-SHA256SUMS.txt) identify the original Windows ZIP used for upgrade tests. Keep test copies and working directories private.

Use Windows x64, PowerShell 7, a Microsoft-signed .NET 8 SDK with the Windows Desktop targeting pack and runtime, and 64-bit CPython 3.11 or newer from the Python Software Foundation. The portable tests also use Node.js with built-in WebSocket support, Microsoft Edge and the Microsoft C# compiler supplied with the Windows .NET Framework. Use short paths and fresh directories outside the checkout.

From the root of the checkout in PowerShell, point the first command at the downloaded kit ZIP.

```powershell
.\Restore-Inputs.ps1 -Archive "$HOME\Downloads\Source-Facet-0.9.5-build-inputs.zip" -Destination 'D:\FacetInputs'
.\Build-Local.ps1 -Kit 'D:\FacetInputs' -Output 'D:\FacetBuild' -Portable
```

**Restore-Inputs** verifies the release kit, extracts the 161 named source, data and test files and obtains two pinned upstream archives over HTTPS. Both archives are checked before use. To use a verified offline cache instead, append `-Cache 'D:\ExistingInputs'` to the first command. The cache uses the two relative archive paths listed below.

| Upstream archive | Cache location | Verification |
| --- | --- | --- |
| [Sidekick 2026.12.9](https://github.com/Sidekick-Poe/Sidekick/releases/tag/v2026.12.9) | `Packages/Sidekick-windows-x64-Portable.zip` | [Publisher SHA-256](../Sidekick%20add-on/Verification/Publisher.json) and [reviewed source commit](https://github.com/Sidekick-Poe/Sidekick/commit/43687217a31059adf127b0364c849af61951a457) |
| [Microsoft .NET SDK 10.0.405](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json) | `Sidekick add-on/Vendor/dotnet-sdk-10.0.405-win-x64.zip` | Microsoft SHA-512 and a Microsoft signature check on the extracted SDK executable |

[Upstream.json](../Sidekick%20add-on/Verification/Upstream.json) records the source signature status. Sidekick 2026.12.9 was released with an unsigned source revision. The one-time [review record](../Build/Partner/partner_trust.py) pins the official release, Windows ZIP digest and length, commit, Git tree and compiled source inputs. Other upstream revisions still require a verified signature. The SHA-256 confirms the ZIP matches the published asset. It does not sign the upstream commit.

The [input inventory](../build-inputs.json) pins every file by SHA-256. It includes game data 1.0.1.2.2, six embedded catalogue resources, stat mappings, offline fixtures and the selected upstream source files. The patch also checks the source files against their Git blob IDs. No active installation, personal profile, game login or live listing search is needed.

## Find the output

- With `-Portable`, **Facet-Setup-0.9.5.exe** and the verified player ZIP appear at the top of the output folder. The installer embeds the exact tested ZIP. The portable build includes a private .NET 10.0.16 Windows Desktop runtime. It runs the offline catalogue, packaging, document, extraction and paired checks in a fresh directory under **Verification**.
- Omit `-Portable` to build only the local development edition and run its integration checks. Read **Sidekick add-on/Verification/Bridge.log** and **Verification/App SHA256.txt** in the output.
- The build also runs the two comparison suites on synthetic copies. They use the native editor and request serializer with local test handlers, isolate competing price reads and render the sign-in controls with a simulated session. No player account is needed. The installer tests exercise profile preservation with disposable fixtures. The reduced-modifier checks use the English trade catalogue from the pinned ZIP and constructed item copies. The build generates the same numeric sign table for the desktop and the editor. For an approximate match the editor can set a range only if the wording agrees across every candidate ID after accounting for capitalization and the sign. It keeps Sidekick’s warning and leaves selection to the player. A shared ID alone is insufficient. No live search is sent.
- After exiting other copies, run `& 'D:\FacetBuild\App 0.4\Facet.exe' --sidekick` to launch the paired development edition. The historical **App 0.4** folder keeps older launchers working.
- The release checksums identify one build. A new compilation can have different hashes. Share only the verified player installer or ZIP. Other directories contain tests and build inputs.

## Check the editor and assessment

The paired PoE 2 filter component must build independently of the assessment task. On open or reset, start with the modifier and pseudo-stat filters clear. Keep the player's non-stat preferences. Only the native Search action or an explicit retry of a rejected stat submits the editor. Applying or undoing an optional Facet plan is an edit.

- Run the linked tests against the compiled Razor component. The checks exercise a missing suggestion, late response, user edits, reset, change of item, disposal and one deliberate submission. The portable check also exercises the isolated Windows desktop and the two shutdown scenarios.
- Keep the identified gear assessment independent of filter preparation, quick pricing and listing confidence. The existing catalogue resolves each modifier by base and side. See [the decision rules](Equipment.md) and the portable test cases in `Tests/Equipment.cs`.
- Review changes to acceptance labels, combinations, catalogue examples and level decisions before updating regression hashes. Compare the parser, stat directions, search structures and export reports separately. Keep real item copies and any resulting reports outside the checkout.

## Verify Ritual, trade errors and charm variants

The linked suite supplies a named in-memory HTTP handler for a rejected Igniferis modifier and a rate limit. It exercises the real editor, checks a single explicit retry, preserves other selections, and refuses stale responses. Ritual tests cover the rendered cost and total inputs, cross-item comparison, invalid values and expiration. All nine Spirits need exact native IDs and matching sellers.

For the additional offline language test, run the following from the build output in PowerShell after Build-Local completes. This uses the private, verified SDK. It tests a Russian Prospero coin and its stat filters independently of desktop valuation.

```powershell
Push-Location 'Sidekick add-on'
try {
    & .\Vendor\sdk\dotnet.exe Tests/bin/Release/net10.0/Facet.Link.Tests.dll --coin
    if ($LASTEXITCODE) { throw 'Coin check failed' }
} finally { Pop-Location }
```

## Check Windows shutdown

`Build/Share/Pair-test.ps1` runs two processes on an isolated Avalonia desktop. The first reproduces two errors in the upstream window close path, then checks the response to a shutdown query, cancellation, retry and confirmation. The second uses Sidekick’s real tray exit method. Every message targets the test process’s own hidden platform window. No system shutdown or sign-out is requested.

The guard in `Sidekick add-on/Plugin/WindowsSession.cs` applies only to the paired Windows process. When changing Sidekick or Avalonia versions, revisit the platform window class and the order in which the upstream app closes windows and disposes services. If the original exceptions no longer reproduce, review whether the guard can be removed. Include a normal Windows shutdown in manual testing on a suitable test machine.

## Check an upgrade

Use the one preceding ZIP pinned in Test-Setup.ps1. The release tool updates the version and expected digest together. Use that installation to check file preservation, interrupted update recovery and rollback. Fresh install, reinstall and removal checks run within the same test.

The release installer supports `--verify` to check its embedded ZIP without installing anything. For destructive-path testing the following command builds separate QA binaries and operates only on fixtures in a fresh scratch directory. The test deliberately interrupts an in-place update and verifies recovery, retention of private files and removal of the matching Start menu shortcut.

```powershell
$work = (Get-Item 'D:\FacetBuild\Verification\Share-*').FullName
& 'D:\FacetBuild\Build\Setup\Test-Setup.ps1' -Work $work -Scratch 'D:\FacetQA' -Previous 'D:\Checks\Sidekick-Facet-0.9.4-SK2026.12.9-Windows-x64.zip'
```

## Verify paired updates

The desktop tests cover the expected repository and uploader, semantic versions, draft and preview rejection, platform, incomplete downloads, cancellation, redirects and digests. The updater requires the SHA-256 digests of both **Facet-Setup-x.y.z.exe** and **Sidekick-Facet-x.y.z-SKyyyy.mm.n-Windows-x64.zip**. It inspects the embedded ZIP as a .NET resource without loading the installer as code. This is publisher metadata verification through GitHub. Windows will still identify an unsigned installer as unsigned.

For a replay of the immediately preceding release, put the public repository response in `publisher.json`, the GitHub release response in `release.json` and the corresponding Setup asset in one private test folder. From the prepared build directory, run the desktop test executable with `--check-pair <folder>`. This reads the file and replays its download in memory. The QA installer separately exercises the single-use update handoff, recovery from an interrupted upgrade and preservation of user data. It can render the installer at five display scales in a private QA folder with a QA.sandbox marker using --preview.

## Verify English unique searches

The local build checks every row in [the supplement](../Sidekick%20add-on/Plugin/UniqueSupplement.json) with the original Sidekick property, stat and trade code. The test captures serialized requests in memory. It also verifies a reconstructed Gatecrasher tooltip, near matches, a corrupted item and the unrelated currency Legacy of Gatecrasher. No live trade searches run during these checks.

When preparing a paired release, the maintainer tool performs an extra scan before packaging.

1. It compares the league’s public [poe.ninja unique feeds](https://poe.ninja/poe2/api/economy/stash/current/item/overview?league=Conquerors%20of%20Wraeclast&type=UniqueWeapons) with the [PoE2DB unique index](https://poe2db.tw/us/Unique_item), the pinned catalogue and verified English class data. It keeps exact trade bases and separately checks previously supported combinations even when no longer listed.
2. It replays the candidates through the original parser and captures Sidekick’s trade queries. The supplement keeps only unreadable or mismatched identities. A corrected upstream match retires the corresponding entry. A market ID can accompany an exact match. Prices and executable instructions never enter the table.
3. It repeats the requests with the final paired module. The approval window reports coverage. The local draft includes the case list, detection results, source fingerprints, unconfirmed entries and final checks. A failed feed, implausible scan or mismatched final query stops preparation before approval.

The scan runs on the enrolled maintainer PC when preparing a new release. Players receive the checked data with the pair. An ordinary offline build needs only the checked-in supplement and the usual pinned inputs. The scan verifies identities and requests. Roll parsing, listing volume and sale prices require separate evidence.

## Review a Sidekick release

See [the publisher workflow](Partner.md) for automatic preparation and explicit publication. Use the following standalone command for a stricter offline review.

Use the official [Windows x64 portable release](https://github.com/Sidekick-Poe/Sidekick/releases), its GitHub release JSON, the verified commit JSON for its assembly version, and the complete recursive Git tree addressed by that commit. Save all four inputs outside the checkout. The command below performs an offline review.

```powershell
python -B Build/pin_partner.py D:\Checks\release.json D:\Checks\commit.json D:\Checks\tree.json D:\Checks\Sidekick-windows-x64-Portable.zip D:\FacetInputs
```

For a compatible version, repeat with `--apply` in a working copy, review the changes, update the documentation, restore fresh inputs and repeat the complete build and installer tests. The helper checks the release digest and size, each assembly's version and commit, and every Git blob used by the Items module and generator. A difference stops this offline helper for source review. The owner workstation can prepare an isolated candidate when the upstream source layout and integration checks remain compatible. The paired build reuses the publisher's Windows files and builds the modified Items module. A player upgrade only runs Setup.

See [catalogue verification](Catalogue.md) for the independent game version checks.

## Integration map

- **Source/PairSettings.cs**, **Source/SideButtons.cs** and **Source/Tray.cs** control shortcuts and window lifetime.
- **Source/GearComparison.cs** ranks useful benefits. **Source/EffectiveStats.cs** is shared with the paired module to verify combined totals.
- **Source/TradeFamily.cs** defines the reviewed candidate sets. **Sidekick add-on/Plugin/TradeRows.cs** verifies the item and the native query before replacing a filter. The desktop filter suite checks the full catalogue, and **Sidekick add-on/Tests/FamilyChecks.cs** checks the native serialization. Review any new labels, changed candidate IDs and spelling aliases before accepting a new pairing.
- Keep the comparison tests for Runeforged armour and catalyst jewellery. Runeforged items require the tagged base, a matching positive Ward value and the same rune state. For catalysts, match the quality line in the copy since the ordinary quality field can read zero. Only an unchanged roll with its original printed range can qualify. Changing the selected range, removing a checked modifier or inferring a pre-catalyst value would invalidate the comparison.
- **Source/PairControl.cs** and **Source/LinkWire.cs** define messages between the two processes.
- **Sidekick add-on/Plugin/StatPlan.cs** and **SmartSearch.cs** choose the comparison filters and run the eligible search.
- **Sidekick add-on/Plugin/AskEvidence.cs** and **Similarity.cs** separate suggested prices from weaker listing ranges.
- **Build/Setup** compiles the offline installer and runs the upgrade checks.
- **Build/Share** builds the portable launcher, assembles the ZIP and validates the extracted copy.
- **Build/Uninstall/Remove.cs** verifies the installed inventory before moving program files to a recovery directory.

Sidekick’s upstream [licence](../licenses/Sidekick.txt) is preserved. Review the source changes, dependencies and version pins and rerun the tests before upgrading Sidekick.
