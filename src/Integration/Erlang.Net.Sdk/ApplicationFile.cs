using System.Text.Json;
using Erlang;
using Erlang.Compiler;
using static ApplicationTerms;

internal sealed record ApplicationFile(
    string Path,
    string RelativePath,
    string Scope,
    string Package = ""
);
