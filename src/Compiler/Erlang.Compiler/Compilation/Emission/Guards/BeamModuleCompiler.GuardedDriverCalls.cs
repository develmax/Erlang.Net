using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedDriverCalls(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Arity == 0 && ReadClosedBooleanComparison(function) is { } flag)
            {
                owner.EmitLiteralReturn(flag);

                return true;
            }

            return function.Arity switch
            {
                0 => TryEmitDirectoryChoice(function) || TryEmitCaughtResource(function),
                1 => TryEmitShortBooleanCall(function, failure) || TryEmitFalseContinuation(function)
                    || TryEmitElementByCall(function) || TryEmitGuardedListNumber(function, failure)
                    || TryEmitFormattedLookupFailure(function) || TryEmitCallbackCleanup(function, failure)
                    || TryEmitTaggedPrefixScan(function, failure),
                2 => TryEmitTupleIterationStart(function) || TryEmitResponseWait(function),
                3 => TryEmitIndexedTupleLoop(function, failure),
                _ => false
            };
        }

        private static Atom? ReadClosedBooleanComparison(FunctionDefinition function) =>
            function.Clauses is [
                {
                    Guard: null, Patterns: [], Body: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Literal { Value: Atom left }, Right: Expr.Literal { Value: Atom right }
                    } compare
                }]
                ? Term.A(left.Equals(right) == (compare.Operator == ErlangOperators.ExactEqual)
                    ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False)
                : null;

        private bool IsClosedFalseCall(Expr.Call call) =>
            call is { Module: null, DynamicRemote: false, Arguments: [] }
            && localFunctions.TryGetValue((call.Function, 0), out var test)
            && !owner.IsDeclaredNative((test.Name, 0)) && !test.IsInlineFailure
            && ReadClosedBooleanComparison(test) is { Name: ErlangBooleanAtoms.False };

        private bool TryEmitShortBooleanCall(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable left,
                            Right: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable right,
                            Right: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                        }
                    },
                    Body: Expr.Catch
                    {
                        Operand: Expr.Call
                        {
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso, Left: Expr.Call test, Right: Expr.Variable forwarded
                            }]
                        } action
                    }
                }]
                || IsWildcard(input) || left.Name != input.Name || right.Name != input.Name || forwarded.Name != input.Name
                || !IsClosedFalseCall(test) || !TryResolveOrdinaryCallTarget(action, out _))
            {
                return false;
            }

            int done = Label();
            EmitProjectionTest(IsBoolean, 0, failure);
            EmitFrameAllocation(0, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, done);
            var at = EmitBranchCall(test, location);
            EmitBranchCall(action, at);
            Mark(done);
            owner.Op(CatchEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool ReceivesClosedFalse(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                1,
                (_, call) => call.Arguments is [
                Expr.Binary { Operator: ErlangOperators.AndAlso, Left: Expr.Call test }] && IsClosedFalseCall(test)
            );

        private bool TryEmitFalseContinuation(FunctionDefinition function)
        {
            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call { Arguments: [] } initial },
                            var discarded, Expr.Call second,
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call last },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }]
                    }
                }]
                && DiscardedCall(discarded) is { Arguments: [] } side && DistinctBindings(input, saved, result)
                && returned.Name == result.Name && MatchesVariables(second.Arguments, saved) && MatchesVariables(last.Arguments, input)
                && TryResolveOrdinaryCallTarget(initial, out _) && TryResolveOrdinaryCallTarget(second, out _)
                && TryResolveOrdinaryCallTarget(side, out _) && TryResolveOrdinaryCallTarget(last, out _) && ReceivesClosedFalse(function))
            {
                EmitFrameAllocation(0, 1);
                EmitFrameInitialization(0, 1);
                var at = EmitBranchCall(initial, location);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(side, at);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 0);
                at = EmitBranchCall(second, at);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                EmitBranchCall(last, at);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(tag, 0);
                owner.EmitFrameReturn(0);

                return true;
            }

            return false;
        }

        internal bool HasOnlyForwardedFalse(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
                caller.Clauses is [{ Patterns: [Erlang.Pattern.Variable parameter] } row]
                && !IsWildcard(parameter) && MatchesVariables(call.Arguments, parameter) && ReceivesClosedFalse(caller)
                && !LocalFunctionEntries.Walk(row.Body).Any(node => node is Expr.Fun
                    or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension)
            );

        private bool ReceivesTupleAt(FunctionDefinition function, int index) =>
            HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                site.Arguments[index] is Expr.Variable argument && caller.Clauses.Any(row =>
                    row.Patterns.OfType<Erlang.Pattern.Variable>().Any(parameter => parameter.Name == argument.Name
                        && IsUnaryEntryTest(row.Guard, AutoImportNames.IsTuple, parameter))
                    && (ReferenceEquals(site, row.Body) || row.Body is Expr.Call outer
                        && outer.Arguments.Any(item => ReferenceEquals(site, item))))
            );

        private bool TryEmitTupleIterationStart(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable tuple], Guard: var guard,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable item,
                            Expr.Call size, Expr.Variable original]
                    } call
                }]
                || !DistinctBindings(value, tuple) || !IsUnaryEntryTest(guard, AutoImportNames.IsTuple, tuple)
                || !IsUnaryEntryTest(size, AutoImportNames.TupleSize, tuple)
                || item.Name != value.Name || original.Name != tuple.Name
                || !entries.ContainsKey((call.Function, 3)) || !ReceivesTupleAt(function, 1))
            {
                return false;
            }

            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitElementByCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable tuple], Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable index,
                            Value: Expr.Call { Arguments: [Expr.Literal key] } select
                        }, Expr.Call { Function: AutoImportNames.Element } element]
                    }
                }]
                || !DistinctBindings(tuple, index) || !TryResolveOrdinaryCallTarget(select, out _)
                || !owner.ResolvesErlangBif(element) || !MatchesVariables(element.Arguments, index, tuple)
                || !ReceivesTupleAt(function, 0))
            {
                return false;
            }

            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(select, location);
            owner.EmitCallLine(element, at);
            EmitElementInstruction(0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitIndexedTupleLoop(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.Literal { Value: Integer zero },
                        Erlang.Pattern.Variable ignored], Body: Expr.Literal absent
                },
                {
                    Patterns: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable index, Erlang.Pattern.Variable tuple],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer minimum }
                    },
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Element } get,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: Expr.Literal found },
                        {
                            Guard: null, Patterns: [var rest],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable item,
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable current,
                                    Right: Expr.Literal { Value: Integer step }
                                } subtract, Expr.Variable source]
                            } recur
                        }]
                    }
                }]
                || !DistinctBindings(unused, ignored) || !DistinctBindings(value, index, tuple) || !IsWildcard(rest)
                || !zero.Value.IsZero || !minimum.Value.IsZero || !step.Value.IsOne
                || tested.Name != index.Name || !owner.ResolvesErlangBif(get) || !MatchesVariables(get.Arguments, index, tuple)
                || same.Name != value.Name || item.Name != value.Name || current.Name != index.Name || source.Name != tuple.Name
                || recur.Function != function.Name || !entries.ContainsKey((function.Name, 3))
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, site) => ReferenceEquals(site, recur)
                    || caller.Clauses.Any(row => ReferenceEquals(row.Body, site)
                        && site.Arguments is [_, Expr.Call size, Expr.Variable last]
                        && row.Patterns.OfType<Erlang.Pattern.Variable>().Any(input => input.Name == last.Name
                            && IsUnaryEntryTest(size, AutoImportNames.TupleSize, input)))
                ))
            {
                return false;
            }

            int positive = Label();
            int next = Label();
            owner.Op(ExactEqualTest, LabelTag, positive);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(zero);
            owner.EmitLiteralReturn(absent.Value);
            Mark(positive);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(step);
            owner.EmitCallLine(get, location);
            EmitElementInstruction(0);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: 1);
            owner.EmitTypedRegister(2, TupleTypeBits);
            owner.Operand(XRegisterTag, 3);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.EmitLiteralReturn(found.Value);
            Mark(next);
            var at = CallLocation(get, location);
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 3);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                1,
                MaxTupleArity
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(recur, at);

            return true;
        }

        private bool TryEmitTaggedPrefixScan(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: Expr.Literal absent },
                ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                }]
                || ReadClosedListPattern(nil) is not Nil || !IsWildcard(ignored) || IsWildcard(tail)
                || !MatchesVariables(recur.Arguments, tail) || recur.Function != function.Name || !entries.ContainsKey((function.Name, 1)))
            {
                return false;
            }

            Atom? tag = null;
            var words = new List<(Integer[] Word, Term Value)>();
            var prefixes = new List<(Integer[] Prefix, Expr.Call Call)>();
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var skip, var text] }],
                            Tail: var unused
                        }]
                    }
                    || !IsWildcard(skip) || unused is null || !IsWildcard(unused) || tag is not null && !tag.Equals(key))
                {
                    return false;
                }

                tag = key;
                if (text is Erlang.Pattern.List { Items.Count: >= 2, Tail: Erlang.Pattern.Variable suffix } prefix
                    && !IsWildcard(suffix) && prefix.Items.All(item => item is Erlang.Pattern.Literal { Value: Integer })
                    && row.Body is Expr.Call { Module: null, DynamicRemote: false } convert
                    && MatchesVariables(convert.Arguments, suffix) && entries.ContainsKey((convert.Function, 1)))
                {
                    prefixes.Add((prefix.Items.Cast<Erlang.Pattern.Literal>().Select(item => (Integer)item.Value).ToArray(), convert));
                }
                else if (prefixes.Count == 0 && ReadClosedListPattern(text) is { } literal && row.Body is Expr.Literal result)
                {
                    var items = new List<Integer>();
                    while (literal is Cons { Head: Integer code } cell)
                    {
                        items.Add(code);
                        literal = cell.Tail;
                    }

                    if (literal is not Nil)
                    {
                        return false;
                    }

                    words.Add((items.ToArray(), result.Value));
                }
                else
                {
                    return false;
                }
            }

            // Factor the common suffix only if each prefix has exactly the same
            // fixed one-element endings and the same residual conversion.
            if (prefixes.Count < 2 || words.Count == 0 || prefixes.Select(item => item.Prefix[0]).Distinct().Count() != prefixes.Count
                || prefixes.Any(row => row.Call.Function != prefixes[0].Call.Function))
            {
                return false;
            }

            var routes = prefixes.OrderBy(item => item.Prefix.Length).ToArray();
            var shared = routes[0].Prefix[1..];
            if (routes.Any(route => !route.Prefix.TakeLast(shared.Length).SequenceEqual(shared)))
            {
                return false;
            }

            var endings = new Dictionary<Integer, Term>();
            var seen = new HashSet<(Integer Prefix, Integer End)>();
            foreach (var (word, value) in words)
            {
                if (word.Length < 3 || !routes.Any(route => word.SkipLast(1).SequenceEqual(route.Prefix))
                    || !seen.Add((word[0], word[^1])) || endings.TryGetValue(word[^1], out var old) && !old.Equals(value))
                {
                    return false;
                }

                endings[word[^1]] = value;
            }

            if (endings.Count < 2 || words.Count != routes.Length * endings.Count)
            {
                return false;
            }

            var branches = routes.OrderByDescending(route => route.Prefix[0].Value)
                .Where(route => route.Prefix.Length > shared.Length + 1)
                .Select(route => (route.Prefix, Target: Label())).ToArray();
            int join = Label();
            var choices = endings.OrderByDescending(pair => pair.Key.Value).Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            int convertSuffix = Label();
            int next = Label();
            int empty = Label();
            EmitProjectList(
                0,
                1,
                0,
                empty
            );
            EmitDetailRecordTest(
                1,
                3,
                tag!,
                next
            );
            owner.EmitTuplePart(1, 2, 1);
            EmitProjectList(
                1,
                2,
                1,
                next
            );
            EmitLiteralBranches(
                2,
                next,
                routes.Select(route => ((Term)route.Prefix[0], route.Prefix.Length == shared.Length + 1
                ? join : branches.Single(item => ReferenceEquals(item.Prefix, route.Prefix)).Target)).ToArray()
            );
            foreach (var branch in branches)
            {
                Mark(branch.Target);
                foreach (Integer code in branch.Prefix.Skip(1).SkipLast(shared.Length))
                {
                    Match(code);
                }

                if (branch.Target != branches[^1].Target)
                {
                    JumpTo(join);
                }
            }

            Mark(join);
            foreach (var code in shared)
            {
                Match(code);
            }

            EmitProjectList(
                1,
                0,
                2,
                convertSuffix
            );
            EmitLiteralBranches(0, convertSuffix, choices.Select(pair => ((Term)pair.Key, pair.Target)).ToArray());
            foreach (var item in choices)
            {
                Mark(item.Target);
                EmitProjectionTest(IsNil, 2, convertSuffix);
                owner.EmitLiteralReturn(item.Value);
            }

            Mark(convertSuffix);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(routes[0].Call, location);
            Mark(next);
            EmitPreparedTail(recur, location);
            Mark(empty);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitLiteralReturn(absent.Value);

            return true;

            void Match(Integer code)
            {
                EmitProjectList(
                    1,
                    2,
                    1,
                    next
                );
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(code);
            }
        }

        private bool TryEmitGuardedListNumber(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: null }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual, Left: Expr.Literal { Value: Integer lower },
                            Right: Expr.Variable first
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable second,
                            Right: Expr.Literal { Value: Integer upper }
                        }
                    },
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Minus, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer offset }
                    } subtract
                },
                {
                    Patterns: [Erlang.Pattern.Variable list], Guard: var check,
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call convert },
                        Clauses: [
                        { Patterns: [Erlang.Pattern.Variable parsed], Guard: var test, Body: Expr.Variable result },
                        { Guard: null, Patterns: [var ignored], Body: Expr.Literal invalid }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal other }]
                || IsWildcard(head) || first.Name != head.Name || second.Name != head.Name || value.Name != head.Name
                || lower.Value > upper.Value || lower.Value < long.MinValue || upper.Value > long.MaxValue
                || !DistinctBindings(list, parsed) || !IsUnaryEntryTest(check, AutoImportNames.IsList, list)
                || !IsUnaryEntryTest(test, AutoImportNames.IsInteger, parsed) || !MatchesVariables(convert.Arguments, list)
                || !TryResolveOrdinaryCallTarget(convert, out _) || parsed.Name != result.Name || !IsWildcard(ignored))
            {
                return false;
            }

            int fallback = Label();
            int caught = Label();
            int bad = Label();
            int done = Label();
            EmitProjectList(
                0,
                1,
                2,
                fallback
            );
            EmitProjectionTest(IsNil, 2, fallback);
            owner.Op(IsGreaterOrEqual, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(lower);
            owner.Op(IsGreaterOrEqual, LabelTag, fallback);
            owner.LiteralOperand(upper);
            owner.EmitTypedRegister(1, AnyTypeBits, lower: (long)lower.Value);
            var at = location;
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 2);
            owner.EmitTypedRegister(
                1,
                NumberTypeBits,
                (long)lower.Value,
                (long)upper.Value
            );
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            EmitProjectionTest(IsList, 0, done);
            EmitFrameAllocation(1, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            EmitBranchCall(convert, location);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 0);
            EmitProjectionTest(IsInteger, 0, bad);
            owner.EmitFrameReturn(1);
            Mark(bad);
            owner.EmitConstant(invalid.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.EmitLiteralReturn(other.Value);

            return true;
        }

        private sealed record NestedRaise(Expr.Call Raise, Atom Outer, Atom Inner);

        private NestedRaise? ReadNestedRaise(Expr expression, Erlang.Pattern.Variable input) =>
            expression is Expr.Call { Arguments: [var reason] } call
            && ReadNestedTagResult(reason, input) is { } tags
            && ReadStackFreeThrow(call, requireCallerHandler: true) is { } raised
                ? new(raised, tags.Outer, tags.Inner) : null;

        private void EmitNestedRaise(
            NestedRaise failure,
            int slots,
            BeamSourceLocation previous,
            int inputTag = XRegisterTag
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(failure.Inner);
            owner.Operand(inputTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(failure.Outer);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitBranchTail(failure.Raise, slots, previous);
        }

        private bool TryEmitDirectoryChoice(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal argument] } call,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason]
                            }], Body: var reject
                        },
                        {
                            Patterns: [Erlang.Pattern.Variable path], Guard: var list,
                            Body: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable source, Right: var suffix } append
                        }]
                    } choice
                }]
                || !TryResolveOrdinaryCallTarget(call, out _) || ReadNestedRaise(reject, reason) is not { } failure
                || !IsUnaryEntryTest(list, AutoImportNames.IsList, path) || IsWildcard(path)
                || source.Name != path.Name || !TryFoldSourceConstant(suffix, out var tail))
            {
                return false;
            }

            int other = Label();
            int bad = Label();
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(argument.Value, 0);
            var at = EmitBranchCall(call, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                other
            );
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitNestedRaise(failure, 0, at);
            Mark(other);
            EmitProjectionTest(IsList, 0, bad);
            owner.EmitConstant(tail, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppendTail(0);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitFormattedLookupFailure(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable argument, Expr.Call { Arguments: [] } prepare] } invoke,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }],
                            Body: Expr.Literal result
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Catch { Operand: Expr.Call convert },
                                Clauses: [
                                { Patterns: [Erlang.Pattern.Variable text], Guard: var list, Body: var formatted },
                                { Guard: null, Patterns: [var ignored], Body: var original }]
                            }
                        }]
                    } decision
                }]
                || !DistinctBindings(input, reason, text) || !IsWildcard(ignored) || input.Name != argument.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(invoke, out _)
                || !MatchesVariables(convert.Arguments, reason) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !IsUnaryEntryTest(list, AutoImportNames.IsList, text) || !success.Equals(result.Value)
                || ReadNestedRaise(formatted, text) is not { } formattedFailure
                || ReadNestedRaise(original, reason) is not { } originalFailure)
            {
                return false;
            }

            int caught = Label();
            int fallback = Label();
            int atom = Label();
            int bad = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(invoke, at);
            EmitCheckedPairSelector(tag, atom, bad);
            SaveRequestField(0, 1, 0);
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caught);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(convert, at);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 1);
            EmitProjectionTest(IsList, 0, fallback);
            EmitOwnedRecordHeap(6, 1);
            EmitNestedRaise(formattedFailure, 2, at);
            Mark(fallback);
            EmitOwnedRecordHeap(6, 0);
            EmitNestedRaise(
                originalFailure,
                2,
                at,
                YRegisterTag
            );
            Mark(atom);
            EmitConfigurationAtomTest(success, bad);
            owner.EmitFrameReturn(2);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitCaughtResource(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom marker }, Expr.Call { Arguments: [] } prepare]
                                }, var argument]
                            } open
                        },
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable handle], Guard: var guard, Body: Expr.Variable result
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable reason]
                            }], Body: Expr.Sequence { Items: [var discarded, var thrown] }
                        }]
                    } decision
                }]
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryFoldSourceConstant(argument, out var options)
                || !(TryResolveOrdinaryCallTarget(open, out _) || open.Function == AutoImportNames.OpenPort && owner.ResolvesErlangBif(open))
                || IsWildcard(handle) || !IsUnaryEntryTest(guard, AutoImportNames.IsPort, handle) || result.Name != handle.Name
                || DiscardedCall(discarded) is not { Arguments: [Expr.Call { Arguments: [] } produce] } release
                || !TryResolveOrdinaryCallTarget(release, out _) || !TryResolveOrdinaryCallTarget(produce, out _)
                || ReadNestedRaise(thrown, reason) is not { } error)
            {
                return false;
            }

            int caught = Label();
            int failed = Label();
            int bad = Label();
            EmitFrameAllocation(0, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(prepare, location);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(marker, 0);
            owner.EmitConstant(options, 1);
            at = EmitBranchCall(open, at);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 0);
            SaveOutgoingX(0, 0);
            owner.Op(IsPort, LabelTag, failed);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(failed);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                0,
                tag,
                2
            );
            at = EmitBranchCall(produce, at);
            at = EmitBranchCall(release, at);
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTuplePart(
                0,
                1,
                0,
                YRegisterTag
            );
            EmitNestedRaise(error, 1, at);
            Mark(bad);
            owner.EmitLine(CaseSourceLocation(decision) ?? CallLocation(prepare, location));
            owner.Op(CaseEnd, YRegisterTag, 0);

            return true;
        }

        private bool TryEmitCallbackCleanup(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable handle], Guard: var port,
                    Body: Expr.Sequence { Items: [Expr.Call close, var plain, Expr.Literal first] }
                },
                {
                    Patterns: [Erlang.Pattern.Variable handles], Guard: var tuple,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Fun
                            {
                                SelfName: null, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable parameter], Body: Expr.Call action }]
                            } callback, Expr.Call convert]
                        } walk, var many, Expr.Literal second]
                    }
                }]
                || !IsUnaryEntryTest(port, AutoImportNames.IsPort, handle) || IsWildcard(handle)
                || !IsUnaryEntryTest(tuple, AutoImportNames.IsTuple, handles) || IsWildcard(handles)
                || !MatchesVariables(close.Arguments, handle)
                || !(TryResolveOrdinaryCallTarget(close, out _) || close.Function == AutoImportNames.PortClose && owner.ResolvesErlangBif(close))
                || !MatchesVariables(action.Arguments, parameter) || IsWildcard(parameter) || action.DynamicRemote
                || !MatchesVariables(convert.Arguments, handles) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(walk, out _)
                || DiscardedCall(plain) is not { Arguments: [Expr.Call { Arguments: [] } one] } firstCleanup
                || DiscardedCall(many) is not { Arguments: [Expr.Call { Arguments: [] } all] } secondCleanup
                || !TryResolveOrdinaryCallTarget(one, out _) || !TryResolveOrdinaryCallTarget(all, out _)
                || !TryResolveOrdinaryCallTarget(firstCleanup, out _) || !TryResolveOrdinaryCallTarget(secondCleanup, out _))
            {
                return false;
            }

            int collection = Label();
            EmitProjectionTest(IsPort, 0, collection);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(close, location);
            at = EmitBranchCall(one, at);
            EmitBranchCall(firstCleanup, at);
            owner.EmitConstant(first.Value, 0);
            owner.EmitFrameReturn(0);

            Mark(collection);
            EmitProjectionTest(IsTuple, 0, failure);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 1, 1);
            EmitGeneralClosure(
                callback,
                emitCapturedFailure: true,
                heapChecked: true,
                destination: 0,
                destinationTag: YRegisterTag
            );
            at = EmitBranchCall(convert, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(walk, at);
            at = EmitBranchCall(all, at);
            EmitBranchCall(secondCleanup, at);
            owner.EmitConstant(second.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitResponseWait(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable handle],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable receiver, Expr.Literal key, Expr.Variable payload] } invoke,
                        Clauses: [
                        {
                            Guard: null, Patterns: [var nil],
                            Body: Expr.Receive
                            {
                                Timeout: Expr.Literal { Value: Integer duration }, After: { } timeout,
                                Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable body,
                                                    Erlang.Pattern.Variable last]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [Expr.Match { Pattern: Erlang.Pattern.Variable version, Value: Expr.Call parse },
                                                    Expr.Tuple
                                            {
                                                Items: [Expr.Literal status, Expr.Variable data,
                                                        Expr.Variable computed, Expr.Variable retained]
                                            }]
                                        }
                                    }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable reason],
                            Body: Expr.Tuple { Items: [Expr.Literal error, Expr.Variable original, Expr.Literal position] }
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    handle,
                    body,
                    last,
                    version
                ) || !DistinctBindings(input, handle, reason)
                || receiver.Name != handle.Name || payload.Name != input.Name || ReadClosedListPattern(nil) is not Nil
                || !(TryResolveOrdinaryCallTarget(invoke, out _) || invoke.Function == AutoImportNames.PortControl && owner.ResolvesErlangBif(invoke))
                || duration.Value.Sign < 0 || duration.Value > uint.MaxValue || !TryFoldSourceConstant(timeout, out var timedOut)
                || !MatchesVariables(parse.Arguments, body) || !TryResolveOrdinaryCallTarget(parse, out _)
                || data.Name != body.Name || computed.Name != version.Name || retained.Name != last.Name || original.Name != reason.Name)
            {
                return false;
            }

            int loop = Label();
            int retry = Label();
            int wait = Label();
            int failed = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 2);
            owner.EmitOrderedTailMoves([(2, 0), (0, 1)], [(1, key.Value)]);
            var at = EmitBranchCall(invoke, location);
            EmitProjectionTest(IsNil, 0, failed);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                tag,
                retry
            );
            SaveRequestField(0, 2, 1);
            owner.instructions.WriteByte(RemoveMessage);
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(parse, at);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 4, 0);
            owner.LiteralOperand(status.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, loop);
            owner.LiteralOperand(duration);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(timedOut, 0);
            owner.EmitFrameReturn(2);
            Mark(failed);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(error.Value);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(position.Value);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
