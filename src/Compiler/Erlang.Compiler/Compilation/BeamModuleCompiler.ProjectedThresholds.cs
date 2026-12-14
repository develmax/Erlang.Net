using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedThreshold(
            Atom Key,
            Expr.RecordAccess Field,
            Expr.Binary? Adjustment,
            Expr.Binary Offset,
            Integer Step,
            Atom Tag,
            Term Rejected
        );

        private static ProjectedThreshold? ReadProjectedThreshold(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable input, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable size,
                            Value: Expr.RecordAccess { Value: Expr.Variable source } field
                        }, Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable left, Right: Expr.Variable right },
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom tag }, var first, Expr.Binary
                                    {
                                        Operator: ErlangOperators.Minus, Left: Expr.Variable limit, Right: Expr.Literal { Value: Integer step }
                                    } offset,
                                    Expr.Variable last]
                                }
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var rejected }]
                        }]
                    }
                }
                || !DistinctBindings(input, data, size) || data.Name != source.Name || input.Name != left.Name || size.Name != right.Name
                || size.Name != limit.Name || size.Name != last.Name || !TryFoldSourceConstant(rejected, out var failure))
                return null;

            if (first is Expr.Variable direct && direct.Name == input.Name)
                return new(
                    key,
                    field,
                    null,
                    offset,
                    step,
                    tag,
                    failure
                );

            return first is Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable bound, Right: Expr.Variable extra } delta
                && bound.Name == size.Name && extra.Name == input.Name ? new(
                    key,
                    field,
                    delta,
                    offset,
                    step,
                    tag,
                    failure
                ) : null;
        }

        private bool TryEmitProjectedThresholds(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [var first, var second,
                {
                    Patterns: [Erlang.Pattern.Variable start, Erlang.Pattern.Variable end, Erlang.Pattern.Variable data],
                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable lo, Right: Expr.Variable hi },
                    Body: Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable source } field, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable size], Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Less,
                                Left: Expr.Variable from, Right: Expr.Variable limit
                            }, Body: Expr.Case
                            {
                                Value: Expr.RecordAccess again, Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Variable bound], Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Less,
                                        Left: Expr.Variable to, Right: Expr.Variable max
                                    }, Body: Expr.Tuple
                                    {
                                        Items: [Expr.Literal { Value: Atom tag },
                                            Expr.Variable a, Expr.Variable b, Expr.RecordAccess returned]
                                    }
                                },
                                {
                                    Patterns: [Erlang.Pattern.Variable cap], Guard: null, Body: Expr.Tuple
                                    {
                                        Items: [Expr.Literal { Value: Atom accepted },
                                        Expr.Variable c, Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus, Left: Expr.Variable original,
                                            Right: Expr.Literal { Value: Integer step }
                                        } adjust, Expr.Variable retained]
                                    }
                                }]
                            }
                        },
                        { Patterns: [Erlang.Pattern.Variable unused], Guard: null, Body: var invalid }]
                    }
                },
                { Patterns.Count: 3, Guard: null, Body: var other } fallback]
                || !IndependentVariables(fallback.Patterns) || !DistinctBindings(
                    start,
                    end,
                    data,
                    size,
                    bound
                ) || !DistinctBindings(
                    start,
                    end,
                    data,
                    size,
                    cap
                )
                || !IndependentVariables(
                    [unused],
                    start,
                    end,
                    data
                ) || !SameField(field, again) || !SameField(field, returned)
                || lo.Name != start.Name || hi.Name != end.Name || data.Name != source.Name || start.Name != from.Name || limit.Name != size.Name
                || end.Name != to.Name || bound.Name != max.Name || a.Name != start.Name || b.Name != end.Name || c.Name != start.Name
                || original.Name != cap.Name || retained.Name != cap.Name || !TryFoldSourceConstant(invalid, out var bad)
                || !TryFoldSourceConstant(other, out var reversed) || ReadProjectedThreshold(first) is not { } x || ReadProjectedThreshold(second) is not { } y
                || x.Key.Equals(y.Key) || !x.Rejected.Equals(y.Rejected))
                return false;

            int later = Label();
            int earlier = Label();
            int reject = Label();
            int numeric = Label();
            int clamp = Label();
            int outside = Label();
            int malformed = Label();
            var failures = new List<(int Label, Expr.RecordAccess Source)>();
            EmitTagPair(
                0,
                x.Key,
                earlier,
                y.Key,
                later,
                numeric
            );
            Threshold(y, later);
            Threshold(x, earlier);
            Mark(reject);
            owner.EmitConstant(x.Rejected, 0);
            owner.instructions.WriteByte(Return);
            Mark(numeric);
            owner.Op(IsGreaterOrEqual, LabelTag, malformed);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            Project(field, 2);
            Less(0, 2, outside);
            Less(1, 2, clamp);
            Reply(
                tag,
                0,
                1,
                2
            );
            Mark(clamp);
            var at = location;
            owner.EmitArithmeticLine(adjust.SourceLine, ref at);
            EmitCheckedArithmetic(adjust.Operator, 3);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            Reply(
                accepted,
                0,
                1,
                2
            );
            Mark(outside);
            owner.EmitConstant(bad, 0);
            owner.instructions.WriteByte(Return);
            Mark(malformed);
            owner.EmitConstant(reversed, 0);
            owner.instructions.WriteByte(Return);
            foreach (var (label, read) in failures)
            {
                Mark(label);
                if (read.SourceLine > 0)
                    owner.EmitLine(new BeamSourceLocation(read.PreprocessorFile ?? location.File, read.SourceLine));

                owner.Op(BadRecord, XRegisterTag, 2);
            }

            return true;

            void Threshold(ProjectedThreshold row, int label)
            {
                Mark(label);
                Project(row.Field, 0);
                Less(1, 0, reject);
                var last = location;
                if (row.Adjustment is { } delta)
                {
                    owner.EmitArithmeticLine(delta.SourceLine, ref last);
                    EmitCheckedArithmetic(delta.Operator, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 1);
                }

                owner.EmitArithmeticLine(row.Offset.SourceLine, ref last);
                EmitCheckedArithmetic(row.Offset.Operator, 2);
                if (row.Adjustment is null)
                    owner.Operand(XRegisterTag, 0);
                else
                    owner.EmitTypedRegister(0, NumberTypeBits);

                owner.LiteralOperand(row.Step);
                owner.Operand(XRegisterTag, 2);
                Reply(
                    row.Tag,
                    1,
                    2,
                    0
                );
            }

            void Project(Expr.RecordAccess read, int destination)
            {
                int failure = Label();
                failures.Add((failure, read));
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    Term.A(read.Name),
                    read.Arity
                );
                owner.EmitTuplePart(2, read.Index, destination);
            }

            void Less(int left, int right, int failure)
            {
                owner.Op(IsLess, LabelTag, failure);
                owner.Operand(XRegisterTag, left);
                owner.Operand(XRegisterTag, right);
            }

            void Reply(
                Atom result,
                int lower,
                int upper,
                int total
            )
            {
                EmitOwnedRecordHeap(5, 3);
                owner.EmitTagMatchTuple(
                    0,
                    (AtomTag, owner.Intern(result.Name)),
                    (XRegisterTag, lower),
                    (XRegisterTag, upper),
                    (XRegisterTag, total)
                );
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
