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

        private bool TryEmitClosedReasonSelection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                    }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable saved, Expr.Tuple
                        {
                            Items: [var prefix,
                        Expr.List { Tail: null, Items: [Expr.Call transform] }]
                        }]
                    } recurse
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable reason],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [var category, Expr.Variable value, Expr.Variable detail] }] } thrown
                }]
                || !DistinctBindings(context, payload) || !DistinctBindings(input, reason)
                || saved.Name != context.Name || value.Name != input.Name || detail.Name != reason.Name
                || !HasOrdinaryClosedTryTarget(recurse) || recurse.Function != function.Name
                || !MatchesVariables(transform.Arguments, payload) || !TryResolveOrdinaryCallTarget(transform, out _)
                || !TryFoldSourceConstant(prefix, out var title) || !TryFoldSourceConstant(category, out var kind)
                || ReadStackFreeThrow(thrown) is not { } raise)
            {
                return false;
            }

            var rows = new List<(Atom Key, Term Argument, Expr.Call Tail)>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable arg, Erlang.Pattern.Literal { Value: Atom key }],
                        Body: Expr.Call { Arguments: [Expr.Variable forwarded, var replacement] } tail
                    }
                    || IsWildcard(arg) || forwarded.Name != arg.Name || tail.Function != function.Name
                    || !HasOrdinaryClosedTryTarget(tail) || !TryFoldSourceConstant(replacement, out var literal)
                    || literal is not TupleTerm || rows.Any(r => r.Key.Name == key.Name))
                {
                    return false;
                }
                rows.Add((key, literal, tail));
            }

            // A final atom comparison can disappear only when all edges,
            // including recursive calls, supply a tuple or a covered atom.
            if (rows.Count == 0 || !HasOnlyLocalCalls(
                function,
                2,
                (_, call) => call.Arguments[1] is Expr.Tuple
                || TryFoldSourceConstant(call.Arguments[1], out var term)
                    && (term is TupleTerm || term is Atom atom && rows.Any(r => r.Key.Name == atom.Name))
            ))
            {
                return false;
            }

            int atoms = Label();
            int fallback = Label();
            owner.Op(IsTuple, LabelTag, atoms);
            owner.EmitTypedRegister(1, AtomTypeBits | TupleTypeBits);
            EmitDetailRecordTest(
                1,
                2,
                tag,
                fallback,
                TupleTypeBits
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(1, 1, 0);
            EmitBranchCall(transform, location);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(title);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            EmitTerminalCallTail(
                recurse,
                null,
                true,
                1
            );

            Mark(fallback);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(kind);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitPreparedTail(raise, location);

            Mark(atoms);
            rows.Sort((a, b) => CompareAtoms(b.Key, a.Key));
            for (int i = 0; i < rows.Count; i++)
            {
                int next = i + 1 < rows.Count ? Label() : 0;
                if (next != 0)
                {
                    EmitExactInput(1, rows[i].Key, next);
                }

                owner.EmitConstant(rows[i].Argument, 1);
                EmitPreparedTail(rows[i].Tail, location);
                if (next != 0)
                {
                    Mark(next);
                }
            }

            return true;
        }

        private void EmitExactInput(int inputRegister, Term expected, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, inputRegister);
            owner.LiteralOperand(expected);
        }
    }
}
