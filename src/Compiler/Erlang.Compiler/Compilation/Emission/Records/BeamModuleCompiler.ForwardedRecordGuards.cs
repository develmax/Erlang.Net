using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // On a normal case edge each ordinary argument to the discriminant
        // has been evaluated. Follow unmodified parameter forwarding only.
        private bool ProvesForwardedRecord(FunctionDefinition root, int index, Expr.RecordAccess access)
        {
            if (HasDominatingRecordRead(root, index, access)
                || HasProvenRecordInput(
                    root,
                    index,
                    access.Name,
                    access.Arity
                ))
            {
                return true;
            }

            var visited = new HashSet<(string Name, int Arity, int Index)>();
            var pending = new Queue<(FunctionDefinition Target, int Index)>();
            pending.Enqueue((root, index));
            bool proved = false;
            while (pending.TryDequeue(out var current))
            {
                var (target, column) = current;
                if (!visited.Add((target.Name, target.Arity, column)))
                {
                    continue;
                }

                if (!CanEmitClosedTryTuple(target) || !HasOnlyLocalCalls(target, target.Arity, Accepts))
                {
                    return false;
                }

                bool Accepts(FunctionDefinition caller, Expr.Call call)
                {
                    if (call.Arguments[column] is not Expr.Variable value)
                    {
                        return false;
                    }

                    var row = caller.Clauses.FirstOrDefault(clause => HasUnshadowedInvocation(clause, call));
                    if (row is null)
                    {
                        return false;
                    }

                    // A successful top-level call evaluates all its arguments,
                    // including record reads. Only follow the exact tail site,
                    // never a call under a closure, branch or comprehension.
                    if (row.Body is Expr.Sequence { Items: [.., var tail] } sequence && ReferenceEquals(tail, call)
                        && sequence.Items.SkipLast(1).Any(step =>
                        {
                            var expression = step is Expr.Match match ? match.Value : step;

                            return Checked(expression)
                                || expression is Expr.Call { DynamicRemote: false } previous && previous.Arguments.Any(Checked);
                        }))
                    {
                        proved = true;

                        return true;
                    }

                    if (call.Arguments.Any(Checked)
                        || LocalFunctionEntries.Walk(row.Body).OfType<Expr.Case>().Any(choice =>
                            (Checked(choice.Value) || choice.Value is Expr.Call { DynamicRemote: false } query
                                && query.Arguments.Any(Checked))
                            && choice.Clauses.Any(arm => HasUnshadowedInvocation(arm, call))))
                    {
                        proved = true;

                        return true;
                    }

                    int source = Array.FindIndex(row.Patterns.ToArray(),
                        pattern => pattern is Erlang.Pattern.Variable input && !IsWildcard(input) && input.Name == value.Name);
                    if (source < 0)
                    {
                        return false;
                    }

                    pending.Enqueue((caller, source));

                    return true;

                    bool Checked(Expr expression) =>
                        expression is Expr.RecordAccess { Value: Expr.Variable input } read && input.Name == value.Name
                        && read.Name == access.Name && read.Arity == access.Arity;
                }
            }

            return proved;
        }

        private bool TryEmitCheckedFieldChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable receiver],
                    Body: Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable source } read, Clauses: [
                        { Guard: null, Patterns: [var empty], Body: var constant },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable payload], Body: Expr.Call call }]
                    }
                }]
                || !DistinctBindings(input, receiver, payload) || source.Name != input.Name || !IsEmptyListPattern(empty)
                || !TryFoldSourceConstant(constant, out var result) || !MatchesVariables(call.Arguments, receiver, payload)
                || !ProvesForwardedRecord(function, 0, read))
            {
                return false;
            }

            if (!TryResolveOrdinaryCallTarget(call, out var target))
            {
                if (call is not { DynamicRemote: false, Function: AutoImportNames.PortCommand }
                    || !owner.ResolvesErlangBif(call))
                {
                    return false;
                }

                target = ErlangModuleNames.Module;
            }

            int invoke = Label();
            owner.EmitTuplePart(0, read.Index, 0);
            owner.EmitNilTest(XRegisterTag, 0, invoke);
            owner.EmitLiteralReturn(result);
            Mark(invoke);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRegisterTailTarget(call with { Module = target }, 2);

            return true;
        }

        private bool TryEmitProjectedLookupChain(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable root], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable normalized, Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [var key, Expr.RecordAccess field] } query,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.RecordAccess substitute },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable value }]
                            }
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable found,
                            Value: Expr.Call { Arguments: [Expr.RecordAccess source, var option] } search
                        },
                    Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [
                        Expr.RecordAccess repeated, Expr.Variable selected, Expr.Variable context]
                            } dispatch,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Call tail },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.RecordAccess fallback] }
                            }]
                        }]
                    }
                }]
                || value.Name != other.Name || !DistinctBindings(root, other) || selected.Name != normalized.Name
                || context.Name != found.Name || tuple.Items.Count < 2 || tuple.Items.Count + 2 >= FirstReservedXRegister
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !TryFoldSourceConstant(key, out var literal) || !TryFoldSourceConstant(option, out var setting)
                || !TryResolveOrdinaryCallTarget(query, out var first) || !TryResolveOrdinaryCallTarget(search, out var second)
                || !TryResolveOrdinaryCallTarget(dispatch, out var third) || !HasOrdinaryClosedTryTarget(tail))
            {
                return false;
            }

            var names = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            Expr.RecordAccess[] accesses = [field, source, repeated, substitute, fallback];
            if (accesses.Any(read => read.Value is not Expr.Variable input || input.Name != root.Name
                    || read.Name != field.Name || read.Arity != field.Arity)
                || !DistinctBindings([root, normalized, found, .. names])
                || !MatchesVariables(tail.Arguments, [root, .. names, normalized])
                || !ProvesForwardedRecord(function, 0, field))
            {
                return false;
            }

            int existing = Label();
            int lookup = Label();
            int atom = Label();
            int invalid = Label();
            EmitBranchFrame(1, 1);
            owner.EmitTuplePart(0, field.Index, 1);
            owner.EmitConstant(literal, 0);
            var at = EmitBranchCall(query with { Module = first }, location);
            owner.EmitAtomTest(0, missing.Name, existing);
            EmitSavedRecordField(1, substitute.Index, 0);
            SaveOutgoingX(0, 0);
            JumpTo(lookup);
            Mark(existing);
            SaveOutgoingX(0, 0);
            Mark(lookup);
            EmitSavedRecordField(1, source.Index, 0);
            owner.EmitConstant(setting, 1);
            at = EmitBranchCall(search with { Module = second }, at);
            EmitSavedRecordField(1, repeated.Index, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            at = EmitBranchCall(dispatch with { Module = third }, at);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            ReloadOutgoingY(0, names.Length + 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                null,
                [],
                []
            ), at, 2);
            Mark(atom);
            owner.EmitAtomTest(0, absent.Name, invalid);
            EmitOwnedRecordHeap(3, 0);
            EmitSavedRecordField(1, fallback.Index, 0);
            EmitWrappingPair(wrapper, 0);
            owner.EmitFrameReturn(2);
            EmitBooleanCaseFailure(invalid, null);

            return true;
        }
    }
}
