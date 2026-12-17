using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedTaggedLiteralTail(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable argument],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable source,
                        Clauses:
                                [
                                {
                                    Guard: null,
                                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value, var field] }],
                                    Body: Expr.Call
                                    {
                                        DynamicRemote: false, Module: null, Arguments: [Expr.Variable forwarded, var constant]
                                    } call
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                    Body: Expr.Call { Arguments: [Expr.Literal] } thrown
                                }
                                ]
                    }
                }
                ]
                || !DistinctBindings(argument, value) || source.Name != argument.Name || forwarded.Name != value.Name
                || ReadClosedTuplePatternLiteral(field) is not { } exact
                || !AttributeLiteral.TryNormalizeConstant(constant, out Term extra)
                || !entries.TryGetValue((call.Function, call.Arguments.Count), out int entry)
                || ReadStackFreeThrow(thrown, requireCallerHandler: true) is not { } raised)
            {
                return false;
            }

            // Keep the tuple in the entry register until the only surviving
            // field is needed by the tail call. The closed pattern column is
            // an exact literal test, including fully constant nested tuples.
            int failure = Label();
            EmitDetailRecordTest(
                0,
                3,
                tag,
                failure
            );
            EmitLiteralFieldTest(
                0,
                2,
                exact,
                failure
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(extra, 1);
            EmitTailLocal(entry, call.Arguments.Count, null);

            Mark(failure);
            owner.EmitConstant(((Expr.Literal)raised.Arguments[1]).Value, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            owner.EmitCallLine(raised, location);
            EmitRegisterTailTarget(raised, raised.Arguments.Count);

            return true;
        }

        private bool TryEmitSharedTaggedFields(FunctionDefinition function, int failure)
        {
            Term? empty = null;
            if (function.Clauses.Count == 4)
            {
                if (function.Clauses is not [
                    { Guard: null, Patterns: [var left, var binary, var right], Body: Expr.Literal zero },
                    { Guard: null, Patterns: [var before, var list, var after], Body: Expr.Literal nil },
                    ..]
                    || !IsEffectWildcard(left) || !IsEffectWildcard(right)
                    || !IsEffectWildcard(before) || !IsEffectWildcard(after)
                    || ReadClosedTuplePatternLiteral(binary) is not BitString { BitLength: 0 }
                    || !IsEmptyListPattern(list) || !zero.Value.Equals(nil.Value))
                {
                    return false;
                }

                empty = zero.Value;
            }

            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count is not (2 or 4)
                || function.Clauses is not [..,
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple,
                        Pattern.Variable argument, Pattern.Literal flag],
                    Body: var expression
                },
                {
                    Guard: null,
                    Patterns: [var next, var ignored, var option],
                    Body: Expr.Call alternate
                }]
                || EntryShape(next) is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom other }, ..] } fallback
                || IsWildcard(argument) || !tag.Equals(other)
                || tuple.Items.Count != fallback.Items.Count || !IsEffectWildcard(option))
            {
                return false;
            }

            var first = new HashSet<string>(StringComparer.Ordinal) { argument.Name };
            var second = new HashSet<string>(StringComparer.Ordinal);
            if (next is AliasPattern alias && (alias.Left as Pattern.Variable ?? alias.Right as Pattern.Variable) is { } name
                && !IsWildcard(name))
            {
                second.Add(name.Name);
            }

            Expr.Call inner;
            Expr.Call use;
            if (expression is Expr.Call { Arguments: [.., Expr.Call nested] } direct)
            {
                inner = nested;
                use = direct;
            }
            else if (expression is Expr.Sequence
            {
                Items: [
                Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call producerCall },
                Expr.Call { Arguments: [.., Expr.Variable result] } tail]
            }
                && !IsWildcard(binding) && binding.Name == result.Name && first.Add(binding.Name))
            {
                inner = producerCall;
                use = tail;
            }
            else
            {
                return false;
            }

            bool forward = !IsEffectWildcard(ignored);
            if (forward && (ignored is not Pattern.Variable input || !second.Add(input.Name)
                    || alternate.Arguments is not [.., Expr.Variable original] || input.Name != original.Name)
                || inner.Arguments is not [Expr.Variable forwarded] || argument.Name != forwarded.Name
                || !TryResolveOrdinaryCallTarget(use, out var module)
                || !TryResolveOrdinaryCallTarget(alternate, out _)
                || ReadEntryCall(inner, [argument.Name]) is not { } producer)
            {
                return false;
            }

            var fields = new List<int>();
            int selector = -1;
            Term? literal = null;
            for (int field = 1; field < tuple.Items.Count; field++)
            {
                Pattern left = tuple.Items[field];
                Pattern right = fallback.Items[field];
                if (IsEffectWildcard(right))
                {
                    if (IsEffectWildcard(left))
                    {
                        continue;
                    }

                    if (selector >= 0 || ReadClosedTuplePatternLiteral(left) is not { } test)
                    {
                        return false;
                    }

                    selector = field;
                    literal = test;
                    continue;
                }

                int index = fields.Count;
                if (left is not Pattern.Variable a || right is not Pattern.Variable b
                    || IsWildcard(a) || IsWildcard(b) || !first.Add(a.Name) || !second.Add(b.Name)
                    || index >= alternate.Arguments.Count || index >= use.Arguments.Count
                    || use.Arguments[index] is not Expr.Variable read || read.Name != a.Name
                    || alternate.Arguments[index] is not Expr.Variable again || again.Name != b.Name)
                {
                    return false;
                }

                fields.Add(field);
            }

            int count = fields.Count;
            int live = function.Arity + count;
            if (literal is null || count < 2 || live >= FirstReservedXRegister
                || use.Arguments.Count != count + 1 || alternate.Arguments.Count != count + (forward ? 1 : 0))
            {
                return false;
            }

            if (empty is not null)
            {
                int shortResult = Label();
                int testFields = Label();
                owner.Op(ExactNotEqualTest, LabelTag, shortResult);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(new BitString([]));
                EmitProjectionTest(IsNil, 1, testFields);
                Mark(shortResult);
                owner.EmitConstant(empty, 0);
                owner.instructions.WriteByte(Return);
                Mark(testFields);
            }

            // Both rows consume the same fields. Complete these reads before
            // reusing X0 for the discriminator. Only the nested call needs Y.
            int miss = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            for (int index = 0; index < count; index++)
            {
                owner.EmitTuplePart(0, fields[index], function.Arity + index);
            }

            owner.EmitTuplePart(0, selector, 0);
            EmitGuardedResultEquality(0, literal, miss);
            EmitGuardedResultEquality(2, flag.Value, miss);
            EmitFrameAllocation(live, count);
            for (int index = 0; index < count; index++)
            {
                SaveOutgoingX(function.Arity + index, index);
            }

            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(producer);
            for (int index = count - 1; index > 0; index--)
            {
                ReloadOutgoingY(index, index);
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                count
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                use,
                module,
                [],
                []
            ), CallLocation(inner, location), count);
            Mark(miss);
            var moves = Enumerable.Range(0, count)
                .Select(index => (Destination: index, Source: function.Arity + index)).ToList();
            if (forward)
            {
                moves.Add((count, 1));
            }

            owner.EmitOrderedTailMoves(moves, []);
            EmitRegisterTailTarget(alternate, alternate.Arguments.Count);

            return true;
        }

        private bool TryEmitSingleValueColumns(FunctionDefinition function, int failure)
        {
            if (TryEmitSharedTaggedFields(function, failure))
            {
                return true;
            }

            if (function.Arity != 1 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure)
            {
                return false;
            }

            return TryEmitGuardedLiteralConstructor(function, failure)
                || TryEmitLiteralFieldSearch(function, failure)
                || TryEmitLiteralFieldCall(function, failure)
                || TryEmitProjectedRecordPair(function, failure);
        }

        // A selector built only to be matched need not be materialized.
        // Keep the individual fields live until the fallback constructs it.
        private bool TryEmitProjectedRecordPair(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var shape],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable inner, Value: Expr.RecordAccess { Value: Expr.Variable source } outer },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable flag,
                            Value: Expr.RecordAccess { Value: Expr.RecordAccess { Value: Expr.Variable a } left } nested
                        },
                        Expr.Match { Pattern: Pattern.Variable value, Value: Expr.RecordAccess { Value: Expr.Variable b } right },
                        Expr.Case
                        {
                            Value: Expr.Tuple pair,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [var test, Pattern.Literal { Value: Atom marker }] }],
                                Body: Expr.Variable returned
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [var x, var y] }], Body: Expr.Tuple fallback
                            }]
                        }]
                    }
                }]
                || ReadEventRecord(shape) is not { Alias: null, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(source.Name, out int field) || inner.Name != a.Name || inner.Name != b.Name
                || left.Arity != right.Arity || left.Name != right.Name || left.Index == right.Index
                || !DistinctBindings(
                    inner,
                    flag,
                    value,
                    new Pattern.Variable(source.Name)
                )
                || !MatchesVariables(pair.Items, value, flag) || !MatchesVariables(fallback.Items, value, flag)
                || returned.Name != value.Name || !IsEffectWildcard(x) || !IsEffectWildcard(y)
                || ReadEventRecord(test) is not { Alias: null, Fields.Count: 0 } target)
            {
                return false;
            }

            int other = Label();
            int badNested = Label();
            int badInner = Label();
            int badOuter = Label();
            EmitDetailRecordTest(
                0,
                row.Count,
                row.Tag,
                failure
            );
            owner.EmitTuplePart(0, field, 0);
            EmitDetailRecordTest(
                0,
                outer.Arity,
                Term.A(outer.Name),
                badOuter
            );
            owner.EmitTuplePart(0, outer.Index, 0);
            EmitDetailRecordTest(
                0,
                left.Arity,
                Term.A(left.Name),
                badInner
            );
            owner.EmitTuplePart(0, left.Index, 1);
            EmitDetailRecordTest(
                1,
                nested.Arity,
                Term.A(nested.Name),
                badNested
            );
            owner.EmitTuplePart(0, right.Index, 0);
            owner.EmitTuplePart(1, nested.Index, 1);
            EmitDetailRecordTest(
                0,
                target.Count,
                target.Tag,
                other
            );
            owner.EmitAtomTest(1, marker.Name, other);
            owner.instructions.WriteByte(Return);
            Mark(other);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            EmitProjectionFailure(badNested, nested, 1);
            EmitProjectionFailure(badInner, left, 0);
            EmitProjectionFailure(badOuter, outer, 0);

            return true;

        }

        private void EmitProjectionFailure(int label, Expr.RecordAccess access, int register)
        {
            Mark(label);
            if (access.SourceLine > 0)
            {
                owner.EmitLine(new(access.PreprocessorFile ?? location.File, access.SourceLine));
            }

            owner.Op(BadRecord, XRegisterTag, register);
        }

        private bool TryEmitBoundFieldComparison(FunctionDefinition function)
        {
            if (function.Arity != 2 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable record, Pattern.Variable supplied],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: var shape, Value: Expr.Variable source },
                            Expr.Match { Pattern: Pattern.Variable received, Value: Expr.Call { Arguments: [Expr.Variable argument] } call },
                            Expr.Case
                            {
                                Value: Expr.Tuple pair, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom disabled }, var skip] }],
                                    Body: var normal
                                },
                                {
                                    Guard: Expr.Call { DynamicRemote: false, Function: AutoImportNames.IsBinary } guard,
                                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable check, Pattern.Literal { Value: Atom absent }] }],
                                    Body: var missing
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b] }],
                                    Body: var equal
                                },
                                { Guard: null, Patterns: [Pattern.Variable fail], Body: var rejected }]
                            }]
                        }
                    }]
                || record.Name != source.Name || !DistinctBindings(record, supplied, received)
                || ReadEventRecord(shape) is not { Fields.Count: 2, Alias: null } row
                || !row.Fields.TryGetValue(argument.Name, out int field)
                || row.Fields.Keys.Any(name => name == supplied.Name || name == received.Name || name == source.Name)
                || !MatchesVariables(pair.Items, supplied, received) || !MatchesVariables(guard.Arguments, supplied)
                || !owner.ResolvesErlangBif(guard) || !TryResolveOrdinaryCallTarget(call, out _)
                || !IsEffectWildcard(skip) || a.Name != supplied.Name || b.Name != supplied.Name || check.Name != supplied.Name
                || row.Fields.ContainsKey(fail.Name) || fail.Name == supplied.Name || fail.Name == source.Name || fail.Name == received.Name
                || !AttributeLiteral.TryNormalizeConstant(rejected, out var error)
                || !HasProvenRecordInput(
                    function,
                    0,
                    row.Tag.Name,
                    row.Count
                ))
            {
                return false;
            }

            var saved = row.Fields.Single(p => p.Key != argument.Name);
            if (saved.Value >= field || Read(normal) is not { } success || Read(equal) is not { } same
                || !success.Equals(same) || Read(missing) is not { } warning)
            {
                return false;
            }

            int compare = Label();
            int accepted = Label();
            int mismatch = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(
                0,
                saved.Value,
                0,
                outputTag: YRegisterTag
            );
            owner.EmitTuplePart(0, field, 0);
            EmitBranchCall(call, location);
            owner.Op(ExactNotEqualTest, LabelTag, accepted);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(disabled);
            owner.EmitAtomTest(0, absent.Name, compare);
            owner.Op(IsBinary, LabelTag, compare);
            owner.Operand(YRegisterTag, 1);
            ReturnResult(warning);
            Mark(compare);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            Mark(accepted);
            ReturnResult(success);
            Mark(mismatch);
            owner.EmitConstant(error, 0);
            owner.EmitFrameReturn(2);

            return true;

            (Term Tag, Term Extra)? Read(Expr expression)
            {
                if (expression is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable variable, var extra] }
                    && variable.Name == saved.Key && AttributeLiteral.TryNormalizeConstant(extra, out var value))
                {
                    return (tag.Value, value);
                }

                return null;
            }

            void ReturnResult((Term Tag, Term Extra) result)
            {
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(result.Tag);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(result.Extra);
                owner.EmitFrameReturn(2);
            }
        }

        // beam_core_to_ssa:opt_single_valued/1 combines a complex literal
        // only when its type column has one candidate. Do not collapse the
        // enclosing tuple or a subpattern containing bindings.
        private static (Atom Tag, int Key, Term Literal, int Value)? ReadLiteralFields(Pattern.Tuple tuple, string result)
        {
            if (result == VariableScopeNames.Wildcard || tuple.Items is not [Pattern.Literal { Value: Atom tag }, ..])
            {
                return null;
            }

            int key = 0;
            int value = 0;
            Term? literal = null;
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                var item = tuple.Items[i];
                if (IsEffectWildcard(item))
                {
                    continue;
                }

                if (item is Pattern.Variable field && field.Name == result && value == 0)
                {
                    value = i;
                }
                else if (key == 0 && item is Pattern.Tuple && ReadClosedTuplePatternLiteral(item) is { } exact)
                {
                    key = i;
                    literal = exact;
                }
                else
                {
                    return null;
                }
            }

            return literal is not null && value > key ? (tag, key, literal, value) : null;
        }

        private void EmitLiteralFieldTest(
            int record,
            int index,
            Term literal,
            int failure
        )
        {
            int register = record + 1;
            owner.EmitTuplePart(record, index, register);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
            owner.LiteralOperand(literal);
        }

        private bool TryEmitGuardedLiteralConstructor(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom marker }],
                    Body: Expr.Literal { Value: Atom same }
                },
                {
                    Guard: Expr.Call { DynamicRemote: false } guard, Patterns: [Pattern.Variable input], Body: var body
                }]
                || !marker.Equals(same) || IsWildcard(input) || !MatchesVariables(guard.Arguments, input)
                || !owner.ResolvesErlangBif(guard) || TypeGuardOpcode(guard) is not (IsBinary or IsBitString)
                || (body is Expr.RecordConstruction record ? RecordExpressions.Create(record) : body) is not Expr.Tuple tuple)
            {
                return false;
            }

            var fields = new List<Term?>();
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable variable && variable.Name == input.Name)
                {
                    fields.Add(null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out var constant))
                {
                    fields.Add(constant);
                }
                else
                {
                    return false;
                }
            }

            if (!fields.Contains(null))
            {
                return false;
            }

            int build = Label();
            owner.EmitAtomTest(0, marker.Name, build);
            owner.instructions.WriteByte(Return);
            Mark(build);
            owner.Op(TypeGuardOpcode(guard), LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(fields.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var field in fields)
            {
                if (field is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(field);
                }
            }

            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitLiteralFieldSearch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom marker }], Body: Expr.Literal stop },
                { Guard: null, Patterns: [Pattern.List { Items: [], Tail: null }], Body: Expr.Literal nil },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Tuple tuple], Tail: Pattern.Variable ignored }],
                    Body: Expr.Variable value
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable skip], Tail: Pattern.Variable rest }],
                    Body: Expr.Call { DynamicRemote: false, Module: null } recurse
                }]
                || !stop.Value.Equals(nil.Value) || ignored.Name == value.Name || skip.Name == rest.Name || IsWildcard(rest)
                || recurse.Function != function.Name || !MatchesVariables(recurse.Arguments, rest)
                || ReadLiteralFields(tuple, value.Name) is not { } fields)
            {
                return false;
            }

            int next = Label();
            int scalar = Label();
            int empty = Label();
            int done = Label();
            owner.EmitNonemptyList(0, scalar);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                1,
                tuple.Items.Count,
                fields.Tag,
                next
            );
            EmitLiteralFieldTest(
                1,
                fields.Key,
                fields.Literal,
                next
            );
            owner.EmitTuplePart(1, fields.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(next);
            EmitTerminalCallTail(
                recurse,
                null,
                false,
                0
            );
            Mark(scalar);
            owner.Op(IsAtom, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                marker.Name,
                failure,
                AtomTypeBits
            );
            JumpTo(done);
            Mark(empty);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            Mark(done);
            owner.EmitLiteralReturn(stop.Value);

            return true;
        }

        private bool TryEmitLiteralFieldCall(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple tuple],
                    Body: Expr.Tuple { Items: [Expr.Literal success, Expr.Call { Arguments: [var prefix, Expr.Variable value] } call] }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom same }, ..] } fallback],
                    Body: Expr.Tuple { Items: [Expr.Literal error, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable key] }] }
                }]
                || !TryResolveOrdinaryCallTarget(call, out _) || !AttributeLiteral.TryNormalizeConstant(prefix, out var constant)
                || ReadLiteralFields(tuple, value.Name) is not { } fields
                || !same.Equals(fields.Tag) || tuple.Items.Count != fallback.Items.Count
                || fallback.Items[fields.Key] is not Pattern.Variable bound || IsWildcard(bound) || bound.Name != key.Name
                || fallback.Items.Where((_, i) => i != 0 && i != fields.Key).Any(item => !IsEffectWildcard(item)))
            {
                return false;
            }

            int miss = Label();
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                fields.Tag,
                failure
            );
            EmitLiteralFieldTest(
                0,
                fields.Key,
                fields.Literal,
                miss
            );
            EmitFrameAllocation(1, 0);
            owner.EmitTuplePart(0, fields.Value, 1);
            owner.EmitConstant(constant, 0);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(3, 1);
            Wrap(success.Value, 0);
            owner.EmitFrameReturn();
            Mark(miss);
            EmitOwnedRecordHeap(6, 2);
            Wrap(reason.Value, 1);
            Wrap(error.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void Wrap(Term tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, register);
            }
        }

        // A branch can reconstruct its input pair under any number of
        // constant tags. Keep X0 when the innermost constructor is identical.
        private bool TryEmitTaggedResultColumns(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || !CanEmitClosedTryTuple(function) || function.Clauses.Count < 3 || function.IsInlineFailure)
            {
                return false;
            }

            var branches = new List<(Atom Tag, Term[] Wrappers, bool Context, bool Reuse)>();
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item] }, Pattern.Variable context]
                    }
                    || branches.Any(row => row.Tag.Equals(tag)) || !IsWildcard(context) && context.Name == item.Name)
                {
                    return false;
                }

                var wrappers = new List<Term>();
                Expr result = clause.Body;
                while (result is Expr.Tuple { Items: [Expr.Literal prefix, var inner] })
                {
                    wrappers.Add(prefix.Value);
                    result = inner;
                }

                if (wrappers.Count == 0 || result is not Expr.Variable output || output.Name == VariableScopeNames.Wildcard
                    || output.Name != context.Name && output.Name != item.Name)
                {
                    return false;
                }

                bool useContext = output.Name == context.Name;
                bool reuse = !useContext && wrappers[^1].Equals(tag);
                if (reuse)
                {
                    wrappers.RemoveAt(wrappers.Count - 1);
                }

                branches.Add((tag, wrappers.ToArray(), useContext, reuse));
            }

            if (!branches.Any(row => row.Reuse))
            {
                return false;
            }

            branches.Sort((a, b) => TermOrder.Compare(a.Tag, b.Tag, exact: true));
            var blocks = branches.AsEnumerable().Reverse().Select(row => (Row: row, Entry: Label())).ToArray();
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 2);
            EmitAtomMatrixSelection(2, failure, blocks.Reverse().Select(block => (block.Row.Tag, block.Entry)));
            foreach (var (row, entry) in blocks)
            {
                Mark(entry);
                int register = row.Context ? 1 : 0;
                if (row.Wrappers.Length > 0)
                {
                    EmitOwnedRecordHeap(3 * row.Wrappers.Length, register + 1);
                }

                if (!row.Reuse && !row.Context)
                {
                    owner.EmitTuplePart(0, 1, 0);
                }

                foreach (Term wrapper in row.Wrappers.Reverse())
                {
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(wrapper);
                    owner.Operand(XRegisterTag, register);
                    register = 0;
                }

                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitClosedComparisonDirections(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [var first, var second, { Guard: null } last]
                || !HasUnconditionalParameters(last)
                || Direction(first) is not { } a || Direction(second) is not { } b || a.Key.Equals(b.Key)
                || !a.Result.Equals(b.Result) || !AttributeLiteral.TryNormalizeConstant(last.Body, out var fallback)
                || ReadFiniteAtomArguments(function, 2, requireInferredAtomType: false) is not { Count: 2 } keys
                || !keys.Contains(a.Key) || !keys.Contains(b.Key))
            {
                return false;
            }

            // A failed test on the first atom implies the second atom.
            // Failure of its numeric guard instead goes straight to the
            // catch-all, without evaluating the other direction.
            int alternative = Label();
            int success = Label();
            int reject = Label();
            owner.EmitAtomTest(2, a.Key.Name, alternative);
            Compare(a.Left);
            JumpTo(success);
            Mark(alternative);
            Compare(b.Left);
            Mark(success);
            owner.EmitLiteralReturn(a.Result);
            Mark(reject);
            owner.EmitLiteralReturn(fallback);

            return true;

            void Compare(int left)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, reject);
                owner.Operand(XRegisterTag, left);
                owner.Operand(XRegisterTag, 1 - left);
            }

            static (Atom Key, int Left, Term Result)? Direction(Clause clause)
            {
                if (clause is not
                    {
                        Patterns: [Pattern.Variable x, Pattern.Variable y, Pattern.Literal { Value: Atom key }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual,
                            Left: Expr.Variable l, Right: Expr.Variable r
                        } comparison
                    }
                    || !DistinctBindings(x, y)
                    || !(l.Name == x.Name && r.Name == y.Name || l.Name == y.Name && r.Name == x.Name)
                    || !AttributeLiteral.TryNormalizeConstant(clause.Body, out var value))
                {
                    return null;
                }

                bool reverse = comparison.Operator == ErlangOperators.LessOrEqual;

                return (key, (l.Name == x.Name) == reverse ? 1 : 0, value);
            }
        }

        private bool TryEmitTupleResultDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [var shape],
                    Body: Expr.Call { Arguments: [Expr.Literal first, Expr.Variable forwarded] } whole
                },
                {
                    Guard: Expr.Call { DynamicRemote: false, Function: AutoImportNames.IsInteger } guard,
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable value, var options] }],
                    Body: Expr.Call { Arguments: [Expr.Literal second, Expr.Variable integer] } convert
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [var tagged, Pattern.Variable ignored] }],
                    Body: Expr.Variable result
                }]
                || ReadEventRecord(shape) is not { Count: > 2, Fields.Count: 0, Alias: { } alias } parent
                || alias.Name != forwarded.Name || !TryResolveOrdinaryCallTarget(whole, out var fullModule)
                || ReadEventRecord(options) is not { Fields.Count: 0, Alias: null } metadata
                || IsWildcard(value) || !owner.ResolvesErlangBif(guard) || !MatchesVariables(guard.Arguments, value)
                || integer.Name != value.Name || !TryResolveOrdinaryCallTarget(convert, out var module)
                || ReadEventRecord(tagged) is not { Fields.Count: 1, Alias: null } child
                || !child.Fields.TryGetValue(result.Name, out int field) || ignored.Name == result.Name
                || !HasOnlyLocalCalls(function, 1, (_, site) => IsTupleProducer(site.Arguments[0])))
            {
                return false;
            }

            int record = Label();
            int pair = Label();
            int other = Label();
            EmitTwoArities(
                2,
                pair,
                parent.Count,
                record,
                failure
            );
            Mark(record);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, parent.Tag.Name, failure);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            Tail(first.Value, whole, fullModule);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitDetailRecordTest(
                2,
                metadata.Count,
                metadata.Tag,
                other
            );
            owner.Op(IsInteger, LabelTag, other);
            owner.Operand(XRegisterTag, 1);
            Tail(second.Value, convert, module);
            Mark(other);
            EmitDetailRecordTest(
                1,
                child.Count,
                child.Tag,
                failure
            );
            owner.EmitTuplePart(1, field, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void Tail(Term literal, Expr.Call call, string? target)
            {
                owner.EmitConstant(literal, 0);
                if (target is not null)
                {
                    owner.EmitCallLine(call, location);
                }

                EmitTerminalCallTail(
                    call,
                    target,
                    false,
                    0
                );
            }

            bool IsTupleProducer(Expr input)
            {
                if (HasTupleResult([input], null))
                {
                    return true;
                }

                if (input is not Expr.Call { Module: null, DynamicRemote: false } call
                    || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var producer)
                    || owner.IsDeclaredNative((producer.Name, producer.Arity)))
                {
                    return false;
                }

                foreach (var clause in producer.Clauses)
                {
                    if (HasTupleResult([clause.Body], null)
                        || clause.Body is Expr.Variable aliasResult
                            && clause.Patterns.Any(p => AliasOfTuple(p, aliasResult.Name, parent.Count)))
                    {
                        continue;
                    }

                    if (clause.Body is not Expr.Sequence { Items: [.., Expr.Case decision] }
                        || decision.Clauses.Any(arm => !HasTupleResult([arm.Body], null)
                            && !ReturnsMatchedTuple(decision, arm)))
                    {
                        return false;
                    }
                }

                return true;
            }

            static bool ReturnsMatchedTuple(Expr.Case choice, Clause arm)
            {
                if (choice.Value is not Expr.Tuple columns || arm.Patterns is not [Pattern.Tuple patterns]
                    || columns.Items.Count != patterns.Items.Count || arm.Body is not Expr.Variable returned)
                {
                    return false;
                }

                for (int i = 0; i < columns.Items.Count; i++)
                {
                    if (columns.Items[i] is Expr.Variable variable && variable.Name == returned.Name
                        && patterns.Items[i] is Pattern.Tuple)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private bool TryEmitDelayedRecordReads(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            return TryEmitRecordFieldContinuation(clause, failure)
                || TryEmitDelayedPairOperand(clause, failure)
                || TryEmitCheckedRecordLookupTail(clause);
        }

        // The record and the field are both arguments of the continuation.
        // Give the field its own slot after saving the incoming arguments.
        private bool TryEmitRecordFieldContinuation(Clause clause, int failure)
        {
            if (clause.Patterns is not [var shape, ..] || clause.Patterns.Count >= FirstReservedXRegister
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable input] } inspect,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom tag }], Body: Expr.Call tail },
                    { Guard: null, Patterns: [Pattern.Variable ignored], Body: var fallback }]
                }
                || ReadEventRecord(shape) is not { Alias: { } whole, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(input.Name, out int field)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out var value)
                || !TryResolveOrdinaryCallTarget(inspect, out _) || !TryResolveOrdinaryCallTarget(tail, out var module))
            {
                return false;
            }

            var forwarded = clause.Patterns.Skip(1).OfType<Pattern.Variable>().ToArray();
            Pattern.Variable[] arguments = [whole, new(input.Name), .. forwarded];
            if (forwarded.Length + 1 != clause.Patterns.Count || !DistinctBindings(arguments)
                || !MatchesVariables(tail.Arguments, arguments) || arguments.Any(v => v.Name == ignored.Name))
            {
                return false;
            }

            int slots = arguments.Length;
            int reject = Label();
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(slots - 1, slots);
            for (int x = slots - 2; x >= 0; x--)
            {
                SaveOutgoingX(x, slots - 1 - x);
            }

            owner.EmitTuplePart(
                0,
                field,
                0,
                outputTag: YRegisterTag
            );
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(inspect, location);
            owner.EmitAtomTest(0, tag.Name, reject);
            ReloadOutgoingY(0, 1);
            for (int x = slots - 1; x >= 2; x--)
            {
                ReloadOutgoingY(slots - x, x);
            }

            ReloadOutgoingY(slots - 1, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                module,
                [],
                []
            ), at, slots);
            Mark(reject);
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(slots);

            return true;
        }

        // A failed pair match must retain the whole producer result. The
        // inner call can consume the checked record before the outer call
        // needs the pair field, so neither projection needs a spill.
        private bool TryEmitDelayedPairOperand(Clause clause, int failure)
        {
            if (clause.Patterns is not [Pattern.Variable a, Pattern.Variable b, Pattern.Variable c, var shape]
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable discard] },
                        Value: Expr.Call producer
                    } match,
                        Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable left, Expr.Variable payload, Expr.Variable right,
                                    Expr.Call { Arguments: [Expr.Variable field] } convert]
                        } test
                    } decision]
                }
                || ReadEventRecord(shape) is not { Alias: null, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(field.Name, out int index)
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    first,
                    new Pattern.Variable(field.Name)
                )
                || new[] { a.Name, b.Name, c.Name, first.Name, field.Name }.Contains(discard.Name)
                || !MatchesVariables(producer.Arguments, c)
                || left.Name != a.Name || payload.Name != first.Name || right.Name != b.Name
                || !TryResolveOrdinaryCallTarget(producer, out _) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(test, out _)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || !AttributeLiteral.TryNormalizeConstant(yes, out var positive)
                || !AttributeLiteral.TryNormalizeConstant(no, out var negative))
            {
                return false;
            }

            int hit = Label();
            int miss = Label();
            int invalid = Label();
            int bad = Label();
            EmitDetailRecordTest(
                3,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(producer, location);
            SaveOutgoingX(0, 0);
            owner.EmitTupleCheck(0, 2, bad);
            owner.EmitTuplePart(
                1,
                index,
                0,
                YRegisterTag
            );
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(convert, at);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(3, 0);
            owner.EmitSlotKills([0, 2, 3]);
            EmitBranchCall(test, at);
            EmitBooleanSelector(hit, miss, invalid);
            owner.EmitConstant(positive, 0);
            owner.EmitFrameReturn(4);
            Mark(miss);
            owner.EmitConstant(negative, 0);
            owner.EmitFrameReturn(4);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));
            EmitBinaryDetailBadMatch(bad, match, producer);

            return true;
        }

        private bool TryEmitCheckedRecordLookupTail(Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable root] || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Variable inner, Value: Expr.RecordAccess { Value: Expr.Variable a } outer },
                        Expr.Match { Pattern: Pattern.Variable field, Value: Expr.RecordAccess { Value: Expr.Variable b } nested },
                        Expr.Match { Pattern: Pattern.Variable list, Value: Expr.Call prepare },
                        Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var prefix, Expr.Variable source] } lookup,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: var missing },
                        {
                            Guard: null, Patterns: [var shape],
                            Body: Expr.Call { Arguments: [var key, Expr.Variable item] } tail
                        }]
                    } choice]
                }
                || !DistinctBindings(
                    root,
                    inner,
                    field,
                    list,
                    new Pattern.Variable(item.Name)
                )
                || a.Name != root.Name || b.Name != inner.Name || source.Name != list.Name
                || !MatchesVariables(prepare.Arguments, field) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(tail, out var module)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var selector)
                || !AttributeLiteral.TryNormalizeConstant(missing, out var fallback)
                || !AttributeLiteral.TryNormalizeConstant(key, out var constant)
                || ReadEventRecord(shape) is not { Alias: null, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(item.Name, out int index))
            {
                return false;
            }

            int scalar = Label();
            int invalid = Label();
            int badInner = Label();
            int badOuter = Label();
            EmitDetailRecordTest(
                0,
                outer.Arity,
                Term.A(outer.Name),
                badOuter
            );
            owner.EmitTuplePart(0, outer.Index, 0);
            EmitDetailRecordTest(
                0,
                nested.Arity,
                Term.A(nested.Name),
                badInner
            );
            EmitFrameAllocation(1, 0);
            owner.EmitTuplePart(0, nested.Index, 0);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(selector, 0);
            at = EmitBranchCall(lookup, at);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, index, 1);
            owner.EmitConstant(constant, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                module,
                [],
                []
            ), at, 0);
            Mark(scalar);
            owner.EmitAtomTest(0, absent.Name, invalid);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn();
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));
            EmitProjectionFailure(badInner, nested, 0);
            EmitProjectionFailure(badOuter, outer, 0);

            return true;
        }

        private static Term? ReadClosedTuplePatternLiteral(Pattern pattern)
        {
            switch (pattern)
            {
                case Pattern.Literal literal:
                    return literal.Value;
                case BitPattern { Segments.Count: 0 }:
                    return new BitString([]);
                case Pattern.Tuple tuple:
                    {
                        var fields = new Term[tuple.Items.Count];
                        for (int index = 0; index < tuple.Items.Count; index++)
                        {
                            if (ReadClosedTuplePatternLiteral(tuple.Items[index]) is not { } field)
                            {
                                return null;
                            }

                            fields[index] = field;
                        }

                        return Term.Tuple(fields);
                    }
                default:
                    return null;
            }
        }
    }
}
