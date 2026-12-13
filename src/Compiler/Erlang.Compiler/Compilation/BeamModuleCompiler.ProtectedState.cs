using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedStateCall(
            int Width,
            Atom Tag,
            int Argument,
            Expr.Call Call,
            int Compare,
            Atom TagResult,
            CaughtProduct Catch
        );

        private bool ProvesAtomAndListProduct(Expr.Call call)
        {
            if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative((call.Function, call.Arguments.Count))
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                || target.Clauses is not [
                    {
                        Guard: null, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call { Module: null, DynamicRemote: false } atom },
                            Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call { Module: null, DynamicRemote: false } list },
                            Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                        ]
                        }
                    }
                ] || !DistinctBindings(first, second) || first.Name != left.Name || second.Name != right.Name
                || owner.IsDeclaredNative((atom.Function, atom.Arguments.Count)) || owner.IsDeclaredNative((list.Function, list.Arguments.Count))
                || !localFunctions.TryGetValue((atom.Function, atom.Arguments.Count), out var predicate)
                || !localFunctions.TryGetValue((list.Function, list.Arguments.Count), out var producer)
                || predicate.IsInlineFailure || predicate.Clauses.Count == 0 || !predicate.Clauses.All(row => OnlyAtoms(row.Body))
                || ReadGroundPairColumns(producer) is not { } columns)
            {
                return false;
            }

            // Closing the cycle at the same list producer is sound: the
            // seed is nil, every step either conses or forwards its result,
            // and the exception branches have no other normal exit.
            foreach (var callee in columns.Select(row => row.Forward.Function).Distinct())
            {
                if (!localFunctions.TryGetValue((callee, 7), out var convert)
                    || ReadCheckedPairBounds(convert) is not { } checkedCall
                    || checkedCall.Target is not null || checkedCall.Skip.Function != producer.Name
                    || checkedCall.Limits.Any(limit => limit.Target is not null || limit.Continue.Function != producer.Name))
                {
                    return false;
                }
            }

            return true;

            bool OnlyAtoms(Expr body) => body switch
            {
                Expr.Literal { Value: Atom } => true,
                Expr.Case decision => decision.Clauses.Count > 0 && decision.Clauses.All(row => OnlyAtoms(row.Body)),
                Expr.Call
                {
                    Function: AutoImportNames.Throw or AutoImportNames.Error or AutoImportNames.Exit,
                    DynamicRemote: false, Arguments.Count: 1
                } fail => owner.ResolvesErlangBif(fail),
                _ => false
            };
        }

        private ProjectedStateCall? ReadProjectedStateCall(Clause row)
        {
            if (row is not
                {
                    Guard: { } gate, Patterns: [
                        _, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable file, Erlang.Pattern.Variable format,
                        Erlang.Pattern.Variable options, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                                _, _, _, _, Expr.RecordAccess { Value: Expr.Variable before } read
                            ]
                        } call,
                        Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, Erlang.Pattern.Variable result] }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable value, Right: Expr.Variable expected
                                    },
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable check,
                                        Right: Expr.RecordAccess { Value: Expr.Variable after } compare
                                    }
                                },
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable selected, Expr.Variable final] }
                            }
                        ]
                    } attempt
                } || !HasUnconditionalParameters(row)
                || owner.ReadRecordTest(gate) is not { Value: Expr.Variable tested } test || tested.Name != state.Name
                || test.Arity != read.Arity || test.Name.Name != read.Name || read.Index <= 0 || read.Index >= test.Arity
                || read.Arity != compare.Arity || read.Name != compare.Name || compare.Index <= 0 || compare.Index >= compare.Arity
                || !MatchesVariables(
                    call.Arguments.Take(4).ToArray(),
                    mode,
                    file,
                    format,
                    options
                )
                || value.Name != result.Name || expected.Name != options.Name || check.Name != flag.Name
                || before.Name != state.Name || after.Name != state.Name || final.Name != state.Name || selected.Name != options.Name)
            {
                return null;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            if (ReadCaughtProduct(attempt, names) is not { } caught || !BindOnce(names, flag, result) || !ProvesAtomAndListProduct(call))
            {
                return null;
            }

            return new(
                test.Arity,
                test.Name,
                read.Index,
                call,
                compare.Index,
                tag,
                caught
            );
        }

        private (Expr.Call Prepare, Expr.Call Recur, Expr.Case Choice)? ReadStateInitRetry(FunctionDefinition function)
        {
            if (function.Clauses[0] is not
                {
                    Patterns: [
                        Erlang.Pattern.Variable peer, Erlang.Pattern.Variable mode, Erlang.Pattern.Variable file,
                        Erlang.Pattern.Variable format, Erlang.Pattern.Variable options, Erlang.Pattern.Variable state
                    ],
                    Guard: Expr.Call list,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } call,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable accepted, Erlang.Pattern.Variable created
                                ]
                            }],
                            Body: Expr.Call { Module: null, DynamicRemote: false } recur
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom fail },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable code, Erlang.Pattern.Variable text] }
                                ]
                            }],
                            Body: Expr.Tuple
                            {
                                Items: [
                                    Expr.Literal { Value: Atom error }, Expr.Tuple { Items: [Expr.Variable reason, Expr.Variable detail] }
                                ]
                            }
                        }
                        ]
                    } choice
                } || !IsListGuard(list, state.Name)
                || !DistinctBindings(
                    peer,
                    mode,
                    file,
                    format,
                    options,
                    state,
                    accepted,
                    created
                )
                || !DistinctBindings(
                    peer,
                    mode,
                    file,
                    format,
                    options,
                    state,
                    code,
                    text
                )
                || !MatchesVariables(
                    call.Arguments,
                    peer,
                    mode,
                    file,
                    format,
                    options,
                    state
                )
                || !MatchesVariables(
                    recur.Arguments,
                    peer,
                    mode,
                    file,
                    format,
                    accepted,
                    created
                )
                || function.Name != recur.Function || text.Name != detail.Name || reason.Name != code.Name || !fail.Equals(error)
                || !localFunctions.TryGetValue((call.Function, 6), out var target) || ReadPreparedState(target) is not { } plan
                || !plan.Measured.Result.Equals(ok) || !plan.Plain.Result.Equals(ok)
                || !plan.Catch.Result.Equals(fail) || !IsError(plan.Invalid, fail) || !IsError(plan.Default, fail))
            {
                return null;
            }

            return (call, recur, choice);

            static bool IsError(Term term, Atom failure) =>
                term is TupleTerm { Items: [Atom tag, TupleTerm { Items.Count: 2 }] } && tag.Equals(failure);
        }

        private bool TryEmitProtectedStateRetry(FunctionDefinition function)
        {
            if (function.Arity != 6 || function.Clauses.Count < 4 || ReadConvertedState(function) is not { } fallback
                || ReadStateInitRetry(function) is not { } prefix)
            {
                return false;
            }

            var columns = new SortedDictionary<int, ProjectedStateCall>();
            Atom? status = null;
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (ReadProjectedStateCall(row) is not { } column || !columns.TryAdd(column.Width, column)
                    || status is not null && !status.Equals(column.TagResult))
                {
                    return false;
                }
                status = column.TagResult;
            }

            int enter = Label();
            int identity = Label();
            int states = Label();
            int joined = 0;
            var actions = columns.Values.Reverse().Select((item, index) =>
            {
                int start = Label();
                if (index == columns.Count - 1)
                {
                    joined = Label();
                }

                return (Branch: item, Label: start, Catch: Label());
            }).ToArray();
            int propagate = Label();
            int convert = Label();
            int invalid = Label();
            int[] failures = actions.Select(_ => Label()).ToArray();
            owner.Op(IsList, LabelTag, states);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 4);
            for (int i = 3; i >= 0; i--)
            {
                SaveOutgoingX(i, 3 - i);
            }

            var at = EmitBranchCall(prefix.Prepare, location);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, invalid);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, identity);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, enter);
            Mark(enter);
            owner.EmitTuplePart(0, 1, 4);
            owner.EmitTuplePart(0, 2, 5);
            for (int i = 3; i >= 0; i--)
            {
                ReloadOutgoingY(3 - i, i);
            }
            EmitPreparedFrameTail(new EntryCall(
                prefix.Recur,
                null,
                [],
                []
            ), at, 4);
            Mark(identity);
            owner.EmitFrameReturn(4);

            Mark(states);
            owner.EmitTupleArityDispatch(convert, actions.Reverse().Select(item => (item.Branch.Width, item.Label)).ToArray(), 5);
            for (int i = 0; i < actions.Length; i++)
            {
                var (row, label, handler) = actions[i];
                int fail = failures[i];
                Mark(label);
                owner.EmitTuplePart(5, 0, 6);
                owner.EmitAtomTest(6, row.Tag.Name, convert);
                owner.EmitTuplePart(5, row.Argument, 0);
                EmitFrameAllocation(6, 3);
                SaveOutgoingX(5, 0);
                SaveOutgoingX(4, 1);
                owner.Op(TryEnter, YRegisterTag, 2);
                owner.Operand(LabelTag, handler);
                for (int j = 1; j < 5; j++)
                {
                    owner.Op(Swap, XRegisterTag, (j + 1) % 5);
                    owner.Operand(XRegisterTag, j);
                }
                EmitBranchCall(row.Call, location);
                owner.Op(TryEnd, YRegisterTag, 2);
                owner.EmitTuplePart(0, 1, 1);
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.EmitTypedRegister(1, ProperListTypeBits);
                owner.Operand(YRegisterTag, 1);
                owner.EmitTuplePart(0, 0, 1);
                EmitSavedRecordField(0, row.Compare, 2);
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.EmitTypedRegister(1, AtomTypeBits);
                owner.Operand(XRegisterTag, 2);
                if (i != actions.Length - 1)
                {
                    JumpTo(joined);
                }
                else
                {
                    Mark(joined);
                    EmitOwnedRecordHeap(4, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(row.TagResult);
                    owner.Operand(YRegisterTag, 1);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitFrameReturn(3);
                }

                EmitCaughtProduct(
                    row.Catch,
                    handler,
                    3,
                    propagate
                );
            }

            EmitPropagatedCatch(propagate);
            Mark(convert);
            EmitConvertedState(fallback);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(prefix.Choice));
            for (int i = 0; i < actions.Length; i++)
            {
                Mark(failures[i]);
                owner.EmitLine(CallLocation(actions[i].Branch.Call, location));
                owner.Op(TryCaseEnd, XRegisterTag, 0);
            }

            return true;
        }
    }
}
