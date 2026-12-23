# Release engineering

## Build without publishing

Use a clean disposable checkout on Windows x64 with Python 3.13, PowerShell 7, .NET SDK 10.0.400, Visual Studio 2026 and the .NET Framework 4.8 targeting pack. Set VS_ROOT to the Visual Studio installation directory if it is outside the default Community path. Run from the repository root.

```powershell
$env:DOTNET_DefaultStackSize = '2000000'
$env:DOTNET_PROCESSOR_COUNT = '4'
python tools/Build/test_delivery.py
python tools/Build/delivery.py v1.2.3
```

The tag argument is a local input. These commands do not create a Git tag. Use three decimal components from 0 through 65534 with no leading zeros. This range works for assembly and editor versions. Development defaults stay at 0.1.0. During a build, the script temporarily stamps SDK dependencies, template references, OTP build tooling and both editor manifests. It restores their original bytes on exit. Avoid concurrent builds in that checkout. Use a new checkout after interruption.

## Inspect the output

The distribution directory is artifacts/delivery. The nuget folder contains packages and available symbols. packages.json records dependencies. The feed ZIP includes the whole folder. Two independently installable VSIX files carry the same version. SHA256SUMS covers the individual files and archives. To verify the release asset subset in Git Bash, run the following in a directory containing all release assets.

```bash
grep -v '  nuget/' SHA256SUMS | sha256sum -c -
```

The build checks versions, internal dependencies, server DLLs and templates. A clean package cache restores Orders and Pricing from this feed only. CLR and BEAM must both print 42. The interop runner also checks the six archived sketches. These checks complement the repository's existing validation and OTP comparisons. Review the other required checks on the chosen commit before tagging.

## Configure once

1. Protect version tags and configure a GitHub environment named **release**. Restrict deployments to trusted version tags. Configure reviewers if release approval is required.
2. Set **NUGET_API_KEY** for the owned package IDs, **VSCE_PAT** for the VS Code publisher and **VS_MARKETPLACE_PAT** for Visual Studio. Keep keys in that environment. GitHub Release creation uses the job token.
3. Verify ownership of each ID in packages.json. The SDK and hybrid packages use distinct IDs. Do not assume ownership of an existing Erlang.Net listing.
4. Confirm the VS Code publisher erlang-net and Visual Studio publisher Erlang.Net with internal name ErlangNet before first publication. Adjust both the VSIX identity and tools/Build/marketplace.json to match the actual listings. The Visual Studio runner needs VsixPublisher.exe from the extensibility workload.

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
