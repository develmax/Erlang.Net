using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedListOutput(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity < 4 || function.Arity + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable sink,
                        Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail }, ..] parameters,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [Expr.Variable target, Expr.Call format, Expr.List { Tail: null } row] } write, Expr.Call next]
                    }
                },
                { Guard: null, Patterns: [_, Erlang.Pattern.List { Items: [], Tail: null }, ..] empty, Body: var result }]
                || !IndependentVariables([empty[0], .. empty.Skip(2)]) || !TryFoldSourceConstant(result, out var complete)
                || parameters.Skip(2).Any(p => p is not Erlang.Pattern.Variable) || target.Name != sink.Name
                || ReadEventRecord(head) is not { Alias: null } record || row.Items is not [Expr.Variable, .., Expr.Call]
                || new[] { write, format, next }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }
            var inputs = parameters.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] bindings = [sink, tail, .. inputs];
            if (!DistinctBindings(bindings) || bindings.Any(v => record.Fields.ContainsKey(v.Name))
                || !MatchesVariables(format.Arguments, inputs) || !MatchesVariables(next.Arguments, bindings))
            {
                return false;
            }

            var conversions = new List<(Expr.Call Call, int Index, int Arg)>();
            var direct = new SortedSet<int>();
            var columns = new List<(int Direct, int Conversion)>();
            foreach (var expr in row.Items)
            {
                if (expr is Expr.Variable source && record.Fields.TryGetValue(source.Name, out int directIndex))
                {
                    columns.Add((directIndex, -1));
                    direct.Add(directIndex);
                }
                else if (expr is Expr.Call { Arguments: [Expr.Variable field, Expr.Variable arg] } call
                    && TryResolveOrdinaryCallTarget(call, out _) && record.Fields.TryGetValue(field.Name, out int index)
                    && inputs.Any(input => input.Name == arg.Name))
                {
                    int position = Array.FindIndex(inputs, input => input.Name == arg.Name);
                    columns.Add((-1, conversions.Count));
                    conversions.Add((call, index, position));
                }
                else
                {
                    return false;
                }
            }

            int temp = conversions.Count;
            int arity = function.Arity;
            int frame = temp + arity + 1;
            if (direct.Count >= FirstReservedXRegister || frame >= FirstReservedXRegister)
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(1, done);
            owner.EmitListParts(
                1,
                XRegisterTag,
                arity,
                XRegisterTag,
                arity + 1
            );
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                arity,
                record.Tag,
                record.Count
            );
            EmitFrameAllocation(arity + 2, frame);
            EmitFrameInitialization(0, temp);
            SaveOutgoingX(arity, temp);
            SaveOutgoingX(arity + 1, temp + 1);
            for (int i = arity - 1; i >= 2; --i)
            {
                SaveOutgoingX(i, frame - i);
            }
            SaveOutgoingX(0, frame - 1);
            // Shift the forwarded arguments by two. Each chain is independent.
            for (int start = 1; start >= 0; --start)
            {
                for (int i = start; i < inputs.Length; i += 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 2,
                        XRegisterTag,
                        i
                    );
                }
            }
            var at = EmitBranchCall(format, location);
            for (int i = 0; i < temp; i++)
            {
                var (call, index, position) = conversions[i];
                owner.EmitTuplePart(
                    temp,
                    index,
                    1,
                    YRegisterTag
                );
                SaveOutgoingX(0, temp - 1 - i);
                ReloadOutgoingY(frame - 2 - position, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                at = EmitBranchCall(call, at);
            }

            EmitOwnedRecordHeap(columns.Count * ConsHeapWords, 1);
            var registers = new Dictionary<int, int>();
            foreach (int index in direct)
            {
                int register = registers.Count + 1;
                registers.Add(index, register);
                owner.EmitTuplePart(
                    temp,
                    index,
                    register,
                    YRegisterTag
                );
            }
            for (int i = columns.Count - 1; i >= 0; --i)
            {
                var (index, conversion) = columns[i];
                int tag = conversion < 0 || conversion == temp - 1 ? XRegisterTag : YRegisterTag;
                int source = conversion < 0 ? registers[index] : conversion == temp - 1 ? 0 : temp - 2 - conversion;
                EmitBranchCons(() => owner.Operand(tag, source), i == columns.Count - 1 ? null : 0, i == 0 ? 2 : 0);
            }
            ReloadOutgoingY(temp - 1, 1);
            EmitRangeTrim(temp + 1, arity);
            ReloadOutgoingY(arity - 1, 0);
            at = EmitBranchCall(write, at);
            ReloadOutgoingY(0, 1);
            for (int i = arity - 1; i >= 2; --i)
            {
                ReloadOutgoingY(arity - i, i);
            }
            ReloadOutgoingY(arity - 1, 0);
            EmitRetiredBranch(next, arity, at);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.EmitLiteralReturn(complete);

            return true;
        }
    }
}
