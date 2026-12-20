# Publishing Masrah

The [package manifest](../tools/package-ids.txt) lists the packages sharing the version in `Directory.Build.props`. Normal pushes to `main`, pull requests and manual CI runs only build, test and pack. Pushing a matching `v*` tag is the release trigger.

## One-time NuGet.org setup

Sign in as the NuGet user that will publish the packages. Open **Trusted Publishing** from the profile menu and add a **GitHub Actions** policy:

| Field | Value |
| --- | --- |
| Policy name | `Masrah` (descriptive only) |
| Package owner | `MoaidHathot` |
| Repository owner | `MoaidHathot` |
| Repository | `Masrah` |
| Workflow file | `release.yml` (filename only) |
| Environment | `nuget.org` |
| Scope | Push new packages **and** package versions |
| Package glob | `Masrah*` |

Before the first release of a new ID check ownership, available names and the Trusted Publishing policy. If NuGet offers a temporary activation window, make the first release during that window or reactivate the policy before releasing. Keep the archive count and both explicit allowlists in `release.yml` in sync with `tools/package-ids.txt`. See [NuGet's Trusted Publishing guide](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing).

## GitHub configuration

The publish job declares `environment: nuget.org`. To require manual approval, configure that environment's reviewers in GitHub before pushing a release tag. The workflow defaults to the public NuGet profile name `MoaidHathot`; a repository or environment **variable** `NUGET_USER` overrides it when the publishing account differs. Use the individual profile name, not an email. No stored NuGet key is needed.

## Cutting a release

1. Set the complete version, including any prerelease suffix, in `Directory.Build.props`. Review the changelog and usage examples.
2. Merge the reviewed commit into `main`; check that CI passes. From that commit, verify the version, build and test the packages locally:

   ```powershell
    ./tools/release-version.ps1 -Tag v0.5.0-alpha.1
   ./tools/pack.ps1
   ./tools/smoke-test.ps1
   ```

3. When ready to publish, tag that commit and push only the tag:

   ```sh
    git tag -a v0.5.0-alpha.1 -m "Masrah 0.5.0-alpha.1"
    git push origin v0.5.0-alpha.1
   ```

4. Watch **Actions → Release**. The workflow checks the originating repository's immutable ID, tag, declared version and `main` ancestry. It calls CI, which packs once, runs the suite and terminal checks, and installs the exact archives on Windows, Ubuntu and macOS. Only the isolated publish job can request an OIDC identity. It downloads that artifact, validates the expected filenames, runs `NuGet/login` and immediately uses the short-lived key to push the packages, core first. No rebuild or checkout is performed by that job.
5. A separate read-only job waits for NuGet indexing and compares each public archive to the tested artifact, excluding NuGet's repository signature. A final job creates the GitHub release, marking suffixed versions as prereleases.

If indexing is slow, retry the failed confirmation job or run `./tools/verify-published.ps1 -Version 0.5.0-alpha.1` against the downloaded CI archives in `artifacts/packages`. Push retries skip duplicates, but a mismatch in published files fails confirmation. For a corrected package, use a new version and tag. If login or publishing fails, check the repository, filename, environment, username, scope and policy activation on NuGet.org.
