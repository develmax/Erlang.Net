# Delivery checkpoint · 2026-12-23

Base commit aa5ddd7b4d3da069d5cc57770ebc295b58241566 includes PR #165. Compared the six archive sketches and routing_policy.erl against examples/Interop before editing. The archive proposed typed handles. The examples use supported terms and ProcessRuntime.

[Initial Windows run](https://github.com/develmax/Erlang.Net/actions/runs/51428683734) on 69e8984557063c46f522c11b06fea4808355b594 passed the editor discovery and Python test step. The latter covers version boundaries, restoration on exception, missing packages and inconsistent VSIX metadata. This snapshot does not certify the remaining build or the final head.

Reproduce with Python 3.13 and the [release prerequisites](../../handbook/Releases.md).

```powershell
python tools/Build/test_delivery.py
python tools/Build/delivery.py v0.1.1
python -m pip install Markdown==3.8.2
python tools/Build/handbook.py
```

The release script invokes the interop runner and checks the local feed with both engines. Verify the latest [PR checks](https://github.com/develmax/Erlang.Net/pull/166/checks) before release. No registry, editor marketplace, Wiki or Pages publication was performed at this checkpoint. No change to runtime registrations or previous OTP readiness evidence.
