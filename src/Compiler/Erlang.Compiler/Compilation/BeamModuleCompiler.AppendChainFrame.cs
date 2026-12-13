using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedAppendChain(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b, Pattern.Variable c],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y] } first,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Call
                            {
                                Arguments: [
                        Expr.Variable key, Expr.RecordAccess { Value: Expr.Variable source } access]
                            } second,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Call
                                {
                                    Arguments: [
                            Expr.Variable p, Expr.Variable q, Expr.Variable r]
                                } third,
                                Right: Expr.Call { Arguments: [Expr.Variable u, Expr.Variable v] } fourth
                            } inner
                        } middle
                    } outer
                }]
                || !DistinctBindings(a, b, c) || x.Name != a.Name || y.Name != b.Name || key.Name != a.Name || source.Name != b.Name
                || p.Name != a.Name || q.Name != b.Name || r.Name != c.Name || u.Name != a.Name || v.Name != b.Name
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryResolveOrdinaryCallTarget(third, out _) || !TryResolveOrdinaryCallTarget(fourth, out _))
            {
                return false;
            }

            int bad = Label();
            EmitBranchFrame(3, 1);
            var at = EmitBranchCall(first, location);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                2,
                Term.A(access.Name),
                access.Arity
            );
            owner.EmitTuplePart(
                2,
                access.Index,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(second, at);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 3);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(third, at);
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            TrimConsumedInput(3);
            at = EmitBranchCall(fourth, at);
            Reduce(inner, 2, false);
            Reduce(middle, 0, false);
            Reduce(outer, 0, true);
            Mark(bad);
            owner.Op(BadRecord, YRegisterTag, 2);

            return true;

            void Reduce(Expr.Binary append, int slot, bool tail)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(slot, 0);
                if (!tail)
                {
                    if (slot == 0)
                    {
                        TrimConsumedInput(2);
                    }
                    else
                    {
                        EmitFrameInitialization(slot, slot + 1);
                    }
                }

                owner.EmitArithmeticLine(append.SourceLine, ref at);
                if (tail)
                {
                    EmitAppendTail(2);
                }
                else
                {
                    EmitAppend();
                }
            }
        }

        private void EmitAppendTail(int size)
        {
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            owner.Operand(BeamWire.UnsignedTag, size);
        }

        private bool TryEmitCapturedAndForwarded(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Arguments: [
                Expr.Fun { SelfName: null } closure, Expr.Variable forwarded]
                    } call
                } clause]
                || !HasUnconditionalParameters(clause) || function.Arity < 2
                || clause.Patterns[^1] is not Pattern.Variable last || forwarded.Name != last.Name
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters))
            {
                return false;
            }

            var bindings = parameters.ToDictionary(p => p.Name, _ => (Term)Nil.Value);
            var captures = ClosureCaptures.Capture(closure, bindings);
            if (captures.Count == 0 || captures.Count + closure.Clauses[0].Patterns.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            var registers = parameters.Select((p, index) => (p.Name, index)).ToDictionary(pair => pair.Name, pair => pair.index);
            owner.EmitClosureAllocation(captures.Count, function.Arity, 1);
            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            if (function.Arity > 2)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    function.Arity - 1,
                    XRegisterTag,
                    1
                );
            }

            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitNonemptyReduction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var empty },
                { Guard: null, Patterns: [Pattern.List { Tail: null, Items: [Pattern.Variable value] }], Body: Expr.Variable only },
                {
                    Guard: null, Patterns: [Pattern.List { Tail: Pattern.Variable rest, Items: [Pattern.Variable head] }],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable input, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var prefix,
                            Right: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recurse
                        }
                    } append
                }]
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(empty, out _) || !DistinctBindings(value)
                || !DistinctBindings(head, rest) || only.Name != value.Name || input.Name != head.Name || next.Name != rest.Name
                || recurse.Function != function.Name || AppendPrefix(prefix) is not { Count: > 0 } elements
                || !elements.All(e => e is Expr.Literal) || owner.IsDeclaredNative((function.Name, 1))
                || !HasOnlyLocalCalls(function, 1, (caller, call) => ReferenceEquals(call, recurse)
                    || caller.Clauses.Any(row => IsNonemptyListInvocation(row, call))))
            {
                return false;
            }

            int many = Label();
            owner.EmitNonemptyList(0, failure);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsNil, LabelTag, many);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(many);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(recurse, location);
            EmitOwnedRecordHeap(elements.Count * 2, 1);
            for (int i = elements.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(((Expr.Literal)elements[i]).Value), 0, i == 0 ? 1 : 0);
            }

            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppendTail(1);

            return true;
        }

        private static bool IsNonemptyListInvocation(Clause row, Expr.Call call)
        {
            if (call.Arguments is not [Expr.Variable variable]
                || row.Body is not Expr.Try { Body: Expr.Call outer }
                || !outer.Arguments.Any(arg => ReferenceEquals(arg, call)))
            {
                return false;
            }

            return row.Patterns.OfType<Pattern.List>().SelectMany(list => list.Items).OfType<Pattern.Tuple>()
                .SelectMany(tuple => tuple.Items).OfType<AliasPattern>().Any(alias =>
                    TryReadPatternAlias(alias, out var name, out var shape) && name.Name == variable.Name
                    && shape is Pattern.List { Items.Count: > 0 });
        }

        private bool TryEmitAppendChainFrame(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            Expr body = clause.Body;
            Expr.Call? consumer = null;
            Term? tupleMember = null;
            if (body is Expr.Call { DynamicRemote: false, Arguments: [var argument] } call
                && call.Module is not (null or ErlangModuleNames.Module))
            {
                consumer = call;
                body = argument;
            }
            else if (body is Expr.Tuple { Items: [var value, var constant] }
                && AttributeLiteral.TryNormalizeConstant(constant, out Term member))
            {
                tupleMember = member;
                body = value;
            }

            if (body is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable retained,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var prefix,
                        Right: Expr.Binary { Operator: ErlangOperators.Append } inner
                    }
                } outer
                || AppendPrefix(prefix) is not { Count: > 0 } items
                || !items.All(item => AttributeLiteral.TryNormalizeConstant(item, out _))
                || AppendPrefix(inner.Left) is not null
                || !IsPreparedOperand(inner.Left) || !IsPreparedOperand(inner.Right))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(pattern => pattern.Name).ToArray();
            int saved = Array.IndexOf(parameters, retained.Name);
            var append = new Expr.Call(ErlangModuleNames.Module, ErlangOperators.Append, [inner.Left, inner.Right]);
            if (saved < 0 || retained.Name == VariableScopeNames.Wildcard
                || ReadEntryCall(append, parameters) is not { } first)
            {
                return false;
            }

            const int frame = 1;
            EmitFrameAllocation(Math.Max(saved + 1, EntryCallLiveCount(first, parameters)), frame);
            owner.MoveRegister(
                XRegisterTag,
                saved,
                YRegisterTag,
                0
            );
            EmitEntryCallArguments(first);
            var previous = location;
            owner.EmitArithmeticLine(inner.SourceLine, ref previous);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);

            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords * items.Count);
            owner.Operand(BeamWire.UnsignedTag, 1);
            for (int index = items.Count - 1; index >= 0; index--)
            {
                AttributeLiteral.TryNormalizeConstant(items[index], out Term head);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(head);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, index == 0 ? 1 : 0);
            }

            Load(0);
            if (consumer is null && tupleMember is null)
            {
                owner.EmitArithmeticLine(outer.SourceLine, ref previous);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                owner.Operand(BeamWire.UnsignedTag, frame);

                return true;
            }

            owner.Op(TrimFrame, BeamWire.UnsignedTag, frame);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref previous);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            if (consumer is not null)
            {
                owner.EmitCallLine(consumer, previous);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(consumer.Module!, consumer.Function, 1));
                owner.Operand(BeamWire.UnsignedTag, 0);
            }
            else
            {
                EmitTupleWithX0([(null, null), (null, tupleMember)]);
                owner.EmitFrameReturn(0);
            }

            return true;
        }
    }
}
