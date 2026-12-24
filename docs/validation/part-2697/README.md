# Part 2697 — Integrating the two editor branches

- Compared the ten non-workflow editor changes in release/editors-012 at e2982a88 with PR 170 at e8480fde. Contents match. Keep the full PR delivery workflow and leave version-specific publishing in the tagged history.
- Reproduced a stale pending source plan in the Windows worktree. Recomputed TextLF byte counts and hashes for the VS Code package manifest and Visual Studio debug package. Updated the dependent plan's input records for the pending plan and workflow and propagated both workflow pins.
- Ran the passive Python source consistency step from .github/workflows/validate.yml with py -B and a fresh report path. All 13 checks passed. This step does not execute native code or establish runtime compatibility.
- Built tools/Build/Erlang.Handbook with the installed .NET 10.0.404 SDK from the parent directory and ran the resulting DLL in the worktree. Seven chapters rendered, including VisualStudio.html. CI uses the repository SDK pin.
- [Editor publication](https://github.com/develmax/Erlang.Net/actions/runs/51595070130) succeeded separately. The regular PR workflow must still validate all packages and platforms.
