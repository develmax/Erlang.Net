using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateOptionArm(
            Atom Key,
            int Slot,
            byte Test,
            int Type,
            EventRecord? Nested
        );

        private StateOptionArm? ReadStateOptionArm(Clause row, FunctionDefinition function, Expr.RecordUpdate state)
        {
            if (row.Patterns is not [Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable input]
                || row.Body is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable next,
                    Expr.RecordUpdate { Value: Expr.Variable prior, Fields: [{ Index: var slot, Value: var rhs }] } change]
                } call
                || !DistinctBindings(rest, input) || input.Name != prior.Name || rest.Name != next.Name
                || call.Function != function.Name || state.Arity != change.Arity || state.Name != change.Name
                || slot <= 0 || slot >= state.Arity)
                return null;

            if (head is Erlang.Pattern.Literal { Value: Atom atom } && row.Guard is null
                && rhs is Expr.Call { Function: AutoImportNames.Self, DynamicRemote: false, Arguments: [] } self
                && owner.ResolvesErlangBif(self))
                return new(
                    atom,
                    slot,
                    0,
                    PidTypeBits,
                    null
                );

            if (head is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var pattern] }
                || rhs is not Expr.Variable source)
                return null;

            var nested = ReadEventRecord(pattern);
            var binding = pattern as Erlang.Pattern.Variable ?? nested?.Alias;
            if (binding is null || source.Name != binding.Name || !DistinctBindings(rest, input, binding))
                return null;

            var tested = binding;
            if (nested is not null)
            {
                if (nested.Fields.Count != 1 || row.Guard is null)
                    return null;

                tested = new Erlang.Pattern.Variable(nested.Fields.Keys.Single());
                if (!DistinctBindings(
                    rest,
                    input,
                    binding,
                    tested
                ))
                    return null;
            }

            (byte Test, int Type) facts = row.Guard switch
            {
                null => (0, 0),
                Expr.Call { DynamicRemote: false } when IsUnaryEntryTest(row.Guard, AutoImportNames.IsFunction, tested) => (IsFunction, FunTypeBits),
                Expr.Call { DynamicRemote: false } when IsUnaryEntryTest(row.Guard, AutoImportNames.IsBoolean, tested) => (IsBoolean, AtomTypeBits),
                Expr.Call { DynamicRemote: false } when IsUnaryEntryTest(row.Guard, AutoImportNames.IsInteger, tested) => (IsInteger, IntegerTypeBits),
                _ => (0, -1)
            };

            return facts.Type < 0 ? null : new(
                key,
                slot,
                facts.Test,
                nested is null ? facts.Type : TupleTypeBits,
                nested
            );
        }

        private sealed record StateOptionTest(int Slot, bool Equal, Term Value);

        private bool TryEmitStateOptionFold(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [_, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable state],
                    Body: Expr.Call { Module: null, DynamicRemote: false } keep
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [], Tail: null } or Erlang.Pattern.Literal { Value: Nil }, var pattern],
                    Body: Expr.If
                    {
                        Clauses: [_, ..,
                        {
                            Guard: var setDefault, Body: Expr.RecordUpdate
                            {
                                Value: Expr.Variable basis,
                                Fields: [{ Index: var slot, Value: var value }]
                            } update
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable returned }]
                    } validation
                }]
                || !IndependentVariables([ignored], rest, state) || !DistinctBindings(rest, state)
                || keep.Function != function.Name || !MatchesVariables(keep.Arguments, rest, state)
                || ReadEventRecord(pattern) is not { Alias: { } alias } record || alias.Name != returned.Name
                || basis.Name != alias.Name || update.Name != record.Tag.Name || update.Arity != record.Count || update.Arity >= RecordUpdateArityLimit
                || !TryFoldSourceConstant(value, out var replacement))
                return false;

            StateOptionTest? ReadTest(Expr? expression) => expression is Expr.Binary
            { Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual, Left: Expr.Variable name, Right: var sentinel } comparison
                && record.Fields.TryGetValue(name.Name, out int index) && TryFoldSourceConstant(sentinel, out var constant)
                && constant is Atom or Integer ? new(index, comparison.Operator == ErlangOperators.ExactEqual, constant) : null;

            if (ReadTest(setDefault) is not { Equal: true } initial || initial.Slot != slot)
                return false;

            var errors = new List<(StateOptionTest First, StateOptionTest Second, Term Reason, Expr.Call Call)>();
            foreach (var check in validation.Clauses.SkipLast(2))
            {
                if (check.Guard is not Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var left, Right: var right }
                    || ReadTest(left) is not { } first || ReadTest(right) is not { } second
                    || check.Body is not Expr.Call { DynamicRemote: false, Function: AutoImportNames.Error, Arguments: [var argument] } error
                    || !owner.ResolvesErlangBif(error) || !TryFoldSourceConstant(argument, out var reason))
                    return false;

                errors.Add((first, second, reason, error));
            }

            var rows = function.Clauses.SkipLast(2).ToArray();
            var byKey = new SortedDictionary<Atom, List<StateOptionArm>>(MapKeyOrder);
            var plain = new List<StateOptionArm>();
            var edits = new Dictionary<int, int>();
            foreach (var row in rows)
            {
                if (ReadStateOptionArm(row, function, update) is not { } option)
                    return false;

                edits[option.Slot] = edits.GetValueOrDefault(option.Slot) | (option.Type == 0 ? AnyTypeBits : option.Type);
                if (option.Type == PidTypeBits)
                    plain.Add(option);
                else
                {
                    if (!byKey.TryGetValue(option.Key, out var options))
                        byKey.Add(option.Key, options = []);

                    options.Add(option);
                }
            }

            if (plain.Count != 1 || byKey.Count < 2)
                return false;

            // Every entry must create a fresh, nonliteral tuple. Tail recursion
            // either passes it on unchanged or transfers ownership to the edit.
            bool seeded = false;
            var domains = new Dictionary<int, OptionDomain>();

            bool IsSeed(FunctionDefinition caller, Expr.Call site)
            {
                if (ReferenceEquals(caller, function))
                    return ReferenceEquals(site, keep) || rows.Any(row => ReferenceEquals(site, row.Body));

                if (site.Arguments[1] is not Expr.RecordConstruction { Wildcard: null } seed
                    || !CreatesOwnedRecord(seed, update) || ReadProviderTuple(seed) is not { } tuple
                    || caller.Clauses is not [var callerRow] || callerRow.Body is not Expr.Sequence seq
                    || !seq.Items.OfType<Expr.Match>().Any(bind => ReferenceEquals(bind.Value, site))
                    || !owner.exportedFunctions.Contains((caller.Name, caller.Arity)) || !tuple.Items.OfType<Expr.Variable>().Any(variable =>
                        callerRow.Patterns.OfType<Erlang.Pattern.Variable>().Any(name => !IsWildcard(name) && name.Name == variable.Name)))
                    return false;

                foreach (int index in record.Fields.Values)
                {
                    if (!TryFoldSourceConstant(tuple.Items[index], out var term) || term is not (Integer or Atom))
                        return false;

                    int bits = edits.GetValueOrDefault(index);
                    if (bits == AnyTypeBits)
                        return false;

                    long? exact = null;
                    if (term is Integer integer && (bits & IntegerTypeBits) == 0)
                    {
                        if (integer.Value < long.MinValue || integer.Value > long.MaxValue)
                            return false;

                        exact = (long)integer.Value;
                    }

                    bits |= term is Integer ? IntegerTypeBits : AtomTypeBits;
                    // beam_types:join_unions widens distinct 'other' alternatives.
                    if ((bits & (FunTypeBits | PidTypeBits)) == (FunTypeBits | PidTypeBits))
                        bits |= MatchableTypeBits | MapTypeBits | ReferenceTypeBits | IdentifierPortTypeBit;

                    var domain = new OptionDomain(bits, exact, exact);
                    if (!domains.TryAdd(index, domain) && domains[index] != domain)
                        return false;
                }

                seeded = true;

                return true;
            }

            if (!HasOnlyLocalCalls(function, function.Arity, IsSeed) || !seeded)
                return false;

            var cases = byKey.Reverse().Select(pair => (Key: pair.Key,
                Arms: pair.Value.Select(option => (Option: option, Target: Label())).ToArray())).ToArray();
            int bare = Label();
            int skip = Label();
            int finish = Label();
            EmitProjectList(
                0,
                2,
                0,
                finish
            );
            EmitProjectionTest(IsTuple, 2, bare);
            owner.Op(TestArity, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 2);
            EmitAtomMatrixSelection(3, skip, cases.Reverse().Select(group => (group.Key, group.Arms[0].Target)));
            foreach (var group in cases)
            {
                var arms = group.Arms;
                for (int index = 0; index < arms.Length; index++)
                {
                    var (arm, target) = arms[index];
                    Mark(target);
                    int miss = index + 1 < arms.Length ? arms[index + 1].Target : skip;
                    if (arm.Nested is { } nested)
                    {
                        EmitDetailRecordTest(
                            2,
                            nested.Count,
                            nested.Tag,
                            miss
                        );
                        owner.EmitTuplePart(2, nested.Fields.Values.Single(), 3);
                    }

                    if (arm.Test != 0)
                        EmitProjectionTest(arm.Test, arm.Nested is null ? 2 : 3, miss);

                    Transfer(arm);
                }
            }

            Mark(bare);
            owner.EmitAtomTest(2, plain[0].Key.Name, skip);
            Transfer(plain[0]);
            Mark(skip);
            EmitPreparedTail(keep, location);
            Mark(finish);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitTuplePart(1, slot, 0);
            var deferred = new List<(int Label, int Index)>();
            for (int index = 0; index < errors.Count; index++)
            {
                var error = errors[index];
                int next = Label();
                Compare(error.First, false, next);
                if (error.First.Slot == slot)
                {
                    int uncommon = Label();
                    Compare(error.Second, true, uncommon);
                    deferred.Add((uncommon, index));
                }
                else
                {
                    Compare(error.Second, false, next);
                    Raise(index);
                }

                Mark(next);
            }

            int unchanged = Label();
            Compare(initial, false, unchanged);
            EmitOwnedRecordHeap(record.Count + 1, 2);
            EmitOwnedRecordUpdate(
                record.Count,
                XRegisterTag,
                1,
                0,
                [(slot, 0, 0, replacement)],
                unique: true
            );
            owner.instructions.WriteByte(Return);
            Mark(unchanged);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);
            foreach (var (label, index) in deferred)
            {
                Mark(label);
                Raise(index);
            }

            return true;

            void Transfer(StateOptionArm arm)
            {
                bool self = arm.Type == PidTypeBits;
                EmitOwnedRecordHeap(record.Count + 1, self ? 2 : 3);
                if (self)
                    EmitReceiverSelf(2);

                EmitOwnedRecordUpdate(
                    record.Count,
                    XRegisterTag,
                    1,
                    1,
                    [(arm.Slot, XRegisterTag, 2, null)],
                    unique: true,
                    operandType: arm.Type
                );
                EmitPreparedTail(keep, location);
            }

            void Compare(StateOptionTest check, bool invert, int miss)
            {
                int input = check.Slot == slot ? 0 : 2;
                if (input != 0)
                    owner.EmitTuplePart(1, check.Slot, input);

                var domain = domains[check.Slot];
                owner.Op(check.Equal != invert ? ExactEqualTest : ExactNotEqualTest, LabelTag, miss);
                owner.EmitTypedRegister(
                    input,
                    domain.Bits,
                    domain.Lower,
                    domain.Upper
                );
                owner.LiteralOperand(check.Value);
            }

            void Raise(int index)
            {
                owner.EmitConstant(errors[index].Reason, 0);
                EmitPreparedTail(errors[index].Call, location);
            }
        }
    }
}
