# Prepare a paired Sidekick release

## For players

Start **Sidekick + Facet** as usual. The paired app checks the latest stable Facet release on GitHub in the background. The tray menu and Settings show an available pair. **Check GitHub on launch** can be switched off. **Check for updates** still works when it is off. Existing preferences survive upgrades. Downloads and restarts need confirmation.

An official Sidekick release can arrive before a compatible pair. Continue using the installed version until the approved pair appears. A standalone Sidekick installation has its own update channel. Run only one copy at a time.

## For the publisher

An optional Windows workstation checks for a stable [Sidekick release](https://github.com/Sidekick-Poe/Sidekick/releases) whenever the enrolled paired installation checks for updates. It runs once and exits. It uses no service, scheduled task or game capture. A mutex prevents duplicate builds. Startup is quiet. Use **Sidekick release checks** or **Review release for approval** in the tray or Settings to see progress.

The one-time enrollment links one Windows account and installation path to a local copy of the checked-out release tooling. The registration uses Windows data protection and records hashes of the interpreter, tool and local configuration. The player ZIP contains none of the publisher files, registrations, app data or GitHub credentials. An unregistered client never runs the tool. Keep both the source checkout and workstation directory private and writable only by the publisher and administrators.

From a clean, trusted main checkout, run the following in PowerShell 7. Use separate local paths with enough free space for the build and the retained drafts. Use a publisher account already configured with Git Credential Manager. See [build requirements](BUILD.md). The tool uses 64-bit CPython including Tk and Git for Windows. Run the tests before enrollment.

~~~powershell
python -B Build/Partner/test_partner.py
.\Build\Partner\Enroll.ps1 -Pair 'D:\Facet' -Workspace 'D:\FacetJobs' -Drafts 'D:\FacetDrafts' -Shortcut 'D:\Review Sidekick updates.lnk'
~~~

The workstation verifies tool signatures. A PowerShell supplied inside a versioned WindowsApps folder is copied and checked locally to survive host updates. If the interpreter or developer tools change, recheck the publishers and repeat enrollment. To disable the integration, move the registration file **%LOCALAPPDATA%\Facet\Publisher\enrolled.bin** out of that directory. No player settings have to change.

## What a check does

1. Check the public publisher and exact Windows x64 portable asset. Skip an unchanged release. Reject a downgrade, pre-release, changed package under the same version, wrong publisher or incomplete Git tree.
2. Verify the signed revision, archive digest, module identity, runtime and selected Git blobs. The reviewed 2026.12.9 snapshot has a [single exact exception](BUILD.md) for its unsigned commit. A future unsigned revision still stops preparation. Keep the old build inputs and download only changed item sources. A changed generator, licence, source layout or overwritten method body needs review. Each text replacement must match exactly once.
3. Prepare a clean local clone with one new Facet patch number. Cross-check public catalogue data and replay [exact unique searches](BUILD.md#verify-english-unique-searches) through the native parser. Regenerate the supplement before packaging.
4. Build the modified Items module with the upstream binaries, compile the app, check the linked editor, run the regression reports and verify the ZIP and installer. Replay the exact unique cases with the same Items DLL that ships in the ZIP.
5. Check one upgrade from the immediately preceding public Facet ZIP, fresh installation, private file retention, rollback, a partial update, a consumed restart request and removal. Replay the proposed release through the client verifier offline.
6. Keep a local draft with checked source, four assets, notes and evidence. No tag, push or asset upload occurs during preparation. Success removes the disposable build directories. A failure leaves logs for a manual retry. A failed build does not replace the installed pair.

## Download order

The release notes and GitHub Assets list show Setup first and Portable second. The updater relies on their original filenames, including the full Sidekick version in the ZIP name. GitHub orders downloads by filename and displays the shorter labels supplied by the publisher. The build kit starts with `Source-Facet-` and the checksum list is `Verification-SHA256SUMS.txt`. Use the actual filenames in the checksums.

When preparing the next pair, use the verified input kit and checksum links from the previous release. The publisher accepts either a complete current pair or a complete legacy pair of developer files. Mixed or duplicate assets stop preparation.

## Approval

Review **Release.md**, **Draft.json** and the test logs from **Review files**. **Later** leaves the draft pending. **Approve and publish** rechecks the draft, source, latest public version, account and repository. It pushes the approved commit and tag together, uploads all four assets to an unpublished GitHub draft, checks the returned SHA-256 digests, and publishes the verified release. Only this action accesses the GitHub credential through Git Credential Manager. Use the same review window to retry an interrupted transfer. Conflicting assets, source or ownership stop publication.

The separate **feature** mode stages a manually prepared, single-commit patch release based on public main. It permits the current Sidekick version while still requiring all checks. Use it only for the release that introduces these features and review its notes. It cannot publish.

~~~powershell
python -I -B -X utf8 "$env:LOCALAPPDATA\Facet\Publisher\Publisher.pyz" feature
~~~

The first approved release enables this flow for new player installations. Users on a version that saved the previous Off default can enable startup checks in Settings.
