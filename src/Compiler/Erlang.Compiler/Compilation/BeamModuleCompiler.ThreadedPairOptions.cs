using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A match on the last parameter can be erased only when every
        // incoming edge provides the tag and exact width. Keep the source
        // variable distinct from all projected and subsequently bound names.
        private EventRecord? ReadThreadedProjection(
            FunctionDefinition function,
            Clause clause,
            Expr.Match projection,
            params Erlang.Pattern.Variable[] results
        )
        {
            if (clause.Patterns is not [.., Erlang.Pattern.Variable last]
                || projection.Value is not Expr.Variable source || last.Name != source.Name
                || ReadEventRecord(projection.Pattern) is not { Alias: null, Fields.Count: > 0 } record
                || clause.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return null;
            }

            Erlang.Pattern.Variable[] names = [.. clause.Patterns.Cast<Erlang.Pattern.Variable>(), .. results];
            if (!DistinctBindings(names) || names.Any(variable => record.Fields.ContainsKey(variable.Name)))
            {
                return null;
            }

            var access = new Expr.RecordAccess(
                source,
                record.Tag.Name,
                record.Count,
                record.Fields.Values.First()
            );

            return HasThreadedRecord(function, access) ? record : null;
        }

        private bool TryEmitThreadedPairOptions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, _],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match projection,
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved,
                            Value: Expr.Call { Arguments: [Expr.Variable key, Expr.Variable argument] } build
                        },
                                Expr.Call
                        {
                            Arguments: [
                                        Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] },
                                        Expr.List
                            {
                                Tail: null, Items: [..,
                                                Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, Expr.Variable field] }]
                            } options]
                        } finish]
                    }
                } row]
                || key.Name != item.Name || saved.Name != result.Name
                || !BindActionCall(ref build) || !BindOptionTail(ref finish)
                || ReadConstantArguments(options.Items.SkipLast(1)) is not { } prefix
                || ReadThreadedProjection(
                    function,
                    row,
                    projection,
                    saved
                ) is not { } record
                || !record.Fields.TryGetValue(argument.Name, out int first)
                || !record.Fields.TryGetValue(field.Name, out int second) || first >= second)
            {
                return false;
            }

            EmitFrameAllocation(2, 1);
            owner.EmitTuplePart(1, first, 2);
            SaveRequestField(1, second, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(build, location);
            EmitOwnedRecordHeap(6 + ConsHeapWords * (prefix.Length + 1), 1);
            EmitWrappingPair(tag, 0);
            EmitMessagePair(
                name,
                YRegisterTag,
                0,
                1
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            for (int i = prefix.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[i]), 1, 1);
            }

            EmitPreparedFrameTail(new EntryCall(
                finish,
                finish.Module,
                [],
                []
            ), at, 1);

            return true;

            bool BindOptionTail(ref Expr.Call target)
            {
                if (BindActionCall(ref target))
                {
                    return true;
                }
                if (target is not { Function: AutoImportNames.OpenPort, DynamicRemote: false } || !owner.ResolvesErlangBif(target))
                {
                    return false;
                }

                target = target with
                {
                    Module = ErlangModuleNames.Module
                };

                return true;
            }
        }
    }
}
