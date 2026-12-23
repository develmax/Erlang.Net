using System.Text.Json;
using Erlang;
using Erlang.Compiler;
using static ApplicationTerms;

internal sealed record ApplicationIndex(
    string Name,
    string Version,
    string[] Modules,
    string[] Files,
    Requirement[] Dependencies
)
{
    public string DirectoryName => "lib/" + Name + "-" + Version;
}
