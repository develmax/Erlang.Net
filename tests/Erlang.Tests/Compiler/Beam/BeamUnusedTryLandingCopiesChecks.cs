using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamUnusedTryLandingCopiesChecks
{
    private const int Handler = 3;
    private const int LabelCount = Handler + 1;
    private const string IncorrectRewrite = "Unused exception landing copies must preserve live handler values and root operands.";

    internal static async Task Check()
    {
        const string source = """
            -module(beam_unused_try_landing_copies).
            -export([probe/0, size_of/1, class/1, preserve/2]).

            size_of(X) -> try length(X) catch _:_ -> marker end.
            class(X) -> try length(X) catch C:_ -> C end.
            preserve(X, P) -> try length(X) catch C:R -> {P,C,R} end.

            probe() ->
                2 = size_of([1,2]), marker = size_of(not_a_list),
                error = class(not_a_list), {saved,error,badarg} = preserve(not_a_list,saved),
                0 = preserve([],none),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_unused_try_landing_copies",
            source,
            "e809b38b62801ae6c272379a1ccb2d5eff3ee510e61654cc5dfb9d5659b60df0"
        );

        await CheckExecution();
    }

    private static async Task CheckExecution()
    {
        byte[] original = Fixture();
        byte[] reduced = Fixture(compacted: true);
        byte[] withSeparateClass = Fixture(saveClass: true, separateClass: true);
        byte[] compactedSeparate = Fixture(compacted: true, separateClass: true);
        var wide = BeamModule.Prepare(Image(original[..^1], labels: LabelCount));
        var narrow = BeamModule.Prepare(Image(reduced[..^1], labels: LabelCount));
        var withAlias = BeamModule.Prepare(Image(withSeparateClass[..^1], labels: LabelCount));
        var withoutAlias = BeamModule.Prepare(Image(compactedSeparate[..^1], labels: LabelCount));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term input = Term.List(Term.I(1), Term.I(2));
            Term badInput = Term.A("not_a_list");
            foreach (BeamModule image in new[] { wide, narrow, withAlias, withoutAlias })
            {
                if (!Term.I(2).Equals(await image.Invoke(context, BeamOpcodeEdgeNames.Run, input))
                    || !Term.A(BeamOpcodeEdgeNames.Marker).Equals(await image.Invoke(
                        context,
                        BeamOpcodeEdgeNames.Run,
                        badInput
                    )))
                {
                    throw new InvalidOperationException(IncorrectRewrite);
                }
            }

            return Nil.Value;
        });
    }

    private static byte[] Fixture(
        bool compacted = false,
        bool saveClass = false,
        byte[]? continuation = null,
        bool separateClass = false,
        bool initializeClass = true
    )
    {
        byte[] entry = Start(
            1,
            2,
            2,
            1
        );
        int width = separateClass ? 2 : 1;
        byte[] initialize = separateClass && initializeClass ? [Move, A(0), Y(1)] : [];
        byte[] copies = compacted ? [] :
        [
            .. (saveClass ? new[] { Move, X(0), Y(separateClass ? 1 : 0) } : []),
            Move, X(1), Y(0), Move, X(2), X(0), Move, X(0), Y(0)
        ];
        continuation ??= [Move, A(7), X(0), Deallocate, U(width), Return];

        return
        [
            .. entry,
            Allocate, U(width), U(1), .. initialize, TryEnter, Y(0), F(Handler),
            ExternalCall, U(1), U(0), TryEnd, Y(0), Deallocate, U(width), Return,
            Label, U(Handler), TryCase, Y(0), .. copies, .. continuation, EndCode
        ];
    }
}
