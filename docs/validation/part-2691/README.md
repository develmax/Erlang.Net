# Dual-target delivery checkpoint

Windows, SDK 10.0.404. Ran in an isolated staging copy of the delivery sources.

```text
dotnet run --project tools/Build/Erlang.Delivery -- test
PASS release versions, restoration, dependency order, selection, integrity and VSIX
```

Exit code 0. This includes synthetic package merge checks. It does not prove the full release feed builds. The SDK 11 [example failure](https://github.com/develmax/Erlang.Net/actions/runs/51539332875/job/159284175793) selected SDK 10.0.405 from examples/Interop. The fix replaces the nested pin only on the SDK 11 runner. See [PR checks](https://github.com/develmax/Erlang.Net/pull/168/checks) for subsequent results.
