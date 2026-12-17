using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamCallConstructionProbe;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamTerminalEffectCallTrimChecks
{
    internal const string TestName = "compiler/beam/trims-the-final-retained-effect-call-slot";

    private const string PlannerSource = """
        -module(beam_call_frame_reuse).
        -export([run/1]).
        run(Seed) ->
            Root = support:root(Seed),
            Bar = support:new_bar(),
            Menu1 = support:new_menu([]),
            Menu2 = support:new_menu([]),
            Menu3 = support:new_menu([]),
            support:prepare(Menu1, 1),
            support:prepare(Menu2, 2),
            support:prepare(Menu3, 3),
            support:link(Bar, Menu1, one),
            support:link(Bar, Menu2, two),
            support:link(Bar, Menu3, three),
            support:set_bar(Root, Bar),
            Status = support:status(Root, []),
            support:prepare(Status, 4),
            Tools = support:tools(Root, []),
            support:install(Tools, 5, support:asset(icon), [{help, value}]),
            support:ready(Tools),
            support:set_tools(Root, Tools),
            support:notify(Root, action, [{status, Status}]),
            support:finish(Root).
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_terminal_effect_call_trim).
            -export([probe/0, final/2, saved/2, shared/2, later/2]).

            final(A,B) -> Root = id(A), mark(B), mark(Root), ok.
            saved(A,B) -> Root = id(A), mark(B), mark(Root), Root.
            shared(A,B) ->
                Root = id(A),
                case B of stop -> Root; _ -> mark(B), mark(Root), done end.
            later(A,B) -> Saved = id(A), Other = id(B), mark(Saved), mark(Other), {ok,Saved}.
            id(V) -> V.
            mark(V) -> put(log,[V|get(log)]).

            probe() ->
                put(log,[]), ok = final(a,b), [a,b] = erase(log),
                put(log,[]), a = saved(a,b), [a,b] = erase(log),
                put(log,[]), a = shared(a,stop), [] = get(log),
                done = shared(c,d), [c,d] = erase(log),
                put(log,[]), {ok,a} = later(a,b), [b,a] = erase(log),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_effect_call_trim",
            source,
            "12961882b200622a7425dcd359d100f53ef07ccb37f04f5bd3a5a2e032ab4562"
        );
    }

    private static Task CheckExistingCases()
    {
        CheckSourcePlanner();

        return Task.CompletedTask;

    }

    private static void CheckSourcePlanner()
    {
        var probe = new BeamCallConstructionProbe(CodeGeneration.CompileBeamModule(PlannerSource, "beam_call_frame_reuse.erl"));
        object[] body = WithoutLines(probe.Body("run"));
        int[] links = Enumerable.Range(0, body.Length).Where(i => Opcode(body[i]) == ExternalCall
            && probe.UsesImport(
                body[i],
                1,
                "support",
                "link",
                3
            )).ToArray();
        int setBar = probe.CallIndex(
            body,
            "support",
            "set_bar",
            2
        );
        int notify = probe.CallIndex(
            body,
            "support",
            "notify",
            3
        );
        if (links.Length != 3 || links[1] < 4 || links[2] < 4 || setBar < 3 || notify < 5
            || Opcode(body[links[1] - 2]) != InitYRegisters
            || Opcode(body[links[2] - 2]) != TrimFrame
            || Value(Operand(body[links[2] - 2], 0)) != 2
            || Opcode(body[setBar - 2]) != InitYRegisters
            || Opcode(body[notify - 5]) != PutTuple || Opcode(body[notify - 4]) != PutList
            || Opcode(body[notify - 2]) != TrimFrame
            || Value(Operand(body[notify - 2], 0)) != 1
            || Value(Operand(body[notify - 2], 1)) != 1)
        {
            throw new InvalidOperationException("The direct call chain must trim at the last read and preserve reserved future stores.");
        }
    }

}
