using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecordMapArm(
            Atom Tag,
            int Width,
            Atom? Mode,
            Atom? Nested,
            int NestedWidth,
            int Projection,
            Atom? Required,
            Term? Output,
            int Left,
            int Right,
            Expr.Call Tail
        );

        private RecordMapArm? ReadRecordMapArm(Clause row, string function)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right, var output] }],
                        Tail: Expr.Call { DynamicRemote: false, Module: null, Arguments: [Expr.Variable rest] } recurse
                    }
                }
                || tail.Name != rest.Name || IsWildcard(tail) || recurse.Function != function)
            {
                return null;
            }

            if (row.Guard is null && output is Expr.Literal literal
                && ReadIndependentFields(new Erlang.Pattern.Tuple(tuple.Items.Skip(1).ToArray()), [tail.Name]) is { } flat
                && flat.TryGetValue(left.Name, out int lhs) && flat.TryGetValue(right.Name, out int rhs) && lhs != rhs)
            {
                return new(
                    tag,
                    tuple.Items.Count,
                    null,
                    null,
                    0,
                    0,
                    null,
                    literal.Value,
                    lhs + 1,
                    rhs + 1,
                    recurse
                );
            }

            if (tuple.Items is not [_, Erlang.Pattern.Variable a, var selector, Erlang.Pattern.Variable b, var inner, ..]
                || !DistinctBindings(a, b, tail) || left.Name != a.Name || right.Name != b.Name
                || tuple.Items.Skip(5).Any(field => !IsWildcard(field)))
            {
                return null;
            }

            if (IsWildcard(selector) && inner is Erlang.Pattern.Literal { Value: Atom expected } && row.Guard is null
                && output is Expr.Literal fixedValue)
            {
                return new(
                    tag,
                    tuple.Items.Count,
                    null,
                    null,
                    0,
                    0,
                    expected,
                    fixedValue.Value,
                    1,
                    3,
                    recurse
                );
            }

            if (selector is not Erlang.Pattern.Literal { Value: Atom mode })
            {
                return null;
            }

            if (row.Guard is null && inner is Erlang.Pattern.Tuple nested
                && ReadSingleTupleField(nested) is { Field: Erlang.Pattern.Variable variable } part
                && DistinctBindings(
                    a,
                    b,
                    tail,
                    variable
                ) && output is Expr.Variable item && item.Name == variable.Name)
            {
                return new(
                    tag,
                    tuple.Items.Count,
                    mode,
                    part.Tag,
                    nested.Items.Count,
                    part.Index,
                    null,
                    null,
                    1,
                    3,
                    recurse
                );
            }

            if (inner is Erlang.Pattern.Variable record && DistinctBindings(
                a,
                b,
                tail,
                record
            )
                && row.Guard is { } guard && owner.ReadRecordTest(guard) is { Value: Expr.Variable subject } proof
                && subject.Name == record.Name && output is Expr.RecordAccess { Value: Expr.Variable read } field
                && field.Name == proof.Name.Name && field.Arity == proof.Arity && field.Index > 0 && field.Index < field.Arity
                && read.Name == record.Name)
            {
                return new(
                    tag,
                    tuple.Items.Count,
                    mode,
                    proof.Name,
                    proof.Arity,
                    field.Index,
                    null,
                    null,
                    1,
                    3,
                    recurse
                );
            }

            return null;
        }

        private bool TryEmitRecordMapDispatch(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity != 1 || function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var nil }, .., var alternate, var secondary,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable t }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } skip
                }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !IsWildcard(ignored) || IsWildcard(t)
                || skip.Function != function.Name || next.Name != t.Name || !entries.TryGetValue((function.Name, 1), out int entry)
                || ReadRecordMapArm(alternate, function.Name) is not { Required: { } expected, Output: { } fallback } basic
                || ReadRecordMapArm(secondary, function.Name) is not { Mode: null, Required: null, Output: { } fixedValue } flat
                || flat.Width >= basic.Width)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, RecordMapArm>(Comparer<Atom>.Create(CompareAtoms));
            foreach (Clause row in function.Clauses.Skip(1).SkipLast(3))
            {
                if (ReadRecordMapArm(row, function.Name) is not { Mode: { } selector, Nested: not null } arm
                    || arm.Width != basic.Width || !arm.Tag.Equals(basic.Tag) || !arms.TryAdd(selector, arm))
                {
                    return false;
                }
            }

            if (arms.Count < 2)
            {
                return false;
            }

            int primary = Label();
            var labels = arms.Keys.Reverse().ToDictionary(atom => atom, _ => Label());
            int plain = Label();
            int small = Label();
            int drop = Label();
            int other = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTupleArityDispatch(drop, [(flat.Width, small), (basic.Width, primary)], register: 1);
            Mark(primary);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitAtomTest(2, basic.Tag.Name, drop);
            owner.EmitTuplePart(1, basic.Left, 2);
            owner.EmitTuplePart(1, 2, 3);
            owner.EmitTuplePart(1, basic.Right, 4);
            owner.EmitTuplePart(1, 4, 1);
            EmitAtomMatrixSelection(3, plain, arms.Keys.Select(mode => (mode, labels[mode])));
            foreach (var (mode, arm) in arms.Reverse())
            {
                Mark(labels[mode]);
                owner.EmitRecordTest(
                    plain,
                    XRegisterTag,
                    1,
                    arm.Nested!,
                    arm.NestedWidth
                );
                Retain(arm, 3);
                EmitSavedTuplePart(
                    2,
                    arm.Projection,
                    XRegisterTag,
                    1
                );
                Build(
                    YRegisterTag,
                    0,
                    1,
                    null,
                    3
                );
            }

            Mark(plain);
            owner.EmitAtomTest(1, expected.Name, drop);
            Retain(basic, 2);
            Build(
                YRegisterTag,
                0,
                1,
                fallback,
                2
            );
            Mark(small);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitAtomTest(2, flat.Tag.Name, drop);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(flat.Tail, location);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            EmitSavedTuplePart(
                0,
                Math.Min(flat.Left, flat.Right),
                XRegisterTag,
                1
            );
            EmitSavedTuplePart(
                0,
                Math.Max(flat.Left, flat.Right),
                XRegisterTag,
                2
            );
            bool ordered = flat.Left < flat.Right;
            Build(
                XRegisterTag,
                ordered ? 1 : 2,
                ordered ? 2 : 1,
                fixedValue,
                1
            );
            Mark(drop);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, null);
            Mark(other);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void Retain(RecordMapArm arm, int size)
            {
                EmitFrameAllocation(5, size);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(4, 1);
                if (size == 3)
                {
                    SaveOutgoingX(1, 2);
                }

                EmitBranchCall(arm.Tail, location);
                EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            }

            void Build(
                int kind,
                int a,
                int b,
                Term? constant,
                int size
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.Operand(kind, a);
                owner.Operand(kind, b);
                if (constant is not null)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(size);
            }
        }
    }
}
