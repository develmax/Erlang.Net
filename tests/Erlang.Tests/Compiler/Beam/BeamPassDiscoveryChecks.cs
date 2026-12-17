using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamPassDiscoveryChecks
{
    internal const string TestName = "compiler/beam/generator-follows-apply-and-make-fun-exports";
    private const string WrongClosure = "Unexpected set of reachable pass functions.";

    internal static Task Run()
    {
        const string target = """
            -module(renamed_target).
            -export([value/1, value/2, other/1]).
            value(X) -> helper(X).
            value(X,Y) -> {X,Y}.
            other(X) -> X.
            helper(X) -> {ok,X}.
            private(X) -> ignored.
            """;
        const string caller = """
            -module(dynamic_caller).
            -export([known/1, one/2, closed/0, open/2, missing/0]).
            known(X) -> apply(renamed_target,value,[X]).
            one(F,X) -> erlang:apply(renamed_target,F,[X|[]]).
            closed() -> erlang:make_fun(renamed_target,value,2).
            open(F,Args) -> apply(renamed_target,F,Args).
            missing() -> apply(renamed_target,private,[42]).
            """;
        var inputs = new[] { new Parser(target).ParseModule(), new Parser(caller).ParseModule() };

        void Check(string function, int arity, params (string Name, int Arity)[] expected)
        {
            var entry = ("dynamic_caller", function, arity);
            var found = new PassClosure(inputs).Trace(entry);
            found.Remove(entry);
            if (!found.SetEquals(expected.Select(item => ("renamed_target", item.Name, item.Arity))))
            {
                throw new InvalidOperationException($"{WrongClosure} {function}/{arity} -> {string.Join(", ", found)}");
            }
        }

        Check(
            "known",
            1,
            ("value", 1),
            ("helper", 1)
        );
        Check(
            "one",
            2,
            ("value", 1),
            ("helper", 1),
            ("other", 1)
        );
        Check("closed", 0, ("value", 2));
        Check(
            "open",
            2,
            ("value", 1),
            ("helper", 1),
            ("value", 2),
            ("other", 1)
        );
        Check("missing", 0);

        return Task.CompletedTask;
    }
}
