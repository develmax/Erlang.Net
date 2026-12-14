using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamCallConstructionProbe;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamTerminalEffectCallTrimChecks
{
    internal const string TestName = "compiler/beam/trims-the-final-retained-effect-call-slot";
    private const string Pass = "TrimSingleSlotAfterFinalCallSetup";
    private const string Mismatch = "Expected the final ordinary call to use its outgoing argument root after the last frame trim.";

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

    internal static Task Run()
    {
        CheckSourcePlanner();

        var compiler = new BeamModuleCompiler("terminal_effect_call_trim_fixture");
        if (Rewrite(Fixture()) is not byte[] trimmed || !trimmed.SequenceEqual(Fixture(trimmed: true))
            || Rewrite(trimmed) is not null || Rewrite(Fixture(sharedEntry: true)) is not null
            || Rewrite(Fixture(returnSaved: true)) is not null)
        {
            throw new InvalidOperationException(Mismatch);
        }

        _ = Call(
            compiler,
            "Import",
            "trim_probe_support",
            "observe",
            0
        );
        if (RewriteLinear(Relocation(writesLater: true)) is not null
            || RewriteLinear(Relocation()) is not byte[] relocated
            || !relocated.SequenceEqual(Relocation(trimmed: true)))
        {
            throw new InvalidOperationException("A dead slot that is written later blocks the highest candidate relocation.");
        }

        byte[] prefix =
        [
            .. Start(
                1,
                2,
                1,
                3
            ),
            Allocate, U(3), U(3), Move, X(0), Y(0), Move, X(1), Y(1), Move, X(2), Y(2),
            PutList, Y(0), X(1), X(0)
        ];
        byte[] invoke = [Line, U(1), LocalCall, U(1), F(2)];
        byte[] finish = [Move, Y(0), X(0), Deallocate, U(1), Return, EndCode];
        byte[] earlier =
        [
            .. prefix, InitYRegisters, ExtendedListOperand, U(1), Y(0), .. invoke,
            TrimFrame, U(2), U(1), .. finish
        ];
        byte[] expected =
        [
            .. prefix, TrimFrame, U(1), U(2), .. invoke, TrimFrame, U(1), U(1), .. finish
        ];
        if (RewriteLinear(earlier, beforeListRelease: true) is not { } actual || !actual.SequenceEqual(expected)
            || RewriteLinear(expected, beforeListRelease: true) is not null
            || RewriteLinear([
                .. prefix, InitYRegisters, ExtendedListOperand, U(1), Y(1), .. invoke,
                TrimFrame, U(2), U(1), .. finish
            ], beforeListRelease: true) is not null)
        {
            throw new InvalidOperationException(Mismatch);
        }

        return Task.CompletedTask;

        byte[]? RewriteLinear(byte[] bytes, bool beforeListRelease = false) => (byte[]?)Call(
            compiler,
            "TrimLinearStackFrames",
            new ReadOnlyMemory<byte>(bytes),
            3,
            null,
            null,
            beforeListRelease
        );

        byte[]? Rewrite(byte[] bytes) => (byte[]?)Call(
            compiler,
            Pass,
            new ReadOnlyMemory<byte>(bytes),
            4
        );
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

    private static byte[] Relocation(bool writesLater = false, bool trimmed = false)
    {
        byte frame = U(trimmed ? 1 : 3);
        byte source = Y(0);
        byte[] clearOrTrim = trimmed ? [Move, Y(0), Y(2), TrimFrame, U(2), U(1)]
            : [InitYRegisters, ExtendedListOperand, U(1), Y(1)];
        byte[] later = writesLater ? [Move, X(0), Y(2), Move, Y(2), X(1)] : [];

        return [
            .. Start(
                1,
                2,
                1,
                3
            ), Allocate, U(3), U(3), Move, X(0), Y(0), Move, X(1), Y(1),
            Move, X(2), Y(2), .. clearOrTrim, Line, U(1), ExternalCall, U(0), U(0),
            .. later, Move, source, X(0), Deallocate, frame, Return, EndCode
        ];
    }

    private static byte[] Fixture(bool trimmed = false, bool sharedEntry = false, bool returnSaved = false)
    {
        byte[] released = trimmed ? [TrimFrame, U(1), U(0)] : [];
        byte[] marker = sharedEntry ? [Label, U(3)] : [];
        byte source = returnSaved ? Y(0) : A(1);

        return
        [
            .. Start(
                1,
                2,
                1,
                2
            ),
            Allocate, U(2), U(2), Move, X(0), Y(0), Move, X(1), Y(1),
            Move, Y(0), X(0), TrimFrame, U(1), U(1), LocalCall, U(1), F(2),
            .. marker, Move, Y(0), X(0), .. released, Line, U(1), LocalCall, U(1), F(2),
            Move, source, X(0), Deallocate, U(trimmed ? 0 : 1), Return, EndCode
        ];
    }
}
