# Release engineering

## Build without publishing

Use a clean disposable checkout on Windows x64 with PowerShell 7, .NET SDK 10.0.400, Visual Studio 2026 and the .NET Framework 4.8 targeting pack. Set VS_ROOT to the Visual Studio installation directory if it is outside the default Community path. Run from the repository root.

```powershell
$env:DOTNET_DefaultStackSize = '2000000'
$env:DOTNET_PROCESSOR_COUNT = '4'
dotnet run --project tools/Build/Erlang.Delivery -- test
dotnet run --project tools/Build/Erlang.Delivery -- build v1.2.3
dotnet run --project tools/Build/Erlang.Delivery -- verify v1.2.3 artifacts/delivery Erlang.Net.Compiler
```

The tag argument is a local input. These commands do not create a Git tag. Use three decimal components from 0 through 65534 with no leading zeros. This range works for assembly and editor versions. Development defaults stay at 0.1.0. During a build, the C# tool temporarily stamps SDK dependencies, template references, OTP build tooling and both editor manifests. It restores their original bytes on exit. Avoid concurrent builds in that checkout. Use a new checkout after interruption.

## Inspect the output

The distribution directory is artifacts/delivery. The nuget folder contains packages and available symbols. packages.json records dependencies. The feed ZIP includes the whole folder. Two independently installable VSIX files carry the same version. SHA256SUMS covers the individual files and archives. To verify the release asset subset in Git Bash, run the following in a directory containing all release assets.

```bash
grep -v '  nuget/' SHA256SUMS | sha256sum -c -
```

The C# tool verifies exact package and symbol sets and writes publish-order.txt with dependencies first. The build checks versions, internal dependencies, server DLLs and templates. A clean package cache restores Orders and Pricing from this feed only. CLR and BEAM must both print 42. The interop runner also checks the six archived sketches. These checks complement the repository's existing validation and OTP comparisons. Review the other required checks on the chosen commit before tagging.

## Configure once

1. Merge the reviewed workflow to main. In [Actions settings](https://github.com/develmax/Erlang.Net/settings/actions) allow GitHub-owned actions and NuGet/login. Keep the default token read-only. The publish job requests contents write for GitHub Releases and id-token write for the short-lived registry credentials.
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

The NuGet job exchanges the GitHub identity using [NuGet/login](https://github.com/NuGet/login). VS Code uses Node 22 and [vsce with OIDC](https://code.visualstudio.com/api/working-with-extensions/publishing-extension). Visual Studio needs the extensibility workload and [VsixPublisher with OIDC](https://learn.microsoft.com/visualstudio/extensibility/visualstudio-extensibility/ship/publish-via-command-line). Check the activation window shown by each service when creating a new policy.

### Optional fallback

Use secrets in the **release** environment only. For NuGet, leave NUGET_USER unset and configure NUGET_API_KEY scoped to the intended packages with permission for new packages and versions. For Marketplace, create an Azure DevOps PAT for All accessible organizations with Marketplace (Manage). Set VSCE_PAT for Code or VS_MARKETPLACE_PAT for Visual Studio. Each editor uses its token when present. Revoke or rotate tokens before expiry. Remove the respective token when switching back to OIDC.

## Publish a full release

On a reviewed main commit with successful checks, creating and pushing a version tag triggers the distribution build and all four destinations. For example, use the following commands only when ready to publish.

```bash
git tag v1.2.3
git push origin v1.2.3
```

## Select a destination

Open Actions → Build and release Erlang.Net → Run workflow. For publication select the **tag**, then choose a component. Each run rebuilds and verifies the distribution before publication.

| Component | Operation |
| --- | --- |
| check | Dry run on a branch or tag. Branch builds use synthetic version 0.1.1 to expose stale defaults. |
| nuget | Push the complete feed or enter one exact package ID, such as Erlang.Net.Compiler. |
| vscode | Publish the prebuilt VS Code VSIX. |
| visualstudio | Publish the Visual Studio VSIX using the marketplace manifest. |
| github | Create a GitHub Release for an existing tag with both extensions, the feed ZIP, checksums and inventory. |
| all | Run all destinations in order. |

For a single package ensure its exact dependencies already exist in the target feed. The publisher does not recursively push dependencies. Supervisor functionality follows the owning OTP packages, with no separate invented NuGet product.

## Recover from a partial release

Publishing across registries is not atomic. Record which destinations succeeded. Inspect the failing log and retry the missing component against the same tag if only credentials or service availability changed. NuGet skips duplicates. Verify symbols separately if the original push stopped between uploads. Do not replace published binaries or move a tag. For changed code or metadata increment the version and rerun all checks.

## Documentation hosting

Enable Pages with GitHub Actions as its source. Enable Wiki and initialize it once with a Home page if the wiki repository is empty. The documentation workflow builds a preview on pull requests and deploys on main. The Wiki job replaces generated chapters including Home and preserves unrelated pages. Run the handbook workflow from main after enabling either destination.
