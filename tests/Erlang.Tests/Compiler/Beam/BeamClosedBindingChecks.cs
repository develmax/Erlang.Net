using System.Text;
using Erlang.Compiler;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamClosedBindingChecks
{
    internal const string TestName = "compiler/beam/closed-literal-bindings-cross-calls-as-literals";
    private const string Module = "beam_closed_binding";
    private const string Source = """
        -module(beam_closed_binding).
        -export([straight/1, choose/1, pattern/1, guard/1, shadow/1]).

        straight(Value) ->
            Closed = {tag, 7},
            Result = keep(Value),
            {Closed, Result}.

        choose(Value) ->
            Closed = [a, b],
            case keep({Value, Closed}) of
                {take, Result} -> Result;
                _ -> missing
            end.

        pattern(Value) ->
            Closed = {tag, 7},
            case Value of
                Closed -> same;
                _ -> different
            end.

        guard(Value) ->
            Closed = [a, b],
            case Value of
                Other when Other =:= Closed -> same;
                _ -> different
            end.

        shadow(Value) ->
            Closed = {tag, 7},
            case Value of
                take -> F = fun(Closed) -> Closed end, F(Value);
                _ -> Closed
            end.

        keep(Value) -> Value.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_closed_binding).
            -export([probe/0, guarded/1, replace/1, shadow/1, effect/1]).

            guarded(X) ->
                V = {tag,7},
                case id(X) of V -> match; {tag,Other} when Other == 7 -> numeric; _ -> other end.
            replace(X) ->
                V = [a,b],
                case id(X) of take -> V; _ -> X = V end.
            shadow(X) ->
                V = {tag,7}, F = fun(V) -> {local,V} end, {F(X),V}.
            effect(X) ->
                V = {tag,put(key,X)}, {get(key),V}.
            id(X) -> X.

            probe() ->
                match = guarded({tag,7}),
                numeric = guarded({tag,7.0}),
                other = guarded(other),
                [a,b] = replace(take),
                [a,b] = replace([a,b]),
                {'EXIT',{{badmatch,[a,b]},_}} = catch replace(fail),
                {{local,passed},{tag,7}} = shadow(passed),
                {new,{tag,undefined}} = effect(new),
                {next,{tag,new}} = effect(next),
                erase(key),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closed_binding",
            source,
            "b56f7ab0705f729b8a00bb2e1e3011e3d00fecc988595208203dd5c3f16951bc"
        );
    }

    private static async Task CheckExistingCases()
    {
        CheckTailArgumentOrder();

        var image = BeamModule.Prepare(BeamCompilerOracle.CompileAndCompare(Source, Module + ".erl"));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term atom = Term.A("value");
            Term tuple = Term.Tuple(Term.A("tag"), Term.I(7));
            Term list = Term.List(Term.A("a"), Term.A("b"));
            if (!(await image.Invoke(context, "straight", atom)).Equals(Term.Tuple(tuple, atom))
                || !(await image.Invoke(context, "choose", Term.A("take"))).Equals(list)
                || !(await image.Invoke(context, "choose", atom)).Equals(Term.A("missing"))
                || !(await image.Invoke(context, "pattern", tuple)).Equals(Term.A("same"))
                || !(await image.Invoke(context, "pattern", atom)).Equals(Term.A("different"))
                || !(await image.Invoke(context, "guard", list)).Equals(Term.A("same"))
                || !(await image.Invoke(context, "guard", atom)).Equals(Term.A("different"))
                || !(await image.Invoke(context, "shadow", Term.A("take"))).Equals(Term.A("take"))
                || !(await image.Invoke(context, "shadow", atom)).Equals(tuple))
            {
                throw new InvalidOperationException(BeamClosedBindingDiagnostics.ChangedResult);
            }

            return Nil.Value;
        });

    }

    private static void CheckTailArgumentOrder()
    {
        const string module = "beam_closed_tail_order";
        string file = module + ".erl";
        string source = Encoding.UTF8.GetString(BeamModuleEmissionChecks.Read(file));
        byte[] reference = BeamModuleEmissionChecks.Read(module + ".beam");
        byte[] compiled = CodeGeneration.CompileBeamModule(source, file);
        if (!compiled.AsSpan().SequenceEqual(reference))
        {
            throw new InvalidOperationException(BeamClosedBindingDiagnostics.TailArgumentOrder);
        }

        _ = BeamModule.Prepare(compiled);
    }

}
