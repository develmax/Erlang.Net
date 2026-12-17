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
        private readonly record struct ReplyFacts(
            int Type,
            int FieldType,
            bool PairsOnly,
            ClosedInputRange? Head,
            Atom? Alternate,
            bool AlternateAtoms,
            Atom? SingleAtom
        );

        private ReplyFacts ReadProjectedReplyType(Expr.Call root, Atom tag)
        {
            int types = 0;
            bool excludesNil = true;
            bool pairsOnly = true;
            bool hasPair = false;
            bool bounded = true;
            bool closed = true;
            bool alternateAtoms = true;
            bool unique = true;
            Atom? single = null;
            Atom? alternate = null;
            ClosedInputRange? heads = null;
            var seen = new HashSet<(string, int)>();
            Visit(root);
            if (types != LocalAtomOrTupleType)
            {
                return default;
            }

            bool pairs = hasPair && pairsOnly;
            int fieldType = excludesNil ? NonNilTypeBits : 0;
            if (pairs && !excludesNil)
            {
                fieldType = TupleTypeBits | (ProperListTypeBits & ~ConsTypeBits);
            }

            return new(
                types,
                fieldType,
                pairs,
                pairs && bounded ? heads : null,
                closed ? alternate : null,
                alternateAtoms,
                unique ? single : null
            );

            // The tag partitions the return set. Only a complete proof for
            // all tuple constructors allows eliminating the alternate test.
            void Observe(
                Expr key,
                Expr field,
                Clause? row,
                Clause? prior
            )
            {
                if (key is not Expr.Literal { Value: Atom name })
                {
                    closed = false;
                }
                else if (!name.Equals(tag))
                {
                    alternate ??= name;
                    closed &= alternate.Equals(name);
                    alternateAtoms &= field is Expr.Literal { Value: Atom };

                    return;
                }

                if (AttributeLiteral.TryNormalizeConstant(field, out var literal) && literal is Nil)
                {
                    excludesNil = false;

                    return;
                }

                excludesNil &= NonNil(field, row, prior);
                Expr head;
                if (field is Expr.Tuple { Items: [var first, _] })
                {
                    head = first;
                }
                else if (literal is TupleTerm { Items: [var number, _] })
                {
                    head = new Expr.Literal(number);
                }
                else
                {
                    pairsOnly = false;

                    return;
                }

                hasPair = true;
                if (!ReadBound(head, out long value))
                {
                    bounded = false;

                    return;
                }

                heads = heads is { } interval
                    ? new(Math.Min(interval.Minimum, value), Math.Max(interval.Maximum, value))
                    : new(value, value);
            }

            void Visit(Expr value, Clause? row = null, Clause? prior = null)
            {
                switch (value)
                {
                    case Expr.Literal { Value: Atom atom }:
                        single ??= atom;
                        unique &= single.Equals(atom);
                        types |= AtomTypeBits;
                        break;
                    case Expr.Tuple tuple:
                        types |= TupleTypeBits;
                        if (tuple.Items is [var key, var field])
                        {
                            Observe(
                                key,
                                field,
                                row,
                                prior
                            );
                        }
                        else
                        {
                            closed = false;
                        }

                        break;
                    case Expr.Literal { Value: TupleTerm constant }:
                        types |= TupleTypeBits;
                        if (constant.Items is [var first, var second])
                        {
                            Observe(
                                new Expr.Literal(first),
                                new Expr.Literal(second),
                                row,
                                prior
                            );
                        }
                        else
                        {
                            closed = false;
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


        private void EmitReplyProjectionTest(ReplyFacts reply, int register, int forward)
        {
            owner.Op(IsTuple, LabelTag, forward);
            if (reply.FieldType == 0)
            {
                owner.Operand(XRegisterTag, register);
            }
            else
            {
                owner.EmitTypedRegister(register, reply.FieldType);
            }

            if (!reply.PairsOnly)
            {
                owner.Op(TestArity, LabelTag, forward);
                owner.Operand(XRegisterTag, register);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }
        }

        private void EmitReplyHeadTest(
            ReplyFacts reply,
            Term expected,
            int failure,
            int register = 0
        )
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            if (reply.Head is { } range)
            {
                owner.EmitTypedRegister(
                    register,
                    IntegerTypeBits,
                    range.Minimum,
                    range.Maximum
                );
            }
            else
            {
                owner.Operand(XRegisterTag, register);
            }

            owner.LiteralOperand(expected);
        }

        private bool TryEmitSingleRecordRequest(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Patterns: [
                    Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag },
                        Pattern.Literal { Value: Atom key }, Pattern.Variable source]
                    },
                    Pattern.Variable input]
                } row] || !DistinctBindings(source, input))
            {
                return false;
            }

            if (row is
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable argument,
                            Expr.List { Items: [var prefix], Tail: Expr.Variable tail }]
                        } send,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                            Pattern.Literal { Value: Atom ok }, Pattern.Variable ignored]
                            }], Body: var result
                        }, var miss]
                    }
                }
                && argument.Name == source.Name && tail.Name == input.Name
                && ignored.Name != source.Name && ignored.Name != input.Name
                && HasFreshIdentityExit(miss, source, input) && HasOrdinaryClosedTryTarget(send)
                && AttributeLiteral.TryNormalizeConstant(prefix, out var head)
                && AttributeLiteral.TryNormalizeConstant(result, out var direct))
            {
                int fallback = Label();
                EmitPrefix();
                EmitFrameAllocation(2, 0, ConsHeapWords);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(head);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTuplePart(0, 2, 0);
                EmitBranchCall(send, location);
                EmitReplyTagTest(ReadProjectedReplyType(send, ok), ok, fallback);
                owner.EmitConstant(direct, 0);
                owner.EmitFrameReturn(0);
                Mark(fallback);
                owner.EmitFrameReturn(0);

                return true;
            }

            if (row.Guard is null || PredicateConjuncts(row.Guard).ToArray() is not [
                    var integer, Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable size, Right: var floor }]
                || size.Name != input.Name || !IsDirectStateBif(integer, AutoImportNames.IsInteger, input.Name)
                || !ReadRequestBound(floor, out long minimum)
                || row.Body is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: { } inner, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Pattern.Variable packet, Value: Expr.Bits bits },
                        Expr.Case
                            {
                                Value: Expr.Call first, Clauses: [var early, var accepted,
                                {
                                    Guard: null, Patterns: [Pattern.Tuple
                                    {
                                        Items: [
                                Pattern.Literal { Value: Atom alternate }, Pattern.Literal reason]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Call { Module: not null, DynamicRemote: false, Arguments.Count: 0 } effect,
                                    Expr.Case { Value: Expr.Call again, Clauses: [var repeatedEarly, var repeated, var finalMiss] }]
                                    }
                                }, var firstMiss]
                            }]
                        }
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var invalid }]
                }
                || !ReadRequestRange(PredicateConjuncts(inner).ToArray(), input.Name, out var range)
                || minimum < range.Minimum || minimum > range.Maximum || !DistinctBindings(source, input, packet)
                || !AttributeLiteral.TryNormalizeConstant(invalid, out var outside)
                || !SameArguments(first, source, packet) || !SameArguments(again, source, packet)
                || !HasOrdinaryClosedTryTarget(first) || !HasOrdinaryClosedTryTarget(again) || again.Function != first.Function
                || !HasFreshIdentityExit(
                    firstMiss,
                    source,
                    input,
                    packet
                ) || !HasFreshIdentityExit(
                    finalMiss,
                    source,
                    input,
                    packet
                )
                || !ReadProjection(
                    early,
                    accepted,
                    packet,
                    out var plan
                )
                || !ReadProjection(
                    repeatedEarly,
                    repeated,
                    packet,
                    out var retry
                ) || !plan.Equals(retry))
            {
                return false;
            }

            var facts = ReadProjectedReplyType(first, plan.Tag);
            if (!alternate.Equals(facts.Alternate) || alternate.Equals(plan.Tag))
            {
                return false;
            }

            var segments = ReadBinaryConstruction(bits);
            if (segments.Count == 0 || segments.Any(part => part.Bytes is null &&
                (part.Kind != BitSegmentTypes.Integer || part.Size is not Expr.Literal { Value: Integer }
                    || part.Value is not Expr.Variable number || number.Name != input.Name)))
            {
                return false;
            }

            int project = Label();
            int recover = Label();
            int shortResult = Label();
            int projectAgain = Label();
            int forward = Label();
            int reject = Label();
            EmitPrefix();
            owner.Op(IsInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(Term.I(minimum));
            owner.Op(IsGreaterOrEqual, LabelTag, reject);
            owner.LiteralOperand(Term.I(range.Maximum));
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: minimum);
            var at = location;
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                2,
                BinaryConstructionResultUnit(segments),
                2,
                segments.Count
            );
            foreach (var segment in segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    owner.EmitTypedRegister(
                        1,
                        IntegerTypeBits,
                        minimum,
                        range.Maximum
                    );
                    EmitDirectOperand(row, segment.Size);
                }
            }

            // The first call dominates the retry. Both arguments are live
            // through its effect, but only the tested input survives retry.
            const int frame = 3;
            EmitFrameAllocation(3, frame);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(
                0,
                2,
                0,
                XRegisterTag,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            Load(0);
            at = EmitBranchCall(first, at);
            owner.Op(IsTuple, LabelTag, forward);
            owner.EmitTypedRegister(0, facts.Type);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, plan.Tag.Name, recover);
            EmitProjection(2, project, false);

            Mark(recover);
            owner.Op(ExactEqualTest, LabelTag, forward);
            if (facts.AlternateAtoms)
            {
                owner.EmitTypedRegister(2, AtomTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 2);
            }

            owner.LiteralOperand(reason.Value);
            at = EmitBranchCall(effect, at);
            Load(1, 1);
            Load(0);
            ClearDetailSlots(0, 1);
            EmitBranchCall(again, at);
            EmitReplyTagTest(facts, plan.Tag, forward);
            owner.EmitTuplePart(0, 1, 1);
            EmitProjection(1, projectAgain, true);
            Mark(forward);
            owner.EmitFrameReturn(frame);
            Mark(reject);
            owner.EmitConstant(outside, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitPrefix()
            {
                EmitDetailRecordTest(
                    0,
                    3,
                    tag,
                    failure
                );
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitAtomTest(2, key.Name, failure);
            }

            static bool SameArguments(Expr.Call call, Pattern.Variable carrier, Pattern.Variable saved) =>
                call.Arguments is [Expr.Variable port, Expr.Variable command]
                && port.Name == carrier.Name && command.Name == saved.Name;

            bool ReadProjection(
                Clause special,
                Clause normal,
                Pattern.Variable saved,
                out (Atom Tag, Term Head, Term Limit, Term Short, Atom Label) projection
            )
            {
                projection = default;
                if (special is not
                    {
                        Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom name },
                            Pattern.Tuple { Items: [Pattern.Literal test, Pattern.Variable skip] }]
                        }],
                        Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable length, Right: Expr.Literal limit }
                    } || length.Name != input.Name || !AttributeLiteral.TryNormalizeConstant(special.Body, out var constant)
                    || normal is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom other },
                            Pattern.Tuple { Items: [Pattern.Variable unused, Pattern.Variable data] }]
                        }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Variable value] }
                    } || !name.Equals(other) || value.Name != data.Name || IsWildcard(data) || unused.Name == data.Name
                    || new[] { skip, unused, data }.Any(p => p.Name == source.Name || p.Name == input.Name || p.Name == saved.Name))
                {
                    return false;
                }

                projection = (name, test.Value, limit.Value, constant, label);

                return true;
            }

            void EmitProjection(int field, int keep, bool last)
            {
                EmitReplyProjectionTest(facts, field, forward);
                owner.EmitTuplePart(field, 0, 0);
                EmitReplyHeadTest(facts, plan.Head, keep);
                owner.Op(last ? ExactNotEqualTest : ExactEqualTest, LabelTag, last ? keep : shortResult);
                owner.EmitTypedRegister(
                    2,
                    IntegerTypeBits,
                    minimum,
                    range.Maximum,
                    YRegisterTag
                );
                owner.LiteralOperand(plan.Limit);
                if (last)
                {
                    Mark(shortResult);
                    owner.EmitConstant(plan.Short, 0);
                    owner.EmitFrameReturn(frame);
                }

                Mark(keep);
                EmitOwnedRecordHeap(3, field + 1);
                owner.EmitTuplePart(field, 1, 0);
                EmitWrappingPair(plan.Label, 0);
                owner.EmitFrameReturn(frame);
            }
        }

        private void EmitReplyTagTest(ReplyFacts reply, Atom success, int forward)
        {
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
                    EmitRequestLower(2, minimum, bad);
                }

                EmitRequestLower(1, first.Minimum, outside);
                EmitRequestUpper(1, first, outside);
                if (initialMinimum.HasValue)
                {
                    EmitRequestUpper(2, second, outside);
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
            EmitReplyTagTest(reply, success, forward);
            if (direct is not null)
            {
                owner.EmitConstant(direct, 0);
            }
            else
            {
                owner.EmitTuplePart(0, 1, 1);
                EmitReplyProjectionTest(reply, 1, forward);
                if (initialMinimum.HasValue)
                {
                    owner.EmitTuplePart(1, 0, 0);
                    EmitReplyHeadTest(reply, emptyField!, project);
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
        }

        private void EmitRequestLower(int input, long minimum, int target)
        {
            owner.Op(IsGreaterOrEqual, LabelTag, target);
            owner.EmitTypedRegister(input, IntegerTypeBits);
            owner.LiteralOperand(Term.I(minimum));
        }

        private void EmitRequestUpper(int input, ClosedInputRange interval, int outside)
        {
            owner.Op(IsGreaterOrEqual, LabelTag, outside);
            owner.LiteralOperand(Term.I(interval.Maximum));
            owner.EmitTypedRegister(input, IntegerTypeBits, lower: interval.Minimum);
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

        // Group disjoint constructors before sorting their literal keys.
        // Integer inputs are rewritten by the leading row. The following
        // tuple and atom rows can be reordered only within separate domains.
        private bool TryEmitNormalizingDispatch(FunctionDefinition function)
        {
            var rows = function.Clauses;
            if (function.Arity != 1 || !CanUseEntryTypeFacts() || recursiveClosure is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || rows is not [
                {
                    Patterns: [Pattern.Variable number], Guard: { } test, Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }]
                    } normalize
                },
                    .., { Patterns: [Erlang.Pattern.Variable], Guard: null, Body: var fallback }]
                || IsWildcard(number) || value.Name != number.Name || !IsDirectStateBif(test, AutoImportNames.IsInteger, number.Name)
                || normalize.Function != function.Name || !HasOrdinaryClosedTryTarget(normalize)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out var invalid))
            {
                return false;
            }

            var atoms = new Dictionary<Atom, (Term Argument, Expr.Call Call)>();
            var pairs = new Dictionary<Atom, (Atom Tag, Term Suffix)>();
            foreach (var row in rows.Skip(1).SkipLast(1))
            {
                if (row is
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom key }],
                        Body: Expr.Call { Arguments: [var arg] } tail
                    }
                    && tail.Function == function.Name && HasOrdinaryClosedTryTarget(tail)
                    && AttributeLiteral.TryNormalizeConstant(arg, out var constant)
                    && atoms.TryAdd(key, (constant, tail)))
                {
                    continue;
                }

                if (row is not
                    {
                        Guard: { } guard,
                        Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom selector }, Pattern.Variable field] }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable projected, var suffix] }
                    } || IsWildcard(field) || projected.Name != field.Name || !IsDirectStateBif(guard, AutoImportNames.IsInteger, field.Name)
                    || !AttributeLiteral.TryNormalizeConstant(suffix, out var literal) || !pairs.TryAdd(selector, (result, literal)))
                {
                    return false;
                }
            }

            if (atoms.Count < 2 || pairs.Count < 2)
            {
                return false;
            }

            int compound = Label();
            var tuples = Schedule(pairs.Keys);
            int simple = Label();
            var scalars = Schedule(atoms.Keys);
            int miss = Label();
            owner.Op(IsInteger, LabelTag, compound);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(tag, 0);
            EmitTerminalCallTail(
                normalize,
                null,
                false,
                0
            );
            Mark(compound);
            owner.Op(IsTuple, LabelTag, simple);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitLiteralBranches(1, miss, tuples);
            foreach (var (key, label) in tuples)
            {
                var (result, suffix) = pairs[(Atom)key];
                Mark(label);
                owner.Op(IsInteger, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(result);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(suffix);
                owner.instructions.WriteByte(Return);
            }

            Mark(simple);
            EmitLiteralBranches(0, miss, scalars);
            foreach (var (key, label) in scalars)
            {
                Mark(label);
                var (argument, call) = atoms[(Atom)key];
                owner.EmitConstant(argument, 0);
                EmitTerminalCallTail(
                    call,
                    null,
                    false,
                    0
                );
            }

            Mark(miss);
            owner.EmitConstant(invalid, 0);
            owner.instructions.WriteByte(Return);

            return true;

            (Term Key, int Label)[] Schedule(IEnumerable<Atom> keys) =>
                keys.OrderByDescending(key => key, Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)))
                    .Select(key => ((Term)key, Label())).ToArray();
        }

        // A recursive tail edge adds no new normal return. All other
        // results must be tuples. Arity alone must imply the expected
        // tag, the integer projection and a bounded final element.
        private bool ReadIntegerTriple(Expr.Call call, Atom tag, out ClosedInputRange range)
        {
            range = default;
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            var target = localFunctions[(call.Function, call.Arguments.Count)];
            bool hasTriple = false;
            foreach (var row in target.Clauses)
            {
                if (row.Body is Expr.Call tail && tail.Function == target.Name && tail.Arguments.Count == target.Arity
                    && HasOrdinaryClosedTryTarget(tail))
                {
                    continue;
                }

                if (row.Body is Expr.Tuple other && other.Items.Count != 3
                    || row.Body is Expr.Literal { Value: TupleTerm literal } && literal.Items.Count != 3)
                {
                    continue;
                }

                if (row.Body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, var middle, var suffix] }
                    || !tag.Equals(key) || !ReadBound(suffix, out long value)
                    || !(ReadBound(middle, out _) || middle is Expr.Variable variable && row.Guard is { } guard
                        && PredicateConjuncts(guard).Any(predicate => IsDirectStateBif(predicate, AutoImportNames.IsInteger, variable.Name))))
                {
                    return false;
                }

                range = hasTriple
                    ? new(Math.Min(range.Minimum, value), Math.Max(range.Maximum, value))
                    : new(value, value);
                hasTriple = true;
            }

            return hasTriple;
        }

        private bool TryEmitNormalizedFieldTail(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || !CanUseEntryTypeFacts() || recursiveClosure is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom record }, Pattern.Literal { Value: Atom key },
                        Pattern.Variable payload]
                    }, Pattern.Variable argument],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input] } call,
                        Clauses: [
                        {
                            Guard: { } guard, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                    Pattern.Literal { Value: Atom tag }, Pattern.Variable number, Pattern.Variable code]
                            }],
                            Body: Expr.Call { Arguments: [Expr.Variable port, Expr.Bits bits] } tail
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom same }, var ignored, var discarded]
                            }], Body: var invalid
                        },
                            var miss]
                    }
                } row]
                || !DistinctBindings(
                    payload,
                    argument,
                    number,
                    code
                ) || input.Name != argument.Name || port.Name != payload.Name
                || !tag.Equals(same) || !IsWildcard(ignored) || !IsWildcard(discarded)
                || !HasFreshIdentityExit(miss, payload, argument) || !HasOrdinaryClosedTryTarget(tail)
                || !AttributeLiteral.TryNormalizeConstant(invalid, out var reject)
                || !ReadRequestRange(PredicateConjuncts(guard).ToArray(), number.Name, out var limits)
                || !ReadIntegerTriple(call, tag, out var codes))
            {
                return false;
            }

            var segments = ReadBinaryConstruction(bits);
            if (segments.Count == 0 || segments.Any(part => part.Bytes is null &&
                (part.Kind != BitSegmentTypes.Integer || part.Size is not Expr.Literal { Value: Integer }
                    || part.Value is not Expr.Variable value || value.Name != number.Name && value.Name != code.Name)))
            {
                return false;
            }

            int outside = Label();
            int forward = Label();
            EmitDetailRecordTest(
                0,
                3,
                record,
                failure
            );
            owner.EmitTuplePart(0, 1, 2);
            // The payload belongs to the live X prefix of the success frame.
            owner.frameEntryTupleReads.Add((entries[(function.Name, function.Arity)], 0, 2, 3));
            owner.EmitTuplePart(0, 2, 3);
            owner.EmitAtomTest(2, key.Name, failure);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(call, location);
            owner.Op(TestArity, LabelTag, forward);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, outside);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(Term.I(limits.Minimum));
            owner.Op(IsGreaterOrEqual, LabelTag, outside);
            owner.LiteralOperand(Term.I(limits.Maximum));
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: limits.Minimum);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                2,
                BinaryConstructionResultUnit(segments),
                1,
                segments.Count
            );
            foreach (var segment in segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    bool first = ((Expr.Variable)segment.Value).Name == number.Name;
                    var range = first ? limits : codes;
                    owner.EmitTypedRegister(
                        first ? 1 : 0,
                        IntegerTypeBits,
                        range.Minimum,
                        range.Maximum
                    );
                    EmitDirectOperand(row, segment.Size);
                }
            }

            Load(0);
            EmitTerminalCallTail(
                tail,
                null,
                true,
                1
            );
            Mark(outside);
            owner.EmitConstant(reject, 0);
            owner.EmitFrameReturn(1);
            Mark(forward);
            owner.EmitFrameReturn(1);

            return true;
        }

        // Partition by the first literal before consuming a list prefix.
        // Failure must retain both entry operands until all length and
        // shape tests have succeeded. A live suffix can then go straight
        // to the stack slot that spans the projection call.
        private bool TryEmitPrefixColumns(FunctionDefinition function)
        {
            if (function.Arity != 2 || !CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable right],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom failure },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, Expr.Variable key, Expr.Variable payload] }]
                    }
                }
                || !DistinctBindings(left, right) || left.Name != key.Name || right.Name != payload.Name)
            {
                return false;
            }

            var groups = new Dictionary<Integer, List<Clause>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns is not [Pattern.Literal { Value: Integer selector }, _])
                {
                    return false;
                }

                if (!groups.TryGetValue(selector, out var rows))
                {
                    groups.Add(selector, rows = []);
                }

                rows.Add(row);
            }

            if (groups.Count < 2)
            {
                return false;
            }

            var arms = new List<(Term Key, Action<int, int> Emit, bool Split)>();
            foreach (var (selector, rows) in groups.OrderByDescending(item => item.Key.Value))
            {
                if (rows is [
                    { Guard: null, Patterns: [_, var nil], Body: var empty },
                    {
                        Guard: null, Patterns: [_, Pattern.Variable item], Body: Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom label }, Expr.Variable data]
                        }
                    }]
                    && IsEmptyListPattern(nil) && !IsWildcard(item) && item.Name == data.Name
                    && AttributeLiteral.TryNormalizeConstant(empty, out var constant))
                {
                    arms.Add((selector, (_, nonempty) =>
                    {
                        owner.EmitNilTest(XRegisterTag, 1, nonempty);
                        owner.EmitConstant(constant, 0);
                        owner.instructions.WriteByte(Return);
                        Mark(nonempty);
                        EmitOwnedRecordHeap(3, 2);
                        EmitWrappingPair(label, 1);
                        owner.instructions.WriteByte(Return);
                    }, true));
                }
                else if (rows is [
                    {
                        Guard: { } guard, Patterns: [_, Pattern.Variable input],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call { Arguments: [Expr.Variable source] } unary] }
                    }] && !IsWildcard(input) && input.Name == source.Name && IsDirectStateBif(guard, AutoImportNames.IsList, input.Name)
                    && !unary.DynamicRemote && (HasOrdinaryClosedTryTarget(unary) || owner.ResolvesErlangBif(unary)))
                {
                    arms.Add((selector, (miss, _) =>
                    {
                        owner.Op(IsList, LabelTag, miss);
                        owner.Operand(XRegisterTag, 1);
                        EmitFrameAllocation(2, 0);
                        owner.MoveToX0(XRegisterTag, 1);
                        EmitBranchCall(unary, location);
                        EmitOwnedRecordHeap(3, 1);
                        EmitWrappingPair(tag, 0);
                        owner.EmitFrameReturn(0);
                    }, false));
                }
                else if (rows is [
                    {
                        Guard: null, Patterns: [_, Pattern.List list], Body: Expr.Tuple
                        {
                            Items: [
                    Expr.Literal { Value: Atom result }, var wrapped]
                        }
                    }]
                    && ReadPrefixProjection(list, wrapped) is { } projection)
                {
                    arms.Add((selector, (miss, _) =>
                        EmitPrefixProjection(
                            projection.Call,
                            result,
                            projection.Suffix,
                            miss
                        ), false));
                }
                else
                {
                    return false;
                }
            }

            var labels = arms.Select(arm => (Start: Label(), Nonempty: arm.Split ? Label() : 0)).ToArray();
            int fallback = Label();
            EmitLiteralBranches(0, fallback, arms.Select((arm, i) => (arm.Key, labels[i].Start)).ToArray());
            for (int i = 0; i < arms.Count; i++)
            {
                Mark(labels[i].Start);
                arms[i].Emit(fallback, labels[i].Nonempty);
            }

            Mark(fallback);
            EmitOwnedRecordHeap(7, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(reason);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitWrappingPair(failure, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private (Expr.Call Call, bool Suffix)? ReadPrefixProjection(Pattern.List list, Expr result)
        {
            bool open = list.Tail is not null;
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (open)
            {
                if (list.Tail is not Pattern.Variable suffix || IsWildcard(suffix)
                    || result is not Expr.Tuple { Items: [var nested, Expr.Variable rest] } || rest.Name != suffix.Name)
                {
                    return null;
                }

                names.Add(suffix.Name);
                result = nested;
            }

            if (result is not Expr.Call call || call.Arguments.Count != list.Items.Count || !HasOrdinaryClosedTryTarget(call)
                || list.Items.Count < 2 || list.Items.Count + 2 >= FirstReservedXRegister)
            {
                return null;
            }

            for (int index = 0; index < list.Items.Count; index++)
            {
                if (list.Items[index] is not Pattern.Variable item || IsWildcard(item) || !names.Add(item.Name)
                    || call.Arguments[index] is not Expr.Variable arg || arg.Name != item.Name)
                {
                    return null;
                }
            }

            return (call, open);
        }

        private void EmitPrefixProjection(
            Expr.Call call,
            Atom label,
            bool suffix,
            int failure
        )
        {
            int count = call.Arguments.Count;
            var moves = new List<(int Destination, int Source)>();
            int cursor = 1;
            const int next = 3;
            for (int i = 0; i < count; i++)
            {
                owner.EmitNonemptyList(cursor, failure);
                bool final = suffix && i == count - 1;
                int head = i == 0 ? 2 : i + 3;
                if (final)
                {
                    // The final extraction may reuse its destination argument
                    // when that register is free. Otherwise X0 is dead here.
                    EmitFrameAllocation(head, 1);
                    head = moves.Any(move => move.Source == i) ? 0 : i;
                }

                owner.Op(GetList, XRegisterTag, cursor);
                owner.Operand(XRegisterTag, head);
                owner.Operand(final ? YRegisterTag : XRegisterTag, final ? 0 : next);
                cursor = next;
                if (i != head)
                {
                    moves.Add((i, head));
                }
            }

            if (!suffix)
            {
                owner.EmitNilTest(XRegisterTag, cursor, failure);
                EmitFrameAllocation(count + 3, 0);
            }

            owner.EmitOrderedTailMoves(moves, []);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(suffix ? 6 : 3, 1);
            if (suffix)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
            }

            EmitWrappingPair(label, 0);
            owner.EmitFrameReturn(suffix ? 1 : 0);
        }

        private sealed record PairProducer(
            Clause Row,
            Expr.Call Repeat,
            Expr.Call Reverse,
            Expr.Call Finish,
            Term Seed,
            Term Invalid,
            Term Outside,
            ClosedInputRange Key,
            ClosedInputRange Length,
            string KeyName,
            Expr.Bits Packet
        );

        private PairProducer? ReadPairProducer(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 3))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable id, var nil, Pattern.Variable collected],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable carrier, Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                            Arguments: [Expr.Variable list]
                        } reverse, var start]
                    } finish
                },
                {
                    Patterns: [Pattern.Variable first, Pattern.List
                    {
                        Items: [
                            Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable size] }], Tail: Pattern.Variable rest
                    },
                            Pattern.Variable acc],
                    Guard: { } entry,
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: { } inner, Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable original, Expr.Variable next,
                                Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable length, Expr.Bits bits] }], Tail: Expr.Variable previous }
                            ]
                            } repeat
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var rejected }]
                    }
                } row,
                { Guard: null } miss]
                || !IsEmptyListPattern(nil) || !DistinctBindings(id, collected) || carrier.Name != id.Name || collected.Name != list.Name
                || !HasOrdinaryClosedTryTarget(finish) || !AttributeLiteral.TryNormalizeConstant(start, out var seed)
                || !DistinctBindings(
                    first,
                    key,
                    size,
                    rest,
                    acc
                ) || first.Name != original.Name || next.Name != rest.Name
                || previous.Name != acc.Name || length.Name != size.Name || !HasOrdinaryClosedTryTarget(repeat)
                || repeat.Function != function.Name || !HasUnconditionalParameters(miss)
                || !AttributeLiteral.TryNormalizeConstant(miss.Body, out var invalid)
                || !AttributeLiteral.TryNormalizeConstant(rejected, out var outside)
                || PredicateConjuncts(entry).ToArray() is not [var a, var b, Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable value, Right: var limit
                }]
                || value.Name != size.Name || !IsDirectStateBif(a, AutoImportNames.IsInteger, key.Name)
                || !IsDirectStateBif(b, AutoImportNames.IsInteger, size.Name) || !ReadRequestBound(limit, out long low))
            {
                return null;
            }

            var bounds = PredicateConjuncts(inner).ToArray();
            if (bounds.Length != 6 || !ReadRequestRange(bounds[..3], key.Name, out var offset)
                || !ReadRequestRange(bounds[3..], size.Name, out var count) || low < count.Minimum || low > count.Maximum
                || bits.Segments.Count == 0 || bits.Segments.Any(s => s.Value is Expr.Variable input
                    && input.Name != key.Name && input.Name != size.Name))
            {
                return null;
            }

            return new(
                row,
                repeat,
                reverse,
                finish,
                seed,
                invalid,
                outside,
                offset,
                count with { Minimum = low },
                key.Name,
                bits
            );
        }

        private bool TryEmitPairProducer(FunctionDefinition function)
        {
            if (ReadPairProducer(function) is not { } plan)
            {
                return false;
            }

            var segments = ReadBinaryConstruction(plan.Packet);
            if (segments.Count == 0 || segments.Any(s => s.Bytes is null &&
                (s.Kind != BitSegmentTypes.Integer || s.Size is not Expr.Literal { Value: Integer } || s.Value is not Erlang.Compiler.Expr.Variable)))
            {
                return false;
            }

            int outside = Label();
            int done = Label();
            int invalid = Label();
            EmitPairHead(function.Arity, done, invalid);
            owner.EmitTuplePart(3, 1, 3);
            owner.Op(IsInteger, LabelTag, invalid);
            owner.Operand(XRegisterTag, 3);
            EmitRequestLower(3, plan.Length.Minimum, invalid);
            EmitRequestLower(4, plan.Key.Minimum, outside);
            EmitRequestUpper(4, plan.Key, outside);
            EmitRequestUpper(3, plan.Length, outside);
            var at = location;
            owner.EmitArithmeticLine(plan.Packet.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                5,
                BinaryConstructionResultUnit(segments),
                4,
                segments.Count,
                3 + ConsHeapWords
            );
            foreach (var segment in segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    bool key = ((Expr.Variable)segment.Value).Name == plan.KeyName;
                    var range = key ? plan.Key : plan.Length;
                    owner.EmitTypedRegister(
                        key ? 4 : 3,
                        IntegerTypeBits,
                        range.Minimum,
                        range.Maximum
                    );
                    EmitDirectOperand(plan.Row, segment.Size);
                }
            }

            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            owner.Op(PutList, XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            EmitTerminalCallTail(
                plan.Repeat,
                null,
                false,
                0
            );
            Mark(outside);
            owner.EmitConstant(plan.Outside, 0);
            owner.instructions.WriteByte(Return);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 1, invalid);
            EmitReversedTail(
                function.Arity,
                plan.Reverse,
                plan.Finish,
                plan.Seed
            );
            Mark(invalid);
            owner.EmitConstant(plan.Invalid, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // Reversing a list preserves its element type. Check every seed
        // and recursive edge of both functions before skipping any tests
        // on the list spine or its elements.
        private ClosedInputRange? ReversedPairRange(FunctionDefinition function, Expr.Call first, Expr.Call second)
        {
            ClosedInputRange? range = null;
            if (!HasOnlyLocalCalls(function, 3, Accepts))
            {
                return null;
            }

            return range;

            bool Accepts(FunctionDefinition caller, Expr.Call call)
            {
                if (caller.Name == function.Name && caller.Arity == 3)
                {
                    return ReferenceEquals(call, first) || ReferenceEquals(call, second);
                }

                if (ReadPairProducer(caller) is not { } plan || !ReferenceEquals(call, plan.Finish)
                    || !HasOnlyLocalCalls(
                        caller,
                        3,
                        (_, edge) => ReferenceEquals(edge, plan.Repeat)
                        || AttributeLiteral.TryNormalizeConstant(edge.Arguments[2], out var seed) && seed is Nil
                    ))
                {
                    return false;
                }

                range = range is { } known
                    ? new(Math.Min(known.Minimum, plan.Length.Minimum), Math.Max(known.Maximum, plan.Length.Maximum))
                    : plan.Length;

                return true;
            }
        }

        private bool TryEmitReversedPairs(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 3))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable ignored, var nil, Pattern.Variable result],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom complete }, Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                            Arguments: [Expr.Variable reversed]
                        } reverse]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable id, Pattern.List
                    {
                        Items: [
                            Pattern.Tuple { Items: [Pattern.Variable length, Pattern.Variable command] }], Tail: Pattern.Variable rest
                    },
                            Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable arg] } call,
                        Clauses: [
                        {
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom key },
                                        Pattern.Tuple { Items: [Pattern.Literal head, Pattern.Variable skip] }]
                            }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactNotEqual,
                                Left: Expr.Variable checkedLength, Right: Expr.Literal limit
                            },
                            Body: Expr.Call early
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom same },
                                        Pattern.Tuple { Items: [Pattern.Variable unused, Pattern.Variable payload] }]
                            }],
                            Body: Expr.Call normal
                        }, var miss]
                    }
                }]
                || !IsEmptyListPattern(nil) || ignored.Name == result.Name || IsWildcard(result) || result.Name != reversed.Name
                || !DistinctBindings(
                    id,
                    length,
                    command,
                    rest,
                    acc,
                    payload
                ) || input.Name != id.Name || arg.Name != command.Name
                || !HasOrdinaryClosedTryTarget(call) || !key.Equals(same) || length.Name != checkedLength.Name
                || early.Arguments is not [_, _, Expr.List { Items: [var empty] }]
                || !AttributeLiteral.TryNormalizeConstant(empty, out var constant)
                || normal.Arguments is not [_, _, Expr.List { Items: [Expr.Variable value] }] || value.Name != payload.Name)
            {
                return false;
            }

            var bound = new[] { id, length, command, rest, acc };
            if (!HasFreshIdentityExit(miss, bound) || bound.Any(p => p.Name == skip.Name || p.Name == unused.Name)
                || payload.Name == unused.Name || !Continues(early) || !Continues(normal)
                || ReversedPairRange(function, early, normal) is not { } range)
            {
                return false;
            }

            var facts = ReadProjectedReplyType(call, key);
            bool proven = facts.PairsOnly && facts.FieldType == NonNilTypeBits;
            int field = proven ? 0 : 1;
            int project = Label();
            int forward = Label();
            int done = Label();
            const int frame = 4;
            owner.EmitNonemptyList(1, done);
            EmitFrameAllocation(3, frame);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.Op(GetList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTuplePart(
                0,
                0,
                0,
                XRegisterTag,
                YRegisterTag
            );
            owner.EmitTuplePart(0, 1, 1);
            Load(3);
            EmitBranchCall(call, location);
            EmitReplyTagTest(facts, key, forward);
            owner.EmitTuplePart(0, 1, field);
            if (!proven)
            {
                EmitReplyProjectionTest(facts, field, forward);
            }

            int test = 1 - field;
            owner.EmitTuplePart(field, 0, test);
            EmitReplyHeadTest(
                facts,
                head.Value,
                project,
                test
            );
            owner.Op(ExactNotEqualTest, LabelTag, project);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                range.Minimum,
                range.Maximum,
                YRegisterTag
            );
            owner.LiteralOperand(limit.Value);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(constant);
            Continue(early);
            Mark(project);
            EmitOwnedRecordHeap(ConsHeapWords, field + 1);
            owner.EmitTuplePart(field, 1, 0);
            owner.Op(PutList, XRegisterTag, 0);
            Continue(normal);
            Mark(forward);
            owner.EmitFrameReturn(frame);
            Mark(done);
            EmitFrameAllocation(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(reverse, location);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(complete, 0);
            owner.EmitFrameReturn(0);

            return true;

            bool Continues(Expr.Call recur) =>
                recur.Function == function.Name && HasOrdinaryClosedTryTarget(recur)
                && recur.Arguments is [Expr.Variable port, Expr.Variable next, Expr.List { Items.Count: 1, Tail: Expr.Variable tail }]
                && port.Name == id.Name && next.Name == rest.Name && tail.Name == acc.Name;

            void Continue(Expr.Call recur)
            {
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 2);
                Load(1, 1);
                Load(3);
                EmitTerminalCallTail(
                    recur,
                    null,
                    true,
                    frame
                );
            }
        }


        // OTP beam_ssa_type joins initial counter values at the recursive
        // entry. Positive steps preserve the minimum, including after a
        // successful conversion. A foreign or indirect edge invalidates it.
        private long? IndexedFoldMinimum(FunctionDefinition function, params Expr.Call[] steps)
        {
            long? minimum = null;
            if (!HasOnlyLocalCalls(function, function.Arity, Accepts))
            {
                return null;
            }

            return minimum;

            bool Accepts(FunctionDefinition caller, Expr.Call edge)
            {
                if (steps.Any(step => ReferenceEquals(edge, step)))
                {
                    return true;
                }

                if (!ReadBound(edge.Arguments[2], out long seed)
                    || function.Arity == 4 && (!AttributeLiteral.TryNormalizeConstant(edge.Arguments[3], out var list) || list is not Nil))
                {
                    return false;
                }

                minimum = minimum is { } previous ? Math.Min(previous, seed) : seed;

                return true;
            }
        }

        private static Atom? ErrorReasonWrapper(Clause handler, params Pattern.Variable[] bound)
        {
            if (handler is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom { Name: ErlangExceptionClasses.Error } },
                        Pattern.Variable reason, Pattern.Variable stack]
                    }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable field] }
                } || field.Name != reason.Name || IsWildcard(reason) || !IsWildcard(stack)
                || bound.Any(p => p.Name == reason.Name))
            {
                return null;
            }

            return tag;
        }

        private void EmitErrorClassBranch(int token, int rethrow)
        {
            owner.Op(TryCase, YRegisterTag, token);
            owner.Op(ExactEqualTest, LabelTag, rethrow);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(Term.A(ErlangExceptionClasses.Error));
        }

        private void EmitCaughtReason(Atom tag, int frame, int rethrow)
        {
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(tag, 1);
            owner.EmitFrameReturn(frame);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
        }

        private sealed record IndexedStep(
            Expr.Call Recur,
            Expr.Binary Increment,
            Expr.Bits Packet,
            List<BinaryConstructionSegment> Segments
        );

        private IndexedStep? ReadIndexedStep(
            FunctionDefinition function,
            Clause row,
            Expr.Call recur,
            string payload
        )
        {
            if (row.Patterns is not [Pattern.Variable id, Pattern.List
                {
                    Items: [Pattern.Tuple
                    {
                        Items: [Pattern.Variable key, _]
                    }], Tail: Pattern.Variable rest
                }, Pattern.Variable index, Pattern.Variable list]
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                || recur.Arguments is not [Expr.Variable carrier, Expr.Variable next, Expr.Binary increment,
                    Expr.List { Items: [Expr.Bits packet], Tail: Expr.Variable previous }]
                || id.Name != carrier.Name || rest.Name != next.Name || list.Name != previous.Name
                || !IsPositiveIncrement(increment, index.Name))
            {
                return null;
            }

            var segments = ReadBinaryConstruction(packet);
            if (segments.Count == 0 || !segments.All(Valid))
            {
                return null;
            }

            return new(
                recur,
                increment,
                packet,
                segments
            );

            bool Valid(BinaryConstructionSegment segment) =>
                segment.Bytes is not null
                || segment is { Kind: BitSegmentTypes.Integer, Size: Expr.Literal { Value: Integer }, Value: Expr.Variable input }
                    && input.Name == key.Name
                || segment is
                {
                    Kind: BitSegmentTypes.Binary, Size: Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } },
                    Value: Expr.Variable suffix
                } && suffix.Name == payload;
        }

        private sealed record IndexedProducer(
            Expr.Call Reverse,
            Expr.Call Finish,
            Term Seed,
            Term Invalid,
            Atom Tag,
            Term Reason,
            ClosedInputRange Range,
            IndexedStep Direct,
            IndexedStep Converted,
            Expr.Call Convert,
            Atom Error,
            long Minimum
        );

        private IndexedProducer? ReadIndexedProducer(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 4))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable id, var nil, Pattern.Variable ignored, Pattern.Variable collected],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable carrier, Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                            Arguments: [Expr.Variable list]
                        } reverse, var start]
                    } finish
                },
                {
                    Patterns: [Pattern.Variable first, Pattern.List
                    {
                        Items: [
                            Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }], Tail: Pattern.Variable rest
                    },
                            Pattern.Variable counter, Pattern.Variable acc],
                    Guard: { } entry, Body: Expr.If { Clauses: [var fast, var slow, var outside] }
                } row, { Guard: null } miss]
                || !IsEmptyListPattern(nil) || !DistinctBindings(id, collected) || carrier.Name != id.Name || collected.Name != list.Name
                || ignored.Name == id.Name || ignored.Name == collected.Name
                || !HasOrdinaryClosedTryTarget(finish) || !AttributeLiteral.TryNormalizeConstant(start, out var seed)
                || !DistinctBindings(
                    first,
                    key,
                    value,
                    rest,
                    counter,
                    acc
                ) || !IsDirectStateBif(entry, AutoImportNames.IsInteger, key.Name)
                || !HasUnconditionalParameters(miss) || !AttributeLiteral.TryNormalizeConstant(miss.Body, out var invalid)
                || fast is not { Guard: { } fastGuard, Body: Expr.Call direct }
                || slow is not
                {
                    Guard: { } slowGuard, Body: Expr.Try
                    {
                        After: null, Body: Expr.Call
                        {
                            Arguments: [Expr.Variable arg], DynamicRemote: false
                        } convert,
                        Clauses: [{ Guard: null, Patterns: [Pattern.Variable binary], Body: Expr.Call converted }], Catches: [var handler]
                    }
                }
                || arg.Name != value.Name || !owner.ResolvesErlangBif(convert) || convert.Function != AutoImportNames.IolistToBinary
                || outside is not
                {
                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag },
                    Expr.Tuple { Items: [Expr.Variable number, var reason] }]
                    }
                }
                || counter.Name != number.Name || !AttributeLiteral.TryNormalizeConstant(reason, out var literal))
            {
                return null;
            }

            var tests = PredicateConjuncts(fastGuard).ToArray();
            var bound = new[] { first, key, value, rest, counter, acc };
            if (tests.Length != 4 || !ReadRequestRange(tests[..3], key.Name, out var range)
                || !IsDirectStateBif(tests[3], AutoImportNames.IsBinary, value.Name)
                || !ReadRequestRange(PredicateConjuncts(slowGuard).ToArray(), key.Name, out var alternate) || range != alternate
                || IsWildcard(binary) || bound.Any(p => p.Name == binary.Name) || ErrorReasonWrapper(handler, bound) is not { } error
                || ReadIndexedStep(
                    function,
                    row,
                    direct,
                    value.Name
                ) is not { } raw
                || ReadIndexedStep(
                    function,
                    row,
                    converted,
                    binary.Name
                ) is not { } normalized
                || IndexedFoldMinimum(function, direct, converted) is not { } minimum)
            {
                return null;
            }

            return new(
                reverse,
                finish,
                seed,
                invalid,
                tag,
                literal,
                range,
                raw,
                normalized,
                convert,
                error,
                minimum
            );
        }

        private void EmitPairHead(int arity, int done, int invalid)
        {
            owner.EmitNonemptyList(1, done);
            owner.Op(GetList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, arity);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsTuple, LabelTag, invalid);
            owner.Operand(XRegisterTag, arity);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, arity);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(arity, 0, arity + 1);
            owner.Op(IsInteger, LabelTag, invalid);
            owner.Operand(XRegisterTag, arity + 1);
        }

        private void EmitReversedTail(
            int arity,
            Expr.Call reverse,
            Expr.Call finish,
            Term seed
        )
        {
            EmitFrameAllocation(arity, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, arity - 1);
            EmitBranchCall(reverse, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(seed, 2);
            Load(0);
            EmitTerminalCallTail(
                finish,
                null,
                true,
                1
            );
        }

        private bool TryEmitIndexedProducer(FunctionDefinition function)
        {
            if (ReadIndexedProducer(function) is not { } plan)
            {
                return false;
            }

            int convert = Label();
            int caught = Label();
            int rethrow = Label();
            int outside = Label();
            int done = Label();
            int invalid = Label();
            EmitPairHead(function.Arity, done, invalid);
            EmitRequestLower(5, plan.Range.Minimum, outside);
            EmitRequestUpper(5, plan.Range, outside);
            owner.EmitTuplePart(4, 1, 4);
            owner.Op(IsBinary, LabelTag, convert);
            owner.Operand(XRegisterTag, 4);
            EmitStep(plan.Direct, false);

            // Only the conversion is protected. The catch token is the
            // highest slot. The key is consumed first on the success edge.
            Mark(convert);
            EmitFrameAllocation(6, 6);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(0, 4);
            owner.Op(TryEnter, YRegisterTag, 5);
            owner.Operand(LabelTag, caught);
            owner.MoveToX0(XRegisterTag, 4);
            EmitBranchCall(plan.Convert, location);
            owner.Op(TryEnd, YRegisterTag, 5);
            EmitStep(plan.Converted, true);
            Mark(caught);
            EmitErrorClassBranch(5, rethrow);
            EmitCaughtReason(plan.Error, 6, rethrow);

            Mark(outside);
            EmitOwnedRecordHeap(6, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(plan.Reason);
            EmitWrappingPair(plan.Tag, 0);
            owner.instructions.WriteByte(Return);

            Mark(done);
            owner.EmitNilTest(XRegisterTag, 1, invalid);
            EmitReversedTail(
                function.Arity,
                plan.Reverse,
                plan.Finish,
                plan.Seed
            );
            Mark(invalid);
            owner.EmitConstant(plan.Invalid, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitStep(IndexedStep step, bool framed)
            {
                int tag = framed ? YRegisterTag : XRegisterTag;
                int packet = framed ? 0 : 4;
                EmitSeededIncrement(
                    step.Increment,
                    framed ? 1 : 6,
                    tag,
                    framed ? 3 : 2,
                    framed ? 1 : 2,
                    plan.Minimum
                );
                var at = owner.lastEmittedLine;
                owner.EmitArithmeticLine(step.Packet.SourceLine, ref at);
                owner.BeginBinaryConstruction(
                    0,
                    framed ? 2 : 6,
                    BinaryConstructionResultUnit(step.Segments),
                    packet,
                    step.Segments.Count,
                    ConsHeapWords
                );
                foreach (var segment in step.Segments)
                {
                    if (EmitBinaryConstructionSegment(segment))
                    {
                        continue;
                    }

                    if (segment.Kind == BitSegmentTypes.Integer)
                    {
                        owner.EmitTypedRegister(
                            framed ? 0 : 5,
                            IntegerTypeBits,
                            plan.Range.Minimum,
                            plan.Range.Maximum,
                            tag
                        );
                    }
                    else
                    {
                        owner.EmitTypedRegister(packet, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                    }

                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }

                owner.Op(PutList, XRegisterTag, packet);
                owner.Operand(tag, framed ? 2 : 3);
                owner.Operand(XRegisterTag, 3);
                if (framed)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    Load(1, 1);
                    Load(4);
                }

                EmitTerminalCallTail(
                    step.Recur,
                    null,
                    framed,
                    framed ? 6 : 0
                );
            }
        }

        private bool TryEmitIndexedConsumer(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 3))
                || function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Variable skipId, var nil, Pattern.Variable skipCount], Body: var complete },
                {
                    Guard: null,
                    Patterns: [Pattern.Variable id, Pattern.List { Items: [Pattern.Variable item], Tail: Pattern.Variable rest },
                            Pattern.Variable index],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable carrier, Expr.Variable arg] } call,
                        Clauses: [var success, var exceptional, var fallback]
                    }
                }]
                || !IsEmptyListPattern(nil) || !IsWildcard(skipId) && skipId.Name == skipCount.Name
                || !AttributeLiteral.TryNormalizeConstant(complete, out var doneValue)
                || !DistinctBindings(
                    id,
                    item,
                    rest,
                    index
                ) || id.Name != carrier.Name || item.Name != arg.Name
                || !HasOrdinaryClosedTryTarget(call)
                || success is not
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable ignored] }],
                    Body: Expr.Call { Arguments: [Expr.Variable port, Expr.Variable next, Expr.Binary step] } recur
                }
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur) || port.Name != id.Name || next.Name != rest.Name
                || !IsPositiveIncrement(step, index.Name)
                || exceptional is not { Guard: null, Patterns: [var special], Body: Expr.Variable identity }
                || UnwrapTerminalPattern(special) is not (Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom alternate },
                    Pattern.Literal reason]
                }, { } alias)
                || identity.Name != alias || alias == VariableScopeNames.Wildcard || alternate.Equals(tag)
                || fallback is not
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable why] }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrap }, Expr.Tuple { Items: [Expr.Variable number, Expr.Variable error] }] }
                }
                || !key.Equals(alternate) || number.Name != index.Name || why.Name != error.Name || IsWildcard(why))
            {
                return false;
            }

            var bound = new[] { id, item, rest, index };
            if (bound.Any(p => p.Name == ignored.Name || p.Name == alias || p.Name == why.Name)
                || IndexedFoldMinimum(function, recur) is not { } minimum
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, edge) => ReferenceEquals(edge, recur)
                    || ReadIndexedProducer(caller) is { } producer && ReferenceEquals(edge, producer.Finish)
                ))
            {
                return false;
            }

            var facts = ReadProjectedReplyType(call, tag);
            if (!alternate.Equals(facts.Alternate) || facts.SingleAtom is not { } unmatched)
            {
                return false;
            }

            int checkReason = Label();
            int attachIndex = Label();
            int done = Label();
            int failed = Label();
            owner.EmitNonemptyList(1, done);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.Op(GetList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            var line = EmitBranchCall(call, location);
            owner.Op(IsTuple, LabelTag, failed);
            owner.EmitTypedRegister(0, facts.Type);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(ExactEqualTest, LabelTag, checkReason);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(tag);
            EmitSeededIncrement(
                step,
                0,
                YRegisterTag,
                1,
                2,
                minimum
            );
            Load(0, 1);
            Load(2);
            EmitTerminalCallTail(
                recur,
                null,
                true,
                3
            );
            Mark(checkReason);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, attachIndex);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(reason.Value);
            owner.EmitFrameReturn(3);
            Mark(attachIndex);
            EmitOwnedRecordHeap(6, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitWrappingPair(wrap, 0);
            owner.EmitFrameReturn(3);
            Mark(done);
            owner.EmitConstant(doneValue, 0);
            owner.instructions.WriteByte(Return);
            Mark(failed);
            owner.EmitLine(line);
            owner.instructions.WriteByte(CaseEnd);
            owner.LiteralOperand(unmatched);

            return true;
        }

        private sealed record ProjectedGuard(
            Expr.Call Decode,
            Expr.Call Apply,
            Atom Tag,
            Atom Record,
            Term Field,
            ClosedInputRange Bounds
        );

        private ProjectedGuard? ReadProjectedGuard(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not [
                {
                    Patterns: [Pattern.Variable data, Pattern.Variable list], Guard: { } guard,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable mode] } decode,
                        Clauses: [var first, var miss]
                    }
                }]
                || !DistinctBindings(data, list) || mode.Name != list.Name || !IsDirectStateBif(guard, AutoImportNames.IsList, list.Name)
                || !HasOrdinaryClosedTryTarget(decode) || ReadGuardedFold(localFunctions[(decode.Function, 1)]) is not { } fold
                || fold.Extension < 0 || fold.Extension > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || fold.Plan.Fallback is not TupleTerm { Items: [Atom invalid, _] }
                || first is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable flags, Pattern.Variable options] }],
                    Guard: { } check, Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Variable original, Expr.Variable value, Expr.Variable opts]
                        } apply, Clauses: [var success, var other]
                    }
                }
                || !DistinctBindings(
                    data,
                    list,
                    flags,
                    options
                ) || !IsDirectStateBif(check, AutoImportNames.IsInteger, flags.Name)
                || data.Name != original.Name || flags.Name != value.Name || options.Name != opts.Name || !HasOrdinaryClosedTryTarget(apply)
                || !HasFreshIdentityExit(
                    other,
                    data,
                    list,
                    flags,
                    options
                )
                || miss is not { Guard: null, Patterns: [var fail], Body: Expr.Variable forwarded }
                || UnwrapTerminalPattern(fail) is not (Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom key },
                    Pattern.Variable ignored]
                }, { } alias)
                || !key.Equals(invalid) || forwarded.Name != alias || alias == VariableScopeNames.Wildcard
                || alias == data.Name || alias == list.Name || ignored.Name == alias || ignored.Name == data.Name || ignored.Name == list.Name
                || success is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag },
                    Pattern.Variable handle]
                    }], Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom wrap },
                    Expr.RecordConstruction
                        {
                            Wildcard: null, Definition: { Fields: [var a, var b] } definition,
                            Fields: [var constant, { Value: Expr.Variable payload } last]
                        }]
                    }
                }
                || !tag.Equals(wrap) || !DistinctBindings(
                    data,
                    list,
                    flags,
                    options,
                    handle
                )
                || handle.Name != payload.Name || a.Name != constant.Name || b.Name != last.Name
                || !AttributeLiteral.TryNormalizeConstant(constant.Value, out var field))
            {
                return null;
            }

            var bounds = fold.Plan.Bounds;
            var extended = MaskResultRange(bounds, ErlangOperators.BitwiseOr, fold.Extension);
            var range = new ClosedInputRange(Math.Min(bounds.Lower, extended.Lower), Math.Max(bounds.Upper, extended.Upper));

            return new(
                decode,
                apply,
                tag,
                Term.A(definition.Name),
                field,
                range
            );
        }

        private bool TryEmitProjectedGuard(FunctionDefinition function, int failure)
        {
            if (ReadProjectedGuard(function) is not { } plan)
            {
                return false;
            }

            int forward = Label();
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(plan.Decode, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(IsInteger, LabelTag, forward);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits | AtomTypeBits,
                plan.Bounds.Minimum,
                plan.Bounds.Maximum
            );
            owner.EmitTuplePart(0, 1, 2);
            Load(0);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(plan.Apply, location);
            owner.Op(IsTaggedTuple, LabelTag, forward);
            if (ReadAcquisition(localFunctions[(plan.Apply.Function, 3)]) is not null)
            {
                owner.EmitTypedRegister(0, TupleTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(plan.Tag);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(plan.Record);
            owner.LiteralOperand(plan.Field);
            owner.Operand(XRegisterTag, 0);
            EmitWrappingPair(plan.Tag, 0);
            owner.EmitFrameReturn(1);
            Mark(forward);
            owner.EmitFrameReturn(1);

            return true;
        }

        private sealed record Acquisition(
            Expr.Call Create,
            Term Constant,
            Expr.Bits Header,
            List<BinaryConstructionSegment> Segments,
            Expr.Call Invoke,
            Expr.Call Release,
            Atom ReturnTag,
            Atom HandlerTag,
            ReplyFacts Reply
        );

        private bool IsStaticRequest(Expr.Call call) =>
            !call.DynamicRemote && (call.Module is not null || HasOrdinaryClosedTryTarget(call));

        private Acquisition? ReadAcquisition(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 3))
                || function.Clauses is not [
                    {
                        Patterns: [Pattern.Variable data, Pattern.Variable flags, Pattern.Variable options], Guard: null,
                        Body: Expr.Try
                        {
                            After: null, Body: Expr.Call { Arguments: [var literal, Expr.Variable argument] } create,
                            Clauses: [
                                {
                                    Patterns: [Pattern.Variable handle], Guard: null,
                                    Body: Expr.Case
                                    {
                                        Value: Expr.Call
                                        {
                                            Arguments: [Expr.Variable id, Expr.List
                                            {
                                                Items: [Expr.Bits header],
                                                Tail: Expr.Variable tail
                                            }]
                                        } invoke, Clauses: [var failure, var success]
                                    }
                                }],
                            Catches: [var handler]
                        }
                    }]
                || !DistinctBindings(
                    data,
                    flags,
                    options,
                    handle
                ) || !IsStaticRequest(create) || !HasOrdinaryClosedTryTarget(invoke)
                || !AttributeLiteral.TryNormalizeConstant(literal, out var constant)
                || options.Name != argument.Name || handle.Name != id.Name || data.Name != tail.Name
                || ErrorReasonWrapper(
                    handler,
                    data,
                    flags,
                    options
                ) is not { } tag
                || failure is not
                {
                    Guard: null, Patterns: [var shape],
                    Body: Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Variable used] } release, Expr.Variable result] }
                }
                || UnwrapTerminalPattern(shape) is not (Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom invalid },
                    Pattern.Variable unused]
                }, { } alias)
                || alias == VariableScopeNames.Wildcard || alias == unused.Name || alias != result.Name
                || used.Name != handle.Name || !HasOrdinaryClosedTryTarget(release)
                || success is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom key },
                    Pattern.Variable ignored]
                    }], Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrap }, Expr.Variable value] }
                }
                || key.Equals(invalid) || value.Name != handle.Name
                || new[] { data, flags, options, handle }.Any(p => p.Name == ignored.Name || p.Name == unused.Name || p.Name == alias))
            {
                return null;
            }

            var reply = ReadProjectedReplyType(invoke, key);
            if (!invalid.Equals(reply.Alternate) || reply.SingleAtom is null || !key.Equals(wrap))
            {
                return null;
            }

            var segments = ReadBinaryConstruction(header);
            if (segments.Count == 0 || segments.Any(s => s.Bytes is null
                && (s is not { Kind: BitSegmentTypes.Integer, Value: Expr.Variable input, Size: Expr.Literal { Value: Integer } }
                    || input.Name != flags.Name)))
            {
                return null;
            }

            return new(
                create,
                constant,
                header,
                segments,
                invoke,
                release,
                wrap,
                tag,
                reply
            );
        }

        private bool TryEmitAcquisition(FunctionDefinition function)
        {
            if (ReadAcquisition(function) is not { } plan)
            {
                return false;
            }

            ClosedInputRange? bounds = null;
            if (!HasOnlyLocalCalls(function, 3, Accepts) || bounds is not { } range)
            {
                return false;
            }

            const int token = 3;
            const int frame = token + 1;
            int release = Label();
            int caught = Label();
            int rethrow = Label();
            int failed = Label();
            EmitFrameAllocation(3, frame);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, caught);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(plan.Constant, 0);
            var at = EmitBranchCall(plan.Create, location);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitArithmeticLine(plan.Header.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                0,
                BinaryConstructionResultUnit(plan.Segments),
                0,
                plan.Segments.Count,
                ConsHeapWords
            );
            foreach (var segment in plan.Segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    owner.EmitTypedRegister(
                        1,
                        IntegerTypeBits,
                        range.Minimum,
                        range.Maximum,
                        YRegisterTag
                    );
                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }

            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitFrameInitialization(1, 3);
            Load(0);
            var line = EmitBranchCall(plan.Invoke, at);
            // The token dies at try_end. Reuse its slot for the only value
            // live after release so beam_trim can remove the whole prefix.
            SaveOutgoingX(0, token);
            owner.Op(IsTuple, LabelTag, failed);
            owner.EmitTypedRegister(0, plan.Reply.Type);
            owner.EmitTuplePart(0, 0, 0);
            owner.Op(ExactEqualTest, LabelTag, release);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.ReturnTag);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(plan.ReturnTag);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(frame);

            Mark(release);
            Load(0);
            EmitRangeTrim(token, 1);
            EmitBranchCall(plan.Release, line);
            Load(0);
            owner.EmitFrameReturn(1);

            Mark(caught);
            EmitErrorClassBranch(token, rethrow);
            EmitCaughtReason(plan.HandlerTag, frame, rethrow);
            Mark(failed);
            owner.EmitLine(line);
            owner.instructions.WriteByte(CaseEnd);
            owner.LiteralOperand(plan.Reply.SingleAtom!);

            return true;

            bool Accepts(FunctionDefinition caller, Expr.Call edge)
            {
                if (ReadProjectedGuard(caller) is not { } proof || !ReferenceEquals(proof.Apply, edge))
                {
                    return false;
                }

                bounds = bounds is { } known
                    ? new(Math.Min(known.Minimum, proof.Bounds.Minimum), Math.Max(known.Maximum, proof.Bounds.Maximum))
                    : proof.Bounds;

                return true;
            }
        }

        // At a binary conversion back edge the result is byte aligned.
        // Join the other inputs only when each site proves a non-empty
        // cons or a bitstring whose unit is a multiple of the byte width.
        private bool HasByteOrConsInput(FunctionDefinition function, Expr.Call retry)
        {
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            if (owner.exportedFunctions.Contains(signature) || sites.Indirect.Contains(signature)
                || !sites.Direct.TryGetValue(signature, out var callers))
            {
                return false;
            }

            bool cons = false;
            foreach (var site in callers)
            {
                if (site.InNestedScope)
                {
                    return false;
                }
                if (ReferenceEquals(site.Call, retry))
                {
                    continue;
                }

                var argument = site.Call.Arguments[1];
                if (argument is Expr.List { Items.Count: > 0 } or Expr.Literal { Value: Cons })
                {
                    cons = true;
                    continue;
                }
                if (argument is Expr.Bits bits && Aligned(bits)
                    || argument is Expr.Literal { Value: BitString literal } && literal.BitLength % BitSyntaxDefaults.BinaryUnit == 0)
                {
                    continue;
                }
                if (argument is not Expr.Variable command)
                {
                    return false;
                }

                // A successful match dominates the rest of this sequence.
                // A call can destroy the X register but cannot rebind an
                // Erlang variable. Nested scopes were excluded above.
                if (Dominates(site.Clause.Body)
                    || site.Clause.Body is Expr.If choices && choices.Clauses.Any(row => Dominates(row.Body)))
                {
                    continue;
                }

                bool Dominates(Expr body)
                {
                    if (body is not Expr.Sequence sequence)
                    {
                        return false;
                    }

                    bool assigned = false;
                    foreach (var expression in sequence.Items)
                    {
                        if (assigned && LocalFunctionEntries.Walk(expression).Any(e => ReferenceEquals(e, site.Call)))
                        {
                            return true;
                        }

                        if (expression is Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.Bits value }
                            && bound.Name == command.Name && Aligned(value))
                        {
                            assigned = true;
                        }
                    }

                    return false;
                }

                if (!ReversedElement(site, command))
                {
                    return false;
                }
            }

            return cons;

            bool Aligned(Expr.Bits value) =>
                BinaryConstructionResultUnit(ReadBinaryConstruction(value)) % BitSyntaxDefaults.BinaryUnit == 0;

            bool ReversedElement(AtomCallSites.Site site, Expr.Variable input)
            {
                if (site.Caller.Arity != 3 || site.Clause.Body is not Expr.Case { Value: Expr.Call invoke }
                    || !ReferenceEquals(invoke, site.Call)
                    || site.Clause.Patterns is not [_, Pattern.List { Items: [var head], Tail: Pattern.Variable rest }, _])
                {
                    return false;
                }

                bool pair = head is Pattern.Tuple { Items: [_, Pattern.Variable field] } && field.Name == input.Name;
                if (!pair && (head is not Pattern.Variable element || element.Name != input.Name))
                {
                    return false;
                }

                bool seeded = false;
                bool closed = HasOnlyLocalCalls(
                    site.Caller,
                    3,
                    (caller, edge) =>
                {
                    if (caller.Name == site.Caller.Name && caller.Arity == 3)
                    {
                        return edge.Arguments[1] is Expr.Variable tail && tail.Name == rest.Name
                            && LocalFunctionEntries.Walk(site.Clause.Body).Any(e => ReferenceEquals(e, edge));
                    }

                    seeded = true;
                    if (pair)
                    {
                        return ReadPairProducer(caller) is { } source && ReferenceEquals(source.Finish, edge)
                            && Aligned(source.Packet)
                            && HasOnlyLocalCalls(
                                caller,
                                3,
                                (_, call) => ReferenceEquals(source.Repeat, call)
                                || AttributeLiteral.TryNormalizeConstant(call.Arguments[2], out var seed) && seed is Nil
                            );
                    }

                    return ReadIndexedProducer(caller) is { } producer && ReferenceEquals(producer.Finish, edge)
                        && Aligned(producer.Direct.Packet) && Aligned(producer.Converted.Packet);
                }
                );

                return closed && seeded;
            }
        }

        private bool TryEmitConversionRetry(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not [
                {
                    Patterns: [Pattern.Variable id, Pattern.Variable payload], Guard: { } guard,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } submit,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal expected],
                                Body: Expr.Call { Arguments: [Expr.Variable carrier] } continuation
                            }],
                        Catches: [var special, var fallback]
                    }
                } row,
                {
                    Patterns: [Pattern.Variable saved, Pattern.Variable raw], Guard: null,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call { Arguments.Count: 1 } convert,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Variable binary],
                                Body: Expr.Call { Arguments: [Expr.Variable previous, Expr.Variable result] } retry
                            }],
                        Catches: [var handler]
                    }
                }]
                || !DistinctBindings(id, payload) || a.Name != id.Name || b.Name != payload.Name || carrier.Name != id.Name
                || !IsStaticRequest(submit) || !HasOrdinaryClosedTryTarget(continuation)
                || PredicateConjuncts(guard).ToArray() is not [var first, var second]
                || ReadEntryTypeGuard(row, first) is not (var opcode, 0)
                || !IsDirectStateBif(second, AutoImportNames.IsBinary, payload.Name)
                || !DistinctBindings(saved, raw, binary) || !IsDirectStateBif(convert, AutoImportNames.IolistToBinary, raw.Name)
                || saved.Name != previous.Name || binary.Name != result.Name || !HasOrdinaryClosedTryTarget(retry)
                || retry.Function != function.Name || ErrorReasonWrapper(handler, saved, raw) is not { } tag
                || !tag.Equals(ErrorReasonWrapper(fallback, id, payload))
                || special is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [
                    Pattern.Literal { Value: Atom { Name: ErlangExceptionClasses.Error } }, Pattern.Literal reason,
                    Pattern.Variable stack]
                    }], Body: var replacement
                }
                || !IsWildcard(stack) || !AttributeLiteral.TryNormalizeConstant(replacement, out var mapped))
            {
                return false;
            }

            int map = Label();
            int normalize = Label();
            int caught = Label();
            int report = Label();
            int rethrow = Label();
            int failed = Label();
            owner.Op(opcode, LabelTag, normalize);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsBinary, LabelTag, normalize);
            if (HasByteOrConsInput(function, retry))
            {
                owner.EmitTypedRegister(1, ConsTypeBits | MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }

            Begin(map);
            var line = EmitBranchCall(submit, location);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            Load(0);
            EmitTerminalCallTail(
                continuation,
                null,
                true,
                2
            );
            Mark(map);
            EmitErrorClassBranch(1, rethrow);
            owner.Op(ExactEqualTest, LabelTag, report);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(reason.Value);
            owner.EmitConstant(mapped, 0);
            owner.EmitFrameReturn(2);

            // The token and saved argument occupy identical slots on both
            // paths. Share the generic error and rethrow continuations.
            Mark(normalize);
            Begin(caught);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(convert, location);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            Load(0);
            EmitTerminalCallTail(
                retry,
                null,
                true,
                2
            );
            Mark(caught);
            EmitErrorClassBranch(1, rethrow);
            Mark(report);
            EmitCaughtReason(tag, 2, rethrow);
            Mark(failed);
            owner.EmitLine(line);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            void Begin(int handlerLabel)
            {
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(0, 0);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, handlerLabel);
            }
        }

        private bool TryEmitSingleColumnDispatch(FunctionDefinition function, int failure)
        {
            if (CanUseEntryTypeFacts() && recursiveClosure is null && !function.IsInlineFailure
                && !owner.IsDeclaredNative((function.Name, function.Arity))
                && (TryEmitProjectedGuard(function, failure) || TryEmitAcquisition(function) || TryEmitConversionRetry(function)
                || TryEmitPairProducer(function) || TryEmitReversedPairs(function)
                || TryEmitIndexedProducer(function) || TryEmitIndexedConsumer(function)))
            {
                return true;
            }

            if (TryEmitPrefixColumns(function) || TryEmitNormalizingDispatch(function) || TryEmitNormalizedFieldTail(function, failure)
                || TryEmitSingleRecordRequest(function, failure) || TryEmitBoundedRecordRequest(function, failure)
                || TryEmitProjectedBinaryTail(function, failure))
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
