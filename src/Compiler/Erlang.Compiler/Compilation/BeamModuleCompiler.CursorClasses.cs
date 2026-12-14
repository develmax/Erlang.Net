using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorLiteral(Cons Key, CursorToken Token, Term Value);

        private CursorLiteral? ReadCursorLiteral(
            Clause clause,
            Erlang.Pattern.Variable rest,
            Erlang.Pattern.Variable previous,
            Erlang.Pattern.Variable start
        )
        {
            if (clause is not
                {
                    Guard: null, Patterns: [var test], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable suffix, Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable index, var field] }],
                            Tail: Expr.Variable old
                        }, Expr.Variable next
                    ]
                    } call
                }
                || ReadClosedListTree(test) is not Cons key || !HasOrdinaryClosedTryTarget(call)
                || suffix.Name != rest.Name || old.Name != previous.Name || index.Name != start.Name
                || next.Name != start.Name || !TryFoldSourceConstant(field, out var value))
            {
                return null;
            }

            return new(key, new(call, tag), value);
        }

        private sealed record CursorClass(Expr.Call Test, Expr.Call Short, Expr Otherwise);

        private CursorClass? ReadCursorClass(
            Expr expression,
            Erlang.Pattern.Variable rest,
            Erlang.Pattern.Variable previous,
            Erlang.Pattern.Variable start,
            Erlang.Pattern.Variable item
        )
        {
            if (expression is not Expr.Case { Value: Expr.Call inspect } choice
                || !ReadBooleanBranches(choice, out var yes, out var no) || !MatchesVariables(inspect.Arguments, item)
                || !HasOrdinaryClosedTryTarget(inspect) || !HasPredicateResult(inspect)
                || yes is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable suffix, Expr.List { Items: [Expr.Tuple pair], Tail: Expr.Variable old }, Expr.Variable next
                ]
                } call || !MatchesVariables(pair.Items, item, start)
                || suffix.Name != rest.Name || old.Name != previous.Name || next.Name != start.Name
                || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            return new(inspect, call, no);
        }

        private bool TryEmitClassifiedCursorProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable ch, Erlang.Pattern.Variable input, Erlang.Pattern.Variable stack, Erlang.Pattern.Variable start
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable run, Erlang.Pattern.Variable rest] },
                            Value: Expr.Call { Arguments: [Expr.Variable source, var seed] } read
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable word, Value: Expr.List { Items: [Expr.Variable first], Tail: { } build }
                        },
                        var action
                    ]
                    }
                }
            ] || !DistinctBindings(
                ch,
                input,
                stack,
                start,
                run,
                rest,
                word
            )
                || source.Name != input.Name || first.Name != ch.Name || !TryFoldSourceConstant(seed, out var initial)
                || !HasOrdinaryClosedTryTarget(read) || !HasFixedTupleCallResult(read, 2)
                || ReadProjectionChain(build, run.Name) is not { } chain)
            {
                return false;
            }

            var names = new HashSet<string>([ch.Name, input.Name, stack.Name, start.Name, run.Name, rest.Name, word.Name],
                StringComparer.Ordinal);
            CursorLiteral? special = null;
            if (action is Expr.Case
                {
                    Value: Expr.Variable selected, Clauses: [
                        var match, { Guard: null, Patterns: [var ignored], Body: var fallback }
                    ]
                } && selected.Name == word.Name && AcceptsFreshDiscards(names, ignored)
                && ReadCursorLiteral(
                    match,
                    rest,
                    stack,
                    start
                ) is { } literal)
            {
                special = literal;
                action = fallback;
            }
            if (ReadCaughtCursor(
                action,
                word,
                start,
                names
            ) is not { } caught)
            {
                return false;
            }

            var predicate = ReadCursorClass(
                caught.Body,
                rest,
                stack,
                start,
                caught.Result
            );
            if (ReadCursorToken(
                predicate?.Otherwise ?? caught.Body,
                rest,
                stack,
                start,
                start,
                caught.Result
            ) is not { } token)
            {
                return false;
            }

            int failure = Label();
            EmitGeneralFrame(4, 3, 4);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(initial, 1);
            var at = EmitBranchCall(read, location);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 0);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitProjectionChain(chain, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), 0, 0);
            if (special is not null)
            {
                int normal = Label();
                owner.Op(ExactEqualTest, LabelTag, normal);
                owner.EmitTypedRegister(0, ConsTypeBits);
                owner.LiteralOperand(special.Key);
                EmitCursorToken(
                    special.Token,
                    4,
                    false,
                    constant: special.Value,
                    retained: true
                );
                Mark(normal);
            }

            at = EmitCaughtCursor(
                caught,
                3,
                failure,
                at,
                save: predicate is not null
            );
            if (predicate is not null)
            {
                int expanded = Label();
                ReloadOutgoingY(3, 0);
                EmitBranchCall(predicate.Test, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, expanded);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 3);
                owner.Operand(YRegisterTag, 1);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    2,
                    1
                );
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(0, 0);
                EmitPreparedFrameTail(new EntryCall(
                    predicate.Short,
                    null,
                    [],
                    []
                ), at, 4);
                Mark(expanded);
            }
            EmitCursorToken(
                token,
                4,
                false,
                valueSlot: predicate is null ? null : 3,
                retained: true
            );
            Mark(failure);
            EmitCursorFault(caught.Failure, 1, 4);

            return true;
        }
    }
}
