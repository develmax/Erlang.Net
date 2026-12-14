using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTailClosureBatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence { Items: [Expr.Match { Value: Expr.Fun }, .., Expr.Call tail] } body } row]
                || !IndependentVariables(row.Patterns) || row.Patterns.Any(IsWildcard)
                || tail.Arguments.Count != function.Arity + body.Items.Count - 1 || tail.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(tail, out _))
                return false;

            var scope = row.Patterns.Cast<Erlang.Pattern.Variable>().ToList();
            var names = scope.Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            var closures = new List<Expr.Fun>();
            foreach (var item in body.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Fun { SelfName: null } callback }
                    || !BindOnce(names, name) || !HasClosureInputs(callback, scope.ToArray()))
                    return false;

                scope.Add(name);
                closures.Add(callback);
            }

            if (!MatchesVariables(tail.Arguments, scope.ToArray()))
                return false;

            owner.EmitClosureAllocation(0, function.Arity, closures.Count);
            for (int i = 0; i < closures.Count; i++)
                EmitGeneralClosure(closures[i], heapChecked: true, destination: function.Arity + i);

            EmitPreparedTail(tail, location);

            return true;
        }

        private bool TryEmitFreshCallbackInput(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Patterns: [Erlang.Pattern.Variable input], Guard: { } guard,
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call prepare },
                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable data] } invoke, var result]
                        }
                    }]
                || !DistinctBindings(input, value) || !IsUnaryEntryTest(guard, AutoImportNames.IsList, input)
                || !MatchesVariables(prepare.Arguments, input) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !HasClosureInputs(callback, [input, value]) || data.Name != value.Name
                || !TryResolveOrdinaryCallTarget(invoke, out _) || !TryFoldSourceConstant(result, out var literal))
                return false;

            EmitProjectionTest(IsList, 0, failure);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(prepare, location);
            owner.EmitClosureAllocation(0, 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitGeneralClosure(callback, heapChecked: true);
            EmitBranchCall(invoke, at);
            owner.EmitConstant(literal, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        // The tuple dies at the last get_tuple_element. SSA reuses its register
        // for that field and resolves the argument cycle with adjacent swaps.
        private bool TryEmitForwardedTupleCallback(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, CaptureCount: 0, GuardFailure: null }
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: > 1 } tuple], Body: Expr.Call tail }]
                || tuple.Items.Count >= FirstReservedXRegister || !IndependentVariables(tuple.Items) || tuple.Items.Any(IsWildcard)
                || !MatchesVariables(tail.Arguments, tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !HasOrdinaryClosedTryTarget(tail))
                return false;

            int width = tuple.Items.Count;
            EmitTupleArityGuard(0, width, failure);
            for (int i = 0; i < width; i++)
                owner.EmitTuplePart(0, i, (i + 1) % width);

            for (int i = 1; i < width; i++)
            {
                owner.Op(Swap, XRegisterTag, (i + 1) % width);
                owner.Operand(XRegisterTag, i);
            }

            EmitPreparedTail(tail, location);

            return true;
        }

        private bool TryEmitProjectedCallbackDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                { Guard: null, Patterns: [AliasPattern alias, ..] } selected, { Guard: null, Patterns: [Erlang.Pattern.Variable whole, ..] } general]
                || !TryReadPatternAlias(alias, out var saved, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable part, Erlang.Pattern.Literal tag] }
                || !DistinctBindings(part, saved) || !IndependentVariables(selected.Patterns.Skip(1), saved, part)
                || !IndependentVariables(general.Patterns) || IsWildcard(whole)
                || Read(selected, saved, part) is not { } matching || Read(general, whole, null) is not { } other)
                return false;

            int fallback = Label();
            EmitTupleArityGuard(0, 2, fallback);
            owner.EmitTuplePart(0, 1, function.Arity);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, function.Arity);
            owner.LiteralOperand(tag.Value);
            matching();
            Mark(fallback);
            other();

            return true;

            Action? Read(Clause clause, Erlang.Pattern.Variable source, Erlang.Pattern.Variable? field)
            {
                if (clause.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: Expr.Fun { SelfName: null } lambda },
                        Expr.Call { Arguments: [Expr.Variable use, Expr.Variable data, ..] } target]
                    }
                    || variable.Name != use.Name || source.Name != data.Name || IsWildcard(variable)
                    || !TryResolveOrdinaryCallTarget(target, out _) || target.Arguments.Count > function.Arity)
                    return null;

                var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [source.Name] = 0 };
                for (int index = 1; index < clause.Patterns.Count; index++)
                {
                    var name = (Erlang.Pattern.Variable)clause.Patterns[index];
                    if (!IsWildcard(name))
                        registers.Add(name.Name, index);
                }

                if (field is not null)
                    registers.Add(field.Name, function.Arity);

                if (registers.ContainsKey(variable.Name))
                    return null;

                for (int index = 2; index < target.Arguments.Count; index++)
                {
                    if (target.Arguments[index] is not Expr.Variable argument || !registers.TryGetValue(argument.Name, out int register)
                        || register != index)
                        return null;
                }

                var captures = ClosureCaptures.Capture(lambda, registers.ToDictionary(p => p.Key, _ => (Term)Nil.Value, StringComparer.Ordinal));
                int live = Math.Max(
                    target.Arguments.Count,
                    captures.Keys.Select(name => registers[name] + 1)
                    .Where(count => count <= function.Arity).DefaultIfEmpty(1).Max()
                );

                return () =>
                {
                    owner.EmitClosureAllocation(captures.Count, live, 1);
                    if (field is not null && captures.ContainsKey(field.Name))
                        owner.EmitTuplePart(0, 0, function.Arity);

                    EmitGeneralClosure(
                        lambda,
                        heapChecked: true,
                        destination: 1,
                        captureRegisters: registers
                    );
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    EmitPreparedTail(target, location);
                };
            }
        }

        private bool TryEmitElementCallbackFork(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, GuardFailure: null }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable row, ..] parameters,
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Function: AutoImportNames.Element,
                            Arguments: [Expr.Variable index, Expr.Variable tuple]
                        } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Call { Arguments: [Expr.Variable context, Expr.Variable arg] } effect,
                            Expr.Apply { Function: Expr.Variable onHit, Arguments: [Expr.Variable hitArg] } hit]
                            }
                        },
                        { Guard: null, Patterns: [var other], Body: var fallback }]
                    }
                }]
                || !IndependentVariables(parameters) || parameters.Any(IsWildcard)
                || !owner.ResolvesErlangBif(read) || tuple.Name != row.Name || !IsWildcard(other)
                || !TryResolveOrdinaryCallTarget(effect, out _) || arg.Name != input.Name || hitArg.Name != input.Name)
                return false;

            Term? returned = null;
            if (fallback is Expr.Sequence { Items: [var action, var final] })
            {
                if (!TryFoldSourceConstant(final, out returned))
                    return false;

                fallback = action;
            }

            if (fallback is not Expr.Apply { Function: Expr.Variable onMiss, Arguments: [Expr.Variable missArg] } miss
                || missArg.Name != input.Name)
                return false;

            int selector = Register(index);
            int resource = Register(context);
            int first = Register(onHit);
            int second = Register(onMiss);
            if (selector < 2 || resource < 2 || first < 2 || second < 2)
                return false;

            int skip = Label();
            owner.EmitCallLine(read, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
            owner.Operand(XRegisterTag, selector);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(marker.Value);
            var previous = CallLocation(read, location);
            EmitFrameAllocation(Math.Max(resource, first) + 1, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(first, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, resource);
            var at = EmitBranchCall(effect, previous);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitUnaryInvocation(hit, false, ref at);
            owner.EmitFrameReturn(2);
            Mark(skip);
            EmitFrameAllocation(second + 1, 0);
            owner.MoveRegister(
                XRegisterTag,
                second,
                XRegisterTag,
                1
            );
            EmitUnaryInvocation(miss, false, ref previous);
            if (returned is not null)
                owner.EmitConstant(returned, 0);

            owner.EmitFrameReturn(0);

            return true;

            int Register(Expr.Variable variable) => Array.FindIndex(parameters.ToArray(), p =>
                p is Erlang.Pattern.Variable name && name.Name == variable.Name);
        }
    }
}
