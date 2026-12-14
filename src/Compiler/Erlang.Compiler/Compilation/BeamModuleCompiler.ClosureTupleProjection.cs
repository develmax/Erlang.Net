using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClosureTupleProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (recursiveClosure is not null)
            {
                if (recursiveClosure is { SelfName: null, CaptureCount: 0, GuardFailure: null, EntryPatternFailure: false }
                    && (TryEmitProjectedTypePredicate(function) || TryEmitImmediateTupleTail(function)))
                {
                    return true;
                }

                return TryEmitClosureTupleTransfer(function);
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call report, ..,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable result] },
                            Value: Expr.Call { Arguments: [Expr.Variable caller, Expr.List { Tail: null, Items: [Expr.Tuple tuple] }] } collect
                        } singleton,
                            Expr.Variable returned
                        ]
                    } sequence
                } row]
                || !DistinctBindings(input, result) || caller.Name != input.Name || returned.Name != result.Name
                || tuple.Items.Count >= FirstReservedXRegister || tuple.Items.Count != sequence.Items.Count - 3
                || ReadDictionaryNotification(report, null) is not { } notification || !BindActionCall(ref collect))
            {
                return false;
            }

            var environment = new Dictionary<string, Term>(StringComparer.Ordinal) { [input.Name] = Nil.Value };
            var occurrences = new List<Action>();
            var operands = new List<Action>();
            int words = tuple.Items.Count + 1 + ConsHeapWords;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (sequence.Items[i + 1] is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var value }
                    || IsWildcard(variable) || environment.ContainsKey(variable.Name) || result.Name == variable.Name
                    || tuple.Items[i] is not Expr.Variable operand || operand.Name != variable.Name)
                {
                    return false;
                }

                int register = occurrences.Count;
                if (value is Expr.Fun { SelfName: null } closure)
                {
                    closure = SubstituteAnonymousHelper(row, closure) ?? closure;
                    var free = ClosureCaptures.Capture(closure, environment);
                    if (free.Keys.Any(name => name != input.Name))
                    {
                        return false;
                    }

                    words += free.Count;
                    occurrences.Add(() => EmitStackBoundClosure(closure, new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        [input.Name] = 0
                    }, register));
                    operands.Add(() => owner.Operand(XRegisterTag, register));
                }
                else if (value is Expr.FunctionReference reference && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                {
                    occurrences.Add(() => owner.EmitDeclaredFunctionReference(reference, entry, register));
                    operands.Add(() => owner.Operand(XRegisterTag, register));
                }
                else if (ReadExternalFunctionLiteral(value) is { } external)
                {
                    operands.Add(() => owner.LiteralOperand(external));
                }
                else if (TryFoldSourceConstant(value, out var constant))
                {
                    operands.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return false;
                }

                environment.Add(variable.Name, Nil.Value);
            }

            if (occurrences.Count == 0)
            {
                return false;
            }

            int invalid = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitDictionaryNotification(notification, null);
            owner.EmitClosureAllocation(words, 0, occurrences.Count);
            foreach (var make in occurrences)
            {
                make();
            }

            owner.EmitTupleHeader(XRegisterTag, operands.Count);
            foreach (var emit in operands)
            {
                emit();
            }

            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(collect, at);
            EmitProjectList(
                0,
                1,
                2,
                invalid
            );
            EmitProjectionTest(IsNil, 2, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(0);
            EmitColumnMatchFailure(
                invalid,
                singleton,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitClosureTupleTransfer(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, CaptureCount: 1, GuardFailure: null, EntryPatternFailure: false }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [_, .., Erlang.Pattern.Variable data],
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.Exit or AutoImportNames.Throw,
                        Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Tuple tuple] }]
                    } finish
                } row]
                || !owner.ResolvesErlangBif(finish) || !IndependentVariables(row.Patterns)
                || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(args))
            {
                return false;
            }

            var used = new HashSet<int>();
            var items = new List<Action>();
            Expr.Call? prepare = null;
            foreach (var part in tuple.Items)
            {
                if (part is Expr.Variable variable)
                {
                    int index = Array.FindIndex(args, arg => arg.Name == variable.Name);
                    if (index < 0 || index >= function.Arity - 1)
                    {
                        return false;
                    }

                    used.Add(index);
                    items.Add(() => owner.Operand(YRegisterTag, index));
                }
                else if (TryFoldSourceConstant(part, out var value))
                {
                    items.Add(() => owner.LiteralOperand(value));
                }
                else if (prepare is null && part is Expr.Call read && MatchesVariables(read.Arguments, data) && BindActionCall(ref read))
                {
                    items.Add(() => owner.Operand(XRegisterTag, 0));
                    prepare = read;
                }
                else
                {
                    return false;
                }
            }

            if (prepare is null || used.Count != args.Length - 1)
            {
                return false;
            }

            int slots = used.Count;
            EmitFrameAllocation(args.Length, slots);
            for (int i = 0; i < slots; i++)
            {
                SaveOutgoingX(i, i);
            }

            owner.MoveToX0(XRegisterTag, slots);
            var at = EmitBranchCall(prepare, location);
            EmitOwnedRecordHeap(items.Count + 1 + 3, 1);
            owner.EmitTupleHeader(XRegisterTag, items.Count);
            foreach (var emit in items)
            {
                emit();
            }

            EmitMatchedPair(tag.Value, 0);
            EmitProtectedProjectionTail(finish with
            {
                Module = ErlangModuleNames.Module
            }, slots, at);

            return true;
        }
    }
}
