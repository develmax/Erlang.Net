# Release engineering

## Build without publishing

Use a clean disposable checkout on Windows x64 with PowerShell 7, .NET SDKs 10.0.400 and 11.0.100, Visual Studio 2026 and the .NET Framework 4.8 targeting pack. Set VS_ROOT to the Visual Studio installation directory if it is outside the default Community path. Run from the repository root.

```powershell
$env:DOTNET_DefaultStackSize = '2000000'
$env:DOTNET_PROCESSOR_COUNT = '4'
# Stage the .NET 11 feed in a separate checkout, as in the solution-net11 job.
# Copy artifacts/feed-net11 from that checkout into this .NET 10 checkout.
dotnet run --project tools/Build/Erlang.Delivery -- test
dotnet run --project tools/Build/Erlang.Delivery -- build v1.2.3
dotnet run --project tools/Build/Erlang.Delivery -- verify v1.2.3 artifacts/delivery Erlang.Net.Compiler
```

For the .NET 11 checkout, use the SDK selection and environment below before running the same tool. Run this in its own PowerShell session.

```powershell
'{"sdk":{"version":"11.0.100","rollForward":"disable"}}' | Set-Content global.json
$env:BeforeTargetFrameworkInferenceTargets = Join-Path $PWD build/Net11.targets
$env:ErlangBuildNet11 = 'true'
$env:AnalysisLevel = '10.0'
dotnet run --project tools/Build/Erlang.Delivery -- pack11 v1.2.3
```

The release combines the two SDK outputs before computing checksums. It checks the framework assets and runs Orders with both backends on each target. The default project target remains net10.0. To create an application targeting .NET 11, run `dotnet new erlang-console --Framework net11.0` or set `<TargetFramework>net11.0</TargetFramework>` in the project. The editor language server targets .NET 10 with major runtime roll-forward for .NET 11 installations.

The tag argument is a local input. These commands do not create a Git tag. Use three decimal components from 0 through 65534 with no leading zeros. This range works for assembly and editor versions. Development defaults stay at 0.1.0. During a build, the C# tool temporarily stamps SDK dependencies, template references, OTP build tooling and both editor manifests. It restores their original bytes on exit. Avoid concurrent builds in that checkout. Use a new checkout after interruption.

## Inspect the output

The Windows distribution directory is artifacts/delivery. The nuget folder contains packages and available symbols. packages.json records dependencies. The feed ZIP includes the whole folder. Two independently installable VSIX files carry the same version. SHA256SUMS covers the individual files and archives. CI also produces **release-assets**. Download that artifact for a preview of the GitHub Release. From the directory containing all its files use Git Bash or Linux to verify the checksums.

```bash
sha256sum -c SHA256SUMS
```

The C# tool verifies exact package and symbol sets and writes publish-order.txt with dependencies first. The build checks versions, internal dependencies, server DLLs and templates. A clean package cache restores Orders and Pricing from this feed only. CLR and BEAM must both print 42. The separate Documentation examples workflow runs the six interop sketches on pull requests only. Tag and manual delivery runs retain the package checks and skip the sketches. The local build command above still runs them by default. These checks complement the repository's existing validation and OTP comparisons. Review the other required checks on the chosen commit before tagging.

## Standalone compilers

Each platform builds two self-contained executables (.NET 10 and .NET 11), each with its own runtime, native dependencies and notices. The .NET 10 archive keeps its existing name. The .NET 11 archive adds `-net11.0` before the platform suffix. Download the archive for your machine and extract the whole directory. No installed .NET SDK is required to run the compiler. The files are unsigned. macOS notarization and platform installers are outside this build.

| OS | Archive suffix | Entry point |
| --- | --- | --- |
| Windows x64 | win-x64.zip | Erlang.Tool.exe |
| Linux x64 (glibc) | linux-x64.tar.gz | Erlang.Tool |
| macOS Apple Silicon | osx-arm64.tar.gz | Erlang.Tool |
| macOS Intel | osx-x64.tar.gz | Erlang.Tool |

For example, extract Erlang.Net.Tool-1.2.3-linux-x64.tar.gz with tar -xzf into an empty directory. From that directory run the following commands. On Windows use .\Erlang.Tool.exe instead.

```bash
printf '%s\n' '-module(answer).' '-export([value/0]).' 'value() -> 42.' > answer.erl
./Erlang.Tool compile-beam answer.erl answer.beam
./Erlang.Tool compile answer.erl answer.g.cs
```

The generated C# still needs a C# build environment. To reproduce a native package on its target OS from a separate clean checkout with the SDK and native build tools installed, run `dotnet run --project tools/Build/Erlang.Delivery -- standalone v1.2.3 linux-x64` with the appropriate RID. The command extracts the archive and exercises both compiler paths. Run the standalone command once per SDK using the same environment as the corresponding build. CI merges all eight archives under artifacts/standalone and downloads the original distribution under artifacts/delivery before running `dotnet run --project tools/Build/Erlang.Delivery -- collect v1.2.3`.

## Configure once

1. Merge the reviewed workflow to main. In [Actions settings](https://github.com/develmax/Erlang.Net/settings/actions) allow GitHub-owned actions and NuGet/login. Keep the default token read-only. Only GitHub Releases requests contents write. Only GitHub Packages requests packages write. The three external publishers request id-token write.
2. In [Environments](https://github.com/develmax/Erlang.Net/settings/environments) create **release**, select **Selected branches and tags**, and add only a **Tag** rule for `v*`. Leave reviewers and wait timers disabled for unattended releases. Use [rulesets](https://github.com/develmax/Erlang.Net/settings/rules) to restrict creation, modification and deletion of version tags to release maintainers. The workflow also checks ancestry against main.
3. Create or select the publisher in [Marketplace management](https://marketplace.visualstudio.com/manage). In [repository variables](https://github.com/develmax/Erlang.Net/settings/variables/actions) set **MARKETPLACE_PUBLISHER** to its exact ID. Use letters, numbers, underscores or hyphens. This must be a repository variable because both VSIX files are built before the release environment is entered. Development builds default to erlang-net. Publishing requires an explicit value. Check the two listings erlang-net (VS Code) and ErlangNet (Visual Studio) before tagging.
4. Sign in to [NuGet.org](https://www.nuget.org/), open the account menu and select Trusted Publishing. Add a GitHub policy. Under the Marketplace publisher, open Trusted Publishing and create another policy. Use the same values below for both. For NuGet use your individual account with permission to publish the packages. Set **NUGET_USER** in GitHub repository variables to your NuGet profile name. Never store tokens in variables.
5. Check ownership of every ID in publish-order.txt. The current catalog expects 52 packages and 50 matching symbol archives. Hybrid and Templates are the two content-only exceptions. Verify any required organization ownership or reserved prefixes with NuGet before a first release.
6. Run Actions → Build and release Erlang.Net → Run workflow on main with **check**. Inspect the summary, distribution artifact, publish-order.txt and marketplace.json. Verify the version metadata, publisher and installation of both editor packages. A dry run neither authenticates nor reserves package IDs.

| Policy field | Exact value |
| --- | --- |
| Owner | develmax |
| Repository | Erlang.Net |
| Workflow filename | delivery.yml |
| Environment | release |

The NuGet job exchanges the GitHub identity using [NuGet/login](https://github.com/NuGet/login). VS Code uses Node 22 and [vsce 4.1.0 with OIDC](https://code.visualstudio.com/api/working-with-extensions/publishing-extension). Visual Studio builds need the extensibility workload. Uploads pin the signed Microsoft.VSSDK.BuildTools 18.12.1606 package because [18.13.1091 rejects valid sessions](https://github.com/madskristensen/publish-marketplace/issues/4). The pinned tool is [VsixPublisher](https://learn.microsoft.com/visualstudio/extensibility/visualstudio-extensibility/ship/publish-via-command-line). The Visual Studio job exchanges the GitHub identity at the versioned Marketplace token endpoint used by [vsce 4.1.0](https://github.com/microsoft/vscode-vsce/blob/v4.1.0/src/oidc.ts). It passes the masked short-lived credential directly to VsixPublisher for that invocation. Check the activation window shown by each service when creating a new policy.

### Optional fallback

Use secrets in the **release** environment only. For NuGet, leave NUGET_USER unset and configure NUGET_API_KEY scoped to the intended packages with permission for new packages and versions. For Marketplace, create an Azure DevOps PAT for All accessible organizations with Marketplace (Manage). Set VSCE_PAT for Code or VS_MARKETPLACE_PAT for Visual Studio. Each editor uses its token when present. Revoke or rotate tokens before expiry. Remove the respective token when switching back to OIDC.

## Publish a full release

On a reviewed main commit with successful checks, creating and pushing a version tag triggers the distribution build and all five destinations in parallel after a common verification job. For example, use the following commands only when ready to publish.

```bash
git tag v1.2.3
git push origin v1.2.3
```

## Select a destination

Open Actions → Build and release Erlang.Net → Run workflow. For publication select the **tag**, then choose a component. Each run rebuilds and verifies the distribution before publication.

| Component | Operation |
| --- | --- |
| check | Dry run on a branch or tag. Branch builds use synthetic version 0.1.1 to expose stale defaults. |
| nuget | Push to NuGet.org with symbols or enter one exact package ID, such as Erlang.Net.Compiler. |
| packages | Mirror the same nupkg files to GitHub Packages. Optionally select an exact ID. |
| vscode | Publish the prebuilt VS Code VSIX. |
| visualstudio | Publish the Visual Studio VSIX using the marketplace manifest. |
| github | Create a GitHub Release for an existing tag with both extensions, standalone compilers, separate NuGet and Symbols ZIPs, a complete ZIP, SHA256SUMS, inventory and generated notes. |
| all | Start all five independent jobs. No publisher rebuilds a binary. |

For a single package ensure its exact dependencies already exist in the target feed. The publisher does not recursively push dependencies. Supervisor functionality follows the owning OTP packages, with no separate invented NuGet product.

## GitHub Packages mirror

The feed is https://nuget.pkg.github.com/develmax/index.json. Actions authenticates with the job token. Check the first package's repository linkage, visibility and Actions access after initial publication. For an existing package, grant this repository write access in the package settings if needed. Client restores require GitHub Packages credentials with read access. Symbols remain on NuGet.org and in the release archives.

The complete Erlang.Net-VERSION.zip contains the individual release assets and an internal checksum list. The external SHA256SUMS also covers that complete ZIP. The collection job extracts both package archives and compares them byte-for-byte against the original feed.

## Recover from a partial release

Publishing across registries is not atomic. Record which destinations succeeded. Prefer re-running only the failed publisher job while its artifacts are retained to reuse the original bytes. A new dispatch rebuilds the distribution. Inspect the failing log and retry the missing component against the same tag if only credentials or service availability changed. NuGet skips duplicates. Verify symbols separately if the original push stopped between uploads. Do not replace published binaries or move a tag. For changed code or metadata increment the version and rerun all checks.

## Documentation hosting

Enable Pages with GitHub Actions as its source. Enable Wiki and initialize it once with a Home page if the wiki repository is empty. The documentation workflow builds a preview on pull requests and deploys on main. The Wiki job replaces generated chapters including Home and preserves unrelated pages. Run the handbook workflow from main after enabling either destination.

### Visual Studio recovery from a GitHub release

Push a fresh lightweight tag such as `vX.Y.Z-vsretry.1` on the reviewed recovery workflow commit. Only the Visual Studio publisher runs. The original lightweight version tag must be on main. The job downloads the published VSIX and listing manifest, checks both against SHA256SUMS and reads the overview from the original commit. It rejects mismatched identities and versions. Check the existing listing before each retry. Use a new attempt number only for workflow changes. For credential changes rerun the failed job. Keep both the original release and its tag intact.

Visual Studio packages must include the VSSDK installer manifest, catalog and expanded templates. Keep the VSIX author set to the Marketplace display name `Erlang.Net`. The publishing manifest uses the publisher ID `erlang-net`. Recovery requires a valid, unpublished VSIX. Version 0.1.1 was a one-time exception. Its GitHub asset predates the packaging fix. Use [Marketplace](https://marketplace.visualstudio.com/items?itemName=erlang-net.ErlangNet) for installation.
