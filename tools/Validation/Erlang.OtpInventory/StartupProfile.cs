internal sealed record StartupProfile(
    string Name,
    bool LocalFileServer,
    StartupProfile.Choice[] Modules,
    Dictionary<string, string[]> MissingDependencies,
    StrictStartup Strict
)
{
    internal sealed record Choice(
        string Module,
        string[] Requires,
        string[] Exports,
        string[] Assemblies,
        string[] Native
    );
}
