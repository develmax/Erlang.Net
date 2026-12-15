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

        private bool TryEmitSingleValueColumns(FunctionDefinition function, int failure)
        {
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
            Bad(badNested, nested, 1);
            Bad(badInner, left, 0);
            Bad(badOuter, outer, 0);

            return true;

            void Bad(int label, Expr.RecordAccess access, int register)
            {
                Mark(label);
                if (access.SourceLine > 0)
                {
                    owner.EmitLine(new(access.PreprocessorFile ?? location.File, access.SourceLine));
                }

                owner.Op(BadRecord, XRegisterTag, register);
            }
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
