using A = DirectOtpSsaNames;
using L = DirectOtpLibraryNames;
using T = DirectOtpTraversalNames;

internal static class DirectOtpSsaFixtures
{
    internal const string Header = "-module(beam_ssa).\n-export([eval_instr/1]).\n";
    internal const string Entry = "eval_instr/1";
    private const string Evaluation = """
        eval_instr({b_set,_,_,{bif,F},Args}) ->
            Values = case Args of
                [{b_literal,A}] -> [A];
                [{b_literal,A},{b_literal,B}] -> [A,B];
                [{b_literal,A},{b_literal,B},{b_literal,C}] -> [A,B,C];
                _ -> none
            end,
            case Values of
                none -> any;
                _ ->
                    N = length(Values),
                    case erl_bifs:is_pure(erlang,F,N) of
                        true ->
                            try apply(erlang,F,Values) of
                                Result -> {b_literal,Result}
                            catch error:_ -> failed end;
                        false -> any
                    end
            end;
        eval_instr(_) -> any.
        """;
    private const string Pairs = "run(M) -> [{S,L} || L := B <- M, S <- edges(B)].\nedges(X) -> X.";
    private static readonly string[] Calls = ["erl_bifs:is_pure/3", "erlang:length/1", A.Apply];
    private static readonly string[] Iteration = [T.ErrorCall, L.MapIterate, L.MapRefill];

    internal static readonly (string Source, string[] Imports, bool Evaluate)[] Accept =
    [
        (Evaluation, Calls, true),
        (Pairs, Iteration, false)
    ];

    internal static readonly (string Source, string[] Imports, bool Evaluate)[] Reject =
    [
        (Evaluation, [A.Apply, "erl_bifs:is_pure/3"], true),
        (Evaluation, ["erlang:length/1", "erl_bifs:is_pure/3"], true),
        (Change("length(Values)", "length(Args)"), Calls, true),
        (Change("is_pure(erlang,F,N)", "is_pure(erlang,F,1)"), Calls, true),
        (Change("is_pure(erlang,F,N)", "is_pure(lists,F,N)"), Calls, true),
        (Change("is_pure(erlang,F,N)", "is_pure(erlang,other,N)"), Calls, true),
        (Change("apply(erlang,F,Values)", "apply(lists,F,Values)"), Calls, true),
        (Change("apply(erlang,F,Values)", "apply(erlang,other,Values)"), Calls, true),
        (Change("apply(erlang,F,Values)", "apply(erlang,F,Args)"), Calls, true),
        (Change("[A,B,C]", "[A,C,B]"), Calls, true),
        (Change("[A,B]", "[A,B,A]"), Calls, true),
        (Change("[{b_literal,A}]", "[{b_var,A}]"), Calls, true),
        (Change("{b_literal,Result}", "{b_var,Result}"), Calls, true),
        (Change("error:_ -> failed", "throw:_ -> failed"), Calls, true),
        (Change("false -> any", "false -> failed"), Calls, true),
        ("run({F,X}) -> apply(erlang,F,X).", [A.Apply], false),
        ("run(M) -> [{L,S} || L := B <- M, S <- edges(B)].\nedges(X) -> X.", Iteration, false),
        ("run(M) -> [{S,L} || L := B <- M, S <- edges(L)].\nedges(X) -> X.", Iteration, false),
        ("run(M) -> [{S,L} || L := B <- M, S <- B].", Iteration, false),
        ("run(M) -> [{S,L} || L := B <- M, S <- edges(B), S > 0].\nedges(X) -> X.", Iteration, false)
    ];

    private static string Change(string original, string replacement)
    {
        string changed = Evaluation.Replace(original, replacement, StringComparison.Ordinal);
        if (changed == Evaluation)
            throw new InvalidOperationException(original);

        return changed;
    }
}
