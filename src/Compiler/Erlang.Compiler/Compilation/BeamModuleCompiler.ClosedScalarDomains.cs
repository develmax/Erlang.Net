using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A private selector fed exclusively by unsigned one-bit
        // projections cannot reach a third value or a function_clause.
        private bool TryEmitBitChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer { Value.IsZero: true } },
                    Erlang.Pattern.Variable left, var skip], Body: Expr.Variable yes
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer { Value.IsOne: true } },
                    var unused, Erlang.Pattern.Variable right], Body: Expr.Variable no
                }]
                || !IsWildcard(skip) || !IsWildcard(unused) || IsWildcard(left) || IsWildcard(right)
                || left.Name != yes.Name || right.Name != no.Name || !HasOnlyLocalCalls(function, 3, FromBit))
            {
                return false;
            }

            int alternative = Label();
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.I(0));
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(alternative);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            static bool FromBit(FunctionDefinition caller, Expr.Call call) =>
                call.Arguments[0] is Expr.Variable bit && caller.Clauses.Any(row => ReferenceEquals(row.Body, call)
                    && row.Patterns.OfType<BitPattern>().SelectMany(pattern => pattern.Segments).Any(segment =>
                        segment is
                        {
                            Value: Erlang.Pattern.Variable field, Specification:
                            {
                                Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit, Signed: false,
                                Size: Expr.Literal { Value: Integer { Value.IsOne: true } }
                            }
                        }
                        && bit.Name == field.Name && !IsWildcard(field)));
        }

        private bool TryEmitEmptyBinaryColumn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (2 or 3)
                || function.Clauses is not [..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, ..] args,
                    Body: Expr.Call { Arguments: [Expr.Variable arg] } tail
                }]
                || !args.Skip(1).All(IsWildcard) || IsWildcard(input) || input.Name != arg.Name)
            {
                return false;
            }

            if (tail.Function == AutoImportNames.BinaryToInteger && owner.ResolvesErlangBif(tail))
            {
                tail = tail with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindColumnCall(ref tail))
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [var zero, Erlang.Pattern.Variable defaultArg],
                    Body: Expr.Variable result
                }, _]
                && Empty(zero) && !IsWildcard(defaultArg) && defaultArg.Name == result.Name)
            {
                int more = Label();
                EmitExactInput(0, new BitString([]), more);
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
                Mark(more);
                EmitPreparedTail(tail, location);

                return true;
            }

            if (function.Clauses.Count < 3 || function.Clauses[^2] is not
                {
                    Guard: null,
                    Patterns: [var empty, ..] defaults, Body: var other
                }
                || !Empty(empty) || !defaults.Skip(1).All(IsWildcard) || !TryFoldSourceConstant(other, out var fallback))
            {
                return false;
            }

            // Only disjoint literal products can be removed as redundant
            // without changing the priority of another row.
            var tests = new List<(Atom? Tag, Atom Key, Term Expected, Term Answer)>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [var first, .., MapPattern
                        {
                            Fields: [
                            { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Literal literal }]
                        }]
                    }
                    || !Empty(first) || !TryFoldSourceConstant(row.Body, out var answer)
                    || function.Arity == 3 && row.Patterns[1] is not Erlang.Pattern.Literal { Value: Atom })
                {
                    return false;
                }

                var tag = function.Arity == 3 ? (Atom)((Erlang.Pattern.Literal)row.Patterns[1]).Value : null;
                if (tests.Any(test => !test.Key.Equals(key) || Equals(test.Tag, tag) && test.Expected.Equals(literal.Value)))
                {
                    return false;
                }

                tests.Add((tag, key, literal.Value, answer));
            }

            if (tests.Where(test => !test.Answer.Equals(fallback)).ToArray() is not [var selected])
            {
                return false;
            }

            int bad = Label();
            int nonempty = Label();
            int absent = Label();
            int context = function.Arity;
            owner.Op(StartBinaryMatch, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, context);
            owner.Operand(XRegisterTag, context);
            EmitBitMatchHeader(
                context,
                nonempty,
                2,
                0,
                null
            );
            if (selected.Tag is { } match)
            {
                owner.EmitAtomTest(1, match.Name, absent);
            }

            EmitProjectionTest(IsMap, context - 1, absent);
            EmitKnownMapFields(
                XRegisterTag,
                context - 1,
                absent,
                (selected.Key, XRegisterTag, 0)
            );
            EmitExactInput(0, selected.Expected, absent);
            owner.EmitLiteralReturn(selected.Answer);
            Mark(absent);
            owner.EmitLiteralReturn(fallback);
            Mark(nonempty);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, context + 1);
            EmitPreparedTail(tail, location);
            Mark(bad);
            EmitPreparedTail(tail, new BeamSourceLocation(tail.PreprocessorFile ?? location.File, tail.SourceLine));

            return true;

            static bool Empty(Pattern pattern) => pattern is BitPattern { Segments.Count: 0 }
                or Erlang.Pattern.Literal { Value: BitString { BitLength: 0 } };
        }

        private void EmitExactInput(int inputRegister, Term expected, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, inputRegister);
            owner.LiteralOperand(expected);
        }
    }
}
