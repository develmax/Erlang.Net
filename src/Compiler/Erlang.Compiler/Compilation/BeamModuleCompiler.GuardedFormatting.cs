using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Build a decision for each converted field in evaluation order.
        // Delay the unconverted field until the list is allocated. The input
        // tuple must survive both the last guard and every conversion.
        private Action<int>? PlanGuardedFormatting(Clause row, Atom mode)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Literal kind,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] fields }, var unused],
                    Guard: { } guard, Body: Expr.Call
                    {
                        DynamicRemote: false, Arguments: [
                        Expr.List { Tail: null, Items: var items }]
                    } finish
                }
                || !mode.Equals(kind.Value) || !IsWildcard(unused) || !BindFormattingCall(ref finish))
            {
                return null;
            }

            var names = new Dictionary<string, int>();
            for (int i = 1; i < fields.Count; i++)
            {
                if (fields[i] is not Erlang.Pattern.Variable field || IsWildcard(field) || !names.TryAdd(field.Name, i))
                {
                    return null;
                }
            }

            var conversions = new List<(Expr.Call Call, string Field)>();
            var parts = new List<Action>();
            int delayed = -1;
            foreach (var item in items)
            {
                if (item is Expr.Call { Arguments: [Expr.Variable input] } convert
                    && names.ContainsKey(input.Name) && BindFormattingCall(ref convert))
                {
                    int slot = conversions.Count;
                    conversions.Add((convert, input.Name));
                    parts.Add(() => owner.Operand(slot == conversions.Count - 1 ? XRegisterTag : YRegisterTag,
                        slot == conversions.Count - 1 ? 0 : slot));
                }
                else if (item is Expr.Variable value && delayed < 0 && names.TryGetValue(value.Name, out int index))
                {
                    delayed = index;
                    parts.Add(() => owner.Operand(XRegisterTag, 1));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    parts.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return null;
                }
            }

            if (delayed < 0 || conversions.Count < 2)
            {
                return null;
            }

            var terms = ReadConjuncts(guard);
            int next = 0;
            var tests = new List<Action<int>>();
            var atomRegisters = new Dictionary<string, int>();
            foreach (var (call, field) in conversions)
            {
                if (next == terms.Length)
                {
                    return null;
                }

                int input = tests.Count == 0 ? 0 : tests.Count + 2;
                int column = names[field];
                if (IsUnaryEntryTest(terms[next], AutoImportNames.IsInteger, new Erlang.Pattern.Variable(field))
                    && next + 1 < terms.Length && terms[next + 1] is Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual,
                        Left: Expr.Literal { Value: Integer bound }, Right: Expr.Variable key
                    } && key.Name == field)
                {
                    tests.Add(fail =>
                    {
                        owner.EmitTuplePart(1, column, input);
                        EmitProjectionTest(IsInteger, input, fail);
                        owner.Op(IsGreaterOrEqual, LabelTag, fail);
                        owner.EmitTypedRegister(input, IntegerTypeBits);
                        owner.LiteralOperand(bound);
                    });
                    next += 2;
                    continue;
                }

                if (ReadAllowedAtoms(terms[next++], field) is not { Length: >= 2 } keys || !atomRegisters.TryAdd(field, input))
                {
                    return null;
                }

                if (next == terms.Length - 1 && terms[next] is Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                            Left: Expr.Variable left, Right: Expr.Literal { Value: Atom restricted }
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                            Left: Expr.Variable right, Right: Expr.Literal { Value: Atom excluded }
                        }
                    }
                    && left.Name == field && keys.Contains(restricted) && atomRegisters.TryGetValue(right.Name, out int other))
                {
                    next++;
                    tests.Add(fail =>
                    {
                        int check = Label();
                        int accept = Label();
                        owner.EmitTuplePart(1, column, input);
                        owner.EmitMembershipSelect(input, fail,
                            keys.Select(atom => ((Term)atom, atom.Equals(restricted) ? check : accept)));
                        Mark(check);
                        owner.Op(ExactNotEqualTest, LabelTag, fail);
                        owner.EmitTypedRegister(other, AtomTypeBits);
                        owner.LiteralOperand(excluded);
                        Mark(accept);
                    });
                }
                else
                {
                    tests.Add(fail =>
                    {
                        owner.EmitTuplePart(1, column, input);
                        EmitAllowedAtoms(
                            input,
                            keys,
                            Label(),
                            fail
                        );
                    });
                }
            }

            if (next != terms.Length)
            {
                return null;
            }

            return fail =>
            {
                owner.Op(IsTaggedTuple, LabelTag, fail);
                owner.EmitTypedRegister(1, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, fields.Count);
                owner.LiteralOperand(tag);
                foreach (var test in tests)
                {
                    test(fail);
                }

                int count = conversions.Count;
                EmitFrameAllocation(count + 2, count);
                for (int i = 0; i < count - 1; i++)
                {
                    SaveOutgoingX(3 + i, i);
                }

                SaveOutgoingX(1, count - 1);
                var at = EmitBranchCall(conversions[0].Call, location);
                for (int i = 1; i < count; i++)
                {
                    owner.Op(Swap, YRegisterTag, i - 1);
                    owner.Operand(XRegisterTag, 0);
                    at = EmitBranchCall(conversions[i].Call, at);
                }

                EmitOwnedRecordHeap(parts.Count * ConsHeapWords, 1);
                owner.EmitTuplePart(
                    count - 1,
                    delayed,
                    1,
                    YRegisterTag
                );
                for (int i = parts.Count - 1; i >= 0; i--)
                {
                    EmitBranchCons(parts[i], i == parts.Count - 1 ? null : 0, 0);
                }

                EmitBranchTail(finish, count, at);
            };
        }

        private bool BindFormattingCall(ref Expr.Call call)
        {
            if (call is
                {
                    DynamicRemote: false, Function: AutoImportNames.AtomToList or AutoImportNames.IntegerToList
                or AutoImportNames.IolistToBinary
                } && owner.ResolvesErlangBif(call))
            {
                call = call with
                {
                    Module = ErlangModuleNames.Module
                };

                return true;
            }

            return BindColumnCall(ref call);
        }

        private bool TryEmitFormattedDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom read }, Erlang.Pattern.Variable data, Erlang.Pattern.Variable options],
                    Guard: { } guard, Body: Expr.Call consume
                },
                {
                    Patterns: [Erlang.Pattern.Literal kind, Erlang.Pattern.Variable bad, var any], Guard: null,
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, Arguments: [
                        Expr.Tuple { Items: [.., Expr.Variable original] } reason]
                    } raise
                },
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom write }, Erlang.Pattern.Literal { Value: Atom special }, var skip],
                    Guard: null, Body: var seed
                },
                var format,
                {
                    Patterns: [Erlang.Pattern.Literal mode, Erlang.Pattern.Variable raw, Erlang.Pattern.Variable extra], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call prepare },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, ..] fields
                            }, Value: Expr.Call validate
                        },
                        Expr.Variable result]
                    }
                }]
                || !kind.Value.Equals(read) || !mode.Value.Equals(write) || CompareAtoms(read, write) >= 0
                || !IsWildcard(any) || !IsWildcard(skip) || IsWildcard(bad) || original.Name != bad.Name
                || !DistinctBindings(data, options) || !DistinctBindings(raw, extra, saved)
                || !IsUnaryEntryTest(guard, AutoImportNames.IsBinary, data)
                || !MatchesVariables(consume.Arguments, data, options) || !HasOrdinaryClosedTryTarget(consume)
                || !owner.ResolvesErlangBif(raise) || reason.Items.Count < 2
                || ReadConstantArguments(reason.Items.SkipLast(1)) is not { } prefix
                || !TryFoldSourceConstant(seed, out var answer) || PlanGuardedFormatting(format, write) is not { } emit
                || !MatchesVariables(prepare.Arguments, raw) || !BindFormattingCall(ref prepare)
                || !MatchesVariables(validate.Arguments, saved, extra) || !HasOrdinaryClosedTryTarget(validate)
                || result.Name != saved.Name || !fields.Skip(1).All(IsWildcard)
                || owner.ReadClosedTaggedCallResult(
                    localFunctions[(validate.Function, 2)],
                    fields.Count,
                    tag.Name,
                    localFunctions,
                    allowAtom: true
                ) != TupleTypeBits)
            {
                return false;
            }

            int decoding = Label();
            int encoding = Label();
            int literal = Label();
            int fallback = Label();
            int invalid = Label();
            owner.EmitMembershipSelect(0, failure, [(read, decoding), (write, encoding)]);
            Mark(encoding);
            EmitProjectionTest(IsTuple, 1, literal);
            emit(fallback);
            Mark(literal);
            owner.EmitAtomTest(1, special.Name, fallback);
            owner.EmitLiteralReturn(answer);
            Mark(fallback);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(prepare, location);
            ReloadOutgoingY(0, 1);
            SaveOutgoingX(0, 0);
            EmitBranchCall(validate, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(decoding);
            EmitProjectionTest(IsBinary, 1, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitTerminalCallTail(
                consume,
                null,
                false,
                0
            );
            Mark(invalid);
            EmitScalarError(
                raise,
                prefix,
                1,
                true
            );

            return true;
        }
    }
}
