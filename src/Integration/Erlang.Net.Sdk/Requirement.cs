using System.Text.Json;
using Erlang;
using Erlang.Compiler;
using static ApplicationTerms;

internal sealed record Requirement(
    string Name,
    string Version,
    bool External,
    bool Optional
);
