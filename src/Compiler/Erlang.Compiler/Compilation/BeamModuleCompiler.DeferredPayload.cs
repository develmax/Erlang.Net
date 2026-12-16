using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDeferredPayload(FunctionDefinition function, int failure)
        {
            if (function.Arity < 4 || function.Arity >= FirstReservedXRegister || function.Clauses.Count is not (1 or 2)
                || function.Clauses[^1] is not
                {
                    Patterns: [Erlang.Pattern.Variable log, Erlang.Pattern.Variable missing, Erlang.Pattern.Tuple shape, ..],
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Fun
                            {
                                SelfName: null, Clauses: [
                                { Guard: null, Patterns.Count: 0 }]
                            } closure
                        },
                        Expr.Call { Arguments: [Expr.Variable key, Expr.Variable absent, Expr.Variable forwarded, Expr.Variable callback] } tail]
                    }
                } row
                || !HasTupleTag(shape, out var tag) || log.Name != key.Name || missing.Name != absent.Name
                || callback.Name != bound.Name || !TryResolveOrdinaryCallTarget(tail, out _)
                || row.Patterns.Skip(3).Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var outer = row.Patterns.OfType<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. outer, bound]))
            {
                return false;
            }

            var projected = new List<(int Index, string Name)>();
            (int Position, Atom Tag, int Arity, int Field, int Width, int Leaf, string Name)? nested = null;
            for (int index = 1; index < shape.Items.Count; index++)
            {
                var pattern = shape.Items[index];
                if (IsWildcard(pattern))
                {
                    continue;
                }

                if (pattern is Erlang.Pattern.Variable variable)
                {
                    projected.Add((index, variable.Name));
                }
                else if (nested is null && pattern is Erlang.Pattern.Tuple inner
                    && ReadSingleTupleField(inner) is { Field: Erlang.Pattern.Tuple pair } part
                    && pair.Items.Count(p => !IsWildcard(p)) == 1
                    && pair.Items.First(p => !IsWildcard(p)) is Erlang.Pattern.Variable leaf)
                {
                    nested = (index, part.Tag, inner.Items.Count, part.Index, pair.Items.Count,
                        Array.IndexOf(pair.Items.ToArray(), leaf), leaf.Name);
                }
                else
                {
                    return false;
                }
            }

            if (projected.Count == 0 || nested is null && projected.Count != 1 || function.Arity + projected.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < row.Patterns.Count; index++)
            {
                if (row.Patterns[index] is Erlang.Pattern.Variable v)
                {
                    registers.Add(v.Name, index);
                }
            }

            if (nested is { } extra && !registers.TryAdd(extra.Name, function.Arity))
            {
                return false;
            }

            for (int index = 0; index < projected.Count; index++)
            {
                int register = index == projected.Count - 1 ? 2 : function.Arity + 1 + index;
                if (!registers.TryAdd(projected[index].Name, register))
                {
                    return false;
                }
            }

            if (registers.ContainsKey(bound.Name) || !projected.Any(f => f.Name == forwarded.Name))
            {
                return false;
            }

            var captured = ClosureCaptures.Capture(closure, registers.ToDictionary(item => item.Key, _ => (Term)Nil.Value)).Keys.ToHashSet();
            if (nested is null && captured.Contains(forwarded.Name))
            {
                return false;
            }

            Action<int>? prefix = null;
            if (function.Clauses.Count == 2 && (prefix = ReadGuardedConversion(function)) is null)
            {
                return false;
            }

            if (prefix is not null)
            {
                int next = Label();
                prefix(next);
                Mark(next);
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                2,
                tag,
                shape.Items.Count
            );
            if (nested is { } path)
            {
                int temp = function.Arity;
                owner.EmitTuplePart(2, path.Position, temp);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    temp,
                    path.Tag,
                    path.Arity
                );
                owner.EmitTuplePart(temp, path.Field, temp);
                EmitTupleArityGuard(temp, path.Width, failure);
                owner.EmitClosureAllocation(captured.Count, temp + 1, 1);
                owner.EmitTuplePart(temp, path.Leaf, temp);
                foreach (var field in projected)
                {
                    owner.EmitTuplePart(2, field.Index, registers[field.Name]);
                }
            }
            else
            {
                owner.EmitClosureAllocation(captured.Count, function.Arity, 1);
            }

            // Formal parameters come before fresh fields. Within a nested record
            // the later projections are closer to the closure construction.
            var previous = entryCaptureOrder;
            var order = outer.Select(v => v.Name).Concat(projected.AsEnumerable().Reverse().Select(v => v.Name));
            if (nested is { } innerField)
            {
                order = order.Append(innerField.Name);
            }

            entryCaptureOrder = order.Select((name, i) => (name, i)).ToDictionary(e => e.name, e => e.i);
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destination: 3,
                captureRegisters: registers
            );
            entryCaptureOrder = previous;
            if (nested is null)
            {
                owner.EmitTuplePart(2, projected[0].Index, 2);
            }
            else if (registers[forwarded.Name] != 2)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    registers[forwarded.Name],
                    XRegisterTag,
                    2
                );
            }

            EmitPreparedTail(tail, location);

            return true;
        }

        private Action<int>? ReadGuardedConversion(FunctionDefinition function)
        {
            var row = function.Clauses[0];
            if (!HasUnconditionalParameters(row) || row.Patterns[^1] is not Erlang.Pattern.Variable input
                || !IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, input)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call convert },
                            Clauses: [
                            { Patterns: [Erlang.Pattern.Variable value], Guard: var test, Body: Expr.Variable accepted },
                            { Guard: null, Patterns: [var any], Body: Expr.Call compute }]
                        }
                    },
                    Expr.Call { Module: null, DynamicRemote: false } recur]
                }
                || !IsWildcard(any) || value.Name != accepted.Name || !IsUnaryEntryTest(test, AutoImportNames.IsInteger, value)
                || !MatchesVariables(convert.Arguments, input) || !MatchesVariables(compute.Arguments, input)
                || !TryResolveOrdinaryCallTarget(convert, out _) && !(convert.Function == AutoImportNames.ListToInteger && owner.ResolvesErlangBif(convert))
                || !TryResolveOrdinaryCallTarget(compute, out _) && !(compute.Function == AutoImportNames.IolistSize && owner.ResolvesErlangBif(compute))
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), result, value])
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, [.. row.Patterns.SkipLast(1).Cast<Erlang.Pattern.Variable>(), result]))
            {
                return null;
            }

            return next =>
            {
                int arity = function.Arity;
                int last = arity - 1;
                int caught = Label();
                int fallback = Label();
                int join = Label();
                EmitProjectionTest(IsList, last, next);
                EmitFrameAllocation(arity, arity + 1);
                for (int index = last; index >= 0; --index)
                {
                    SaveOutgoingX(index, last - index);
                }
                owner.Op(CatchEnter, YRegisterTag, arity);
                owner.Operand(LabelTag, caught);
                owner.MoveToX0(XRegisterTag, last);
                var at = EmitBranchCall(convert, location);
                Mark(caught);
                owner.Op(CatchEnd, YRegisterTag, arity);
                SaveOutgoingX(0, arity);
                owner.Op(IsInteger, LabelTag, fallback);
                owner.Operand(YRegisterTag, arity);
                Load(arity, last);
                JumpTo(join);
                Mark(fallback);
                Load(0);
                EmitFrameInitialization(0, 1);
                EmitBranchCall(compute, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    last
                );
                Mark(join);
                for (int slot = 1; slot < arity; slot++)
                {
                    Load(slot, last - slot);
                }
                EmitTailLocal(entries[(function.Name, arity)], arity, arity + 1);
            };
        }

        private bool TryEmitLazyResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable empty, Erlang.Pattern.Variable db, Erlang.Pattern.Variable callback],
                    Guard: var guard, Body: Expr.Case
                    {
                        Value: Expr.Call lookup, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Variable absent },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable found], Body: Expr.Tuple
                            {
                                Items: [Expr.Variable value,
                            Expr.Apply { Function: Expr.Variable applied, Arguments.Count: 0 } apply]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(
                    key,
                    empty,
                    db,
                    callback,
                    found
                ) || !IsUnaryEntryTest(guard, AutoImportNames.IsFunction, callback)
                || !MatchesVariables(lookup.Arguments, db, key) || empty.Name != absent.Name || found.Name != value.Name
                || applied.Name != callback.Name || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !HasOnlyLocalCalls(
                    function,
                    4,
                    (caller, site) =>
                    site.Arguments[3] is Expr.Variable argument && caller.Clauses.Any(row =>
                        row.Body is Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { Clauses: [{ Patterns.Count: 0 }] } }, var last]
                        }
                        && ReferenceEquals(last, site) && binding.Name == argument.Name)
                ))
            {
                return false;
            }

            int hit = Label();
            EmitFrameAllocation(4, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(0, missing.Name, hit);
            Load(2);
            owner.EmitFrameReturn(3);
            Mark(hit);
            Load(1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            var at = CallLocation(lookup, location);
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitTypedRegister(0, FunTypeBits);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
