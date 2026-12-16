using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairedOptions(Atom Tag, int Width, Expr.Binary Append);

        private PairedOptions? ReadPairedOptions(IReadOnlyList<Clause> rows)
        {
            if (rows is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        AliasPattern alias]
                    }, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                    Body: Expr.Tuple { Items: [Expr.Variable kept, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }] }
                },
                {
                    Guard: var listTest, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom listKey },
                        Erlang.Pattern.Variable list]
                    }, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d] }],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Variable passed, Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.Variable prefix, Right: Expr.Variable suffix
                        } append]
                    }
                },
                {
                    Guard: var intTest, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom intKey },
                        Erlang.Pattern.Variable number]
                    }, Erlang.Pattern.Tuple { Items: [var skip, Erlang.Pattern.Variable e] }],
                    Body: Expr.Tuple replace
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored, AliasPattern pair], Body: Expr.Variable original }]
                || !TryReadPatternAlias(alias, out var value, out var pattern) || pattern is not Erlang.Pattern.Tuple tuple
                || tuple.Items.Count == 0 || !tuple.Items.All(IsWildcard) || !DistinctBindings(value, a, b)
                || kept.Name != a.Name || item.Name != value.Name || tail.Name != b.Name || !tag.Equals(listKey) || !tag.Equals(intKey)
                || !DistinctBindings(list, c, d) || !IsUnaryEntryTest(listTest, AutoImportNames.IsList, list)
                || c.Name != passed.Name || d.Name != suffix.Name || prefix.Name != list.Name
                || !IsWildcard(skip) || !DistinctBindings(number, e) || !IsUnaryEntryTest(intTest, AutoImportNames.IsInteger, number)
                || !MatchesVariables(replace.Items, number, e) || !TryReadPatternAlias(pair, out var acc, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items.Count: 2 } state || !state.Items.All(IsWildcard)
                || ignored.Name == acc.Name || IsWildcard(acc) || acc.Name != original.Name)
                return null;

            return new(tag, tuple.Items.Count, append);
        }

        private bool TryEmitPairedOptions(FunctionDefinition function, int failure)
        {
            if (ReadPairedOptions(function.Clauses) is not { } plan)
                return false;

            int scalar = Label();
            int integer = Label();
            int fallback = Label();
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                fallback
            );
            owner.EmitTuplePart(0, 1, 2);
            EmitTupleArityGuard(2, plan.Width, scalar);
            CheckState(scalar);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 3);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                1
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            Mark(scalar);
            CheckState(fallback);
            owner.EmitTuplePart(1, 1, 3);
            EmitProjectionTest(IsList, 2, integer);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var at = location;
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, plan.Append.Operator, 2);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(integer);
            EmitProjectionTest(IsInteger, 2, fallback);
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 2), (XRegisterTag, 3));
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(fallback);
            EmitTupleArityGuard(1, 2, failure);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void CheckState(int wrongArity)
            {
                // A non-tuple can never match the accumulator. A tuple of a
                // different arity still participates in the next row.
                EmitProjectionTest(IsTuple, 1, failure);
                owner.Op(TestArity, LabelTag, wrongArity);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }
        }

        private bool TryEmitProjectedFoldRecord(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: 0 }
                || function.IsInlineFailure || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Arity == 2)
                return TryEmitPairedOptions(function, failure);

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound,
                            Value: Expr.Call { Arguments: [Expr.FunctionReference reference, var seed, Expr.Variable input] } call
                        },
                    var built]
                    }
                }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [var left, var right] }
                || ReadRowPayload(left) is not
                {
                    Extra: null, Pattern: Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                } key
                || ReadEventRecord(right) is not { Alias: null, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(input.Name, out int field)
                || !DistinctBindings(
                    whole,
                    a,
                    b,
                    bound,
                    new Erlang.Pattern.Variable(input.Name)
                )
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !TryFoldSourceConstant(seed, out var initial) || !TryResolveOrdinaryCallTarget(call, out _)
                || ReadFoldTuple(built) is not
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Variable x, Expr.Variable y,
                    Expr.Variable original, Expr.Variable result, ..]
                } tuple
                || x.Name != a.Name || y.Name != b.Name || original.Name != whole.Name || bound.Name != result.Name)
                return false;

            var defaults = new List<Term>();
            foreach (var item in tuple.Items.Skip(5))
            {
                if (!TryFoldSourceConstant(item, out var value))
                    return false;

                defaults.Add(value);
            }

            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            EmitDetailRecordTest(
                1,
                key.Width,
                key.Tag,
                failure
            );
            owner.EmitTuplePart(1, key.Index, 1);
            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(0, 1, 2);
            EmitDetailRecordTest(
                2,
                row.Count,
                row.Tag,
                failure
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 3, 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 0);
            owner.EmitTuplePart(2, field, 2);
            owner.EmitConstant(initial, 1);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            foreach (var value in defaults)
                owner.LiteralOperand(value);

            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
