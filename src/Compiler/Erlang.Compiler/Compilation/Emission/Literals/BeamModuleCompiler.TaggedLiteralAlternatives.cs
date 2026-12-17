using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedPairKeys(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [_, _, .., var converted, var identity]
                || converted is not
                {
                    Guard: Expr.Call atomGuard,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable data] }],
                    Body: Expr.Tuple
                    {
                        Items: [
                            Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable source] } convert,
                            Expr.Variable carried]
                    }
                }
                || !DistinctBindings(key, data) || source.Name != key.Name || carried.Name != data.Name
                || !ProvesUnaryGuard(atomGuard, key.Name, AutoImportNames.IsAtom)
                || ReadEntryCall(convert, [key.Name]) is not { } entry
                || identity is not
                {
                    Guard: Expr.Call listGuard,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable value] }],
                    Body: Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second] }
                }
                || !DistinctBindings(list, value) || first.Name != list.Name || second.Name != value.Name
                || !ProvesUnaryGuard(listGuard, list.Name, AutoImportNames.IsList))
            {
                return false;
            }

            var results = new Dictionary<Atom, Term>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                        }],
                        Body: Expr.Tuple { Items: [var replacement, Expr.Variable payload] }
                    }
                    || IsWildcard(field) || field.Name != payload.Name
                    || !TryFoldSourceConstant(replacement, out var literal) || !results.TryAdd(tag, literal))
                {
                    return false;
                }
            }

            // Match the common tuple once. The identity arm and function_clause
            // both need the original X0, so neither field can overwrite it.
            int fallback = Label();
            int last = Label();
            var cases = results.Keys.Order(Comparer<Atom>.Create(CompareAtoms)).Select(tag => (Key: tag, Target: Label())).ToArray();
            EmitProjectionTest(IsTuple, 0, failure);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, fallback, cases);
            foreach (var branch in cases.Reverse())
            {
                Mark(branch.Target);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(results[branch.Key]);
                owner.Operand(XRegisterTag, 2);
                owner.instructions.WriteByte(Return);
            }

            Mark(fallback);
            EmitProjectionTest(IsAtom, 1, last);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(entry);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(last);
            EmitProjectionTest(IsList, 1, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitTaggedLiteralAlternatives(FunctionDefinition function)
        {
            if (TryEmitGuardedPairKeys(function, owner.nextLabel - 2))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [_, .., { Guard: null, Patterns: [Erlang.Pattern.Variable other] } fallback]
                || ReadSingletonTarget(fallback.Body, other, 0) is not { } alternate)
                return false;

            var atoms = new Dictionary<Atom, Action>();
            var tuples = new Dictionary<Atom, Action>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Guard is not null)
                    return false;

                if (row.Patterns is [Erlang.Pattern.Literal { Value: Atom name }] && TryFoldSourceConstant(row.Body, out var value))
                {
                    if (!atoms.TryAdd(name, () =>
                    {
                        owner.EmitConstant(value, 0);
                        owner.instructions.WriteByte(Return);
                    }))
                        return false;
                }
                else if (row.Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                }]
                    || ReadSingletonTarget(row.Body, field, 2) is not { } emit || !tuples.TryAdd(tag, emit))
                    return false;
            }

            if (tuples.Count < 2 || atoms.Count < 2)
                return false;

            int literal = Label();
            int miss = Label();
            EmitProjectionTest(IsTuple, 0, literal);
            owner.Op(TestArity, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitRows(1, tuples);
            Mark(literal);
            EmitRows(0, atoms);
            Mark(miss);
            alternate();

            return true;

            void EmitRows(int register, Dictionary<Atom, Action> rows)
            {
                var cases = rows.Keys.Order(Comparer<Atom>.Create(CompareAtoms)).Select(key => (Key: key, Target: Label())).ToArray();
                EmitAtomMatrixSelection(register, miss, cases);
                foreach (var branch in cases.Reverse())
                {
                    Mark(branch.Target);
                    rows[branch.Key]();
                }
            }

            Action? ReadSingletonTarget(Expr body, Erlang.Pattern.Variable input, int register)
            {
                if (IsWildcard(input) || body is not Expr.Call
                    {
                        Arguments: [var format, Expr.List
                        {
                            Tail: null, Items: [Expr.Variable arg]
                        }]
                    } call || arg.Name != input.Name
                    || !TryFoldSourceConstant(format, out var pattern) || !TryResolveOrdinaryCallTarget(call, out _))
                    return null;

                return () =>
                {
                    EmitOwnedRecordHeap(ConsHeapWords, register + 1);
                    EmitWindowSingleton(XRegisterTag, register, 1);
                    owner.EmitConstant(pattern, 0);
                    EmitPreparedTail(call, location);
                };
            }
        }
    }
}
