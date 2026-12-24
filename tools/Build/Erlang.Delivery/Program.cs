if (args is ["test"])
{
    DeliveryTests.Run();
}
else if (args is ["build", _] or ["build", _, "--separate-examples"])
{
    Distribution.Build(ReleasePlan.VersionOf(args[1]), args.Length == 2);
}
else if (args is ["pack11", _])
{
    string version = ReleasePlan.VersionOf(args[1]);
    Distribution.Stamp(
        version,
        () =>
    {
        string[] flags = ["-m:1", "-p:Version=" + version, "-p:PackageVersion=" + version, "-p:AnalysisLevel=10.0"];
        Distribution.Run(["dotnet", "build", "Erlang.Net.slnx", "-c", "Release", .. flags]);
        Distribution.Run(["dotnet", "msbuild", "tools/Build/PackErlang.proj", "-p:PackageOutputPath=" + Path.GetFullPath("artifacts/feed-net11"), .. flags]);
    }
    );
}
else if (args is ["standalone", _, _])
{
    ReleaseArchives.Standalone(ReleasePlan.VersionOf(args[1]), args[2]);
}
else if (args is ["collect", _])
{
    ReleaseArchives.Collect(ReleasePlan.VersionOf(args[1]));
}
else if (args is ["verify", _, _] or ["verify", _, _, _])
{
    var version = ReleasePlan.VersionOf(args[1]);
    var files = ReleasePlan.Verify(args[2], version);
    foreach (string name in ReleasePlan.Select(files, args.ElementAtOrDefault(3)))
        Console.WriteLine(name);
}
else
{
    throw new ArgumentException(DeliveryErrors.Usage);
}
