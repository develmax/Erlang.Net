using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedLookupApplication(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable args],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } get,
                            Clauses: [
                            { Patterns: [Erlang.Pattern.Literal test], Guard: var guard, Body: Expr.Literal result },
                            {
                                Patterns: [var any], Guard: null,
                                Body: Expr.Call { Arguments: [Expr.Literal { Value: Atom module }, Expr.Variable member, Expr.Variable arguments] } apply
                            }
                        ]
                        }
                    }]
                || !DistinctBindings(name, args) || !IsEffectWildcard(any)
                || !owner.ResolvesErlangBif(get) || !IsApplyBif(apply) || member.Name != name.Name || arguments.Name != args.Name
                || guard is not null && !IsDefaultGuard(guard)
                    && guard is not Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } })
            {
                return false;
            }

            int fallback = Label();
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(key.Value);
            owner.Operand(XRegisterTag, 2);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(test.Value);
            owner.EmitLiteralReturn(result.Value);
            Mark(fallback);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(module, 0);
            EmitPreparedTail(apply, location);

            return true;
        }

        // Fold external fun references through closed literal maps and
        // collapse apply(M, F, [A,...]) only for known atoms and a proper
        // argument list. No effectful expression may be moved above the gate.
        private bool TryEmitGuardedLiteralApplication(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Literal first, Expr.Literal second]
                        } query
                    } choice
                } clause]
                || !TryResolveOrdinaryCallTarget(query, out _) || !ReadBooleanBranches(choice, out var on, out var off)
                || !TryFoldSourceConstant(off, out var disabled) || on is not Expr.Call
                {
                    Arguments: [
                    Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom member }, var arguments]
                } apply || !IsApplyBif(apply))
                return false;

            var all = new List<Expr>();
            Expr? tail = arguments;
            while (tail is Expr.List list)
            {
                all.AddRange(list.Items);
                tail = list.Tail;
            }

            if (tail is not null && !IsNilExpression(tail) || all is not [var source, var value, Expr.Map { Base: null } payload, var options]
                || !TryFoldSourceConstant(source, out var context) || !TryFoldSourceConstant(value, out var kind)
                || !TryFoldSourceConstant(
                    BeamTargetedInlining.Rewrite(options, expression =>
                    ReadExternalFunctionLiteral(expression) is { } external ? new Expr.Literal(external) : expression),
                    out var metadata
                ))
                return false;

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal);
            var values = new Dictionary<string, (int Tag, int Register)>(StringComparer.Ordinal);
            var inputs = new List<int>();
            var projections = new List<int>();
            for (int i = 0; i < clause.Patterns.Count; i++)
            {
                if (clause.Patterns[i] is Erlang.Pattern.Variable param)
                {
                    if (IsWildcard(param) || values.ContainsKey(param.Name) || bindings.ContainsKey(param.Name))
                        return false;

                    Term? known = null;
                    if (HasOnlyLocalCalls(
                        function,
                        function.Arity,
                        (_, site) =>
                            site.Arguments[i] is Expr.Literal literal && (known ??= literal.Value).Equals(literal.Value)
                    )
                        && known is not null)
                    {
                        bindings.Add(param.Name, known);
                        continue;
                    }

                    values.Add(param.Name, (YRegisterTag, inputs.Count));
                    inputs.Add(i);
                }
                else if (i == clause.Patterns.Count - 1 && ReadEventRecord(clause.Patterns[i]) is { Alias: null } record
                    && (HasProvenRecordInput(
                        function,
                        i,
                        record.Tag.Name,
                        record.Count
                    ) || HasOnlyLocalCalls(
                        function,
                        function.Arity,
                        (caller, site) => ReadNoticeJoin(caller) is { } notice && ReferenceEquals(notice.Effect, site)
                            && notice.Test.Name == record.Tag.Name && notice.Test.Arity == record.Count
                    )))
                {
                    inputs.Add(i);
                    foreach (var (name, index) in record.Fields.OrderBy(pair => pair.Value))
                    {
                        if (values.ContainsKey(name) || bindings.ContainsKey(name) || projections.Count >= FirstReservedXRegister)
                            return false;

                        values.Add(name, (XRegisterTag, projections.Count));
                        projections.Add(index);
                    }
                }
                else
                    return false;
            }

            if (inputs.Count == 0 || PlanConstructedMap(
                payload,
                inputs.Count,
                values,
                bindings
            ) is not { } plan)
                return false;

            int accepted = Label();
            int skipped = Label();
            int invalid = Label();
            EmitFrameAllocation(function.Arity, inputs.Count);
            for (int i = inputs.Count - 1; i >= 0; i--)
                SaveOutgoingX(inputs[i], inputs.Count - 1 - i);

            owner.EmitConstant(second.Value, 1);
            owner.EmitConstant(first.Value, 0);
            var at = EmitBranchCall(query, location);
            EmitBooleanSelector(accepted, skipped, invalid);
            EmitOwnedRecordHeap(plan.Words, 0);
            for (int i = 0; i < projections.Count; i++)
                EmitSavedRecordField(0, projections[i], i);

            plan.Emit();
            owner.EmitConstant(kind, 1);
            owner.EmitConstant(metadata, 3);
            owner.EmitConstant(context, 0);
            owner.EmitCallLine(apply, at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, all.Count);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(module.Name, member.Name, all.Count));
            owner.Operand(BeamWire.UnsignedTag, inputs.Count);
            Mark(skipped);
            owner.EmitConstant(disabled, 0);
            owner.EmitFrameReturn(inputs.Count);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice) is { } line && line != at ? line : null);

            return true;
        }

        private (int Words, Action Emit)? PlanConstructedMap(
            Expr.Map map,
            int slots,
            Dictionary<string, (int Tag, int Register)> values,
            Dictionary<string, Term> bindings,
            int outputRegister = 2,
            bool allowSiblings = false,
            int retainedPrefix = 0
        )
        {
            int scratch = retainedPrefix;
            var fields = new SortedDictionary<Atom, Action>(MapKeyOrder);
            var live = values.Values.Where(value => value.Tag == XRegisterTag).Select(value => value.Register).ToHashSet();
            var steps = new List<Action>();
            int words = 0;
            // Keep completed constructors below the next scratch register.
            // Extra siblings may only read immutable stack inputs.
            if (allowSiblings && live.Count != 0)
            {
                return null;
            }

            bool built = false;
            foreach (var field in map.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } } || fields.ContainsKey(key))
                    return null;

                if (AttributeLiteral.TryNormalizeConstant(field.Value, out var literal, bindings))
                {
                    fields.Add(key, () => owner.LiteralOperand(literal));
                }
                else if (retainedPrefix != 0 && field.Value is Expr.Variable variable
                    && values.TryGetValue(variable.Name, out var saved) && saved.Tag == YRegisterTag)
                {
                    fields.Add(key, () => owner.Operand(YRegisterTag, slots - 1 - saved.Register));
                }
                else if ((!built || allowSiblings) && Build(field.Value, scratch))
                {
                    int completed = scratch++;
                    fields.Add(key, () => owner.Operand(XRegisterTag, completed));
                    built = true;
                }
                else
                    return null;
            }

            if (!built || live.Count != 0)
                return null;

            return (words, () =>
            {
                foreach (var emit in steps)
                    emit();

                EmitMapInstruction(
                    false,
                    0,
                    null,
                    scratch,
                    fields.Count,
                    destination: outputRegister
                );
                foreach (var (key, emitField) in fields)
                {
                    owner.LiteralOperand(key);
                    emitField();
                }
            }
            );

            // Process cons spines from the end. Allocate a sibling register
            // for a constructed head only while its tail is live. A projected
            // register cannot be overwritten until its unique use.
            bool Build(Expr expression, int destination)
            {
                if (destination >= FirstReservedXRegister)
                    return false;

                if (expression is Expr.List { Tail: null, Items.Count: > 0 } list)
                {
                    bool last = true;
                    foreach (var item in list.Items.Reverse())
                    {
                        var head = Operand(item, last ? destination : destination + 1);
                        if (head is null || live.Contains(destination))
                            return false;

                        int? next = last ? null : destination;
                        steps.Add(() => EmitBranchCons(head, next, destination));
                        words += ConsHeapWords;
                        last = false;
                    }

                    return true;
                }

                if (expression is not Expr.Tuple { Items.Count: > 0 } tuple)
                    return false;

                var parts = new List<Action>();
                for (int i = tuple.Items.Count - 1; i >= 0; i--)
                {
                    // Nested constructors are emitted before any direct
                    // tuple operands are consumed.
                    if (Operand(tuple.Items[i], i == tuple.Items.Count - 1 ? destination : null) is not { } emit)
                        return false;

                    parts.Add(emit);
                }

                if (live.Contains(destination))
                    return false;

                words += tuple.Items.Count + 1;
                parts.Reverse();
                steps.Add(() =>
                {
                    owner.EmitTupleHeader(XRegisterTag, parts.Count, destination);
                    foreach (var emit in parts)
                        emit();
                });

                return true;
            }

            Action? Operand(Expr expression, int? destination)
            {
                if (AttributeLiteral.TryNormalizeConstant(expression, out var term, bindings))
                    return () => owner.LiteralOperand(term);

                if (expression is Expr.Variable name && values.TryGetValue(name.Name, out var register))
                {
                    if (register.Tag == YRegisterTag)
                        return () => owner.Operand(YRegisterTag, slots - 1 - register.Register);

                    if (live.Remove(register.Register))
                        return () => owner.Operand(XRegisterTag, register.Register);

                    return null;
                }

                return destination is int output && Build(expression, output) ? () => owner.Operand(XRegisterTag, output) : null;
            }
        }
    }
}
