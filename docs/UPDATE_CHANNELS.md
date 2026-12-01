# Update channels transition

## Compatibility contract

The legacy VitanCut Releases feed must contain stable numeric releases only.
Old clients strip prerelease suffixes and inspect just the first 100 releases.
Never publish Preview or standalone hotfix releases to that feed.
Git tags alone do not enter the feed; only GitHub Releases do.

Every future stable compatibility release includes the new updater and all
required database migrations. Old clients can skip intermediate releases.
The installer keeps using the legacy latest stable release endpoint.

## New distribution source

The new client reads the public VitanCut-updates repository's
channels/index.json on main. Schema 1 contains a packages array.
Each package declares id, sequence, version, numericVersion, channel, kind,
line, downloadUrl, sha256, fixes, and releaseUrl.

Sequence is an increasing build sequence within each compatibility line, not a
parsed suffix. Delayed indexing of another channel must not block stable updates.
A hotfix is cumulative and must have the installed channel and compatibility
line. The publication process must reject hotfixes built from another line.
A numeric version lower than the installed Windows version is never offered.
Published package URLs and identities are immutable.

The package contains update-build.json with id, sequence, version, channel,
and line. The selector uses that identity after installation. A transitional
installation without it defaults to release/X.Y.Z.

## Preparation and activation

The preferred deployment installs distribution/update.yml as
.github/workflows/update.yml in VitanCut-updates. It checks out public application
source with persist-credentials disabled and publishes using that repository's
own GITHUB_TOKEN (Contents write), with no personal credential in Actions.
Its stable operation synchronizes the latest numeric source release; the
schedule repeats this every 30 minutes. Manual dispatch publishes Preview or
cumulative hotfixes from the specified source ref. Notes for those builds live
at release-notes/<display_version>.md in the source repository.

The steps below also describe the optional cross-repository publication path.

1. Publish a stable bridge using the existing release workflow. It now embeds
   the stable build identity. Keep the legacy feed free of suffixed releases.
2. Create public gmmbcrimea/VitanCut-updates and its main branch.
3. Configure the update-distribution GitHub environment in VitanCut. Set its
   UPDATE_DISTRIBUTION_TOKEN secret to a fine-grained credential with Contents
   read/write access to VitanCut-updates only. Keep environment approval enabled.
   Do not copy a personal all-repositories credential into the workflow.
4. Use Prepare or publish channel distribution to build Preview or a cumulative
   hotfix. The publish input defaults to false. With publish enabled, the
   protected publication job creates a draft, uploads the immutable ZIP, publishes
   it, downloads it anonymously, and verifies SHA-256 before indexing it.
5. Publication reads the previous catalogue and commits against its file SHA.
   A concurrent writer fails instead of losing entries. Failed public archive
   verification never changes the catalogue. Indexed IDs cannot be replaced;
   rerunning the same indexed build is a no-op. Unfinished drafts require review.
6. Enable repository variable UPDATE_CHANNELS_ENABLED=true after the new feed is
   ready. Every numeric stable tag then publishes to the legacy feed first and
   registers that same archive in the new catalogue. Preview and hotfix packages
   never enter the legacy feed. Ordinary Release updates must use this stable
   workflow, not the channel workflow. Promotion means tagging the tested source
   commit as the next numeric stable version, with matching project version and
   version-specific release notes; the stable build gets its own identity.
7. Both workflows share a non-cancelling distribution concurrency group. Hotfix
   preparation requires an existing ordinary update in the same channel/line and
   rejects numeric downgrades. Maintain a source branch for each supported line;
   never point a hotfix build at unrelated feature development.

While the new index is absent (HTTP 404), clients use strictly stable legacy
releases. Network failures or malformed new indexes do not silently change
the selected channel. The old installer already uses the stable-only feed.

## Still required before production rollout

- Install the distribution workflow and verify its repository-scoped publication.
- If choosing cross-repository publication instead, provision the scoped
  credential and enable environment approval and the flag.
- Test the entire flow with real installed old and new binaries, including
  download interruption, restart, postponement, opt-out, and rollback.
- Review localized update UI on a real installed binary.
- Keep channel preparation separate from public publication until these gates pass.

No remote distribution repository or release is created by the local client.

## Local verification

Core checks inject an isolated HTTP transport; no user installation or live feed
is changed. They cover catalogue selection, stable-only legacy fallback, outage
handling, timeout, cancellation, checksum cache reuse, damaged archives, and
rejection of a package with a missing build identity.

Test-UpdateDistribution.ps1 uses in-process GitHub and download doubles. It checks
publication ordering, idempotency, hotfix base validation, corrupt public assets,
concurrent index writes, recovery, stable source compatibility, and missing
credentials. This is not a substitute for one protected live publication and a
successful installed-client update/restart before production rollout.
