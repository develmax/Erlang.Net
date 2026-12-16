using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NamedResultCall(Expr.Call Call, Term[] Constants, bool TakesResult);

        private bool TryEmitNamedResults(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Body: Expr.Sequence { Items: [.., Expr.List { Tail: null } output] } body } row]
                || row.Patterns.Count > 1 || row.Patterns.Count == 1 && row.Patterns[0] is not Erlang.Pattern.Variable
                || body.Items.Count < 3 || body.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }
            var input = row.Patterns.FirstOrDefault() as Erlang.Pattern.Variable;
            var defined = new HashSet<string>(StringComparer.Ordinal);
            if (input is not null && (IsWildcard(input) || !defined.Add(input.Name)))
            {
                return false;
            }
            var operations = new List<List<NamedResultCall>>();
            var names = new List<string>();
            Expr.Match? pair = null;
            int count = body.Items.Count - 1;
            for (int i = 0; i < count; ++i)
            {
                if (body.Items[i] is not Expr.Match { Value: Expr.Call call } match)
                {
                    return false;
                }
                if (match.Pattern is Erlang.Pattern.Variable variable && !IsWildcard(variable) && defined.Add(variable.Name))
                {
                    names.Add(variable.Name);
                }
                else if (input is null && i == count - 1 && match.Pattern is Erlang.Pattern.Tuple
                {
                    Items: [
                        Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                }
                    && DistinctBindings(left, right) && defined.Add(left.Name) && defined.Add(right.Name))
                {
                    pair = match;
                    names.Insert(0, right.Name);
                    names.Insert(0, left.Name);
                }
                else
                {
                    return false;
                }
                var stages = new List<NamedResultCall>();
                bool usesInput = input is not null && i == count - 1;
                if (!ReadCall(call, stages, usesInput))
                {
                    return false;
                }
                operations.Add(stages);
            }

            if (ReadNamedResults(output, names) is not { } keys)
            {
                return false;
            }
            int frame = count - 1;
            EmitFrameAllocation(function.Arity, frame);
            if (frame > function.Arity)
            {
                EmitFrameInitialization(0, frame - function.Arity);
            }
            if (input is not null)
            {
                SaveOutgoingX(0, frame - 1);
            }
            var at = location;
            for (int i = 0; i < count; ++i)
            {
                if (i == frame && input is not null)
                {
                    owner.Op(Swap, YRegisterTag, frame - 1);
                    owner.Operand(XRegisterTag, 0);
                }
                foreach (var op in operations[i])
                {
                    for (int j = op.Constants.Length - 1; j >= 0; j--)
                    {
                        owner.EmitConstant(op.Constants[j], j + (op.TakesResult ? 1 : 0));
                    }
                    at = EmitBranchCall(op.Call, at);
                }
                if (i < frame && (input is null || i + 1 < frame))
                {
                    SaveOutgoingX(0, i);
                }
            }
            int reject = 0;
            if (pair is not null)
            {
                reject = Label();
                owner.EmitTupleCheck(0, 2, reject);
            }
            EmitOwnedRecordHeap(keys.Length * (3 + ConsHeapWords), 1);
            if (pair is not null)
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
            }
            int? tail = null;
            for (int i = keys.Length - 1; i >= 0; --i)
            {
                bool liveX = pair is null ? i == frame : i < 2;
                int source = pair is null ? (liveX ? 0 : i) : (liveX ? 1 - i : i - 2);
                int temp = liveX ? source : pair is null ? 1 : tail == 2 ? 3 : 2;
                int dest = pair is not null && i >= 2 ? 2 : 0;
                EmitNamedResult(
                    keys[i],
                    liveX ? XRegisterTag : YRegisterTag,
                    source,
                    temp,
                    tail,
                    dest
                );
                tail = dest;
            }
            owner.EmitFrameReturn(frame);
            if (pair is not null)
            {
                Mark(reject);
                if (pair.SourceLine > 0 && (pair.SourceLine != at.Line || pair.PreprocessorFile is not null && pair.PreprocessorFile != at.File))
                {
                    owner.EmitLine(new(pair.PreprocessorFile ?? location.File, pair.SourceLine));
                }
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;

            bool ReadCall(Expr.Call call, List<NamedResultCall> stages, bool usesInput)
            {
                if (!TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return false;
                }
                bool takesResult = usesInput || call.Arguments is [Expr.Call, ..];
                if (usesInput && (call.Arguments is not [Expr.Variable used, ..] || used.Name != input?.Name)
                    || call.Arguments is [Expr.Call nested, ..] && !ReadCall(nested, stages, false))
                {
                    return false;
                }
                var constants = new List<Term>();
                foreach (var argument in call.Arguments.Skip(takesResult ? 1 : 0))
                {
                    if (!TryFoldSourceConstant(argument, out var constant))
                    {
                        return false;
                    }
                    constants.Add(constant);
                }
                stages.Add(new(call with { Module = module }, constants.ToArray(), takesResult));

                return true;
            }
        }

        private static Term[]? ReadNamedResults(Expr.List output, IReadOnlyList<string> names)
        {
            if (output.Tail is not null || output.Items.Count != names.Count)
            {
                return null;
            }
            var keys = new Term[names.Count];
            for (int index = 0; index < names.Count; ++index)
            {
                if (output.Items[index] is not Expr.Tuple { Items: [Expr.Literal key, Expr.Variable value] }
                    || names[index] != value.Name)
                {
                    return null;
                }
                keys[index] = key.Value;
            }

            return keys;
        }

        private void EmitNamedResult(
            Term key,
            int tag,
            int index,
            int temp,
            int? tail,
            int target
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2, temp);
            owner.LiteralOperand(key);
            owner.Operand(tag, index);
            EmitBranchCons(() => owner.Operand(XRegisterTag, temp), tail, target);
        }

        private bool TryEmitProperListAppend(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var end },
                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable only], Tail: null }], Body: Expr.Call last },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call convert, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Call recurse
                        }
                    } append
                }]
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(end, out var empty) || empty is not Nil
                || IsWildcard(only) || !DistinctBindings(head, tail) || !MatchesVariables(last.Arguments, only)
                || !MatchesVariables(convert.Arguments, head) || !MatchesVariables(recurse.Arguments, tail)
                || !TryResolveOrdinaryCallTarget(last, out var final) || !TryResolveOrdinaryCallTarget(convert, out var method)
                || !TryResolveOrdinaryCallTarget(recurse, out var module) || module is not null || recurse.Function != function.Name
                || ReadFoldedSeparator(separator) is not { } prefix)
            {
                return false;
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
            {
                if (caller.Name == function.Name && caller.Arity == 1)
                {
                    return ReferenceEquals(site, recurse);
                }
                if (caller.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable tuple],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable list,
                                Value: Expr.Call { Function: AutoImportNames.TupleToList } unpack
                            }, Expr.Call invoke]
                        }
                    }]
                    || !DistinctBindings(tuple, list) || !ReferenceEquals(site, invoke) || !owner.ResolvesErlangBif(unpack)
                    || !MatchesVariables(unpack.Arguments, tuple) || !MatchesVariables(site.Arguments, list))
                {
                    return false;
                }
                seeded = true;

                return true;
            }
            ) || !seeded)
            {
                return false;
            }

            int next = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsNil, LabelTag, next);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(last with { Module = final }, location);
            Mark(next);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(convert with { Module = method }, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(recurse, at);
            EmitFoldedSeparator(prefix);
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppendTail(1);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
