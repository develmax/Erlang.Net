using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Term? ReadWrappedColumnSuffix(Expr body, Erlang.Pattern.Variable value, int offset = 0)
        {
            if (body is not Expr.List { Tail: null } list || list.Items.Count <= offset
                || list.Items[offset] is not Expr.Variable item || item.Name != value.Name)
            {
                return null;
            }

            Term suffix = Nil.Value;
            for (int i = list.Items.Count - 1; i > offset; --i)
            {
                if (!TryFoldSourceConstant(list.Items[i], out var constant))
                {
                    return null;
                }
                suffix = new Cons(constant, suffix);
            }

            return suffix;
        }

        private bool TryEmitWrappedTailChoice(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable], Body: var first },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable plain, Erlang.Pattern.Literal equal, Erlang.Pattern.Variable ignored],
                    Body: Expr.List { Items: [var extra, ..] } expanded
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable unused, Erlang.Pattern.Tuple record],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable source, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom selected }], Body: var repeated },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom opposite }], Body: Expr.Variable same }]
                    } choice
                }]
                || !TryReadPatternAlias(alias, out var captured, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal head], Tail: { } tail } || !IsWildcard(tail)
                || IsWildcard(captured) || !IndependentVariables([function.Clauses[0].Patterns[2]], captured)
                || !key.Equals(equal.Value) || IsWildcard(plain) || !IndependentVariables([ignored], plain)
                || ReadSingleTupleField(record) is not { Field: Erlang.Pattern.Variable flag } column
                || !DistinctBindings(input, flag) || !IndependentVariables([unused], input, flag)
                || flag.Name != source.Name || input.Name != same.Name || CompareAtoms(selected, opposite) <= 0
                || ReadWrappedColumnSuffix(first, captured) is not { } suffix || !suffix.Equals(ReadWrappedColumnSuffix(repeated, input))
                || !suffix.Equals(ReadWrappedColumnSuffix(expanded, plain, 1)) || !TryFoldSourceConstant(extra, out var prefix))
            {
                return false;
            }

            int ordinary = Label();
            int projected = Label();
            int shared = Label();
            int immediate = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, ordinary);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(head.Value);
            owner.EmitAtomTest(1, key.Name, projected);
            JumpTo(shared);
            Mark(ordinary);
            owner.EmitAtomTest(1, key.Name, projected);
            Wrap(prefix);
            Mark(projected);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                2,
                column.Tag,
                record.Items.Count
            );
            owner.EmitTuplePart(2, column.Index, 1);
            owner.EmitMembershipSelect(1, invalid, [(opposite, immediate), (selected, shared)]);
            Mark(shared);
            Wrap(null);
            Mark(immediate);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            if (CaseSourceLocation(choice) is { } where)
            {
                owner.EmitLine(where);
            }
            owner.Op(CaseEnd, XRegisterTag, 1);

            return true;

            void Wrap(Term? before)
            {
                EmitOwnedRecordHeap((before is null ? 1 : 2) * ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(suffix);
                owner.Operand(XRegisterTag, 0);
                if (before is not null)
                {
                    EmitBranchCons(() => owner.LiteralOperand(before), 0, 0);
                }
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitJoinedProvider(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable input], Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [Expr.Literal literal] } prepare,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Literal a, Expr.Literal b]
                                } read, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable found]
                                    }], Body: Expr.Variable same
                                },
                                { Guard: null, Patterns: [var any], Body: Expr.Literal otherwise }]
                            }
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable reference, Value: Expr.Call
                            {
                                Arguments: [Expr.Literal key, Expr.Variable argument]
                            } invoke
                        },
                            Expr.Tuple { Items: [Expr.Literal result, var value] }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    selected,
                    reference,
                    found
                ) || !IsWildcard(any) || found.Name != same.Name || input.Name != argument.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(invoke, out _) || ReadProviderTuple(value) is not { } tuple)
            {
                return false;
            }
            var output = new List<Action>();
            Expr.Call? provider = null;
            foreach (Expr field in tuple.Items)
            {
                if (field is Expr.Variable variable && (variable.Name == reference.Name || variable.Name == selected.Name))
                {
                    output.Add(() => owner.Operand(YRegisterTag, variable.Name == reference.Name ? 1 : 0));
                }
                else if (field is Expr.Call { Arguments: [] } supply && provider is null && TryResolveOrdinaryCallTarget(supply, out _))
                {
                    provider = supply;
                    output.Add(() => owner.Operand(XRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(field, out var constant))
                {
                    output.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return false;
                }
            }
            if (provider is null)
            {
                return false;
            }

            int miss = Label();
            int joined = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(literal.Value, 0);
            var at = EmitBranchCall(prepare, location);
            owner.EmitConstant(b.Value, 1);
            owner.EmitConstant(a.Value, 0);
            at = EmitBranchCall(read, at);
            owner.EmitRecordTest(
                miss,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            SaveOutgoingX(0, 0);
            JumpTo(joined);
            Mark(miss);
            owner.EmitConstant(otherwise.Value, 0, YRegisterTag);
            Mark(joined);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(invoke, at);
            SaveOutgoingX(0, 1);
            EmitBranchCall(provider, at);
            EmitOwnedRecordHeap(output.Count + 4, 1);
            owner.EmitTupleHeader(XRegisterTag, output.Count);
            foreach (var emit in output)
            {
                emit();
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
