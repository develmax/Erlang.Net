using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndexedFolds(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitClosedListTest(function, entry),
                2 => TryEmitGuardedNoticeForward(function) || TryEmitGuardedTupleSeed(function, failure),
                3 => TryEmitCheckedRecordInit(function),
                4 => TryEmitPairedElementLoop(function, entry),
                _ => false
            };
        }

        private bool ReturnsNormalizedList(Expr.Call producer) =>
            producer is { Module: null, DynamicRemote: false, Arguments.Count: 1 }
            && localFunctions.TryGetValue((producer.Function, 1), out var normalize)
            && !owner.IsDeclaredNative((normalize.Name, 1))
            && normalize.Clauses is [
            {
                Patterns: [Erlang.Pattern.Variable tuple], Guard: Expr.Call { Function: AutoImportNames.IsTuple } guard,
                Body: Expr.Call { Function: AutoImportNames.TupleToList } convert
            },
            { Patterns: [Erlang.Pattern.Variable item], Guard: null, Body: Expr.List { Items: [Expr.Variable only], Tail: null } }]
            && !IsWildcard(tuple) && !IsWildcard(item) && MatchesVariables(guard.Arguments, tuple)
            && MatchesVariables(convert.Arguments, tuple) && owner.ResolvesErlangBif(guard) && owner.ResolvesErlangBif(convert)
            && only.Name == item.Name;

        private bool TryEmitClosedListTest(FunctionDefinition function, int entry)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses.Count < 4
                || function.Clauses[^2] is not { Patterns: [var empty], Guard: null, Body: Expr.Literal done }
                || !IsEmptyListPattern(empty) || function.Clauses[^1] is not { Patterns: [var bad], Guard: null, Body: Expr.Literal fail }
                || !IsWildcard(bad))
            {
                return false;
            }

            var keys = new SortedSet<Atom>(Comparer<Atom>.Create(CompareAtoms));
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Atom key }], Tail: Erlang.Pattern.Variable rest }],
                        Guard: null, Body: Expr.Call { Module: null, DynamicRemote: false } call
                    }
                    || call.Function != function.Name || IsWildcard(rest) || !MatchesVariables(call.Arguments, rest) || !keys.Add(key))
                {
                    return false;
                }

                edges.Add(call);
            }

            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, call) => caller == function
                ? edges.Contains(call)
                : call.Arguments is [Expr.Call normalize] && ReturnsNormalizedList(normalize)
            ))
            {
                return false;
            }

            int again = Label();
            int reject = Label();
            int stop = Label();
            owner.EmitNonemptyList(0, stop);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitAtomMatrixSelection(1, reject, keys.Select(key => (key, again)));
            Mark(again);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, null);
            Mark(reject);
            owner.EmitConstant(fail.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(stop);
            owner.EmitConstant(done.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private sealed record WrappedArguments(
            Expr.Call Raise,
            Term Outer,
            Term Prefix,
            Term Operation
        );

        private WrappedArguments? ReadWrappedArguments(Expr expression, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Tuple
                    {
                        Items: [Expr.Literal outer,
                    Expr.Tuple { Items: [Expr.Literal prefix, Expr.Literal op, Expr.List { Tail: null } pair] }]
                    }]
                } raise
                || !MatchesVariables(pair.Items, first, second)
                || !TryResolveOrdinaryCallTarget(raise, out var external, allowControlTransfer: true) || external is null)
            {
                return null;
            }

            return new(
                raise,
                outer.Value,
                prefix.Value,
                op.Value
            );
        }

        private void EmitWrappedArguments(WrappedArguments plan, int size, BeamSourceLocation previous)
        {
            EmitOwnedRecordHeap(2 * ConsHeapWords + 4 + 3, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, size - 2), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, size - 1), 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Prefix);
            owner.LiteralOperand(plan.Operation);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Outer);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(plan.Raise, size, previous);
        }

        private bool TryEmitGuardedNoticeForward(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Guard: Expr.Call { Function: AutoImportNames.IsAtom } test,
                    Body: Expr.Sequence
                    {
                        Items: [var message, Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable x, Expr.Variable y, var option]
                        } send]
                    }
                },
                { Patterns: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d], Guard: null, Body: Expr.Sequence { Items: [var report, var error] } }]
                || !DistinctBindings(a, b) || !DistinctBindings(c, d) || !MatchesVariables(test.Arguments, b) || !owner.ResolvesErlangBif(test)
                || x.Name != a.Name || y.Name != b.Name || !AttributeLiteral.TryNormalizeConstant(option, out var literal)
                || !entries.TryGetValue((send.Function, 3), out int destination)
                || ReadNoticeArguments(message, a.Name, b.Name) is not { } good
                || ReadNoticeArguments(report, c.Name, d.Name) is not { } bad
                || ReadWrappedArguments(error, c, d) is not { } raised)
            {
                return false;
            }

            int fallback = Label();
            owner.Op(IsAtom, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            EmitPairNotice(good);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(literal, 2);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(owner.LocalCallTarget(send.Function, 3, destination), 3, 2);
            Mark(fallback);
            EmitWrappedArguments(raised, 2, EmitPairNotice(bad));

            return true;

            BeamSourceLocation EmitPairNotice(DictionaryNotice notice)
            {
                EmitFrameAllocation(2, 2, 2 * ConsHeapWords);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);

                return EmitShortNotice(notice, 1, location);
            }
        }

        private bool TryEmitCheckedRecordInit(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c],
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [var message, Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Call convert]
                            } test
                        } decision]
                    }
                }]
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var value },
                    var report, Expr.Variable back]
                }
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    saved
                ) || !MatchesVariables(convert.Arguments, a) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !localFunctions.TryGetValue((test.Function, 1), out var predicate) || owner.IsDeclaredNative((predicate.Name, 1))
                || !predicate.Clauses.All(row =>
                    row.Body is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } }
                    || row.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } repeat && repeat.Function == predicate.Name)
                || ReadProjectionFields(value) is not [Expr.Literal tag, Expr.Call create, Expr.Variable stored]
                || stored.Name != a.Name || saved.Name != back.Name || !MatchesVariables(create.Arguments, b, c)
                || !TryResolveOrdinaryCallTarget(create, out _)
                || ReadNoticeArguments(
                    message,
                    a.Name,
                    b.Name,
                    c.Name
                ) is not { } notice
                || ReadNoticeArguments(report, saved.Name) is not { } result
                || ReadWrappedArguments(no, a, b) is not { } raised)
            {
                return false;
            }

            int reject = Label();
            EmitFrameAllocation(3, 3, 3 * ConsHeapWords);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitDictionaryLookup(0, notice.Key);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 1, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 1, 4);
            owner.EmitConstant(notice.Subject, 2);
            owner.EmitConstant(notice.Format, 3);
            owner.EmitConstant(notice.Level, 1);
            var previous = EmitBranchCall(notice.Call, location);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(convert, previous);
            previous = EmitBranchCall(test, previous);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 1);
            var created = EmitBranchCall(create, previous);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            owner.EmitTupleHeader(YRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitShortNotice(result, 0, created);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(reject);
            EmitWrappedArguments(raised, 3, previous);

            return true;
        }

        private bool IsUnaryBif(Expr? expression, string name, Erlang.Pattern.Variable input) =>
            expression is Expr.Call call && call.Function == name && MatchesVariables(call.Arguments, input)
                && owner.ResolvesErlangBif(call);

        private bool TryEmitGuardedTupleSeed(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable integer, Erlang.Pattern.Variable hint], Guard: var isInteger,
                    Body: Expr.List { Items: [Expr.Variable only], Tail: null }
                },
                { Patterns: [Erlang.Pattern.Variable same, Erlang.Pattern.Literal { Value: Atom keep }], Guard: null, Body: Expr.Variable original },
                {
                    Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable annotation], Guard: var isList,
                    Body: Expr.List { Items: [Expr.Call length], Tail: Expr.Variable tail }
                },
                {
                    Patterns: [Erlang.Pattern.Variable tuple, Erlang.Pattern.Variable data], Guard: var isTuple,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Call size, Expr.Variable source, var empty, Expr.Variable other]
                    } seed
                }]
                || IsWildcard(integer) || IsWildcard(same) || IsWildcard(list) || !DistinctBindings(tuple, data)
                || hint.Name == integer.Name || annotation.Name == list.Name || only.Name != integer.Name || original.Name != same.Name
                || tail.Name != list.Name || source.Name != tuple.Name || other.Name != data.Name || !IsNilExpression(empty)
                || !IsUnaryBif(isInteger, AutoImportNames.IsInteger, integer) || !IsUnaryBif(isList, AutoImportNames.IsList, list)
                || !IsUnaryBif(length, AutoImportNames.Length, list) || !IsUnaryBif(isTuple, AutoImportNames.IsTuple, tuple)
                || !IsUnaryBif(size, AutoImportNames.TupleSize, tuple) || !entries.TryGetValue((seed.Function, 4), out int destination))
            {
                return false;
            }

            int literal = Label();
            int sequence = Label();
            int product = Label();
            owner.Op(IsInteger, LabelTag, literal);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(literal);
            owner.EmitAtomTest(1, keep.Name, sequence);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(sequence);
            owner.Op(IsList, LabelTag, product);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCallLine(length, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(product);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(Nil.Value, 2);
            EmitTailLocal(owner.LocalCallTarget(seed.Function, 4, destination), 4, null);

            return true;
        }

        private bool TryEmitPairedElementLoop(FunctionDefinition function, int entry)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Integer zero }, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable value, Erlang.Pattern.Variable spare],
                    Guard: null, Body: Expr.Variable result
                },
                {
                    Patterns: [Erlang.Pattern.Variable n, Erlang.Pattern.Variable tuple, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable other], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [
                            Expr.Call { Function: AutoImportNames.Element } first,
                            Expr.Call { Function: AutoImportNames.Element } second]
                                } combine, Expr.Variable old]
                            } append
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable count,
                                Right: Expr.Literal { Value: Integer step }
                            } decrement,
                            Expr.Variable source, Expr.Variable updated, Expr.Variable last]
                        } loop]
                    }
                }]
                || zero.Value != 0 || IsWildcard(value) || result.Name != value.Name || !IndependentVariables([unused, spare], value)
                || !DistinctBindings(
                    n,
                    tuple,
                    acc,
                    other,
                    next
                ) || old.Name != acc.Name || count.Name != n.Name || step.Value != 1
                || source.Name != tuple.Name || updated.Name != next.Name || last.Name != other.Name || loop.Function != function.Name
                || !MatchesVariables(first.Arguments, n, tuple) || !MatchesVariables(second.Arguments, n, other)
                || !owner.ResolvesErlangBif(first) || !owner.ResolvesErlangBif(second)
                || !TryResolveOrdinaryCallTarget(combine, out _) || !TryResolveOrdinaryCallTarget(append, out _)
                || !HasOnlyLocalCalls(
                    function,
                    4,
                    (caller, call) => caller == function ? ReferenceEquals(call, loop)
                    : call.Arguments is [Expr.Call { Function: AutoImportNames.TupleSize, Arguments: [Expr.Variable input] } measure,
                        Expr.Variable arg, _, _] && owner.ResolvesErlangBif(measure) && input.Name == arg.Name
                ))
            {
                return false;
            }

            int more = Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(zero);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(more);
            owner.EmitCallLine(first, location);
            var previous = CallLocation(first, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, first.Function, 2));
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 4);
            owner.EmitCallLine(second, previous);
            previous = CallLocation(second, previous);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, second.Function, 2));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                1,
                MaxTupleArity
            );
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 4);
            for (int i = 3; i >= 0; i--)
            {
                SaveOutgoingX(i, 3 - i);
            }

            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 4);
            previous = EmitBranchCall(combine, previous);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            previous = EmitBranchCall(append, previous);
            owner.EmitArithmeticLine(decrement.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, decrement.Operator, 2));
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                1,
                MaxTupleArity,
                YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 3);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(2, 1);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 4, entry), 4, 4);

            return true;
        }
    }
}
