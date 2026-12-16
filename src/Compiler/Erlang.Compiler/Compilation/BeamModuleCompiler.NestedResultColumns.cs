using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A pair of calls consumes projections of a checked record. Only
        // fields needed on both sides of the call must be saved separately.
        private bool TryEmitNestedResultColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [{ Guard: null, Patterns: [var first, Erlang.Pattern.Variable state], Body: var expression }]
                || ReadActionShape(first) is not
                { Alias: { } input, Members: [{ Shape: Erlang.Pattern.Variable source } attribute] } item
                || !DistinctBindings(input, state, source))
            {
                return false;
            }

            var scope = expression as Expr.Try;
            if ((scope?.Body ?? expression) is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: var root, Value: var origin } checkedState,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable key,
                        Value: Expr.Call { Arguments: [var selector, Expr.Variable collection] } lookup
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable id,
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable resultTag, Erlang.Pattern.Variable changed] },
                                    Erlang.Pattern.Variable extra, Erlang.Pattern.Variable candidate, Erlang.Pattern.Variable details, Erlang.Pattern.Variable checksum]
                        },
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable argument, Expr.Variable options,
                                    Expr.Tuple
                            {
                                Items: [Expr.Variable found, Expr.Variable old, Expr.Variable more,
                                        Expr.Variable config, Expr.Variable mode]
                            }, Expr.Variable flag]
                        } invoke
                    } checkedResult,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable selected,
                        Value: Expr.Case
                        {
                            Value: Expr.Variable tested,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal sentinel], Body: Expr.Variable substitute },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Variable present }
                                ]
                        }
                    },
                        Expr.Match { Pattern: Erlang.Pattern.Variable computed, Value: var process },
                        Expr.Tuple { Items: [var leading, var middle, var last, ..] } result
                    ]
                }
                || !IsWildcard(ignored) || tested.Name != candidate.Name || present.Name != candidate.Name
                || argument.Name != input.Name || key.Name != found.Name
                || !TryFoldSourceConstant(selector, out var lookupKey)
                || !TryResolveOrdinaryCallTarget(lookup, out var lookupModule)
                || !TryResolveOrdinaryCallTarget(invoke, out var invokeModule)
                || ReadActionShape(root) is not
                { Alias: null, Members: [var a, var b, var c, var d, var e, var f] } product
                || ReadActionShape(a.Shape) is not
                { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable list } items] } table
                || ReadActionShape(b.Shape) is not
                { Alias: { } baseAlias, Members: [{ Shape: Erlang.Pattern.Variable setting } property] } basis
                || ReadActionShape(d.Shape) is not { Alias: { } dataAlias, Members: var fields } data
                || c.Shape is not Erlang.Pattern.Variable opts || e.Shape is not Erlang.Pattern.Variable prior
                || f.Shape is not Erlang.Pattern.Variable additions
                || fields.Length != (scope is null ? 4 : 3)
                || fields[0].Shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable truth, var unused] }
                || !IsWildcard(unused) || fields[^2].Shape is not Erlang.Pattern.Variable defaultValue
                || fields[^1].Shape is not Erlang.Pattern.Variable kind
                || list.Name != collection.Name || opts.Name != options.Name || prior.Name != old.Name
                || more.Name != additions.Name || defaultValue.Name != substitute.Name || kind.Name != mode.Name
                || flag.Name != truth.Name || config.Name != setting.Name)
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                input,
                state,
                source,
                key,
                id,
                resultTag,
                changed,
                extra,
                candidate,
                details,
                checksum,
                selected,
                computed,
                list,
                setting,
                baseAlias,
                dataAlias,
                opts,
                prior,
                additions,
                truth,
                defaultValue,
                kind
            ))
            {
                return false;
            }

            Expr.Call? acquire = null;
            Expr.Call? finish = null;
            Expr.Call? recover = null;
            Expr.Map? association = null;
            Expr.Case? condition = null;
            Term? mapKey = null;
            Term? mapValue = null;
            Atom? category = null;
            ActionShape? error = null;
            Term? after = null;
            Term? action = null;
            Term? command = null;
            Term? eventKind = null;
            Term? channel = null;
            Expr body;
            if (scope is null)
            {
                if (origin is not Expr.Variable initial || initial.Name != state.Name
                    || result.Items.Count != 3 || leading is not Expr.Variable value || value.Name != computed.Name
                    || middle is not Expr.Variable label || label.Name != resultTag.Name
                    || fields[1].Shape is not Erlang.Pattern.Variable control || !BindOnce(names, control)
                    || process is not Expr.Case
                    {
                        Value: Expr.Variable decision,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }], Body: Expr.Map
                            { Base: Expr.Variable original, Fields: [{ Exact: false } entry] } update
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }], Body: Expr.Variable retained }
                        ]
                    } branch
                    || yes.Name != ErlangBooleanAtoms.True || no.Name != ErlangBooleanAtoms.False
                    || decision.Name != control.Name || original.Name != details.Name || retained.Name != details.Name
                    || !TryFoldSourceConstant(entry.Key, out mapKey) || !TryFoldSourceConstant(entry.Value, out mapValue))
                {
                    return false;
                }

                condition = branch;
                association = update;
                body = last;
            }
            else
            {
                if (origin is not Expr.Call get || !MatchesVariables(get.Arguments, [state, input])
                    || !TryResolveOrdinaryCallTarget(get, out var entryModule)
                    || process is not Expr.Call { Arguments: [var replacement] } transform
                    || !TryResolveOrdinaryCallTarget(transform, out var finalModule)
                    || result.Items is not [var tag, var next, Expr.Variable completed, Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple
                        {
                            Items: [var outer, var inner,
                            Expr.Tuple { Items: [var notification, Expr.Variable label, Expr.Variable output] }]
                        }]
                    }]
                    || completed.Name != computed.Name || label.Name != resultTag.Name || output.Name != details.Name
                    || !TryFoldSourceConstant(tag, out after) || !TryFoldSourceConstant(next, out channel)
                    || !TryFoldSourceConstant(outer, out action) || !TryFoldSourceConstant(inner, out command)
                    || !TryFoldSourceConstant(notification, out eventKind)
                    || scope is not
                    {
                        Clauses.Count: 0, After: null, Catches:
                        [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom exception }, var payload, var trace] }],
                                Body: Expr.Call { Arguments: [Expr.Variable cause, var resume, Expr.Variable original] } handler
                            }]
                    }
                    || !IsEffectWildcard(trace) || ReadActionShape(payload) is not { Members.Length: 0, Alias: { } reason } failure
                    || !BindOnce(names, reason) || reason.Name != cause.Name || original.Name != state.Name
                    || !TryFoldSourceConstant(resume, out var returned) || !returned.Equals(channel)
                    || !TryResolveOrdinaryCallTarget(handler, out var target))
                {
                    return false;
                }

                acquire = get with
                {
                    Module = entryModule
                };
                finish = transform with
                {
                    Module = finalModule
                };
                recover = handler with
                {
                    Module = target
                };
                category = exception;
                error = failure;
                body = replacement;
            }

            if (body is not Expr.RecordUpdate { Fields.Count: 4 } updated || !product.Matches(updated, state)
                || updated.Fields.SingleOrDefault(update => update.Index == b.Index)?.Value is not Expr.RecordUpdate
                { Fields: [{ Value: Expr.Variable version } versionField] } replaceBasis
                || !basis.Matches(replaceBasis) || version.Name != id.Name
                || updated.Fields.SingleOrDefault(update => update.Index == d.Index)?.Value is not Expr.RecordUpdate
                { Fields.Count: 3 } replaceData || !data.Matches(replaceData)
                || updated.Fields.SingleOrDefault(update => update.Index == e.Index)?.Value is not Expr.Variable change
                || change.Name != changed.Name
                || updated.Fields.SingleOrDefault(update => update.Index == f.Index)?.Value is not Expr.Variable rest
                || rest.Name != extra.Name
                || replaceData.Fields.OrderBy(field => field.Index).ToArray() is not
                    [{ Value: Expr.Variable attributeValue } active,
                    { Value: Expr.Variable effective } option, { Value: Expr.Variable check } signature]
                || attributeValue.Name != source.Name || effective.Name != selected.Name || check.Name != checksum.Name
                || !HasOnlyLocalCalls(function, 2, HasInputShape))
            {
                return false;
            }

            int join = Label();
            int transformLabel = Label();
            int mapError = Label();
            int assembled = scope is null ? Label() : 0;
            int caseFailure = scope is null ? Label() : 0;
            int badPair = Label();
            int badState = Label();
            int storedInput = scope is null ? 5 : 6;
            int storedState = scope is null ? 4 : 5;
            int storedData = scope is null ? 3 : 2;
            int storedBase = scope is null ? 2 : 3;
            int storedTuple = scope is null ? 0 : 1;
            int storedDefault = scope is null ? 1 : 0;
            var at = location;
            if (acquire is null)
            {
                owner.EmitTuplePart(1, a.Index, 2);
                table.Check(this, 2, badState);
                owner.EmitTuplePart(1, b.Index, 3);
                basis.Check(this, 3, badState);
                owner.EmitTuplePart(1, d.Index, 4);
                data.Check(this, 4, badState);
                owner.EmitTuplePart(4, fields[0].Index, 5);
                owner.frameEntryTupleReads.Add((entries[(function.Name, function.Arity)], 4, fields[^2].Index, 6));
                owner.EmitTuplePart(4, fields[^2].Index, 6);
                owner.EmitTupleCheck(5, 2, badState);
                EmitFrameAllocation(7, 6);
                SaveOutgoingX(5, storedTuple);
                SaveOutgoingX(6, storedDefault);
                SaveOutgoingX(3, storedBase);
                SaveOutgoingX(4, storedData);
                SaveOutgoingX(1, storedState);
                SaveOutgoingX(0, storedInput);
                owner.EmitTuplePart(2, items.Index, 1);
            }
            else
            {
                EmitFrameAllocation(2, 8);
                EmitFrameInitialization(0, 5);
                SaveOutgoingX(1, storedState);
                SaveOutgoingX(0, storedInput);
                owner.Op(TryEnter, YRegisterTag, 7);
                owner.Operand(LabelTag, transformLabel);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                at = EmitBranchCall(acquire, at);
                SaveOutgoingX(0, 4);
                product.Check(this, 0, badState);
                owner.EmitTuplePart(0, a.Index, 0);
                table.Check(this, 0, badState);
                EmitStackProjection(4, b.Index, storedBase);
                owner.EmitRecordTest(
                    badState,
                    YRegisterTag,
                    storedBase,
                    basis.Tag,
                    basis.Width
                );
                EmitStackProjection(4, d.Index, storedData);
                owner.EmitRecordTest(
                    badState,
                    YRegisterTag,
                    storedData,
                    data.Tag,
                    data.Width
                );
                EmitStackProjection(storedData, fields[0].Index, storedTuple);
                EmitStackProjection(storedData, fields[^2].Index, storedDefault);
                owner.Op(IsTuple, LabelTag, badState);
                owner.Operand(YRegisterTag, storedTuple);
                owner.Op(TestArity, LabelTag, badState);
                owner.Operand(YRegisterTag, storedTuple);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, items.Index, 1);
            }

            owner.EmitConstant(lookupKey, 0);
            at = EmitBranchCall(lookup with
            {
                Module = lookupModule
            }, at);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(
                storedData,
                fields[^1].Index,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                storedBase,
                property.Index,
                2,
                YRegisterTag
            );
            owner.EmitTuplePart(
                4,
                e.Index,
                3,
                YRegisterTag
            );
            owner.EmitTuplePart(
                4,
                f.Index,
                4,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(
                2,
                (XRegisterTag, 0),
                (XRegisterTag, 3),
                (XRegisterTag, 4),
                (XRegisterTag, 2),
                (XRegisterTag, 1)
            );
            owner.EmitTuplePart(
                storedTuple,
                0,
                3,
                YRegisterTag
            );
            owner.EmitTuplePart(
                4,
                c.Index,
                1,
                YRegisterTag
            );
            owner.EmitSlotKills(scope is null ? [0] : [1, 4]);
            ReloadOutgoingY(storedInput, 0);
            at = EmitBranchCall(invoke with
            {
                Module = invokeModule
            }, at);
            owner.EmitTupleCheck(0, 6, badPair);
            owner.EmitTuplePart(0, 1, 1);
            if (scope is not null)
            {
                EmitRangeProjection(0, 4, 4);
            }

            owner.EmitTupleCheck(1, 2, badPair);
            owner.EmitTuplePart(0, 3, 2);
            if (scope is not null)
            {
                EmitRangeProjection(1, 0, 1);
            }

            owner.Op(ExactEqualTest, LabelTag, join);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(sentinel.Value);
            ReloadOutgoingY(storedDefault, 2);
            Mark(join);
            if (association is not null)
            {
                owner.EmitTuplePart(0, 4, 3);
                owner.EmitTuplePart(
                    storedData,
                    fields[1].Index,
                    4,
                    YRegisterTag
                );
                owner.EmitMembershipSelect(4, caseFailure, [(Term.A(ErlangBooleanAtoms.False), assembled), (Term.A(ErlangBooleanAtoms.True), transformLabel)]);
                Mark(transformLabel);
                EmitMapTest(3, mapError);
                owner.Op(PutMapAssoc, LabelTag, 0);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(mapKey!);
                owner.LiteralOperand(mapValue!);
                owner.Op(Jump, LabelTag, assembled);
                Mark(mapError);
                EmitIndexedBadMap(3, 6, new(association.FailureSourceFile ?? location.File, association.FailureSourceLine));
                Mark(assembled);
            }

            int temp = scope is null ? 4 : 3;
            EmitOwnedRecordHeap(basis.Width + data.Width + product.Width + 3 + (scope is null ? 4 : 0), temp);
            owner.EmitTuplePart(0, 0, temp);
            EmitStackRecordUpdateTo(
                basis.Width,
                storedBase,
                temp,
                true,
                (versionField.Index, XRegisterTag, temp, 0)
            );
            owner.EmitTuplePart(0, 5, temp + 1);
            owner.EmitTuplePart(
                storedInput,
                attribute.Index,
                temp + 2,
                YRegisterTag
            );
            EmitStackRecordUpdateTo(
                data.Width,
                storedData,
                2,
                false,
                (active.Index, XRegisterTag, temp + 2, 0),
                (option.Index, XRegisterTag, 2, 0),
                (signature.Index, XRegisterTag, temp + 1, 0)
            );
            int held = scope is null ? temp + 1 : 1;
            owner.EmitTuplePart(1, 1, held);
            owner.EmitTuplePart(0, 2, 0);
            EmitStackRecordUpdateTo(
                product.Width,
                storedState,
                0,
                false,
                (b.Index, XRegisterTag, temp, TupleTypeBits),
                (d.Index, XRegisterTag, 2, TupleTypeBits),
                (e.Index, XRegisterTag, held, 0),
                (f.Index, XRegisterTag, 0, 0)
            );
            if (finish is null)
            {
                owner.EmitTuplePart(1, 0, 1);
                owner.EmitTagMatchTuple(
                    0,
                    (XRegisterTag, 3),
                    (XRegisterTag, 1),
                    (XRegisterTag, 0)
                );
                owner.EmitFrameReturn(6);
                Mark(caseFailure);
                if (CaseSourceLocation(condition!) is { } line)
                {
                    owner.EmitLine(line);
                }

                owner.Op(CaseEnd, XRegisterTag, 4);
            }
            else
            {
                owner.EmitSlotKills([0, 2, 3, 6]);
                at = EmitBranchCall(finish, at);
                owner.Op(TryEnd, YRegisterTag, 7);
                EmitOwnedRecordHeap(15, 1);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(eventKind!);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(YRegisterTag, 4);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(action!);
                owner.LiteralOperand(command!);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(after!);
                owner.LiteralOperand(channel!);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(8);
                Mark(transformLabel);
                EmitCaughtClass(7, category!, mapError);
                error!.Check(this, 1, mapError);
                ReloadOutgoingY(5, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitConstant(channel!, 1);
                EmitPreparedFrameTail(new EntryCall(
                    recover!,
                    recover!.Module,
                    [],
                    []
                ), at, 8);
                EmitPropagatedCatch(mapError);
            }

            EmitTaggedCallMatchFailure(
                checkedResult,
                badPair,
                at,
                at,
                true
            );
            Mark(badState);
            owner.EmitLine(new(checkedState.PreprocessorFile ?? location.File, checkedState.SourceLine));
            owner.Op(BadMatch, scope is null ? XRegisterTag : YRegisterTag, scope is null ? 1 : 4);

            return true;

            bool HasInputShape(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments is not [Expr.Variable request, Expr.Variable payload])
                {
                    return false;
                }

                return caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                    && row.Patterns.Any(pattern => HasEntryAlias(pattern, request.Name, SameItem))
                    && (scope is not null
                        ? row.Patterns.Any(pattern => HasEntryAlias(pattern, payload.Name, SameProduct))
                        : row.Body is Expr.Try
                        {
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: var checkedInput, Value: Expr.Match { Pattern: Erlang.Pattern.Variable captured } },
                            Expr.Case branches]
                            }
                        }
                            && captured.Name == payload.Name && SameProduct(checkedInput)
                            && branches.Clauses.Any(arm => HasUnshadowedInvocation(arm, call))));
            }

            bool SameItem(Pattern pattern) => ReadActionShape(pattern) is { } shape
                && shape.Tag.Equals(item.Tag) && shape.Width == item.Width;

            bool SameProduct(Pattern pattern) => ReadActionShape(pattern) is { } shape
                && shape.Tag.Equals(product.Tag) && shape.Width == product.Width;
        }
    }
}
