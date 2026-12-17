using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Once the producer has returned, its spine cannot raise
        // bad_generator. Individual pattern tests remain unless the
        // exact property follows from every projected producer.
        private bool TryEmitMappedSpineProjection(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.Arity != 1 || function.IsStrictRecursiveListMapper
                || owner.receiveScratchRegisters is not null || function.HasProvenRecursiveTupleInput
                || function.RecursiveGenerator is not
                {
                    Items: [var mapped],
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: var item }, ..]
                } plan || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            if (plan.Qualifiers.Count == 1 && mapped is Expr.Variable kept
                && item is Erlang.Pattern.Tuple source)
            {
                for (int i = 0; i < source.Items.Count; i++)
                {
                    if (source.Items[i] is not AliasPattern alias
                        || !TryReadPatternAlias(alias, out var name, out var shape)
                        || name.Name != kept.Name || IsWildcard(name) || shape is not Erlang.Pattern.Tuple member
                        || !IndependentVariables(member.Items.Concat(source.Items.Where((_, j) => i != j)), name)
                        || !ReceivesMappedSpine(function, 0))
                    {
                        continue;
                    }

                    int skip = Label();
                    int end = Label();
                    EmitProjectList(
                        0,
                        1,
                        0,
                        end
                    );
                    owner.EmitTupleCheck(1, source.Items.Count, skip);
                    owner.EmitTuplePart(1, i, 1);
                    owner.EmitTupleCheck(1, member.Items.Count, skip);
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitRecursiveCons(entry, 1);
                    Finish(skip, end);

                    return true;
                }
            }

            if (plan.Qualifiers.Count == 1 && mapped is Expr.Tuple product
                && item is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } tagged
                && IndependentVariables(tagged.Items.Skip(1)) && product.Items.Count > 1
                && product.Items.Count < FirstReservedXRegister - 1 && ReceivesMappedSpine(function, 0))
            {
                var indexes = new List<int>();
                foreach (var part in product.Items)
                {
                    if (part is not Expr.Variable field || field.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }

                    int index = Array.FindIndex(tagged.Items.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == field.Name);
                    if (index < 1)
                    {
                        return false;
                    }

                    indexes.Add(index);
                }

                // A single tuple root is cheaper than spilling each field
                // separately. Hoist the arity test, sink the field reads.
                int skip = Label();
                int end = Label();
                EmitProjectList(
                    0,
                    1,
                    0,
                    end
                );
                EmitDetailRecordTest(
                    1,
                    tagged.Items.Count,
                    key,
                    skip,
                    ReceivesMappedSpine(function, 0, true) ? TupleTypeBits : 0
                );
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitFieldCall(1, entry);
                EmitOwnedRecordHeap(ConsHeapWords + indexes.Count + 1, 1);
                var fields = new Dictionary<int, int>();
                foreach (int field in indexes.Distinct().Order())
                {
                    fields.Add(field, fields.Count + 1);
                    EmitSavedTuplePart(
                        0,
                        field,
                        XRegisterTag,
                        fields[field]
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, indexes.Count, 1);
                foreach (int field in indexes)
                {
                    owner.Operand(XRegisterTag, fields[field]);
                }

                EmitDigitCons(XRegisterTag, 1);
                owner.EmitFrameReturn(1);
                Finish(skip, end);

                return true;
            }

            if (ReadTupleListProjection(item, mapped) is not { Tag: { } tag, Field: { } projected } row
                || !ReceivesMappedSpine(function, 0, true))
            {
                return false;
            }

            if (plan.Qualifiers.Count == 1)
            {
                int skip = Label();
                int end = Label();
                EmitProjectList(
                    0,
                    1,
                    0,
                    end
                );
                EmitDetailRecordTest(
                    1,
                    row.Arity,
                    tag,
                    skip,
                    TupleTypeBits
                );
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitRecursiveFieldCons(entry, projected);
                Finish(skip, end);

                return true;
            }

            if (mapped is not Expr.Variable value || plan.Qualifiers is not [
                    _, ComprehensionQualifier.Filter { Expression: Expr.Call { Arguments: [Expr.Variable tested] } check }]
                || tested.Name != value.Name || !HasOrdinaryClosedTryTarget(check)
                || !BooleanChain(check, []))
            {
                return false;
            }

            int mismatch = Label();
            int done = Label();
            int rejected = Label();
            EmitProjectList(
                0,
                1,
                0,
                done
            );
            EmitDetailRecordTest(
                1,
                row.Arity,
                tag,
                mismatch,
                TupleTypeBits
            );
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 1);
            owner.Op(GetTupleElement, XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, projected);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(check, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, rejected);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitRecursiveCons(entry, 1);
            Mark(rejected);
            ReloadOutgoingY(1, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 2);
            Finish(mismatch, done);

            return true;

            void Finish(int skip, int end)
            {
                Mark(skip);
                EmitRecursiveListMappingRejection(function, entry, 1);
                Mark(end);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
