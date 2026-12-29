# Repository release signing

## Releasing

Releases are published from a merged, version-only pull request. Nothing is pushed to
`main`: the signed release commit is published through its tag.

1. From a clean checkout of current `main`, generate the version change and push it
   to a `release/VERSION` branch of this repository (not a fork):

   ```sh
   git fetch origin main
   git switch -c release/2.0.5 origin/main
   python3 scripts/release/release_pr.py prepare --version 2.0.5
   git commit -am 'Release 2.0.5'
   git push origin release/2.0.5
   ```

   This sets `VersionPrefix` and removes the `dev` `VersionSuffix` in
   `ScyllaDB.Alternator.csproj`. Versions have no leading `v`, matching the NuGet
   version and Git tag. They must not be below the development version.
2. Open the pull request against `main`. Keep exactly one commit. **Release PR**
   (`release-pr.yml`) recomputes the change from the base revision and rejects any
   other difference. On that exact commit, without release credentials, it checks the
   unused tag and release blockers, runs the release helper tests, build, formatting,
   unit, cluster infrastructure and integration tests, and packs and installs the
   package.
3. After approval and a successful **Release PR validation** job, use **Squash and
   merge**. `main` requires signed commits, which GitHub's rebase merge does not
   create. If `main` advanced, update the branch and let validation run again first.
4. The merge starts **Release** (`release.yml`). Its `handoff` job checks the PR, the
   exact merged source and the successful validation of that PR head. The `build` job
   builds the packages from that source without credentials. The `release` job waits
   for approval of environment `release`, repeats the handoff checks on a fresh
   runner, signs, and publishes.
5. Reopen development with an ordinary pull request:

   ```sh
   git fetch origin main
   git switch -c reopen-development origin/main
   python3 scripts/release/release_pr.py prepare-next --version 2.0.6-dev
   git commit -am 'Start 2.0.6 development'
   ```

   The next release PR is refused until this has merged. After a prerelease such as
   `2.1.0-rc.1`, reopen `2.1.0-dev`.

If a merged release never started publishing, dispatch **Release** from `main` with
the PR number: `gh workflow run release.yml --ref main -f pr=123`. Do not use this
after a NuGet upload may have started; see the recovery steps below.

## Dry run

`Release dry run` (`release-dry-run.yml`) accepts only `release-version`: an
optional string such as `v1.1.0`, defaulting to an empty string. Empty selects the
next patch after the highest stable root Git tag; prerelease and nested tags do
not affect selection. This repository historically uses unprefixed NuGet tags;
selection recognizes both `2.0.5` and `v2.0.5`, while NuGet and prepared release
history retain the native unprefixed version. A repository without stable tags
uses the project's `VersionPrefix`. Existing versions fail before build.

It runs only from `main`, shares the `repository-release` concurrency group with the
`release` job, validates the dispatch SHA, and runs helper tests, build, formatting,
unit tests, cluster infrastructure tests, integration tests, packaging, and
installation checks. It uploads unsigned package previews and sanitized logs. It has no
release environment, signing secrets, NuGet token, OIDC permission, remote Git
updates, or package uploads. It records the selected version and preview result
in the Actions summary.

The former `dry-run`, `skip-tests`, `target-tag`, and `next-version` workflow
inputs are removed. Use `Release dry run` for preview; local Make overrides
remain available for advanced signed rehearsals. `Recover GitHub release` keeps
its native recovery inputs because it repairs notes for already published
packages without preparing or uploading another package. The release-note
classifier input is `pull_request`.


The public certificate in `publisher.asc` is safe to commit and is registered on
`scylladb-publisher`. Keep it available to consumers; it does not belong in secrets.

* Certification fingerprint: `1671E699F54C805D753B18E1E170B137B8BA59B2`
* Signing fingerprint: `D80C8C1E16883977B1A14D54885897037665FAA2`
* Identity: `ScyllaDB Publisher (scylladb/alternator-client-csharp) <publish.code@scylladb.com>`
* Expiration: `2028-10-19T15:45:41+00:00`

Protected `release` environment secrets `GPG_PRIVATE_KEY` (ASCII-armored protected
signing-subkey export) and `GPG_PASSPHRASE` (nonempty single-line passphrase, at most
1024 UTF-8 bytes) supply release signing.
Never upload the full primary private-key backup to CI. Packages and checksums use
the signing subkey, selected by its complete fingerprint with `!`. The primary key
certifies the signing subkey and remains offline.

Release Make targets and directly callable history commands enforce the local
operator policy before release work begins: the authenticated `gh` user must be
`scylladb-publisher` (use `gh auth switch` if needed). In Actions, the protected
`release` environment authorizes operators through its configured deployment
protection rules, including publication reruns. The separate unsigned workflow preview needs no deployment approval. Approved maintainers may differ from the publisher;
the actor's account does not select the signing key. The guard owns the local
operator check for Make entrypoints and directly callable guard commands.
The signer, NuGet publisher credentials, and release operator are separate identities.
A manually set `GITHUB_ACTIONS=true` does not establish deployment approval or grant
credentials.

Each signing stage runs in a scoped `signing.py exec` session. The session imports
only the protected signing subkey, checks that primary private material is absent,
and verifies a fresh-agent signing preflight against the pinned public certificate.
Subkey protection is checked again after first use to reject unprotected native exports.
The preflight agent is stopped before the wrapped command starts, so its cached
passphrase cannot authorize the command's first signature.
Anonymous pipes supply the key import and passphrase; neither credential is written
to a temporary file or included in command-line arguments. Git configuration applies
only to the command and its children. Temporary keyrings are removed on success, failure, or catchable cancellation,
without changing checkout configuration or writing state to `GITHUB_ENV`.
Scoped sessions remove private-key source assignments from Make's serialized
parent overrides so nested Make commands cannot restore those inputs. Nonsecret
command-line overrides retain their precedence, and Make execution flags remain.

For maintainer-driven release preparation:

```sh
export RELEASE_GPG_PRIVATE_KEY_FILE=/private/path/signing-private.asc
export RELEASE_GPG_PASSPHRASE_FILE=/private/path/passphrase.txt
export RELEASE_VERSION=X.Y.Z
make release-dry-run
```

`release-prepare` runs `release-build`, `release-history`, then `release-sign`.
Building first plans the version-only Git tree without changing the checkout. It performs the
existing build, formatting, unit-test, package, and installation checks; set
`RELEASE_SKIP_TESTS=true` to skip project tests while retaining build, formatting,
packaging, and installation checks. `RELEASE_VERSION` optionally overrides the NuGet
version and release tag. Build metadata in release
versions, conditional project versions, and competing `Version`/`PackageVersion`
properties are unsupported. Unsupported targets fail before building or importing keys.
Package tooling receives neither release credential values/file paths nor session
Git/GPG configuration, including credentials passed through Make overrides. Build
tools also receive no `NUGET_PUBLISH_TOKEN`; only the publishing step receives the
short-lived credential returned by NuGet trusted publishing.
Each release build removes old `.nupkg`, `.nupkg.asc`, `SHA256SUMS`, and
`SHA256SUMS.asc` outputs from `PACKAGE_OUTPUT_DIR` before creating new packages.
Other files in the output directory are preserved.

`release-history` creates a signed release commit and a signed annotated tag named
exactly after the release version (for example `2.0.6`). Trusted Git plumbing creates
these objects without
running project code or Git hooks. The original checkout and `HEAD` remain unchanged;
the prepared release commit is available at `refs/heads/release-prepared/VERSION`.
All signing still goes through the scoped signing helper and pinned subkey.

`release-history.json` records the original baseline, versioned source tree, commit
ID, and tag. Verification independently reconstructs the expected version-only
tree from the baseline, requires exactly one new commit with the expected
parent, verifies its signature and the annotated tag, and checks its target.
The manifest is signed alongside the packages. `release-history.bundle` retains
the Git objects and refs for independent inspection, including dry runs and historical
releases. The signed checksums cover the bundle, manifest, and complete package set.
The packages' source revision is the merged pull request's commit on `main`, whose
source equals the signed release commit; the manifest links their common parent to the
release commit without rebuilding after approval.

`release-sign` verifies prepared history, generates `SHA256SUMS`, then signs and
verifies the packages, manifest, and checksums in one batch.
Checksum entries use the C locale's ASCII filename order,
matching publication verification regardless of the caller's locale.
Existing signatures are verified without being overwritten.
`release-dry-run` prepares and signs outputs without uploading them. `release` also
pushes packages only through the protected Actions workflow using NuGet trusted
publishing. `NuGet/login` exchanges the job's GitHub OIDC identity for a short-lived
credential immediately before publication. No stored NuGet API-key secret is used.
Even a direct `release-push` verifies prepared history, the signed manifest,
every detached package signature, the checksum signature, bundle checksums, and
the exact complete package set and version before uploading anything.
NuGet receives the temporary credential through its required CLI option inside the
helper; Make never expands or prints its value. In Actions, validation, tests,
packaging, and installation checks finish before protected approval is requested.
The validation and build jobs have no release environment, signing secrets, publishing
token, or OIDC permission. Validation always runs the release helper tests of the exact
revision, without skipping project tests in Actions. The build job and the dry run preserve the current Makefile,
signing helper, log guard, and certificate outside the checkout before selecting the release source. Local `RELEASE_TARGET_TAG` controls remain available for historical rehearsal; a branch selects its tip and a tag selects its preceding commit. Existing tags remain untouched. Historical preparation and dry runs need
a new unused version; they must not replace the selected tag or another published
tag. New NuGet package publication is supported only from `main`;
the directly callable publisher also requires the validated `main` source.
Selected targets must retain the .NET 10 `ScyllaDB.Alternator` package project policy.
Always invoke the preserved Makefile with `make -f` after changing revisions; the
checkout helper no longer overwrites historical files or deletes local tags.
The build job checks out the merged commit and requires its source tree to equal the one
the handoff verified. The protected release job runs on a fresh runner. It checks out
release tools at the immutable workflow revision
(`github.sha`) and downloads only the exact package artifact by ID from
this workflow run. It starts from the parent of the merged commit and reconstructs
the release plan using tools preserved from the workflow revision. The release tree
must match the merged pull request. Package bytes are treated as data: this runner
never restores, builds, tests, installs, or executes project code. It creates
and verifies signed history, requires the tag to hold exactly the merged source, signs
the unchanged packages, rechecks release blockers,
then publishes. The separate `Release dry run` workflow never enters this signing job; it builds unsigned packages with read-only permissions and requires no release credentials or deployment approval.
Before importing signing credentials, and again before
requesting a NuGet token, the release job requires through GitHub's API that the
release tag does not exist. `main` may advance meanwhile without affecting the release.
Artifact names include the run attempt; release-only reruns reuse the build
output ID and pass through the protected environment again. Local preparation still builds
and signs on the same machine; its scopes prevent direct credential inheritance,
but do not protect against arbitrary same-user persistence.

After successful NuGet publication, the release job pushes only the signed tag, never
`main`. An existing remote tag is not replaced. Git pushes
disable hooks. Historical dry runs retain history in the artifact without publishing
packages or remote refs. Local preparation leaves refs local; `release-push-history` is a separate,
explicit operation. The workflow's Git token has write permission only in the
protected release job; validation remains read-only.

Complex pre-release checks can run before preparation or against signed outputs
after the session closes. Verification needs only the public certificate. Checks
that need to create additional signatures can use their own scoped invocation:

```sh
python3 scripts/release/signing.py exec make YOUR_CHECK_TARGET
```

The low-level signing helper does not impose release-account policy. Wrapped
commands have no overall time limit; each GPG operation has its own timeout and
reads the current passphrase, so long checks do not depend on an agent cache.
A failed command propagates its exit status and still cleans up the session.
Helper failures report a fixed operation label and exit status or error category,
without including command arguments, captured output, or exception payloads.
Do not change or replace existing release tags. A failed verification blocks publication.
Repeated preparation of an existing version fails before rebuilding; resume a
completed local preparation with verification/signing commands, or select a new version.

Consumers should obtain this public certificate from this repository at a reviewed
commit, check the certification fingerprint above through a trusted channel, and
verify release signatures. The Ubuntu keyserver can also serve the certificate:

```sh
gpg --keyserver hkps://keyserver.ubuntu.com --recv-keys 1671E699F54C805D753B18E1E170B137B8BA59B2
gpg --fingerprint 1671E699F54C805D753B18E1E170B137B8BA59B2
gpg --status-fd 1 --verify ARTIFACT.asc ARTIFACT
```

Require a successful GnuPG exit status, exactly one `GOODSIG` matching the signing
subkey's long key ID, and exactly one `VALIDSIG` with the complete signing and
primary fingerprints above. Reject bad, ambiguous, expired, revoked, or failed
signature statuses even when a matching `VALIDSIG` is also present. The helper
enforces these checks for package signatures, Git objects, and its signing preflight.
`git verify-tag --raw TAG` and `git verify-commit --raw COMMIT`
provide the equivalent check for Git objects. Keyserver presence alone establishes
neither trust nor the expected repository identity.

Rotate by preparing a new independent certificate, validating its protected subkey,
registering its public certificate on the publisher account, publishing the public
certificate, reviewing fingerprint/public-certificate updates together, and updating
the secret pair in a coordinated release pause. Keep old public certificates available
for historical releases. Never revoke the previous key merely to rotate it. If a key
is compromised, stop releases and use the offline revocation certificate; fix the
exposure before resuming. After partial publication, inspect the release log and
NuGet's package-version list to identify accepted versions. Verify the retained
packages and signatures before retrying. The existing
[`--skip-duplicate`](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-nuget-push#options)
push treats version conflicts as warnings and continues with other packages.
NuGet publication and Git publication cannot form one transaction. If NuGet succeeded
but the final Git push failed, preserve the retained signed package and history
artifacts, inspect both destinations, and reconcile the verified history before
starting a new release. Do not force a tag or assume
a rebuilt duplicate package is the originally published package.

If GitHub release-note creation fails after the package and signed history were
published, use the protected **Recover GitHub release notes** workflow with the
original release run ID and artifact attempt. It downloads the retained artifact
as data, verifies the signed manifest and the signed release commit and tag with
the pinned public certificate, and compares the exact tag object with GitHub.
Only a missing GitHub release is created; an existing published release is left
unchanged and drafts are rejected. Recovery does not build, sign, publish packages,
or push Git refs and needs no private signing credentials or NuGet token.
Missing, expired, tampered, or mismatched retained history blocks recovery.
See [the release-note procedure](../../.github/RELEASE_NOTES.md) for manual
pre-release classification verification and recovery operation.

## NuGet signatures

The workflow signs the exact `.nupkg` bytes and retains packages, `SHA256SUMS`, the
signed history manifest, Git bundle, and their signatures in the
`nuget-package-RUN_ATTEMPT` Actions artifact. OpenPGP
signatures are detached and are not embedded in NuGet's native signature format. Assembly strong-name signing remains
separate. Git release commits and tags use the same repository signing subkey.

These detached signatures verify the retained pre-publication package bytes.
[NuGet.org repository signing](https://devblogs.microsoft.com/dotnet/introducing-repository-signatures/)
changes the package bytes, so a package downloaded from nuget.org cannot be verified
with this detached signature. Download the matching package, checksums and signatures
from the Actions artifact while it remains available. Actions artifacts expire under
the repository's retention policy; this workflow provides no permanent package or
signature archive. On a `--skip-duplicate` rerun, the artifact may contain a rebuilt
package that NuGet did not publish because the version already existed. Its signature
authenticates those retained bytes, without proving they were published to NuGet.

## Sanitized release logs

`scripts/release/guard.py` captures build and publication stdout/stderr in bounded
memory (8 MiB per command), then redacts complete streams before printing or writing
`stdout.log` and `stderr.log`. It covers raw, multiline, JSON/XML, URL, and Base64
forms of supplied secrets, including signing input files. Raw output is never
spooled to disk. Overflow, incomplete streams, and sanitization failures emit fixed
diagnostics. Log write failures preserve the command status. The workflow uploads
only sanitized logs on success or failure. Set `RELEASE_LOG_DIR` locally to retain
logs elsewhere (default `/tmp/alternator-release-logs`).
Log directories and files are created with modes `0700` and `0600`. Existing log
paths must be owned by the current user and private; symlinks, hard-linked files,
and shared or foreign-owned parent directories are rejected (root-owned sticky
parents such as `/tmp` are allowed). Already-private logs retain append behavior.
For an older shared log directory, choose a new private `RELEASE_LOG_DIR`; rejected
paths emit the fixed log-write diagnostic without changing the child command status.

Release controls reject shell syntax, credential-bearing source URLs, and debug
verbosity before launching the build. The guard is a credential/log safety boundary,
not a sandbox for untrusted project files. Cancellation stops owned process groups;
uncatchable kills or machine failure still require runner/workspace cleanup.

## Deployment environment rollout

The GitHub [`release` environment](https://github.com/scylladb/alternator-client-csharp/settings/environments)
controls deployment approval, reviewer selection, self-review, administrator bypass,
and allowed launch refs through repository settings. Release tooling uses those
settings without imposing a specific reviewer or protection-rule configuration.
The release and recovery jobs declare this environment. Release approval follows
the credential-free build and covers signing and NuGet publication on a separate runner.
YAML alone does not configure these protections or provision secrets. The release
workflow and source checks continue to require `main` for new package publication.

Validate the protected signing-subkey export and nonempty single-line passphrase,
then upload `GPG_PRIVATE_KEY` and `GPG_PASSPHRASE` to that environment
through stdin or a secret-management API. Do not place values in shell command
arguments or logs. Test the credential-free `Release dry run` workflow from `main`; separately validate protected publication, including
initial dispatch and rerun by approved maintainers who differ from `scylladb-publisher`,
then remove repository-level copies of the signing secrets after the environment-aware
workflow is active.
The environment contains `GPG_PRIVATE_KEY` and `GPG_PASSPHRASE`, uploaded through
stdin from the validated repository-specific signing-subkey export and passphrase.
Protected publication validation and repository-secret retirement remain rollout steps.
Configure a NuGet.org trusted publishing policy for owner `scylladb`, repository
`alternator-client-csharp`, workflow file `release.yml`, and environment `release`,
scoped to `ScyllaDB.Alternator`, under the NuGet.org account `scylladb.publish.code`.
The workflow sets this public account name directly; no username variable is needed.
The job requests `id-token: write`; the pinned `NuGet/login` action runs only on
publishing runs, after package verification and the release-blocker recheck. Its
masked output is passed as `NUGET_PUBLISH_TOKEN` only to `release-push`, then scrubbed
from package tooling. A missing token fails closed; stored API keys are not a fallback.
Dry runs skip token exchange and upload. Local signing/dry runs remain supported;
local NuGet publication is disabled.

See [NuGet trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)
for policy registration and the short-lived credential exchange.

## Verification coverage

`make test-release-signing` runs disposable-key/Git and real Make tests with a .NET
substitute, plus guard subprocess tests. It covers independent Actions operator
and signer identities on initial runs and reruns, local publisher authorization,
validation/approval wiring,
separate-workspace signing of unchanged package data with trusted tools,
unsigned/tampered/incompletely listed publication inputs, pinned signer and revocation
and expiry checks, matching `GOODSIG`/`VALIDSIG` records, post-use protection checks,
cleanup failures, cancellation, and sanitized output. Source checks use temporary Git
repositories and a bare remote, substituting GitHub's ref API to cover published
tags, advanced branches, historical tags, and dispatch-SHA consistency.
The `Release signing` PR CI workflow includes both signing and guard tests.
Signed-history tests verify the release commit and the tag, reject unsigned
commits, extra commits and lightweight tags, and exercise the actual tag push against
temporary bare remotes from a detached checkout without an upstream. They cover advanced
remote branches, existing remote tags, and disabled Git hooks. Release PR tests
exercise version changes, merged-source checks, and stale or unvalidated pull requests.

A full C# rehearsal uses the real .NET SDK to pack and install the package and then
signs/verifies its bytes and prepared history with disposable keys via
`make release-dry-run`. An approved protected-environment
workflow run remains a separate rollout check.
