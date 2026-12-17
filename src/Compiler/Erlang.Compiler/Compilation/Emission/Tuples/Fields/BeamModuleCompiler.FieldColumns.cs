using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A list arm consumes the whole column. The other rows either
        // project a field or update one field. Only the record failure,
        // with unchanged input and identical location, can be shared.
        private bool TryEmitFieldColumn(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable record], Body: Expr.Call call } first, _, ..]
                || !DistinctBindings(list, record) || !IsUnaryEntryTest(first.Guard, AutoImportNames.IsList, list)
                || !TryResolveOrdinaryCallTarget(call, out var target))
            {
                return false;
            }

            bool update = call.Arguments.Count == 3;
            Expr.FunctionReference? reference = null;
            int entry = 0;
            if (update)
            {
                if (call.Arguments is not [Expr.FunctionReference fun, Expr.Variable data, Expr.Variable keys]
                    || data.Name != record.Name || keys.Name != list.Name
                    || fun.Arity != 2 || !entries.TryGetValue((fun.Name, fun.Arity), out entry))
                {
                    return false;
                }

                reference = fun;
            }
            else if (function.Clauses.Count < 3 || !MatchesVariables(call.Arguments, list, record))
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, int>(AtomDispatchOrder);
            (string Name, int Size, BeamSourceLocation At)? shared = null;
            foreach (var clause in function.Clauses.Skip(1))
            {
                string name;
                int width;
                int index;
                Atom key;
                BeamSourceLocation at;
                if (update && clause is
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                        }, Erlang.Pattern.Variable input],
                        Body: Expr.RecordUpdate { Value: Expr.Variable original, Fields: [{ Value: Expr.Variable value } item] } edit
                    }
                    && DistinctBindings(field, input) && field.Name == value.Name && original.Name == input.Name)
                {
                    name = edit.Name;
                    width = edit.Arity;
                    key = tag;
                    index = item.Index;
                    at = new(edit.FailureSourceFile ?? location.File, edit.FailureSourceLine);
                }
                else if (!update && clause is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom selector },
                        Erlang.Pattern.Variable argument], Body: Expr.RecordAccess { Value: Expr.Variable source } read
                }
                    && !IsWildcard(argument) && source.Name == argument.Name)
                {
                    name = read.Name;
                    width = read.Arity;
                    key = selector;
                    index = read.Index;
                    at = new(read.PreprocessorFile ?? location.File, read.SourceLine);
                }
                else
                {
                    return false;
                }

                if (index < 1 || index >= width || update && width >= RecordUpdateArityLimit
                    || shared is { } current && current != (name, width, at) || !rows.TryAdd(key, index))
                {
                    return false;
                }

                shared = (name, width, at);
            }

            var shape = shared!.Value;
            int scalar = Label();
            EmitProjectionTest(IsList, 0, scalar);
            if (reference is not null)
            {
                owner.EmitClosureAllocation(0, 2, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitDeclaredFunctionReference(reference, entry, 0);
            }

            EmitPreparedTail(call with { Module = target }, location);
            Mark(scalar);
            // One tag needs no selector register. Delay extracting the
            // replacement until the record check has succeeded.
            bool singleton = rows.Count == 1;
            if (singleton)
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    rows.First().Key,
                    2
                );
            }
            else if (update)
            {
                owner.EmitTupleCheck(0, 2, failure);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitTuplePart(0, 1, 3);
            }

            var branches = rows.Reverse().Select(pair => (pair.Key, pair.Value, Entry: singleton ? 0 : Label())).ToArray();
            int invalid = Label();
            if (!singleton)
            {
                EmitAtomMatrixSelection(update ? 2 : 0, failure, branches.Reverse().Select(row => (row.Key, row.Entry)));
            }

            foreach (var branch in branches)
            {
                if (!singleton)
                {
                    Mark(branch.Entry);
                }
                owner.EmitRecordTest(
                    invalid,
                    XRegisterTag,
                    1,
                    Term.A(shape.Name),
                    shape.Size
                );
                if (update)
                {
                    EmitOwnedRecordHeap(shape.Size + 1, singleton ? 2 : 4);
                    if (singleton)
                    {
                        owner.EmitTuplePart(0, 1, 0);
                    }

                    owner.Op(UpdateRecord, AtomTag, owner.Intern(ReuseRecordUpdateHint));
                    owner.Operand(BeamWire.UnsignedTag, shape.Size);
                    owner.EmitTypedRegister(1, TupleTypeBits);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, branch.Value + 1);
                    owner.Operand(XRegisterTag, singleton ? 0 : 3);
                }
                else
                {
                    owner.EmitTuplePart(1, branch.Value, 0);
                }

                owner.instructions.WriteByte(Return);
            }

            Mark(invalid);
            owner.EmitLine(shape.At);
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private bool TryEmitTaggedLiteralColumn(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1)
            {
                return false;
            }

            var plain = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            var tagged = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            Atom? tag = null;
            foreach (var clause in function.Clauses)
            {
                if (clause.Guard is not null || !TryFoldSourceConstant(clause.Body, out var value))
                {
                    return false;
                }

                if (clause.Patterns is [Erlang.Pattern.Literal { Value: Atom key }] && plain.TryAdd(key, value))
                {
                    continue;
                }

                if (clause.Patterns is not [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom name }, Erlang.Pattern.Literal { Value: Atom field }]
                    }]
                    || tag is not null && tag.Name != name.Name || !tagged.TryAdd(field, value))
                {
                    return false;
                }

                tag = name;
            }

            if (tag is null || plain.Count < 2)
            {
                return false;
            }

            if (tagged.Count == 1)
            {
                var pair = tagged.Single();
                if (!plain.Values.Any(value => TermOrder.Compare(value, pair.Value, exact: true) == 0))
                {
                    return false;
                }

                var targets = new Dictionary<Term, int>();
                foreach (var value in plain.Values.Reverse())
                {
                    if (!targets.ContainsKey(value))
                    {
                        targets.Add(value, Label());
                    }
                }

                owner.Op(ExactNotEqualTest, LabelTag, targets[pair.Value]);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(new TupleTerm([tag, pair.Key]));
                EmitAtomMatrixSelection(0, failure, plain.Select(item => (item.Key, targets[item.Value])));
                foreach (var (value, target) in targets)
                {
                    Mark(target);
                    owner.EmitLiteralReturn(value);
                }

                return true;
            }

            // Shared literal exits belong to the later selection. An early
            // tuple failure may retry the atom column only on non-tuples.
            var owned = new Dictionary<Term, int>();
            var exits = new List<(Term Value, int Target)>();
            foreach (var field in tagged.Values.Reverse())
            {
                if (!plain.Values.Any(value => TermOrder.Compare(value, field, exact: true) == 0))
                {
                    Reserve(field);
                }
            }

            int split = exits.Count;
            int next = Label();
            foreach (var value in plain.Values.Reverse())
            {
                Reserve(value);
            }

            EmitProjectionTest(IsTuple, 0, next);
            owner.Op(IsTaggedTuple, LabelTag, failure);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(0, 1, 1);
            EmitAtomMatrixSelection(1, failure, tagged.Select(pair => (pair.Key, owned[pair.Value])));
            Emit(exits.Take(split));
            Mark(next);
            EmitAtomMatrixSelection(0, failure, plain.Select(pair => (pair.Key, owned[pair.Value])));
            Emit(exits.Skip(split));

            return true;

            void Reserve(Term term)
            {
                if (!owned.ContainsKey(term))
                {
                    int target = Label();
                    owned.Add(term, target);
                    exits.Add((term, target));
                }
            }

            void Emit(IEnumerable<(Term Value, int Target)> rows)
            {
                foreach (var (value, target) in rows)
                {
                    Mark(target);
                    owner.EmitLiteralReturn(value);
                }
            }
        }

        private bool TryEmitHeadOrAtomColumn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1
                || function.Clauses is not [_, _, _, _, ..,
                {
                    Guard: null, Patterns: [var any],
                    Body: Expr.Call { Arguments: [Expr.Literal reason] } other
                }]
                || !IsWildcard(any) || !TryResolveOrdinaryCallTarget(other, out var module, allowControlTransfer: true))
            {
                return false;
            }

            var heads = new SortedDictionary<Atom, Expr.Call>(AtomDispatchOrder);
            var values = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] }
                    && TryFoldSourceConstant(row.Body is Expr.RecordConstruction record ? RecordExpressions.Create(record) : row.Body,
                        out var value) && values.TryAdd(key, value))
                {
                    continue;
                }

                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom name }], Tail: Erlang.Pattern.Variable tail
                        }], Body: Expr.Call call
                    }
                    || IsWildcard(tail) || !MatchesVariables(call.Arguments, tail) || !HasOrdinaryClosedTryTarget(call)
                    || !heads.TryAdd(name, call))
                {
                    return false;
                }
            }

            if (heads.Count < 2 || values.Count < 2)
            {
                return false;
            }

            var cons = heads.Reverse().Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            int atom = Label();
            var direct = values.Reverse().Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            int fallback = Label();
            owner.EmitNonemptyList(0, atom);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitAtomMatrixSelection(1, fallback, cons.Reverse().Select(pair => (pair.Key, pair.Entry)));
            foreach (var row in cons)
            {
                Mark(row.Entry);
                EmitPreparedTail(row.Value, location);
            }

            Mark(atom);
            EmitAtomMatrixSelection(0, fallback, direct.Reverse().Select(pair => (pair.Key, pair.Entry)));
            foreach (var row in direct)
            {
                Mark(row.Entry);
                owner.EmitLiteralReturn(row.Value);
            }

            Mark(fallback);
            owner.EmitConstant(reason.Value, 0);
            EmitPreparedTail(other with { Module = module }, location);

            return true;
        }
    }
}
