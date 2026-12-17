using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OptionDomain(int Bits, long? Lower = null, long? Upper = null);

        private sealed record CheckedOptions(
            Expr.Case Decision,
            Expr.Call Probe,
            Term First,
            Term Second,
            Atom Tag,
            Dictionary<Atom, Atom> Keys,
            Dictionary<int, Atom> Products,
            OptionDomain Domain,
            Expr.Call Reject,
            List<Atom> Path,
            Atom? Missing,
            Atom Default
        );

        private CheckedOptions? ReadCheckedOptions(FunctionDefinition function)
        {
            if (function.Arity != 0 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 0))
                || function.Clauses is not [
                    {
                        Guard: null, Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Literal name, Expr.Literal key] } probe
                        } choice
                    }]
                || !TryResolveOrdinaryCallTarget(probe, out _))
            {
                return null;
            }

            var tags = new Dictionary<Atom, Atom>();
            var products = new Dictionary<int, Atom>();
            var path = new List<Atom>();
            Atom? missing = null;
            Atom? fallback = null;
            Atom? common = null;
            Expr.Call? reject = null;
            int bits = AtomTypeBits;
            long? lower = null;
            long? upper = null;
            foreach (var row in choice.Clauses)
            {
                if (row is { Guard: null, Patterns: [var alternative], Body: Expr.Literal { Value: Atom defaultValue } }
                    && (alternative is Erlang.Pattern.Literal { Value: Atom } || IsWildcard(alternative)))
                {
                    if (fallback is not null || IsWildcard(alternative) && !ReferenceEquals(row, choice.Clauses[^1]))
                    {
                        return null;
                    }

                    missing = (alternative as Erlang.Pattern.Literal)?.Value as Atom;
                    fallback = defaultValue;
                    continue;
                }

                if (reject is not null || row.Patterns is not [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, var payload]
                    }] || common is not null && !common.Equals(tag))
                {
                    return null;
                }

                common = tag;
                if (payload is Erlang.Pattern.Literal { Value: Atom atom } && row is
                    { Guard: null, Body: Expr.Literal { Value: Atom result } } && tags.TryAdd(atom, result))
                {
                    continue;
                }

                if (payload is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom product }, ..] } tuple
                    && row is { Guard: { } guard, Body: Expr.Tuple { Items: [Expr.Literal repeated, ..] } reconstructed }
                    && product.Equals(repeated.Value) && tuple.Items.Count >= 2
                    && tuple.Items.Skip(1).All(item => item is Erlang.Pattern.Variable))
                {
                    var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                    var tests = FoldConjuncts(guard).ToArray();
                    if (!DistinctBindings(fields) || !MatchesVariables(reconstructed.Items.Skip(1).ToArray(), fields)
                        || tests.Length != fields.Length || !tests.Zip(fields).All(pair =>
                            IsUnaryEntryTest(pair.First, AutoImportNames.IsList, pair.Second))
                        || !products.TryAdd(tuple.Items.Count, product))
                    {
                        return null;
                    }

                    bits |= TupleTypeBits;
                    continue;
                }

                if (payload is not Erlang.Pattern.Variable variable || IsWildcard(variable))
                {
                    return null;
                }

                if (row is { Guard: null, Body: Expr.Call { Function: AutoImportNames.Exit, Arguments: [var reason] } exit }
                    && owner.ResolvesErlangBif(exit))
                {
                    while (reason is Expr.Tuple { Items: [Expr.Literal { Value: Atom member }, var nested] })
                    {
                        path.Add(member);
                        reason = nested;
                    }

                    if (path.Count == 0 || reason is not Expr.Variable original || original.Name != variable.Name)
                    {
                        return null;
                    }

                    reject = exit;
                    continue;
                }

                if (bits != AtomTypeBits || row.Body is not Expr.Variable identity || variable.Name != identity.Name
                    || row.Guard is not { } test)
                {
                    return null;
                }

                if (IsUnaryEntryTest(test, AutoImportNames.IsList, variable))
                {
                    bits |= ProperListTypeBits;
                }
                else if (IsUnaryEntryTest(test, AutoImportNames.IsInteger, variable))
                {
                    bits |= IntegerTypeBits;
                }
                else if (FoldConjuncts(test).ToArray() is [
                    var integer, Expr.Binary
                {
                    Operator: ErlangOperators.Greater, Left: Expr.Variable first, Right: Expr.Literal { Value: Integer min }
                },
                    Expr.Binary
                {
                    Operator: ErlangOperators.Less, Left: Expr.Variable second, Right: Expr.Literal { Value: Integer max }
                }]
                    && IsUnaryEntryTest(integer, AutoImportNames.IsInteger, variable)
                    && first.Name == variable.Name && second.Name == variable.Name
                    && min.Value >= long.MinValue && max.Value <= long.MaxValue && min.Value + 1 < max.Value)
                {
                    bits |= IntegerTypeBits;
                    lower = (long)min.Value + 1;
                    upper = (long)max.Value - 1;
                }
                else
                {
                    return null;
                }
            }

            if (common is null || reject is null || fallback is null || tags.Count == 0 && bits == AtomTypeBits
                || products.Count != 0 && (bits != (TupleTypeBits | AtomTypeBits) || products.Count < 2)
                || (bits == AtomTypeBits || products.Count > 0) && tags.Count < 2
                || bits != AtomTypeBits && products.Count == 0 && (tags.Count > 1 || missing is null || !missing.Equals(fallback))
                || (bits == AtomTypeBits) != (missing is null))
            {
                return null;
            }

            return new(
                choice,
                probe,
                name.Value,
                key.Value,
                common,
                tags,
                products,
                new(bits, lower, upper),
                reject,
                path,
                missing,
                fallback
            );
        }

        private bool TryEmitOptionChecks(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity != 0)
            {
                return false;
            }

            if (ReadCheckedOptions(function) is not { } options)
            {
                return TryEmitOptionGroup(function) || TryEmitCaughtOption(function) || TryEmitMapSetting(function);
            }

            EmitFrameAllocation(0, 0);
            owner.EmitConstant(options.Second, 1);
            owner.EmitConstant(options.First, 0);
            var at = EmitBranchCall(options.Probe, location);
            if (options.Products.Count != 0 || options.Missing is null)
            {
                EmitOptionAlternatives(options, at);

                return true;
            }

            int typed = options.Keys.Count > 0 ? Label() : 0;
            int rejected = Label();
            int missing = Label();
            int accepted = options.Domain.Lower.HasValue ? Label() : 0;
            int invalid = Label();
            EmitCheckedPairSelector(options.Tag, missing, invalid);
            owner.EmitTuplePart(0, 1, 0);
            foreach (var (key, value) in options.Keys)
            {
                owner.EmitAtomTest(0, key.Name, typed);
                owner.EmitConstant(value, 0);
                owner.EmitFrameReturn(0);
                Mark(typed);
            }

            EmitProjectionTest((options.Domain.Bits & IntegerTypeBits) == 0 ? IsList : IsInteger, 0, rejected);
            if (options.Domain.Lower is long minimum && options.Domain.Upper is long maximum)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, rejected);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.LiteralOperand(Term.I(minimum));
                owner.Op(IsGreaterOrEqual, LabelTag, accepted);
                owner.EmitTypedRegister(0, IntegerTypeBits, lower: minimum);
                owner.LiteralOperand(Term.I(maximum + 1));
            }
            else
            {
                owner.EmitFrameReturn(0);
            }

            Mark(rejected);
            EmitOptionRejection(options, at);
            Mark(missing);
            owner.EmitAtomTest(0, options.Missing.Name, invalid);
            if (accepted != 0)
            {
                Mark(accepted);
            }

            owner.EmitFrameReturn(0);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(options.Decision) ?? at);

            return true;
        }

        private void EmitOptionAlternatives(CheckedOptions options, BeamSourceLocation at)
        {
            var tuples = options.Products.OrderByDescending(item => item.Key)
                .Select(item => (Arity: item.Key, Tag: item.Value, Entry: Label())).ToArray();
            int scalar = tuples.Length == 0 ? 0 : Label();
            var results = options.Keys.Values.Where(value => !value.Equals(options.Default)).Distinct()
                .ToDictionary(value => value, _ => Label());
            int reject = Label();
            int missing = options.Missing is null ? 0 : Label();
            int common = Label();
            int invalid = options.Missing is null ? 0 : Label();
            if (options.Missing is null)
            {
                EmitDetailRecordTest(
                    0,
                    2,
                    options.Tag,
                    common
                );
            }
            else
            {
                EmitCheckedPairSelector(options.Tag, missing, invalid);
            }

            owner.EmitTuplePart(0, 1, 0);
            if (tuples.Length > 0)
            {
                owner.EmitTupleArityDispatch(reject, tuples.Reverse().Select(item => (item.Arity, item.Entry)).ToArray(),
                    typeFailure: scalar);
                foreach (var (arity, tag, label) in tuples)
                {
                    Mark(label);
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitAtomTest(1, tag.Name, reject);
                    for (int index = 1; index < arity; index++)
                    {
                        owner.EmitTuplePart(0, index, 1);
                        EmitProjectionTest(IsList, 1, reject);
                    }

                    owner.EmitFrameReturn(0);
                }

                Mark(scalar);
            }

            EmitLiteralBranches(
                0,
                reject,
                options.Keys.Select(item =>
                ((Term)item.Key, item.Value.Equals(options.Default) ? common : results[item.Value])).ToArray()
            );
            foreach (var (value, label) in results)
            {
                Mark(label);
                if (options.Keys.Any(item => item.Value.Equals(value) && !item.Key.Equals(value)))
                {
                    owner.EmitConstant(value, 0);
                }

                owner.EmitFrameReturn(0);
            }

            Mark(reject);
            EmitOptionRejection(options, at);
            if (options.Missing is { } marker)
            {
                Mark(missing);
                owner.EmitAtomTest(0, marker.Name, invalid);
            }

            Mark(common);
            owner.EmitConstant(options.Default, 0);
            owner.EmitFrameReturn(0);
            if (invalid != 0)
            {
                EmitBooleanCaseFailure(invalid, CaseSourceLocation(options.Decision) ?? at);
            }
        }

        private void EmitOptionRejection(CheckedOptions options, BeamSourceLocation previous)
        {
            EmitOwnedRecordHeap(3 * options.Path.Count, 1);
            foreach (var tag in options.Path.AsEnumerable().Reverse())
            {
                EmitWrappingPair(tag, 0);
            }

            EmitBranchTail(options.Reject, 0, previous);
        }

        private bool TryEmitOptionGroup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [.., Expr.Case
                        {
                            Value: Expr.Tuple tuple,
                            Clauses: [{ Guard: null, Patterns: [var first], Body: Expr.Literal { Value: Atom missing } }, ..,
                            { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Variable returned }]
                        } decision]
                    } block
                }]
                || tuple.Items.Count < 2 || block.Items.Count != tuple.Items.Count + 1
                || decision.Clauses.Count != tuple.Items.Count + 2 || result.Name != returned.Name || IsWildcard(result)
                || ReadClosedPattern(first) is not TupleTerm all || all.Items.Count != tuple.Items.Count
                || !all.Items.All(item => missing.Equals(item)))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { result.Name };
            var parts = new List<(Expr.Call Read, OptionDomain Domain, Expr.Call Fail, Term Reason)>();
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                if (block.Items[index] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable variable,
                        Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } read
                    }
                    || IsWildcard(variable) || !names.Add(variable.Name)
                    || tuple.Items[index] is not Expr.Variable item || item.Name != variable.Name
                    || !entries.ContainsKey((read.Function, 0)) || !localFunctions.TryGetValue((read.Function, 0), out var producer)
                    || ReadCheckedOptions(producer) is not { } options
                    || decision.Clauses[index + 1] is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple match],
                        Body: Expr.Call { Function: AutoImportNames.Exit, Arguments: [var error] } exit
                    }
                    || match.Items.Count != tuple.Items.Count || match.Items[index] is not Erlang.Pattern.Literal literal
                    || !missing.Equals(literal.Value) || match.Items.Where((_, position) => position != index).Any(field => !IsWildcard(field))
                    || !owner.ResolvesErlangBif(exit) || !TryFoldSourceConstant(error, out var reason))
                {
                    return false;
                }

                parts.Add((read, options.Domain, exit, reason));
            }

            int count = parts.Count;
            int slots = count - 1;
            int partial = Label();
            int[] next = Enumerable.Range(0, count).Select(_ => Label()).ToArray();
            EmitFrameAllocation(0, slots);
            EmitFrameInitialization(0, slots);
            var at = location;
            for (int index = 0; index < count; index++)
            {
                at = EmitBranchCall(parts[index].Read, at);
                if (index < slots)
                {
                    SaveOutgoingX(0, slots - index - 1);
                }
            }

            // If the leading item is missing, either every item is missing
            // or the first missing-item diagnostic wins immediately.
            for (int index = 0; index < count; index++)
            {
                EmitMatch(index, index == 0 ? next[0] : partial);
            }

            owner.EmitFrameReturn(slots);
            Mark(partial);
            for (int index = 0; index < count; index++)
            {
                if (index != 0)
                {
                    EmitMatch(index, next[index]);
                }

                owner.EmitConstant(parts[index].Reason, 0);
                EmitBranchTail(parts[index].Fail, slots, at);
                Mark(next[index]);
            }

            EmitOwnedRecordHeap(count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, count, 0);
            for (int index = 0; index < slots; index++)
            {
                owner.Operand(YRegisterTag, slots - index - 1);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);

            return true;

            void EmitMatch(int index, int onFailure)
            {
                var domain = parts[index].Domain;
                owner.Op(ExactEqualTest, LabelTag, onFailure);
                owner.EmitTypedRegister(
                    index == slots ? 0 : slots - index - 1,
                    domain.Bits,
                    domain.Lower,
                    domain.Upper,
                    index == slots ? XRegisterTag : YRegisterTag
                );
                owner.LiteralOperand(missing);
            }
        }

        private bool TryEmitCaughtOption(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call { Arguments: [] } invoke }, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable reason]
                            }], Body: Expr.Call reject
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable original }]
                    }
                }]
                || IsWildcard(reason) || IsWildcard(other) || original.Name != other.Name
                || !MatchesVariables(reject.Arguments, reason) || !TryResolveOrdinaryCallTarget(invoke, out _)
                || !TryResolveOrdinaryCallTarget(reject, out _, allowControlTransfer: true))
            {
                return false;
            }

            int caught = Label();
            int done = Label();
            EmitFrameAllocation(0, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(invoke, location);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                marker,
                done
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchTail(reject, 1, at);
            Mark(done);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitMapSetting(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: MapPattern fields, Value: Expr.Call { Arguments: [] } source } read,
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Literal first, Expr.Variable input] } test, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }],
                                Body: Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call
                                    {
                                        Arguments: [Expr.Literal key, Expr.Literal value]
                                    } update
                                } match
                            },
                            { Guard: null, Patterns: [var rest], Body: Expr.Literal fallback }]
                        }]
                    }
                }]
                || ReadAtomMapFields(fields) is not [(var field, var selected)] || selected.Name != input.Name || IsWildcard(selected)
                || !TryResolveOrdinaryCallTarget(source, out _) || !TryResolveOrdinaryCallTarget(test, out _)
                || !TryResolveOrdinaryCallTarget(update, out _) || !IsWildcard(rest))
            {
                return false;
            }

            int skip = Label();
            int unexpected = Label();
            int missing = Label();
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(source, location);
            EmitMapTypeTest(0, missing);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (field, XRegisterTag, 1)
            );
            owner.EmitConstant(first.Value, 0);
            at = EmitBranchCall(test, at);
            owner.EmitAtomTest(0, marker.Name, skip);
            owner.EmitConstant(value.Value, 1);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(update, at);
            owner.Op(ExactEqualTest, LabelTag, unexpected);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            owner.EmitFrameReturn(0);
            Mark(skip);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(unexpected);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(missing);
            owner.EmitLine(read.SourceLine == 0 ? CallLocation(source, location) : new(read.PreprocessorFile ?? location.File, read.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
