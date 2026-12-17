using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsIdentityListClause(Clause row, params string[] previous) =>
            row is { Patterns: [Erlang.Pattern.Variable list], Guard: Expr.Call check, Body: Expr.Variable result }
            && !IsWildcard(list) && !previous.Contains(list.Name) && result.Name == list.Name
            && IsListGuard(check, list.Name) && owner.ResolvesErlangBif(check);

        private bool TryEmitListAlternatives(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [var input], Body: Expr.Case choice }])
            {
                return false;
            }

            if (input is Erlang.Pattern.Tuple tuple && ReadSingleTupleField(tuple) is { Field: Erlang.Pattern.Variable key } field
                && choice is
                {
                    Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable id, var value] } read },
                    Clauses: [var identity,
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom caught }, Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom reason },
                            Erlang.Pattern.Variable payload]
                            }]
                        }], Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable outValue] }
                    }]
                }
                && DistinctBindings(key, payload) && id.Name == key.Name && payload.Name == outValue.Name
                && IsIdentityListClause(identity, key.Name) && TryResolveOrdinaryCallTarget(read, out _)
                && AttributeLiteral.TryNormalizeConstant(value, out Term option))
            {
                int handler = Label();
                int other = Label();
                int bad = Label();
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    field.Tag,
                    tuple.Items.Count
                );
                owner.EmitTuplePart(0, field.Index, 0);
                EmitFrameAllocation(1, 1);
                EnterCatch(0, handler);
                owner.EmitConstant(option, 1);
                EmitBranchCall(read, location);
                EndCatch(0, handler);
                owner.Op(IsList, LabelTag, other);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(other);
                owner.EmitCatchTagTest(0, caught.Name, bad);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitCatchTagTest(1, reason.Name, bad);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTuplePart(1, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(prefix.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(bad);
                EmitCaseEnd(CaseSourceLocation(choice));

                return true;
            }

            if (!CanUseEntryTypeFacts() || input is not Erlang.Pattern.Variable options || IsWildcard(options)
                || choice is not
                {
                    Value: Expr.Call
                    {
                        Arguments: [var subject, Expr.Variable source,
                    Expr.Call
                        {
                            Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Nodes,
                            Arguments: []
                        } seed]
                    } lookup,
                    Clauses: [
                    {
                        Guard: null, Patterns: [var nil], Body: Expr.List
                        {
                            Tail: null, Items: [
                        Expr.Call { Arguments: [] } bif]
                        }
                    }, var list, _, _, ..]
                }
                || source.Name != options.Name || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !AttributeLiteral.TryNormalizeConstant(subject, out Term setting) || !IsEmptyListPattern(nil)
                || !IsZeroGuardBif(bif) || !owner.ResolvesErlangBif(bif) || !IsIdentityListClause(list, options.Name))
            {
                return false;
            }

            var cases = new SortedDictionary<Atom, (Expr.Call Call, bool Guarded)>(Comparer<Atom>.Create(CompareAtoms));
            Atom? common = null;
            foreach (var row in choice.Clauses.Skip(2))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom }] } || cases.ContainsKey(atom))
                {
                    return false;
                }

                if (row.Body is Expr.Call direct && !direct.DynamicRemote && direct.Module == seed.Module && direct.Function == seed.Function)
                {
                    if (direct.Arguments.Count == 0 && common is null)
                    {
                        common = atom;
                    }
                    else if (direct.Arguments is not [Expr.Literal selected] || !atom.Equals(selected.Value))
                    {
                        return false;
                    }

                    cases.Add(atom, (direct, false));
                }
                else if (row.Body is Expr.Try
                {
                    Body: Expr.Call { Arguments: [Expr.Literal selector] } probe,
                    Clauses: [var accept, { Guard: null, Patterns: [var rest], Body: Expr.Call fallback }],
                    Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } anything], Body: Expr.Call recover }],
                    After: null
                }
                    && IsIdentityListClause(accept, options.Name) && IsWildcard(rest) && anything.Items.All(IsWildcard)
                    && atom.Equals(selector.Value) && TryResolveOrdinaryCallTarget(probe, out _)
                    && SameFallback(fallback) && SameFallback(recover))
                {
                    cases.Add(atom, (probe, true));
                }
                else
                {
                    return false;
                }
            }

            if (common is null)
            {
                return false;
            }

            int nonempty = Label();
            int atoms = Label();
            var labels = cases.Keys.Reverse().ToDictionary(atom => atom, atom =>
                (Start: Label(), Catch: cases[atom].Guarded ? Label() : 0));
            int invalid = Label();
            EmitBranchFrame(1, 0);
            Call(seed.Module, seed.Function, 0);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitSlotKills([0]);
            owner.EmitConstant(setting, 0);
            EmitBranchCall(lookup, location);
            owner.Op(IsNil, LabelTag, nonempty);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitZeroGuardBif(bif.Function, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(1);
            Mark(nonempty);
            owner.Op(IsNonemptyList, LabelTag, atoms);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(atoms);
            EmitAtomMatrixSelection(
                0,
                invalid,
                cases.Keys.Select(k => (k, labels[k].Start)),
                AnyTypeBits & ~ProperListTypeBits
            );
            foreach (var (atom, branch) in cases.Reverse())
            {
                var (start, failed) = labels[atom];
                Mark(start);
                if (branch.Guarded)
                {
                    owner.Op(TryEnter, YRegisterTag, 0);
                    owner.Operand(LabelTag, failed);
                    owner.EmitConstant(atom, 0);
                    EmitBranchCall(branch.Call, location);
                    owner.Op(TryEnd, YRegisterTag, 0);
                    owner.Op(IsList, LabelTag, labels[common].Start);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                    Mark(failed);
                    owner.Op(TryCase, YRegisterTag, 0);
                    EmitBranchTail(seed, 1, CallLocation(seed, location));
                }
                else
                {
                    EmitBranchTail(branch.Call, 1, branch.Call.Arguments.Count == 0 ? CallLocation(branch.Call, location) : location);
                }
            }

            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            bool SameFallback(Expr.Call expression) => !expression.DynamicRemote && expression.Module == seed.Module
                && expression.Function == seed.Function && expression.Arguments.Count == 0;
        }


        private bool TryEmitPairProjectionChain(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second], Body: Expr.Tuple
                    {
                        Items: [
                    Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } left,
                    Expr.Call { Arguments: [Expr.Variable d, Expr.Variable e] } right]
                    }
                }]
                && DistinctBindings(first, second) && first.Name == a.Name && second.Name == b.Name
                && first.Name == e.Name && second.Name == d.Name
                && TryResolveOrdinaryCallTarget(left, out _) && TryResolveOrdinaryCallTarget(right, out _))
            {
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                var at = EmitBranchCall(left, location);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                SaveOutgoingX(0, 1);
                EmitRangeTrim(1, 1);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(right, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence { Items: [.., Expr.Tuple output] } sequence
                }]
                || IsWildcard(input) || output.Items.Count < 2 || output.Items.Count >= FirstReservedXRegister
                || output.Items.Count + 1 != sequence.Items.Count)
            {
                return false;
            }

            // A failed destructuring would need its own badmatch and the original
            // value. Remove the test only if every normal return is a pair.
            var bound = new HashSet<string> { input.Name };
            var calls = new List<Expr.Call>();
            string current = input.Name;
            int slots = output.Items.Count - 1;
            for (int i = 0; i <= slots; i++)
            {
                if (sequence.Items[i] is not Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable held, Pattern.Variable next] },
                        Value: Expr.Call { Arguments: [Expr.Variable argument] } call
                    }
                    || !bound.Add(held.Name) || IsWildcard(held) || i < slots && IsWildcard(next) || !bound.Add(next.Name)
                    || current != argument.Name || output.Items[i] is not Expr.Variable part || held.Name != part.Name
                    || !TryResolveOrdinaryCallTarget(call, out _) || !HasFixedTupleCallResult(call, 2))
                {
                    return false;
                }

                current = next.Name;
                calls.Add(call);
            }

            EmitFrameAllocation(1, slots);
            owner.EmitSlotKills(Enumerable.Range(0, slots).ToArray());
            var previous = location;
            for (int i = 0; i < slots; i++)
            {
                previous = EmitBranchCall(calls[i], previous);
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(YRegisterTag, slots - 1 - i);
                owner.EmitTuplePart(0, 1, 0);
            }

            EmitBranchCall(calls[^1], previous);
            EmitOwnedRecordHeap(output.Items.Count + 1, 1);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, output.Items.Count);
            for (int i = slots - 1; i >= 0; i--)
            {
                owner.Operand(YRegisterTag, i);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);

            return true;
        }

        private bool TryEmitScaledAccumulator(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 2))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Literal { Value: Integer sentinel }], Tail: Pattern.Variable suffix },
                        Pattern.Variable value], Body: Expr.Tuple { Items: [Expr.Variable answer, Expr.Variable unused] }
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable digit], Tail: Pattern.Variable tail }, Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable delta, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus,
                                Left: Expr.Variable head, Right: Expr.Literal { Value: Integer offset }
                            } subtract
                        },
                            Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest,
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Right: Expr.Variable shift,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply,
                                    Left: Expr.Variable prior, Right: Expr.Literal { Value: Integer factor }
                                } scale
                            } add]
                        } loop]
                    }
                }]
                || !DistinctBindings(suffix, value) || !DistinctBindings(
                    digit,
                    tail,
                    acc,
                    delta
                )
                || answer.Name != value.Name || unused.Name != suffix.Name || digit.Name != head.Name || tail.Name != rest.Name
                || shift.Name != delta.Name || prior.Name != acc.Name || loop.Function != function.Name
                || !HasOnlyLocalCalls(function, 2, (_, call) => ReferenceEquals(call, loop)
                    || call.Arguments[1] is Expr.Literal { Value: Integer }))
            {
                return false;
            }

            int next = Label();
            owner.Op(IsNonemptyList, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(sentinel);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(next);
            var at = location;
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 3);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 2);
            owner.EmitArithmeticLine(scale.SourceLine, ref at);
            EmitCheckedArithmetic(scale.Operator, 3);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.LiteralOperand(factor);
            owner.Operand(XRegisterTag, 1);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 3);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.EmitTypedRegister(2, NumberTypeBits);
            owner.Operand(XRegisterTag, 1);
            EmitRegisterTailTarget(loop, 2);

            return true;
        }
    }
}
