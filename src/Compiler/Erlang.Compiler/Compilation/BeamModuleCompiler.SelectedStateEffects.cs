using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SelectedStateEffect(
            Atom OuterTag,
            int OuterWidth,
            int Subject,
            int Event,
            Atom InnerTag,
            int InnerWidth,
            int Selector,
            int Argument,
            Atom Key,
            EventRecord State,
            Expr.Call Prepare,
            Expr.Call Effect,
            int Field,
            Term Literal,
            Term Reply
        );

        private SelectedStateEffect? ReadSelectedStateEffect(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple outer, var input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable item,
                            Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } prepare
                        },
                    Expr.Call
                        {
                            Arguments: [Expr.RecordAccess { Value: Expr.Variable source } read, var text,
                        Expr.List { Items: [Expr.Variable arg], Tail: null }]
                        } effect,
                    Expr.Tuple { Items: [var prefix, Expr.Variable result] }]
                    }
                }
                || ReadEventRecord(input) is not { Alias: { } alias, Fields.Count: 0 } state
                || source.Name != alias.Name || result.Name != alias.Name || item.Name != arg.Name
                || read.Name != state.Tag.Name || read.Arity != state.Count || read.Index <= 0 || read.Index >= state.Count
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(text, out var literal) || !TryFoldSourceConstant(prefix, out var reply))
                return null;

            var fields = outer.Items.ToArray();
            int nested = Array.FindIndex(fields, field => field is Erlang.Pattern.Tuple);
            if (nested <= 0 || fields[nested] is not Erlang.Pattern.Tuple inner)
                return null;

            var components = inner.Items.ToArray();
            if (components.Length < 3)
                return null;

            int key = Array.FindIndex(components, 1, field => field is Erlang.Pattern.Literal);
            if (key <= 0 || components[key] is not Erlang.Pattern.Literal { Value: Atom selector })
                return null;

            fields[nested] = components[key] = new Erlang.Pattern.Variable(VariableScopeNames.Wildcard);
            if (ReadEventRecord(new Erlang.Pattern.Tuple(fields)) is not { Fields.Count: 1 } sourceRow
                || ReadEventRecord(new Erlang.Pattern.Tuple(components)) is not { Fields.Count: 1 } eventRow
                || !sourceRow.Fields.TryGetValue(first.Name, out int subject) || !eventRow.Fields.TryGetValue(second.Name, out int argument)
                || !DistinctBindings(
                    alias,
                    item,
                    new Erlang.Pattern.Variable(first.Name),
                    new Erlang.Pattern.Variable(second.Name)
                )
                || key >= argument)
                return null;

            return new(
                sourceRow.Tag,
                fields.Length,
                subject,
                nested,
                eventRow.Tag,
                components.Length,
                key,
                argument,
                selector,
                state,
                prepare,
                effect,
                read.Index,
                literal,
                reply
            );
        }

        private bool TryEmitSelectedStateEffects(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 2 || ReadSelectedStateEffect(function.Clauses[0]) is not { } first)
                return false;

            var arms = new SortedDictionary<Atom, SelectedStateEffect>(MapKeyOrder) { [first.Key] = first };
            foreach (var row in function.Clauses.Skip(1))
            {
                if (ReadSelectedStateEffect(row) is not { } arm || !arms.TryAdd(arm.Key, arm)
                    || !arm.OuterTag.Equals(first.OuterTag) || arm.OuterWidth != first.OuterWidth
                    || !arm.InnerTag.Equals(first.InnerTag) || arm.InnerWidth != first.InnerWidth
                    || arm.Event != first.Event || arm.Subject != first.Subject || arm.Selector != first.Selector || arm.Argument != first.Argument)
                    return false;
            }

            var branches = arms.Values.Reverse().Select(arm => (Row: arm, Label: Label())).ToArray();
            EmitDetailRecordTest(
                0,
                first.OuterWidth,
                first.OuterTag,
                failure
            );
            owner.EmitTuplePart(0, first.Event, 2);
            EmitDetailRecordTest(
                2,
                first.InnerWidth,
                first.InnerTag,
                failure
            );
            owner.EmitTuplePart(2, first.Selector, 3);
            owner.EmitTuplePart(2, first.Argument, 2);
            owner.EmitTuplePart(0, first.Subject, 4);
            EmitAtomMatrixSelection(3, failure, branches.Reverse().Select(branch => (branch.Row.Key, branch.Label)));
            foreach (var (row, label) in branches)
            {
                Mark(label);
                EmitDetailRecordTest(
                    1,
                    row.State.Count,
                    row.State.Tag,
                    failure
                );
                EmitFrameAllocation(5, 1);
                SaveOutgoingX(1, 0);
                owner.EmitOrderedTailMoves([(1, 2), (0, 4)], []);
                var at = EmitBranchCall(row.Prepare, location);
                EmitOwnedRecordHeap(2, 1);
                EmitWindowSingleton(XRegisterTag, 0, 2);
                owner.EmitTuplePart(
                    0,
                    row.Field,
                    0,
                    YRegisterTag
                );
                owner.EmitConstant(row.Literal, 1);
                EmitBranchCall(row.Effect, at);
                EmitRetainedRecordReply([row.Reply]);
            }

            return true;
        }
    }
}
