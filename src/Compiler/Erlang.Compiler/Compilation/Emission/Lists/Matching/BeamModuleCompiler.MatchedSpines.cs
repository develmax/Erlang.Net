using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private List<ListMapperCall>? ReadTotalSpineMapper(FunctionDefinition function)
        {
            if (function.Arity != 1 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable value], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.List { Items: [Expr.Call select], Tail: Expr.Call recursion }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable stop], Body: Expr.Variable empty }]
                || !DistinctBindings(value, tail) || IsWildcard(stop) || stop.Name != empty.Name
                || !IsThreadEdge(recursion, function) || !MatchesVariables(recursion.Arguments, tail))
            {
                return null;
            }

            var stages = new List<ListMapperCall>();

            return AppendListMapperCalls(select, value.Name, stages)
                && stages.All(stage => TryResolveOrdinaryCallTarget(stage.Call, out _)) ? stages : null;
        }

        private bool TryEmitTotalSpineMapper(FunctionDefinition function)
        {
            if (!(function.IsRecursiveListMapper || function.HasNilTerminatedMapperResult) || ReadTotalSpineMapper(function) is not { } stages
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitListMapperCalls(stages, location);
            owner.EmitMappingResult(entry, at == location ? null : location);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record MatchedMappedList(
            Expr.Match Match,
            Expr.Call Call,
            Term Source,
            Erlang.Pattern.Variable[] Results
        );

        private bool TryEmitMatchedMappedLists(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence { Items: [_, _, .., var output] steps }
                }])
            {
                return false;
            }

            var product = output is Expr.RecordConstruction { Wildcard: null } record
                ? RecordExpressions.Create(record) : output as Expr.Tuple;
            if (product is null)
            {
                return false;
            }

            var lists = new List<MatchedMappedList>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var step in steps.SkipLast(1))
            {
                if (step is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.List { Items: { Count: > 0 } results, Tail: null },
                        Value: Expr.Call { Arguments: [var input] } call
                    } match
                    || !HasOrdinaryClosedTryTarget(call) || ReadTotalSpineMapper(localFunctions[(call.Function, 1)]) is null
                    || !TryFoldSourceConstant(input, out var source) || source is not Cons
                    || results.Any(result => result is not Erlang.Pattern.Variable variable || IsWildcard(variable) || !names.Add(variable.Name)))
                {
                    return false;
                }

                // A nonempty proper input and an unconditional one-cell mapper
                // prove a first cell and a proper tail. Keep later length tests
                // and retain the entire result in X0 for the badmatch.
                Term suffix = source;
                while (suffix is Cons cell)
                {
                    suffix = cell.Tail;
                }
                if (suffix is not Nil)
                {
                    return false;
                }
                lists.Add(new(
                    match,
                    call,
                    source,
                    results.Cast<Erlang.Pattern.Variable>().ToArray()
                ));
            }

            int last = lists.Count - 1;
            int frame = names.Count - lists[last].Results.Length;
            int live = lists[last].Results.Length + 2;
            if (frame >= FirstReservedXRegister || live >= FirstReservedXRegister
                || !names.SetEquals(product.Items.OfType<Expr.Variable>().Select(input => input.Name))
                || product.Items.Any(field => field is not Expr.Variable && !TryFoldSourceConstant(field, out _)))
            {
                return false;
            }

            var fields = new Dictionary<string, (int Tag, int Register)>(StringComparer.Ordinal);
            int[] bad = lists.Select(_ => Label()).ToArray();
            int slot = frame;
            var at = location;
            EmitFrameAllocation(0, frame);
            EmitFrameInitialization(0, frame);
            for (int i = 0; i <= last; i++)
            {
                var row = lists[i];
                owner.EmitConstant(row.Source, 0);
                at = EmitBranchCall(row.Call, at);
                int tail = i == last ? 2 : 1;
                for (int j = 0; j < row.Results.Length; j++)
                {
                    if (j != 0)
                    {
                        owner.EmitNonemptyList(tail, bad[i]);
                    }
                    int tag = i == last ? XRegisterTag : YRegisterTag;
                    int register = i != last ? --slot : j == 0 ? 1 : j + 2;
                    fields.Add(row.Results[j].Name, (tag, register));
                    owner.EmitListParts(
                        j == 0 ? 0 : tail,
                        tag,
                        register,
                        XRegisterTag,
                        tail
                    );
                }
                owner.Op(IsNil, LabelTag, bad[i]);
                owner.EmitTypedRegister(tail, ProperListTypeBits);
            }

            EmitOwnedRecordHeap(1 + product.Items.Count, live);
            owner.EmitTupleHeader(XRegisterTag, product.Items.Count);
            foreach (var field in product.Items)
            {
                if (field is Expr.Variable input)
                {
                    var target = fields[input.Name];
                    owner.Operand(target.Tag, target.Register);
                }
                else
                {
                    TryFoldSourceConstant(field, out var value);
                    owner.LiteralOperand(value);
                }
            }
            owner.EmitFrameReturn(frame);
            for (int i = last; i >= 0; i--)
            {
                EmitColumnMatchFailure(
                    bad[i],
                    lists[i].Match,
                    XRegisterTag,
                    0
                );
            }

            return true;
        }
    }
}
