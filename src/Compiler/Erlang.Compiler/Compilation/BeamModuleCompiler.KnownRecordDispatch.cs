using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitColumnBranches(FunctionDefinition function, int failure)
        {
            var rows = function.Clauses;
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || rows.Count is not (3 or 4) || rows.Any(row => row.Guard is not null))
            {
                return false;
            }

            // A single tagged product can expose both columns before matching.
            // Every retry must accept the same shape and discard the carrier.
            bool projected = function.Arity == 1;
            Atom? tag = null;
            int width = 0;
            var patterns = new Erlang.Pattern[rows.Count][];
            for (int index = 0; index < rows.Count; index++)
            {
                if (!projected)
                {
                    patterns[index] = rows[index].Patterns.ToArray();
                    continue;
                }

                if (rows[index].Patterns is not [Pattern.Tuple tuple] || !HasTupleTag(tuple, out var key)
                    || index != 0 && (width != tuple.Items.Count || !key.Equals(tag)))
                {
                    return false;
                }

                tag = key;
                width = tuple.Items.Count;
                patterns[index] = tuple.Items.Skip(1).ToArray();
            }

            int[] columns = Enumerable.Range(0, patterns[0].Length)
                .Where(i => patterns.Any(row => row[i] is not Erlang.Pattern.Variable)).ToArray();
            if (columns is not [var left, var right]
                || patterns[0][left] is not Pattern.Literal { Value: Atom atom }
                || patterns[1][left] is not Pattern.Literal { Value: Atom retry } || !atom.Equals(retry)
                || patterns.Skip(2).Any(row => row[left] is not Erlang.Pattern.Variable)
                || patterns[1][right] is not Erlang.Pattern.Variable || patterns[^1][right] is not Erlang.Pattern.Variable
                || projected && patterns.Any(row => row.Where((_, i) => i != left && i != right).Any(p => !IsWildcard(p))))
            {
                return false;
            }

            int first = projected ? 1 : left;
            int second = projected ? 0 : right;
            var branches = new List<(TerminalCaseBranch Plan, bool Frame)>();
            for (int index = 0; index < rows.Count; index++)
            {
                var row = patterns[index];
                if ((index == 0 || index == 2 && rows.Count == 4)
                    && row[right] is not Erlang.Pattern.Literal { Value: Atom }
                    && !(row[right] is Pattern.Tuple nested && HasTupleTag(nested, out _)
                        && nested.Items.Skip(1).All(IsWildcard)))
                {
                    return false;
                }

                // Keep physical argument numbers even when a column is constant.
                string[] parameters = projected ? [Binding(row[right]), Binding(row[left])] : row.Select(Binding).ToArray();
                Expr body = rows[index].Body;
                Expr result = body is Expr.Sequence { Items: [.., var last] } ? last : body;
                if (result is not Expr.Call { Arguments: [_, Expr.List or Expr.Literal] }
                    || !HasDistinctTerminalBindings(parameters)
                    || LowerTerminalCaseArm(null, body, parameters) is not { Tail: true } arm
                    || !projected && !arm.RequiresFrame
                    || AllocateTerminalCaseRegisters(arm, parameters) is not { } branch)
                {
                    return false;
                }

                branches.Add((branch, arm.RequiresFrame));
            }

            if (projected)
            {
                if (!HasProvenRecordInput(
                    function,
                    0,
                    tag!.Name,
                    width
                ))
                {
                    EmitDetailRecordTest(
                        0,
                        width,
                        tag,
                        failure
                    );
                }

                owner.EmitTuplePart(0, left + 1, first);
                owner.EmitTuplePart(0, right + 1, second);
            }

            // Match the common prefix once. Failure of the second test
            // enters its own variable row, never the next outer group.
            int inner = Label();
            int outer = Label();
            owner.EmitAtomTest(
                first,
                atom.Name,
                outer,
                projected ? 0 : ReadAtomEntryType(function, first)
            );
            EmitGroup(0, inner);
            Mark(outer);
            EmitGroup(2, rows.Count == 4 ? Label() : null);

            return true;

            static string Binding(Erlang.Pattern pattern) =>
                pattern is Pattern.Variable variable ? variable.Name : VariableScopeNames.Wildcard;

            void EmitGroup(int start, int? next)
            {
                if (next is int miss)
                {
                    if (patterns[start][right] is Pattern.Tuple shape)
                    {
                        HasTupleTag(shape, out var nestedTag);
                        EmitDetailRecordTest(
                            second,
                            shape.Items.Count,
                            nestedTag,
                            miss
                        );
                    }
                    else if (patterns[start][right] is Pattern.Literal { Value: Atom literal })
                    {
                        int type = projected ? 0 : ReadAtomEntryType(function, second);
                        if (!projected && type == 0
                            && owner.HasGuardedAtomInput((function.Name, function.Arity), second))
                        {
                            type = AtomTypeBits;
                        }

                        owner.EmitAtomTest(
                            second,
                            literal.Name,
                            miss,
                            type
                        );
                    }

                    EmitTerminalCaseArm(branches[start].Plan, branches[start].Frame);
                    Mark(miss);
                    start++;
                }

                EmitTerminalCaseArm(branches[start].Plan, branches[start].Frame);
            }
        }

        private readonly record struct ClosedInputRange(long Minimum, long Maximum);

        private static bool ReadRequestBound(Expr expression, out long bound)
        {
            if (ReadBound(expression, out bound))
            {
                return true;
            }

            if (expression is Expr.Unary { Operator: ErlangOperators.Minus, Operand: var positive }
                && ReadRequestBound(positive, out long number) && number != long.MinValue)
            {
                bound = -number;

                return true;
            }

            if (expression is Expr.Binary { Operator: ErlangOperators.ShiftLeft, Left: var value, Right: var count }
                && ReadBound(value, out long baseValue) && ReadBound(count, out long shift)
                && shift >= 0 && shift < sizeof(long) * BitSyntaxDefaults.BinaryUnit)
            {
                bound = baseValue << (int)shift;

                return (bound >> (int)shift) == baseValue;
            }

            return false;
        }

        private bool ReadRequestRange(Expr[] tests, string input, out ClosedInputRange range)
        {
            range = default;
            if (tests is not [
                var integer,
                Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable low, Right: var minimum },
                Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable high, Right: var limit }]
                || low.Name != input || high.Name != input || !IsDirectStateBif(integer, AutoImportNames.IsInteger, input)
                || !ReadRequestBound(minimum, out long lower) || !ReadRequestBound(limit, out long exclusive)
                || lower >= exclusive)
            {
                return false;
            }

            range = new(lower, exclusive - 1);

            return true;
        }

        // Follow normal returns through try/of, handlers, receives and local
        // tail calls. A recursive edge contributes no new return constructor.
        private (int Type, bool ExcludesNil) ReadProjectedReplyType(Expr.Call root, Atom tag)
        {
            int types = 0;
            bool excludesNil = true;
            var seen = new HashSet<(string, int)>();
            Visit(root);

            return (types == LocalAtomOrTupleType ? types : 0, excludesNil && types == LocalAtomOrTupleType);

            void Visit(Expr value, Clause? row = null, Clause? prior = null)
            {
                switch (value)
                {
                    case Expr.Literal { Value: Atom }:
                        types |= AtomTypeBits;
                        break;
                    case Expr.Tuple tuple:
                        types |= TupleTypeBits;
                        if (tuple.Items is [var key, var field]
                            && (key is not Expr.Literal { Value: Atom atom } || atom.Equals(tag)))
                        {
                            excludesNil &= NonNil(field, row, prior);
                        }

                        break;
                    case Expr.Literal { Value: TupleTerm constant }:
                        types |= TupleTypeBits;
                        if (constant.Items is [Atom keyAtom, Nil] && keyAtom.Equals(tag))
                        {
                            excludesNil = false;
                        }

                        break;
                    case Expr.Call { Module: null, DynamicRemote: false } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                            && !owner.IsDeclaredNative((target.Name, target.Arity)):
                        if (seen.Add((target.Name, target.Arity)))
                        {
                            VisitBranches(target.Clauses);
                        }

                        break;
                    case Expr.Receive { Timeout: null, After: null } receive:
                        VisitBranches(receive.Clauses);
                        break;
                    case Expr.Try { After: null } attempt:
                        if (attempt.Clauses.Count == 0)
                        {
                            Visit(attempt.Body);
                        }
                        else
                        {
                            VisitBranches(attempt.Clauses);
                        }

                        VisitBranches(attempt.Catches);
                        break;
                    case Expr.Sequence { Items: [.., var result] }:
                        Visit(result);
                        break;
                    default:
                        types = AnyTypeBits;
                        break;
                }
            }

            void VisitBranches(IReadOnlyList<Clause> rows)
            {
                for (int index = 0; index < rows.Count; index++)
                {
                    Visit(rows[index].Body, rows[index], index == 0 ? null : rows[index - 1]);
                }
            }

            bool NonNil(Expr field, Clause? current, Clause? previous)
            {
                if (field is Expr.Tuple || AttributeLiteral.TryNormalizeConstant(field, out var literal) && literal is not Nil)
                {
                    return true;
                }

                if (field is Expr.Call { Module: null, DynamicRemote: false } call
                    && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                    && !owner.IsDeclaredNative((target.Name, target.Arity))
                    && target.Clauses.All(c => c.Body is Expr.Binary { Operator: ErlangOperators.BitwiseOr or ErlangOperators.ShiftLeft }))
                {
                    return true;
                }

                // Earlier unguarded rows with the same literal key consumed
                // every [] input before this second argument could be bound.
                return field is Expr.Variable payload
                    && previous is { Guard: null, Patterns: [Pattern.Literal old, var nil] } && IsEmptyListPattern(nil)
                    && current is { Patterns: [Pattern.Literal next, Pattern.Variable input] }
                    && old.Value.Equals(next.Value) && input.Name == payload.Name;
            }
        }

        private bool TryEmitBoundedRecordRequest(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                        Pattern.Literal { Value: Atom tag }, Pattern.Literal { Value: Atom key }, Pattern.Variable payload]
                    }, ..]
                } row,
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [
                        Pattern.Literal { Value: Atom other }, var required, var discarded]
                    }, ..]
                } fallback]
                || !tag.Equals(other) || !IsWildcard(discarded) || IsWildcard(payload)
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out var invalid)
                || fallback.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || !HasDistinctTerminalBindings(fallback.Patterns.Skip(1).Cast<Pattern.Variable>().Select(p => p.Name)))
            {
                return false;
            }

            Expr.Case result;
            Term? rangeError = null;
            ClosedInputRange first = default;
            ClosedInputRange second = default;
            long? initialMinimum = null;
            if (row is { Guard: null, Patterns.Count: 1, Body: Expr.Case simple } && IsWildcard(required))
            {
                result = simple;
            }
            else if (row is
            {
                Guard: { } outer, Patterns: [_, Pattern.Variable offset, Pattern.Variable size],
                Body: Expr.If
                {
                    Clauses: [
                    { Guard: { } inner, Body: Expr.Case decision },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var reject }]
                }
            }
                && required is Pattern.Literal { Value: Atom checkedKey } && checkedKey.Equals(key)
                && DistinctBindings(payload, offset, size)
                && AttributeLiteral.TryNormalizeConstant(reject, out rangeError))
            {
                var entry = PredicateConjuncts(outer).ToArray();
                var bounds = PredicateConjuncts(inner).ToArray();
                if (entry.Length is not (1 or 3) || !IsDirectStateBif(entry[0], AutoImportNames.IsInteger, offset.Name)
                    || bounds.Length != (entry.Length == 1 ? 3 : 6) || !ReadRequestRange(bounds[..3], offset.Name, out first))
                {
                    return false;
                }

                if (entry.Length == 3)
                {
                    if (!IsDirectStateBif(entry[1], AutoImportNames.IsInteger, size.Name)
                        || entry[2] is not Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable number, Right: var threshold }
                        || number.Name != size.Name || !ReadBound(threshold, out long minimum)
                        || !ReadRequestRange(bounds[3..], size.Name, out second)
                        || minimum < second.Minimum || minimum > second.Maximum)
                    {
                        return false;
                    }

                    initialMinimum = minimum;
                    second = second with { Minimum = minimum };
                }

                result = decision;
            }
            else
            {
                return false;
            }

            if (result.Value is not Expr.Call { Arguments: [Expr.Variable source, var argument] } call
                || !HasOrdinaryClosedTryTarget(call) || source.Name != payload.Name
                || result.Clauses is not [..,
                {
                    Guard: null, Patterns: [
                    Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, var data] }]
                } accepted, var miss])
            {
                return false;
            }

            var inputs = row.Patterns.Skip(1).Cast<Pattern.Variable>().Append(payload).ToArray();
            if (!HasFreshIdentityExit(miss, inputs))
            {
                return false;
            }

            Term? command = null;
            Expr.Bits? binary = null;
            Term? direct = null;
            Atom? wrap = null;
            Term? emptyResult = null;
            Term? emptyField = null;
            Term? emptyLength = null;
            if (rangeError is not null && initialMinimum is null)
            {
                if (argument is not Expr.List { Items: [Expr.Bits bytes], Tail: Expr.Variable tail }
                    || tail.Name != inputs[1].Name || result.Clauses.Count != 2
                    || data is not Pattern.Variable ignored || inputs.Any(input => input.Name == ignored.Name)
                    || !AttributeLiteral.TryNormalizeConstant(accepted.Body, out direct))
                {
                    return false;
                }

                binary = bytes;
            }
            else
            {
                if (data is not Pattern.Tuple { Items: [Pattern.Variable unused, Pattern.Variable value] }
                    || inputs.Any(input => input.Name == unused.Name || input.Name == value.Name)
                    || unused.Name == value.Name || IsWildcard(value)
                    || accepted.Body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Variable returned] }
                    || returned.Name != value.Name)
                {
                    return false;
                }

                wrap = label;
                if (initialMinimum is null)
                {
                    if (result.Clauses.Count != 2 || !AttributeLiteral.TryNormalizeConstant(argument, out command))
                    {
                        return false;
                    }
                }
                else
                {
                    if (argument is not Expr.Bits packet || result.Clauses is not [
                        {
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom same }, Pattern.Tuple
                                { Items: [Pattern.Literal head, Pattern.Variable skipped] }]
                            }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactNotEqual,
                                Left: Expr.Variable length, Right: Expr.Literal limitValue
                            }, Body: var early
                        }, _, _]
                        || !same.Equals(success) || inputs.Any(input => input.Name == skipped.Name)
                        || length.Name != inputs[1].Name || !AttributeLiteral.TryNormalizeConstant(early, out emptyResult))
                    {
                        return false;
                    }

                    binary = packet;
                    emptyField = head.Value;
                    emptyLength = limitValue.Value;
                }
            }

            var segments = binary is null ? null : ReadBinaryConstruction(binary);
            if (segments is not null && (segments.Count == 0 || BinaryConstructionResultUnit(segments) % BitSyntaxDefaults.BinaryUnit != 0
                || segments.Any(part => part.Bytes is null &&
                    (part.Kind != BitSegmentTypes.Integer || part.Size is not Expr.Literal { Value: Integer }
                     || part.Value is not Expr.Variable input || (input.Name != inputs[0].Name
                        && (initialMinimum is null || input.Name != inputs[1].Name))))))
            {
                return false;
            }

            // Keep independent exits for a malformed record, the outer
            // argument guard, and values beyond the inner integer interval.
            var reply = ReadProjectedReplyType(call, success);
            int project = initialMinimum.HasValue ? Label() : 0;
            int forward = Label();
            int outside = rangeError is not null ? Label() : 0;
            int bad = Label();
            int frame = initialMinimum.HasValue ? 1 : 0;
            EmitDetailRecordTest(
                0,
                3,
                tag,
                failure
            );
            owner.EmitTuplePart(0, 1, function.Arity);
            owner.EmitAtomTest(function.Arity, key.Name, command is null ? failure : bad);
            var at = location;
            if (binary is not null && segments is not null)
            {
                owner.Op(IsInteger, LabelTag, bad);
                owner.Operand(XRegisterTag, 1);
                if (initialMinimum is long minimum)
                {
                    owner.Op(IsInteger, LabelTag, bad);
                    owner.Operand(XRegisterTag, 2);
                    Lower(2, minimum, bad);
                }

                Lower(1, first.Minimum, outside);
                Upper(1, first);
                if (initialMinimum.HasValue)
                {
                    Upper(2, second);
                }

                owner.EmitArithmeticLine(binary.SourceLine, ref at);
                owner.BeginBinaryConstruction(
                    0,
                    function.Arity,
                    BinaryConstructionResultUnit(segments),
                    1,
                    segments.Count
                );
                foreach (var segment in segments)
                {
                    if (!EmitBinaryConstructionSegment(segment))
                    {
                        int index = ArgumentRegister(row, ((Expr.Variable)segment.Value).Name);
                        var range = index == 1 ? first : second;
                        owner.EmitTypedRegister(
                            index,
                            IntegerTypeBits,
                            range.Minimum,
                            range.Maximum
                        );
                        EmitDirectOperand(row, segment.Size);
                    }
                }
            }

            EmitFrameAllocation(function.Arity, frame, direct is null ? 0 : ConsHeapWords);
            if (initialMinimum.HasValue)
            {
                SaveOutgoingX(2, 0);
            }
            else if (direct is not null)
            {
                owner.Op(PutList, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            }

            owner.EmitTuplePart(0, 2, 0);
            if (command is not null)
            {
                owner.EmitConstant(command, 1);
            }

            EmitBranchCall(call, at);
            owner.Op(IsTaggedTuple, LabelTag, forward);
            if (reply.Type == 0)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitTypedRegister(0, reply.Type);
            }

            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(success);
            if (direct is not null)
            {
                owner.EmitConstant(direct, 0);
            }
            else
            {
                owner.EmitTuplePart(0, 1, 1);
                owner.Op(IsTuple, LabelTag, forward);
                if (reply.ExcludesNil)
                {
                    owner.EmitTypedRegister(1, NonNilTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }

                owner.Op(TestArity, LabelTag, forward);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                if (initialMinimum.HasValue)
                {
                    owner.EmitTuplePart(1, 0, 0);
                    owner.Op(ExactEqualTest, LabelTag, project);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(emptyField!);
                    owner.Op(ExactNotEqualTest, LabelTag, project);
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        second.Minimum,
                        second.Maximum,
                        YRegisterTag
                    );
                    owner.LiteralOperand(emptyLength!);
                    owner.EmitConstant(emptyResult!, 0);
                    owner.EmitFrameReturn(frame);
                    Mark(project);
                }

                EmitOwnedRecordHeap(3, 2);
                owner.EmitTuplePart(1, 1, 0);
                EmitWrappingPair(wrap!, 0);
            }

            owner.EmitFrameReturn(frame);
            Mark(forward);
            owner.EmitFrameReturn(frame);
            if (rangeError is not null)
            {
                Mark(outside);
                owner.EmitConstant(rangeError, 0);
                owner.instructions.WriteByte(Return);
            }

            Mark(bad);
            owner.EmitConstant(invalid, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void Lower(int input, long minimum, int target)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, target);
                owner.EmitTypedRegister(input, IntegerTypeBits);
                owner.LiteralOperand(Term.I(minimum));
            }

            void Upper(int input, ClosedInputRange interval)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, outside);
                owner.LiteralOperand(Term.I(interval.Maximum));
                owner.EmitTypedRegister(input, IntegerTypeBits, lower: interval.Minimum);
            }
        }

        private bool TryEmitProjectedBinaryTail(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Tuple input, ..] } first,
                { Guard: null } fallback]
                || !HasTupleTag(input, out var tag)
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out var other))
            {
                return false;
            }

            int[] fields = Enumerable.Range(1, input.Items.Count - 1).Where(i => !IsWildcard(input.Items[i])).ToArray();
            if (fields is not [var test, var projection]
                || input.Items[test] is not Pattern.Literal { Value: Atom key }
                || input.Items[projection] is not Pattern.Variable payload
                || first.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || !HasDistinctTerminalBindings(first.Patterns.Skip(1).Cast<Pattern.Variable>().Select(p => p.Name).Append(payload.Name)))
            {
                return false;
            }

            bool open = HasUnconditionalParameters(fallback);
            if (!open && (fallback.Patterns is not [Pattern.Tuple retry, ..]
                || retry.Items.Count != input.Items.Count || !HasTupleTag(retry, out var same) || !same.Equals(tag)
                || retry.Items.Skip(1).Any(p => !IsWildcard(p))
                || fallback.Patterns.Skip(1).Any(p => p is not Erlang.Pattern.Variable)
                || !HasDistinctTerminalBindings(fallback.Patterns.Skip(1).Cast<Pattern.Variable>().Select(p => p.Name))))
            {
                return false;
            }

            Expr.Bits prefix;
            int selector = -1;
            Term? missing = null;
            Expr.Call? tail = null;
            var branches = new Dictionary<Atom, (Expr.Call Call, Expr.Bits Bits, List<BinaryConstructionSegment> Parts)>();
            if (first.Body is Expr.Call { Arguments: [Expr.Variable arg, Expr.Bits bits] } direct
                && arg.Name == payload.Name && HasOrdinaryClosedTryTarget(direct))
            {
                prefix = bits;
                tail = direct;
            }
            else if (first.Body is Expr.Sequence
            {
                Items: [
                Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Bits pre },
                Expr.Case { Value: Expr.Variable choice, Clauses: var rows }]
            }
                && !IsWildcard(saved) && saved.Name != payload.Name && FindParameterIndex(first, saved.Name) < 0
                && rows.Count >= 3 && rows[^1] is { Guard: null, Patterns: [var unused] } last
                && IsWildcard(unused) && AttributeLiteral.TryNormalizeConstant(last.Body, out missing))
            {
                prefix = pre;
                selector = FindParameterIndex(first, choice.Name);
                if (selector <= 1)
                {
                    return false;
                }

                foreach (var row in rows.SkipLast(1))
                {
                    if (row is not
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom literal }],
                            Body: Expr.Call { Arguments: [Expr.Variable field, Expr.Bits appended] } call
                        }
                        || field.Name != payload.Name || !HasOrdinaryClosedTryTarget(call)
                        || appended.Segments.Count < 2 || !IsFoldSource(appended.Segments[0], saved.Name)
                        || ReadBinaryConstruction(appended) is not [{ Kind: BinaryAppendSegment }, _, ..] parts
                        || parts.Skip(1).Any(segment => segment.Bytes is null)
                        || !branches.TryAdd(literal, (call, appended, parts)))
                    {
                        return false;
                    }
                }
            }
            else
            {
                return false;
            }

            var values = ReadBinaryConstruction(prefix);
            if (values.Count == 0 || values.Any(segment => segment.Bytes is null
                && (segment.Kind != BitSegmentTypes.Integer || segment.Size is not Expr.Literal { Value: Integer }
                    || segment.Value is not Expr.Variable value || FindParameterIndex(first, value.Name) < 1))
                || BinaryConstructionResultUnit(values) != BitSyntaxDefaults.BinaryUnit)
            {
                return false;
            }

            // The selector and all segment operands must survive the GC
            // point. Delay the payload projection until the binary is ready.
            int live = Math.Max(
                selector + 1,
                values.Where(segment => segment.Bytes is null)
                .Select(segment => ArgumentRegister(first, ((Expr.Variable)segment.Value).Name) + 1)
                .DefaultIfEmpty(1).Max()
            );
            var ordered = branches.OrderByDescending(pair => pair.Key,
                Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true))).ToArray();
            int[] labels = ordered.Select(_ => Label()).ToArray();
            int invalid = tail is null ? Label() : 0;
            int rejected = Label();
            EmitDetailRecordTest(
                0,
                input.Items.Count,
                tag,
                open ? rejected : failure
            );
            owner.EmitTuplePart(0, test, function.Arity);
            owner.EmitAtomTest(function.Arity, key.Name, rejected);

            var at = location;
            owner.EmitArithmeticLine(prefix.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                live,
                BitSyntaxDefaults.BinaryUnit,
                1,
                values.Count
            );
            foreach (var segment in values)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    EmitDirectOperand(first, segment.Value);
                    EmitDirectOperand(first, segment.Size);
                }
            }

            owner.EmitTuplePart(0, projection, 0);
            if (tail is not null)
            {
                EmitTerminalCallTail(
                    tail,
                    null,
                    false,
                    0
                );
            }
            else
            {
                EmitLiteralBranches(selector, invalid, ordered.Select((pair, index) => ((Term)pair.Key, labels[index])).ToArray());
                for (int index = 0; index < ordered.Length; index++)
                {
                    Mark(labels[index]);
                    var (call, appended, parts) = ordered[index].Value;
                    var previous = at;
                    owner.EmitArithmeticLine(appended.SourceLine, ref previous);
                    owner.BeginBinaryConstruction(
                        0,
                        2,
                        BitSyntaxDefaults.BinaryUnit,
                        1,
                        parts.Count
                    );
                    EmitFoldSegment(
                        BinaryAppendSegment,
                        1,
                        XRegisterTag,
                        1,
                        true
                    );
                    foreach (var segment in parts.Skip(1))
                    {
                        EmitBinaryConstructionSegment(segment);
                    }

                    EmitTerminalCallTail(
                        call,
                        null,
                        false,
                        0
                    );
                }

                Mark(invalid);
                owner.EmitConstant(missing!, 0);
                owner.instructions.WriteByte(Return);
            }

            Mark(rejected);
            owner.EmitConstant(other, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitSingleColumnDispatch(FunctionDefinition function, int failure)
        {
            if (TryEmitBoundedRecordRequest(function, failure) || TryEmitProjectedBinaryTail(function, failure))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Tuple tuple, ..] }, _, ..]
                || !ReadOnlyField(tuple, out int field, out var tag))
            {
                return false;
            }

            bool SameColumn(Erlang.Pattern.Tuple row) =>
                row.Items.Count == tuple.Items.Count && ReadOnlyField(row, out int column, out var key)
                && column == field && key.Equals(tag);

            void SelectColumn(int miss)
            {
                if (!HasProvenRecordInput(
                    function,
                    0,
                    tag.Name,
                    tuple.Items.Count
                ))
                {
                    EmitDetailRecordTest(
                        0,
                        tuple.Items.Count,
                        tag,
                        miss
                    );
                }

                // All other fields and the carrier itself are dead on
                // every remaining edge, including the literal default.
                owner.EmitTuplePart(0, field, 0);
            }

            if (function.Arity == 1 && function.Clauses.Count >= 4
                && function.Clauses[^1] is { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var fallback }
                && AttributeLiteral.TryNormalizeConstant(fallback, out var value))
            {
                var rows = function.Clauses.ToArray();
                for (int index = 0; index < rows.Length - 1; index++)
                {
                    if (rows[index].Patterns is not [Pattern.Tuple row] || !SameColumn(row))
                    {
                        return false;
                    }

                    rows[index] = rows[index] with { Patterns = [row.Items[field]] };
                }
                if (!HasLiteralDispatchKeys(rows.SkipLast(1), value))
                {
                    return false;
                }

                owner.EmitLiteralDispatch(
                    rows,
                    location,
                    emitComputedFallback: () =>
                    {
                        owner.EmitConstant(value, 0);
                        owner.instructions.WriteByte(Return);
                    },
                    prepareSelector: SelectColumn
                );

                return true;
            }

            if (tuple.Items[field] is not Pattern.Literal { Value: Atom special }
                || function.Clauses is not [
                {
                    Patterns: [_, Pattern.Variable context],
                    Body: Expr.Call { Arguments: [var immediate, Expr.Variable first] } direct
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple retry, Pattern.Variable saved],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }],
                            Body: Expr.Call { Arguments: [var replacement, Expr.Variable original] } other
                        },
                        { Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Variable returned }
                            ]
                    }
                }
                ] || !SameColumn(retry) || retry.Items[field] is not Pattern.Variable key
                || !DistinctBindings(key, saved, result) || first.Name != context.Name || saved.Name != original.Name
                || result.Name != returned.Name || !MatchesVariables(lookup.Arguments, key, saved)
                || !TryFoldSourceConstant(immediate, out var fast) || !TryFoldSourceConstant(replacement, out var alternate)
                || !TryResolveOrdinaryCallTarget(direct, out _) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !TryResolveOrdinaryCallTarget(other, out _))
            {
                return false;
            }

            SelectColumn(failure);
            int probe = Label();
            int done = Label();
            owner.EmitAtomTest(0, special.Name, probe);
            owner.EmitConstant(fast, 0);
            EmitPreparedTail(direct, location);
            Mark(probe);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(lookup, location);
            owner.EmitAtomTest(0, absent.Name, done);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(alternate, 0);
            EmitBranchTail(other, 1, at);
            Mark(done);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitKnownRecordDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple tuple, Pattern.Variable argument],
                    Body: Expr.Call { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false } call
                },
                { Guard: null, Body: Expr.Literal { Value: Atom result } } fallback
            ] || tuple.Items is not [Pattern.Literal { Value: Atom tag }, ..]
                || argument.Name == VariableScopeNames.Wildcard || !MatchesDetailArguments(call, argument)
                || !HasUnconditionalParameters(fallback))
            {
                return false;
            }

            int field = -1;
            Atom? key = null;
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                switch (tuple.Items[index])
                {
                    case Pattern.Literal { Value: Atom value } when key is null:
                        field = index;
                        key = value;
                        break;
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    default:
                        return false;
                }
            }

            if (key is null || !HasOnlyLocalCalls(
                function,
                2,
                (caller, invocation) =>
                invocation.Arguments[0] is Expr.Variable record
                && (invocation.Arguments[1] is Expr.RecordAccess { Value: Expr.Variable checkedRecord } access
                    && checkedRecord.Name == record.Name && access.Name == tag.Name && access.Arity == tuple.Items.Count
                    || caller.Clauses.Any(clause => clause.Body is Expr.Sequence sequence
                        && sequence.Items.Any(item => ReferenceEquals(item, invocation))
                        && clause.Patterns.Any(pattern => pattern is AliasPattern
                        {
                            Left: Pattern.Tuple typed, Right: Pattern.Variable alias
                        } && alias.Name == record.Name && typed.Items.Count == tuple.Items.Count
                          && typed.Items[0] is Pattern.Literal { Value: Atom actual } && actual.Equals(tag))))
            ))
            {
                return false;
            }

            int other = Label();
            owner.EmitTuplePart(0, field, 0);
            owner.EmitAtomTest(0, key.Name, other);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module!, call.Function, 1));
            Mark(other);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
