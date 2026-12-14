using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The extracted columns are pure only after the common tag and
        // arity check. Use the source register for its last read, then
        // break cycles using beam_ssa_codegen's parallel move ordering.
        private Action? PlanRecordProjectionTail(
            Expr.Call target,
            int inputs,
            int source,
            IReadOnlyDictionary<string, int> untouched,
            Func<Expr, int> readColumn
        )
        {
            if (!BindColumnCall(ref target) || target.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }

            var fields = new SortedDictionary<int, int>();
            var used = new HashSet<int>();
            var moves = new List<(int Destination, int Source)>();
            for (int destination = 0; destination < target.Arguments.Count; destination++)
            {
                Expr argument = target.Arguments[destination];
                if (argument is Expr.Variable name && untouched.TryGetValue(name.Name, out int input))
                {
                    if (!used.Add(input))
                    {
                        return null;
                    }

                    if (destination != input)
                    {
                        moves.Add((destination, input));
                    }
                }
                else
                {
                    int field = readColumn(argument);
                    if (field <= 0 || !fields.TryAdd(field, destination))
                    {
                        return null;
                    }
                }
            }

            if (fields.Count == 0 || used.Count != inputs - 1 || fields.Count + inputs >= FirstReservedXRegister)
            {
                return null;
            }

            int scratch = inputs;
            var reads = new List<(int Field, int Target)>();
            foreach (var (field, destination) in fields)
            {
                int register = reads.Count + 1 < fields.Count ? scratch++ : source;
                reads.Add((field, register));
                if (register != destination)
                {
                    moves.Add((destination, register));
                }
            }

            return () =>
            {
                foreach (var (field, output) in reads)
                {
                    owner.EmitTuplePart(source, field, output);
                }

                owner.EmitOrderedTailMoves(moves, []);
                EmitPreparedTail(target, location);
            };
        }

        private sealed record BoundRecordReads(
            Expr.RecordAccess First,
            int Source,
            Dictionary<string, int> Columns,
            Dictionary<string, int> Inputs
        );

        private static BoundRecordReads? ReadBoundRecordReads(Clause row, IReadOnlyList<Expr> bindings)
        {
            if (!HasUnconditionalParameters(row) || row.Patterns.Any(IsWildcard)
                || bindings.FirstOrDefault() is not Expr.Match
                {
                    Value: Expr.RecordAccess { Value: Expr.Variable input } first
                })
            {
                return null;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            int source = Array.IndexOf(names, input.Name);
            if (source < 0)
            {
                return null;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            var used = new HashSet<int>();
            foreach (var binding in bindings)
            {
                if (binding is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable name, Value: Expr.RecordAccess field
                    }
                    || IsWildcard(name) || names.Contains(name.Name)
                    || !IsFoldField(
                        field,
                        input.Name,
                        first.Name,
                        first.Arity
                    )
                    || field.Index <= 0 || field.Index >= first.Arity || !used.Add(field.Index)
                    || !fields.TryAdd(name.Name, field.Index))
                {
                    return null;
                }
            }

            return new(
                first,
                source,
                fields,
                names.Select((name, index) => (name, index)).Where(item => item.index != source)
                    .ToDictionary(item => item.name, item => item.index, StringComparer.Ordinal)
            );
        }

        private bool TryEmitBoundFieldTransfer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } row]
                || sequence.Items.ToArray() is not [.. var bindings, Expr.Call target]
                || ReadBoundRecordReads(row, bindings) is not { } fields
                || target.Arguments.Count != fields.Inputs.Count + fields.Columns.Count
                || PlanRecordProjectionTail(
                    target,
                    function.Arity,
                    fields.Source,
                    fields.Inputs,
                    expr => expr is Expr.Variable name ? fields.Columns.GetValueOrDefault(name.Name) : 0
                ) is not { } emit)
            {
                return false;
            }

            int failure = Label();
            var access = fields.First;
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                fields.Source,
                Term.A(access.Name),
                access.Arity
            );
            emit();
            EmitColumnRecordFailure(
                failure,
                access,
                XRegisterTag,
                fields.Source
            );

            return true;
        }

        private bool TryEmitRecordArityCalls(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 2
                || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            var branches = new SortedDictionary<int, (Atom Tag, Action Emit)>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var first, ..], Body: Expr.Call target }
                    || ReadEventRecord(first) is not { Alias: { } record, Fields.Count: 0 } shape
                    || !IndependentVariables(row.Patterns.Skip(1), record) || row.Patterns.Skip(1).Any(IsWildcard))
                {
                    return false;
                }

                var inputs = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()
                    .Select((parameter, index) => (parameter.Name, Index: index + 1))
                    .ToDictionary(item => item.Name, item => item.Index, StringComparer.Ordinal);

                int Column(Expr operand) => operand is Expr.RecordAccess field
                    && IsFoldField(
                        field,
                        record.Name,
                        shape.Tag.Name,
                        shape.Count
                    ) && field.Index < shape.Count
                    ? field.Index : 0;

                if (PlanRecordProjectionTail(
                    target,
                    function.Arity,
                    0,
                    inputs,
                    Column
                ) is not { } emit
                    || !branches.TryAdd(shape.Count, (shape.Tag, emit)))
                {
                    return false;
                }
            }

            int test = function.Arity;
            var arms = branches.Select(item => (Width: item.Key, Label: Label(), item.Value.Tag, item.Value.Emit)).ToArray();
            owner.EmitTupleArityDispatch(failure, arms.Select(arm => (arm.Width, arm.Label)).ToArray());
            foreach (var arm in arms.Reverse())
            {
                Mark(arm.Label);
                owner.EmitTuplePart(0, 0, test);
                owner.EmitAtomTest(test, arm.Tag.Name, failure);
                arm.Emit();
            }

            return true;
        }

        private bool TryEmitCapturedApplyPermutation(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: > 0 } closure
                || closure.CaptureCount + 1 != function.Arity
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable input, ..], Body: Expr.Call target } row]
                || !HasUnconditionalParameters(row) || row.Patterns.Any(IsWildcard)
                || ReadFixedApply(target) is not { Module: Expr.Variable module, Function: Expr.Literal name } call
                || module.Name != input.Name || call.Arguments.Count != closure.CaptureCount)
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            var moves = new List<(int Destination, int Source)> { (call.Arguments.Count, 0) };
            var used = new HashSet<int>();
            for (int index = 0; index < call.Arguments.Count; index++)
            {
                int source = call.Arguments[index] is Expr.Variable variable ? Array.IndexOf(parameters, variable.Name) : -1;
                if (source < 1 || !used.Add(source))
                {
                    return false;
                }

                if (index != source)
                {
                    moves.Add((index, source));
                }
            }

            EmitFrameAllocation(function.Arity, 0);
            owner.EmitOrderedTailMoves(moves, [(function.Arity, name.Value)]);
            owner.EmitCallLine(target, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, 0);

            return true;
        }
    }
}
