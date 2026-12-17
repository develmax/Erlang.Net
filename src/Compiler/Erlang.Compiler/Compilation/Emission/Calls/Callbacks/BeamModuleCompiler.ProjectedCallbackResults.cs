using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedCallbackResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable seed, Value: var source },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple tuple,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.FunctionReference callback, Expr.Variable initial, Expr.Variable value]
                            } invoke
                        },
                            Expr.Tuple { Items.Count: > 0 } result
                        ]
                    }
                } clause
            ] || !HasUnconditionalParameters(clause) || !DistinctBindings(input, seed)
                || clause.Patterns.Skip(1).OfType<Erlang.Pattern.Variable>().Any(p => p.Name == seed.Name)
                || initial.Name != seed.Name || value.Name != input.Name
                || !entries.TryGetValue((callback.Name, callback.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(invoke, out var module)
                || ReadProjectionChain(source, input.Name) is not { } calls)
            {
                return false;
            }

            int field = -1;
            string? name = null;
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                if (IsEffectWildcard(tuple.Items[index]))
                {
                    continue;
                }

                if (field >= 0 || tuple.Items[index] is not Erlang.Pattern.Variable item
                    || item.Name == seed.Name || clause.Patterns.OfType<Erlang.Pattern.Variable>().Any(p => p.Name == item.Name))
                {
                    return false;
                }

                field = index;
                name = item.Name;
            }

            if (field < 0 || !result.Items.Any(item => item is Expr.Variable)
                || result.Items.Any(item => item is Expr.Variable variable
                    ? variable.Name != name : !AttributeLiteral.TryNormalizeConstant(item, out _)))
            {
                return false;
            }

            int failed = Label();
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var previous = EmitProjectionChain(calls);
            owner.EmitClosureAllocation(0, 1, 1);
            owner.EmitDeclaredFunctionReference(callback, entry, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 0);
            EmitEntryCall(new EntryCall(
                invoke,
                module,
                [],
                []
            ), previous);
            EmitTupleArityGuard(0, tuple.Items.Count, failed);
            EmitOwnedRecordHeap(result.Items.Count + 1, 1);
            owner.EmitTuplePart(0, field, 0);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            foreach (Expr item in result.Items)
            {
                if (item is Expr.Variable)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(item, out var constant);
                    owner.LiteralOperand(constant);
                }
            }
            owner.EmitFrameReturn(0);
            Mark(failed);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitConvertedCounter(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable key,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.ListToAtom,
                                Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Right: Expr.Call
                                    {
                                        DynamicRemote: false, Function: AutoImportNames.IntegerToList,
                                        Arguments: [Expr.Variable argument]
                                    } format
                                } append]
                            } convert
                        },
                            Expr.Tuple
                        {
                            Items: [Expr.Variable saved, Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                Left: Expr.Variable counter, Right: Expr.Literal { Value: Integer offset }
                            } change]
                        }
                        ]
                    }
                } clause
            ] || !DistinctBindings(input, key) || argument.Name != input.Name
                || counter.Name != input.Name || saved.Name != key.Name
                || !owner.ResolvesErlangBif(format) || !owner.ResolvesErlangBif(convert)
                || ReadRegisterAppendPrefix(clause, convert with { Arguments = [append with { Right = argument }] })
                    is not { Heads.Length: > 0 } prefix)
            {
                return false;
            }

            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitEntryCall(new EntryCall(
                format,
                ErlangModuleNames.Module,
                [],
                []
            ));
            EmitOwnedRecordHeap(prefix.Heads.Length * ConsHeapWords, 1);
            for (int index = prefix.Heads.Length - 1; index >= 0; index--)
            {
                Term head = prefix.Heads[index];
                EmitBranchCons(() => owner.LiteralOperand(head), 0, 0);
            }

            var previous = CallLocation(format, location);
            EmitEntryCall(new EntryCall(
                convert,
                ErlangModuleNames.Module,
                [],
                []
            ), previous);
            previous = CallLocation(convert, previous);
            owner.EmitArithmeticLine(change.SourceLine, ref previous);
            EmitCheckedArithmetic(change.Operator, 1);
            // A successful erlang:integer_to_list/1 proves at least number().
            owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
