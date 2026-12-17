using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReportSource(
            Erlang.Pattern.Variable Input,
            Erlang.Pattern.Variable Key,
            Erlang.Pattern.Variable Stamp,
            Expr.RecordAccess Data,
            Atom Reply,
            Erlang.Pattern.Variable[] Scope
        );

        private sealed record ReportCall(
            Expr.Call Call,
            Term Parameter,
            Expr Code,
            Expr Size
        );

        private ReportCall? ReadReportCall(ReportSource source, Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Variable record, Expr.Literal option,
                    Expr.Variable key, Expr.Variable stamp, var code, var size]
                } call
                || record.Name != source.Input.Name || key.Name != source.Key.Name || stamp.Name != source.Stamp.Name
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            return new(
                call,
                option.Value,
                code,
                size
            );
        }

        private sealed record ConditionalReport(
            ReportCall Action,
            Term Size,
            Term Limit,
            Expr.Call Notify
        );

        private ConditionalReport? ReadConditionalReport(ReportSource source, Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable code, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable reason]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [var report, Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable compared,
                                    Right: Expr.Literal bound
                                }, Body: Expr.Call notify
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal }]
                        }, var reply]
                    }
                }
                || !DistinctBindings([.. source.Scope, code, reason]) || !IndependentVariables([ignored], [.. source.Scope, code, reason])
                || ReadReportCall(source, report) is not { Code: Expr.Variable left, Size: Expr.Literal size } action
                || left.Name != code.Name || compared.Name != code.Name
                || !MatchesVariables(
                    notify.Arguments,
                    source.Input,
                    source.Stamp,
                    reason
                ) || !TryResolveOrdinaryCallTarget(notify, out _)
                || !IsRecordReply(reply, source.Reply, source.Data))
            {
                return null;
            }

            return new(
                action,
                size.Value,
                bound.Value,
                notify
            );
        }

        private sealed record ReportAlternatives(
            Atom PlainTag,
            ReportCall Plain,
            Atom HeaderTag,
            Expr.Call Measure,
            Expr.Call Lookup,
            Term Property,
            Term Default,
            ReportCall Header,
            Expr.Call Count,
            ReportCall Body,
            Atom Missing,
            ReportCall Absent,
            Term Code,
            Term Size
        );

        private ReportAlternatives? ReadReportAlternatives(ReportSource source, Expr.Case choice)
        {
            if (choice.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom plain },
                        Erlang.Pattern.Variable code, Erlang.Pattern.Variable size]
                    }], Body: Expr.Sequence { Items: [var direct, var a] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom header },
                        Erlang.Pattern.Variable head, Erlang.Pattern.Variable ignored]
                    }], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable length, Value: Expr.Call measure },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable status, Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Literal key, Expr.Variable selected, Expr.Literal initial]
                            } lookup
                        }, var prepared, var b]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable outcome, Erlang.Pattern.Variable body] }],
                    Body: Expr.Sequence { Items: [var raw, var c] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Sequence { Items: [var empty, var d] } }]
                || plain.Equals(header) || !DistinctBindings([.. source.Scope, code, size])
                || !DistinctBindings([.. source.Scope, head, length, status])
                || !IndependentVariables([ignored], [.. source.Scope, head, length, status])
                || !DistinctBindings([.. source.Scope, outcome, body])
                || ReadReportCall(source, direct) is not { Code: Expr.Variable first, Size: Expr.Variable second } one
                || code.Name != first.Name || size.Name != second.Name || !MatchesVariables(measure.Arguments, head)
                || selected.Name != head.Name || !TryResolveOrdinaryCallTarget(measure, out _) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || ReadReportCall(source, prepared) is not { Code: Expr.Variable checkedCode, Size: Expr.Variable checkedLength } two
                || status.Name != checkedCode.Name || checkedLength.Name != length.Name
                || ReadReportCall(source, raw) is not { Code: Expr.Variable value, Size: Expr.Call count } three
                || outcome.Name != value.Name || !IsUnaryBif(count, AutoImportNames.IolistSize, body) || !TryResolveOrdinaryCallTarget(count, out _)
                || ReadReportCall(source, empty) is not { Code: Expr.Literal fallback, Size: Expr.Literal bytes } four
                || new[] { a, b, c, d }.Any(item => !IsRecordReply(item, source.Reply, source.Data)))
            {
                return null;
            }

            return new(
                plain,
                one,
                header,
                measure,
                lookup,
                key.Value,
                initial.Value,
                two,
                count,
                three,
                missing,
                four,
                fallback.Value,
                bytes.Value
            );
        }

        private bool TryEmitReportAlternatives(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable record],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable user, Value: Expr.Call { Arguments: [Expr.RecordAccess data] } identify },
                        Expr.Match { Pattern: Erlang.Pattern.Variable stamp, Value: Expr.Call { Arguments.Count: 0 } clock },
                        Expr.Call { Arguments: [Expr.Variable subject, Expr.Variable time, Expr.RecordAccess field] } prepare,
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Literal key, Expr.RecordAccess read] } first, Clauses: [
                            { Body: Expr.Sequence { Items: [.., Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _] }] } } action,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Case
                                {
                                    Value: Expr.Call
                                    { Arguments: [Expr.Literal alternate, Expr.RecordAccess next] } second
                                } nested
                            }]
                        } decision]
                    }
                }]
                || !DistinctBindings(record, user, stamp) || !ReadsField(data, record) || !SameField(data, field) || !SameField(data, read)
                || !SameField(data, next) || subject.Name != record.Name || time.Name != stamp.Name
                || new[] { identify, clock, prepare, first, second }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var source = new ReportSource(
                record,
                user,
                stamp,
                data,
                tag,
                [record, user, stamp]
            );
            if (ReadConditionalReport(source, action) is not { } checkedReport
                || ReadReportAlternatives(source, nested) is not { } branches)
            {
                return false;
            }

            int pass = Label();
            int retry = Label();
            int tagged = Label();
            int header = Label();
            int direct = Label();
            int pair = Label();
            int single = Label();
            int reject = Label();
            int miss = Label();
            int badRecord = Label();
            owner.EmitRecordTest(
                badRecord,
                XRegisterTag,
                0,
                Term.A(data.Name),
                data.Arity
            );
            EmitBranchFrame(1, 4);
            owner.EmitTuplePart(0, data.Index, 0);
            var initial = EmitBranchCall(identify, location);
            SaveOutgoingX(0, 3);
            var previous = EmitBranchCall(clock, initial);
            owner.EmitTuplePart(
                4,
                data.Index,
                2,
                YRegisterTag
            );
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(4, 0);
            previous = EmitBranchCall(prepare, previous);
            owner.EmitTuplePart(
                4,
                data.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(first, previous);
            owner.Op(IsTuple, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 2, 0);
            ReloadOutgoingY(1, 4);
            Arguments(2);
            owner.EmitConstant(checkedReport.Action.Parameter, 1);
            owner.EmitConstant(checkedReport.Size, 5);
            owner.EmitSlotKills([3]);
            ReloadOutgoingY(4, 0);
            previous = EmitBranchCall(checkedReport.Action.Call, at);
            owner.Op(IsGreaterOrEqual, LabelTag, pass);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(checkedReport.Limit);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitSlotKills([0, 1, 2]);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(checkedReport.Notify, previous);
            Mark(pass);
            Result(5);
            Mark(retry);
            owner.EmitAtomTest(0, absent.Name, miss);
            owner.EmitTuplePart(
                4,
                data.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(alternate.Value, 0);
            at = EmitBranchCall(second, at);
            SaveOutgoingX(0, 1);
            owner.Op(IsTuple, LabelTag, single);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(LabelTag, reject);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, pair);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, tagged);
            Mark(tagged);
            owner.EmitTuplePart(0, 0, 0);
            EmitSavedTuplePart(
                1,
                1,
                YRegisterTag,
                0
            );
            EmitTwoWaySelection(
                0,
                reject,
                branches.PlainTag,
                direct,
                branches.HeaderTag,
                header
            );
            Mark(header);
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(0, 0);
            previous = EmitBranchCall(branches.Measure, at);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(branches.Default, 2);
            EmitRangeTrim(1, 4);
            owner.EmitConstant(branches.Property, 0);
            previous = EmitBranchCall(branches.Lookup, previous);
            Arguments(1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.EmitConstant(branches.Header.Parameter, 1);
            ReloadOutgoingY(0, 5);
            Finish(branches.Header, 4, previous);
            Mark(direct);
            owner.EmitTuplePart(
                1,
                2,
                5,
                YRegisterTag
            );
            Arguments(2);
            owner.EmitConstant(branches.Plain.Parameter, 1);
            ReloadOutgoingY(0, 4);
            Finish(branches.Plain, 5, at);
            Mark(pair);
            owner.EmitTuplePart(0, 1, 0);
            previous = EmitBranchCall(branches.Count, at);
            owner.EmitTuplePart(
                1,
                0,
                4,
                YRegisterTag
            );
            Arguments(2);
            owner.EmitConstant(branches.Body.Parameter, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                5
            );
            Finish(branches.Body, 5, previous);
            Mark(single);
            owner.EmitAtomTest(0, branches.Missing.Name, reject);
            Arguments(2);
            owner.EmitConstant(branches.Code, 4);
            owner.EmitConstant(branches.Absent.Parameter, 1);
            owner.EmitConstant(branches.Size, 5);
            Finish(branches.Absent, 5, at);
            Mark(reject);
            if (CaseSourceLocation(nested) is { } rejectedAt)
            {
                owner.EmitLine(rejectedAt);
            }
            owner.Op(CaseEnd, YRegisterTag, 1);
            Mark(miss);
            EmitCaseEnd(CaseSourceLocation(decision));
            Mark(badRecord);
            if (data.SourceLine != 0)
            {
                owner.EmitLine(new(data.PreprocessorFile ?? location.File, data.SourceLine));
            }
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;

            void Arguments(int slot)
            {
                ReloadOutgoingY(slot, 3);
                ReloadOutgoingY(slot + 1, 2);
            }

            void Finish(ReportCall plan, int size, BeamSourceLocation current)
            {
                EmitRangeTrim(size - 1, 1);
                ReloadOutgoingY(0, 0);
                EmitBranchCall(plan.Call, current);
                Result(1);
            }

            void Result(int size)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTuplePart(
                    size - 1,
                    data.Index,
                    0,
                    YRegisterTag
                );
                EmitLookupTag(tag, 0);
                owner.EmitFrameReturn(size);
            }
        }
    }
}
