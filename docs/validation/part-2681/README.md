# Windows packaging and cache lifetime

[Windows run 51428683734](https://github.com/develmax/Erlang.Net/actions/runs/51428683734) built 52 nupkg files and 50 symbol packages at 0.1.1. Both VSIX files passed structural checks. The Visual Studio compiler emitted CS1701 for Microsoft.VisualStudio.Threading. The isolated Orders application published and both value assertions returned before cleanup failed with WinError 5 on Erlang.Build.Tasks.dll. Interop and artifact upload were not reached.

[Handbook run 51429590667](https://github.com/develmax/Erlang.Net/actions/runs/51429590667) produced github-pages and wiki artifacts. Deployment was skipped on the pull request.

Use a fresh checkout and run `python tools/Build/delivery.py v0.1.1` to validate the cache change. The consumer cache is a sibling of the distribution folder and stays outside uploads. Check both PASS lines, the sketch runs and the final artifact upload.
