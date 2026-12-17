using System.Collections;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamClosureRegistrationOrderChecks
{
    internal const string TestName = "compiler/beam/registers-lambdas-in-first-use-order";

    private const string OwnedSource = """
        -module(beam_owned_list_callback).
        -export([run/2]).
        run(X, Y) ->
            Zed = capture_sink:make(X),
            Alpha = capture_sink:make(Y),
            capture_sink:touch(Alpha),
            F = fun({A, B}) ->
                capture_sink:use(Alpha, A, Zed),
                capture_sink:save(Alpha, A, B)
            end,
            [F(Item) || Item <- [{1,2},{3,4}]],
            capture_sink:done(Alpha).
        """;
    private const string WrongCallback = "The known callback did not use its existing lambda registration.";

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_closure_registration_order).
            -export([probe/0, make/2, shared/2, local/1]).

            make(X,Y) ->
                Zed = fun(A) -> {X,A} end,
                Alpha = fun(A) -> {Y,A,X} end,
                {Alpha,Zed,Alpha,fun local/1}.
            shared(X,Y) ->
                F = fun(A) -> {A,X} end,
                {F(Y),F,F}.
            local(A) -> {local,A}.

            probe() ->
                {A,Z,A,L} = make(x,y),
                {y,k,x} = A(k), {x,k} = Z(k), {local,k} = L(k),
                {{y,x},F,F} = shared(x,y), {v,x} = F(v),
                {'EXIT',{{badarity,_},_}} = catch F(),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closure_registration_order",
            source,
            "e46097e4138667c4cb6265c7b48ac9864ab05458d85271c5903cf5a5defb0f81"
        );
    }

    private static Task CheckExistingCases()
    {
        object code = Code(CodeGeneration.CompileBeamModule(OwnedSource, "beam_owned_list_callback.erl"));
        var instructions = ((IEnumerable)Property(code, "Instructions")).Cast<object>();
        if (!instructions.Any(IsOwnedCallback))
        {
            throw new InvalidOperationException(WrongCallback);
        }

        return Task.CompletedTask;
    }

    private static bool IsOwnedCallback(object instruction)
    {
        byte opcode = (byte)Property(Property(instruction, "Definition"), "Opcode");
        var operands = ((IEnumerable)Property(instruction, "Operands")).Cast<object>();

        return opcode == CallFunTyped && (string)Property(operands.First(), "Kind") == BeamBinaryHostNames.Unsigned;
    }

}
