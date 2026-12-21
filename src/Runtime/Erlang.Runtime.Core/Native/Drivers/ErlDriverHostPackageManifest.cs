namespace Erlang;

internal sealed record ErlDriverHostPackageManifest(
    int Protocol,
    string EntryPoint,
    ErlDriverHostPackageFile[] Files
);
