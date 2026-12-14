using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedSettingRow(
            Atom Key,
            Erlang.Pattern.Variable? Alias,
            Erlang.Pattern Pattern,
            Erlang.Pattern.Variable Context,
            Expr? Guard,
            Expr Result
        );

        private static TaggedSettingRow? ReadTaggedSettingRow(Clause row)
        {
            if (row.Patterns is not [var shape, Erlang.Pattern.Variable context])
                return null;

            Erlang.Pattern.Variable? whole = null;
            if (shape is AliasPattern alias && (!TryReadPatternAlias(alias, out whole, out shape) || IsWildcard(whole)))
                return null;

            if (shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var value] })
                return null;

            Erlang.Pattern[] bindings = value is Erlang.Pattern.Tuple pair ? [.. pair.Items] : [value];
            if (!IndependentVariables(bindings, whole is null ? [context] : [context, whole]))
                return null;

            return new(
                key,
                whole,
                value,
                context,
                row.Guard,
                row.Body
            );
        }

        private static bool IsSettingValue(TaggedSettingRow row, Expr value) =>
            value is Expr.Variable whole && row.Alias?.Name == whole.Name
            || value is Expr.Tuple { Items: [Expr.Literal key, Expr.Variable data] } && key.Value.Equals(row.Key)
                && row.Pattern is Erlang.Pattern.Variable item && !IsWildcard(item) && data.Name == item.Name;

        private static (Atom Class, Atom Reason)? ReadSettingFailure(TaggedSettingRow row, Expr body) =>
            body is Expr.Tuple
            {
                Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple
                {
                    Items: [
                Expr.Literal { Value: Atom reason }, var input]
                }]
            }
                && IsSettingValue(row, input) ? (tag, reason) : null;

        private abstract record SettingDecision(Atom Accepted);
        private sealed record SettingAtoms(Atom Ok, Atom[] Choices) : SettingDecision(Ok);
        private sealed record SettingIntegerTuple(Atom Ok, int Width) : SettingDecision(Ok);
        private sealed record SettingArithmetic(
            Atom Ok,
            Expr.Binary Operation,
            Integer Factor,
            Integer Minimum
        ) : SettingDecision(Ok);
        private sealed record SettingConversion(Atom Ok, Expr.Call Call, Term Extra) : SettingDecision(Ok);
        private sealed record SettingPredicate(Atom Ok, Expr.Call Test) : SettingDecision(Ok);
        private sealed record SettingPrepend(
            Atom Ok,
            Term Head,
            Atom Already,
            Integer Index
        ) : SettingDecision(Ok);
        private sealed record SettingCompilation(
            Atom Ok,
            Term Head,
            Expr.Call Call,
            Atom InputTag,
            Atom OutputTag,
            Atom RejectedTag,
            Atom Reason,
            Expr.Case Decision
        ) : SettingDecision(Ok);

        // Propagate a finite set of normal results along the terminal local
        // calls. A cycle alone is not proof that a value will be returned.
        private bool HasClosedSettingResults(
            Expr.Call call,
            Atom left,
            Atom right,
            bool? pairs
        )
        {
            var pending = new Stack<Expr>();
            var visited = new HashSet<(string, int)>();
            pending.Push(call);
            bool produced = false;
            while (pending.TryPop(out var item))
            {
                switch (item)
                {
                    case Expr.Sequence { Items.Count: > 0 } block:
                        pending.Push(block.Items[^1]);
                        break;
                    case Expr.Block wrapped:
                        pending.Push(wrapped.Body);
                        break;
                    case Expr.Case branch:
                        foreach (var arm in branch.Clauses)
                            pending.Push(arm.Body);
                        break;
                    case Expr.If guards:
                        foreach (var arm in guards.Clauses)
                            pending.Push(arm.Body);
                        break;
                    case Expr.Call fail when owner.IsKnownNonreturningLocalResult(fail):
                        break;
                    case Expr.Call { Module: null, DynamicRemote: false } local:
                        var target = (local.Function, local.Arguments.Count);
                        if (owner.IsDeclaredNative(target) || !localFunctions.TryGetValue(target, out var definition))
                            return false;

                        if (visited.Add(target))
                        {
                            foreach (var arm in definition.Clauses)
                                pending.Push(arm.Body);
                        }
                        break;
                    default:
                        Atom? result = item switch
                        {
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _] } when pairs is true || pairs is null && tag.Equals(left) => tag,
                            Expr.Literal { Value: TupleTerm { Items: [Atom tag, _] } } when pairs is true || pairs is null && tag.Equals(left) => tag,
                            Expr.Literal { Value: Atom tag } when pairs is false || pairs is null && tag.Equals(right) => tag,
                            _ => null
                        };
                        if (result is null || !left.Equals(result) && !right.Equals(result))
                            return false;

                        produced = true;
                        break;
                }
            }

            return produced;
        }

        private SettingDecision? ReadSettingDecision(TaggedSettingRow[] entries, Atom rejected, Atom wrong)
        {
            if (entries is not [var row, ..] || row.Guard is null || entries.Length > 2)
                return null;

            var guard = row.Guard;
            if (row.Pattern is Erlang.Pattern.Tuple tuple)
            {
                if (tuple.Items.Count < 2 || !IsWildcard(row.Context))
                    return null;

                var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                var tests = FoldConjuncts(guard).ToArray();
                if (!DistinctBindings(fields) || fields.Length != tests.Length)
                    return null;

                if (fields.Select((field, i) => IsUnaryEntryTest(tests[i], AutoImportNames.IsInteger, field)).All(b => b)
                    && entries.Length == 1 && row.Result is Expr.Tuple { Items: [Expr.Literal { Value: Atom valid }, var original] }
                    && IsSettingValue(row, original))
                    return new SettingIntegerTuple(valid, fields.Length);

                if (fields.Length == 2 && fields.Select((field, i) => IsUnaryEntryTest(tests[i], AutoImportNames.IsList, field)).All(b => b))
                    return ReadPrefixedSetting(entries, fields, rejected);

                return null;
            }

            if (entries.Length != 1 || row.Pattern is not Erlang.Pattern.Variable input || IsWildcard(input))
                return null;

            if (row.Result is Expr.Tuple { Items: [Expr.Literal { Value: Atom ok }, var result] })
            {
                if (guard is Expr.GuardAlternatives alternatives && IsSettingValue(row, result))
                {
                    var choices = new SortedSet<Atom>(MapKeyOrder);
                    foreach (var test in alternatives.Items)
                    {
                        if (test is not Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom candidate }
                            } || tested.Name != input.Name)
                            return null;

                        choices.Add(candidate);
                    }

                    return choices.Count < 2 ? null : new SettingAtoms(ok, choices.ToArray());
                }

                if (FoldConjuncts(guard).ToArray() is [var testType, Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual,
                        Left: Expr.Variable arg, Right: Expr.Literal { Value: Integer min }
                    }]
                    && IsUnaryEntryTest(testType, AutoImportNames.IsInteger, input) && arg.Name == input.Name
                    && min.Value >= int.MinValue && min.Value <= int.MaxValue
                    && result is Expr.Tuple
                    {
                        Items: [Expr.Literal key, Expr.Binary
                        {
                            Operator: ErlangOperators.Multiply
                        or ErlangOperators.Minus or ErlangOperators.Plus, Left: Expr.Variable value,
                            Right: Expr.Literal { Value: Integer amount }
                        } op]
                    }
                    && key.Value.Equals(row.Key) && value.Name == input.Name)
                    return new SettingArithmetic(
                        ok,
                        op,
                        amount,
                        min
                    );

                return null;
            }

            if (!IsUnaryEntryTest(guard, AutoImportNames.IsList, input)
                || row.Result is not Expr.Case
                {
                    Value: Expr.Call call, Clauses: [
                    { Guard: null, Patterns: [var first], Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom accepted }, var wrapped] } },
                    { Guard: null, Patterns: [var second], Body: var failure }]
                } || !TryResolveOrdinaryCallTarget(call, out _))
                return null;

            if (first is Erlang.Pattern.Literal { Value: Atom yes } && second is Erlang.Pattern.Literal { Value: Atom no }
                && !yes.Equals(no) && yes.Name == ErlangBooleanAtoms.True && no.Name == ErlangBooleanAtoms.False
                && MatchesVariables(call.Arguments, input) && IsSettingValue(row, wrapped)
                && ReadSettingFailure(row, failure) is { } error && error.Class.Equals(rejected) && error.Reason.Equals(wrong)
                && HasClosedSettingResults(
                    call,
                    yes,
                    no,
                    false
                ))
                return new SettingPredicate(accepted, call);

            if (first is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] }
                || second is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable reason] }
                || tag.Equals(other) || !tag.Equals(accepted) || !other.Equals(rejected)
                || !DistinctBindings(input, row.Context, payload) || !DistinctBindings(input, row.Context, reason)
                || row.Alias?.Name == payload.Name || row.Alias?.Name == reason.Name
                || call.Arguments is not [Expr.Variable item, var extra, Expr.Variable config]
                || config.Name != row.Context.Name || item.Name != input.Name || !TryFoldSourceConstant(extra, out var constant)
                || wrapped is not Expr.Tuple { Items: [Expr.Literal output, Expr.Variable copied] }
                || copied.Name != payload.Name || !row.Key.Equals(output.Value)
                || failure is not Expr.Tuple { Items: [Expr.Literal repeated, Expr.Variable forwarded] }
                || !other.Equals(repeated.Value) || forwarded.Name != reason.Name
                || !HasClosedSettingResults(
                    call,
                    tag,
                    other,
                    true
                ))
                return null;

            return new SettingConversion(accepted, call, constant);
        }

        private SettingDecision? ReadPrefixedSetting(TaggedSettingRow[] entries, Erlang.Pattern.Variable[] fields, Atom rejected)
        {
            var row = entries[0];

            Term? Head(Expr input) => input is Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable tail }
                && tail.Name == fields[0].Name && TryFoldSourceConstant(prefix, out var literal)
                && literal is Cons { Tail: Nil } cell ? cell.Head
                : input is Expr.List { Items: [var first], Tail: Expr.Variable rest }
                    && rest.Name == fields[0].Name && TryFoldSourceConstant(first, out var value) ? value : null;

            if (entries is [_,
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable mp, var unused] },
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Call
                        {
                            Function: AutoImportNames.Element, DynamicRemote: false, Arguments: [
                        Expr.Literal { Value: Integer position }, Expr.Variable input]
                        } inspect, Right: Expr.Literal { Value: Atom expected }
                    },
                    Result: Expr.Tuple { Items: [Expr.Literal repeated, var original] }
                } already]
                && IsWildcard(unused) && !IsWildcard(mp) && mp.Name == input.Name && owner.ResolvesErlangBif(inspect)
                && IsSettingValue(already, original) && row.Result is Expr.Tuple
                {
                    Items: [
                    Expr.Literal { Value: Atom ok }, Expr.Tuple
                    {
                        Items: [Expr.Literal key, Expr.Tuple
                        {
                            Items: [
                        var prefixed, Expr.Variable right]
                        }]
                    }]
                }
                && ok.Equals(repeated.Value) && key.Value.Equals(row.Key) && right.Name == fields[1].Name && Head(prefixed) is { } prefix)
                return new SettingPrepend(
                    ok,
                    prefix,
                    expected,
                    position
                );

            if (entries.Length != 1 || row.Result is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [var argument] } call,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable payload]
                        }],
                        Body: Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom success }, Expr.Tuple
                            {
                                Items: [
                            Expr.Literal { Value: Atom mapped }, Expr.Tuple { Items: [Expr.Variable parsed, Expr.Variable copied] }]
                            }]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failed }, var ignored] }],
                        Body: var failure
                    }]
                } choice
                || !IsWildcard(ignored) || accepted.Equals(failed) || !DistinctBindings([.. fields, payload])
                || row.Alias?.Name == payload.Name || payload.Name != parsed.Name || copied.Name != fields[1].Name
                || !TryResolveOrdinaryCallTarget(call, out _) || Head(argument) is not { } first
                || ReadSettingFailure(row, failure) is not { } reason || !reason.Class.Equals(rejected))
                return null;

            return new SettingCompilation(
                success,
                first,
                call,
                accepted,
                mapped,
                failed,
                reason.Reason,
                choice
            );
        }

        private bool TryEmitTaggedSettingDispatch(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity != 2 || function.Clauses.Count < 4 || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            var rows = new SortedDictionary<Atom, List<TaggedSettingRow>>(MapKeyOrder);
            foreach (var clause in function.Clauses)
            {
                if (ReadTaggedSettingRow(clause) is not { } row)
                    return false;

                if (!rows.TryGetValue(row.Key, out var group))
                    rows.Add(row.Key, group = []);

                group.Add(row);
            }

            if (rows.Count < 2)
                return false;

            Atom? rejected = null;
            Atom? wrong = null;
            var plans = new SortedDictionary<Atom, SettingDecision>(MapKeyOrder);
            foreach (var (key, group) in rows)
            {
                if (group.Count < 2 || group[^1] is not { Guard: null, Pattern: Erlang.Pattern.Variable } fallback
                    || ReadSettingFailure(fallback, fallback.Result) is not { } error
                    || rejected is not null && !rejected.Equals(error.Class) || wrong is not null && !wrong.Equals(error.Reason))
                    return false;

                rejected = error.Class;
                wrong = error.Reason;
                if (ReadSettingDecision(group.SkipLast(1).ToArray(), rejected, wrong) is not { } plan)
                    return false;

                plans.Add(key, plan);
            }

            var alternatives = plans.Values.OfType<SettingPrepend>().ToArray();
            var rewritten = plans.Values.OfType<SettingCompilation>().ToArray();
            if (alternatives.Select(step => (step.Already, step.Index, step.Accepted)).Distinct().Count() > 1
                || rewritten.Select(step => step.Reason).Distinct().Count() > 1)
                return false;

            // Only equivalent tests with the same success term and the
            // same failure edge can be represented by a shared row.
            var primary = new Dictionary<Atom, Atom>();
            var integers = new Dictionary<SettingIntegerTuple, Atom>();
            foreach (var (key, decision) in plans)
            {
                if (decision is SettingIntegerTuple pair && !integers.TryAdd(pair, key))
                    primary.Add(key, integers[pair]);
                else
                    primary.Add(key, key);
            }

            var labels = primary.Values.Distinct().ToDictionary(key => key, _ => Label());
            int reject = Label();
            int pass = Label();
            int conversionFailed = Label();
            int validateTag = Label();
            var errors = new List<(int Label, Expr.Case Choice)>();
            int pendingConvert = plans.Values.OfType<SettingConversion>().Count();
            int pendingRewrite = rewritten.Length;
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                failure
            );
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            EmitAtomMatrixSelection(2, failure, primary.Select(item => (item.Key, labels[item.Value])));
            foreach (var (key, label) in labels.Reverse())
            {
                Mark(label);
                var decision = plans[key];
                var ok = decision.Accepted;
                switch (decision)
                {
                    case SettingAtoms allowed:
                        if (allowed.Choices.Length == 2 && allowed.Choices[0].Name == ErlangBooleanAtoms.False
                            && allowed.Choices[1].Name == ErlangBooleanAtoms.True)
                            EmitProjectionTest(IsBoolean, 3, reject);
                        else
                        {
                            int valid = Label();
                            EmitAtomMatrixSelection(3, reject, allowed.Choices.Select(atom => (atom, valid)));
                            Mark(valid);
                        }

                        ReturnOriginal(ok);
                        break;
                    case SettingIntegerTuple integersOnly:
                        EmitTupleShapeTest(
                            XRegisterTag,
                            3,
                            integersOnly.Width,
                            reject
                        );
                        for (int i = 0; i < integersOnly.Width; i++)
                        {
                            owner.EmitTuplePart(3, i, 1);
                            EmitProjectionTest(IsInteger, 1, reject);
                        }

                        ReturnOriginal(ok);
                        break;
                    case SettingArithmetic numeric:
                        EmitProjectionTest(IsInteger, 3, reject);
                        owner.Op(IsGreaterOrEqual, LabelTag, reject);
                        owner.EmitTypedRegister(3, IntegerTypeBits);
                        owner.LiteralOperand(numeric.Minimum);
                        var at = location;
                        owner.EmitArithmeticLine(numeric.Operation.SourceLine, ref at);
                        EmitCheckedArithmetic(numeric.Operation.Operator, 4);
                        owner.EmitTypedRegister(3, IntegerTypeBits, (long)numeric.Minimum.Value);
                        owner.LiteralOperand(numeric.Factor);
                        owner.Operand(XRegisterTag, 0);
                        EmitOwnedRecordHeap(6, 1);
                        Box(key);
                        Box(ok);
                        owner.instructions.WriteByte(Return);
                        break;
                    case SettingConversion conversion:
                        EmitProjectionTest(IsList, 3, reject);
                        EmitFrameAllocation(4, 0);
                        owner.MoveRegister(
                            XRegisterTag,
                            1,
                            XRegisterTag,
                            2
                        );
                        owner.EmitConstant(conversion.Extra, 1);
                        owner.MoveToX0(XRegisterTag, 3);
                        EmitBranchCall(conversion.Call, location);
                        owner.EmitTuplePart(0, 0, 1);
                        owner.EmitAtomTest(1, ok.Name, pass);
                        EmitOwnedRecordHeap(6, 1);
                        owner.EmitTuplePart(0, 1, 0);
                        Box(key);
                        Box(ok);
                        owner.EmitFrameReturn(0);
                        if (--pendingConvert == 0)
                        {
                            Mark(pass);
                            owner.EmitFrameReturn(0);
                        }

                        break;
                    case SettingPredicate predicate:
                        EmitProjectionTest(IsList, 3, reject);
                        EmitFrameAllocation(4, 1);
                        SaveOutgoingX(0, 0);
                        owner.MoveToX0(XRegisterTag, 3);
                        EmitBranchCall(predicate.Test, location);
                        int negative = Label();
                        owner.EmitAtomTest(0, ErlangBooleanAtoms.True, negative);
                        EmitRetainedRecordReply([ok]);
                        Mark(negative);
                        EmitOwnedRecordHeap(6, 0);
                        Box(wrong!, YRegisterTag, 0);
                        Box(rejected!);
                        owner.EmitFrameReturn(1);
                        break;
                    case SettingPrepend prepend:
                        ReadListPair(validateTag);
                        EmitOwnedRecordHeap(11, 3);
                        BuildPrefixed(prepend.Head);
                        owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 2));
                        Box(key);
                        Box(ok);
                        owner.instructions.WriteByte(Return);
                        break;
                    case SettingCompilation transform:
                        ReadListPair(reject);
                        EmitFrameAllocation(3, 2, 2);
                        SaveOutgoingX(2, 0);
                        SaveOutgoingX(0, 1);
                        BuildPrefixed(transform.Head);
                        EmitBranchCall(transform.Call, location);
                        int invalid = Label();
                        int success = Label();
                        errors.Add((invalid, transform.Decision));
                        EmitTupleShapeTest(
                            XRegisterTag,
                            0,
                            2,
                            invalid
                        );
                        owner.EmitTuplePart(0, 0, 1);
                        EmitTagPair(
                            1,
                            transform.InputTag,
                            success,
                            transform.RejectedTag,
                            conversionFailed,
                            invalid
                        );
                        Mark(success);
                        EmitOwnedRecordHeap(9, 1);
                        owner.EmitTuplePart(0, 1, 0);
                        owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
                        Box(transform.OutputTag);
                        Box(ok);
                        owner.EmitFrameReturn(2);
                        if (--pendingRewrite == 0)
                        {
                            Mark(conversionFailed);
                            EmitOwnedRecordHeap(6, 0);
                            Box(transform.Reason, YRegisterTag, 1);
                            Box(rejected!);
                            owner.EmitFrameReturn(2);
                        }

                        break;
                }
            }

            if (alternatives.Length > 0)
            {
                var check = alternatives[0];
                Mark(validateTag);
                owner.Op(BifTwo, LabelTag, reject);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
                owner.LiteralOperand(check.Index);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.EmitAtomTest(1, check.Already.Name, reject);
                ReturnOriginal(check.Accepted);
            }

            Mark(reject);
            EmitOwnedRecordHeap(6, 1);
            Box(wrong!);
            Box(rejected!);
            owner.instructions.WriteByte(Return);
            foreach (var (label, choice) in errors)
            {
                Mark(label);
                EmitCaseEnd(CaseSourceLocation(choice));
            }

            return true;

            void Box(Atom tag, int operand = XRegisterTag, int index = 0) =>
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (operand, index));

            void ReadListPair(int invalid)
            {
                EmitTupleShapeTest(
                    XRegisterTag,
                    3,
                    2,
                    reject
                );
                for (int i = 0; i < 2; i++)
                {
                    owner.EmitTuplePart(3, i, i + 1);
                    EmitProjectionTest(IsList, i + 1, invalid);
                }
            }

            void BuildPrefixed(Term head) => EmitBranchCons(() => owner.LiteralOperand(head), 1, 0);

            void ReturnOriginal(Atom ok)
            {
                EmitOwnedRecordHeap(3, 1);
                Box(ok);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
