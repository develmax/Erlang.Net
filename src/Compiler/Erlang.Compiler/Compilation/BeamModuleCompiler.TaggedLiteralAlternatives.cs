using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedLiteralAlternatives(FunctionDefinition function)
        {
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
