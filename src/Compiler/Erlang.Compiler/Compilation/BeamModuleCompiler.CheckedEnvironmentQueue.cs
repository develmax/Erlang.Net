using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CommandInput(
            EventRecord Target,
            EventRecord Data,
            int Field,
            int? NestedField,
            int NestedWidth,
            Atom? NestedTag,
            Atom? Discriminator,
            string Selected
        );

        private CommandInput? ReadCommandInput(Clause row)
        {
            if (row.Patterns is not [var target, Erlang.Pattern.Tuple data]
                || ReadEventRecord(target) is not { Alias: not null } source || source.Fields.Count == 0)
                return null;

            if (ReadEventRecord(data) is { } plain && row.Guard is Expr.Call { Arguments: [Expr.Variable x] }
                && plain.Fields.TryGetValue(x.Name, out int index) && IsUnaryEntryTest(row.Guard, AutoImportNames.IsInteger, new Erlang.Pattern.Variable(x.Name)))
                return new(
                    source,
                    plain,
                    index,
                    null,
                    0,
                    null,
                    null,
                    x.Name
                );

            if (row.Guard is not null)
                return null;

            var fields = data.Items.ToArray();
            int nested = Array.FindIndex(fields, p => p is AliasPattern);
            if (nested <= 0 || fields[nested] is not AliasPattern alias || !TryReadPatternAlias(alias, out var whole, out var shape)
                || IsWildcard(whole) || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } detail)
                return null;

            int key = Enumerable.Range(1, detail.Items.Count - 1).FirstOrDefault(i => !IsWildcard(detail.Items[i]));
            fields[nested] = whole;
            if (key <= 0 || detail.Items[key] is not Erlang.Pattern.Literal { Value: Atom discriminator }
                || detail.Items.Where((_, i) => i > 0 && i != key).Any(p => !IsWildcard(p))
                || ReadEventRecord(new Erlang.Pattern.Tuple(fields)) is not { } outer)
                return null;

            return new(
                source,
                outer,
                nested,
                key,
                detail.Items.Count,
                tag,
                discriminator,
                whole.Name
            );
        }

        private bool TryEmitCheckedEnvironmentQueue(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [_, _, .., Expr.Case environment, var code] } command,
                        Expr.Call { Arguments: [var repeated] } receive]
                    }
                } row]
                || ReadCommandInput(row) is not { } input || !TryResolveOrdinaryCallTarget(command, out _)
                || !TryResolveOrdinaryCallTarget(receive, out _) || !TryFoldSourceConstant(code, out var id)
                || !TryFoldSourceConstant(repeated, out var again) || !id.Equals(again)
                || command.Arguments.Count >= FirstReservedXRegister)
                return false;

            var source = input.Target;
            var data = input.Data;
            var names = source.Fields.Keys.Concat(data.Fields.Keys).Append(source.Alias!.Name).ToArray();
            if (names.Contains(VariableScopeNames.Wildcard) || names.Distinct(StringComparer.Ordinal).Count() != names.Length
                || !UsesFreshWxEnvironment(environment, names)
                || environment.Clauses[^1].Body is not Expr.Call { DynamicRemote: false, Arguments: [var reason] } error
                || environment.Value is not Expr.Call { DynamicRemote: false } || !TryFoldSourceConstant(reason, out var exception))
                return false;

            int env = command.Arguments.Count - 2;
            var outgoing = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < env; i++)
            {
                if (command.Arguments[i] is not Expr.Variable value || !names.Contains(value.Name) || !outgoing.TryAdd(value.Name, i))
                    return false;
            }

            if (!outgoing.ContainsKey(source.Alias!.Name) || !data.Fields.Keys.All(outgoing.ContainsKey) || data.Fields.Count < 2)
                return false;

            // Keep the checked field across the environment read. Defer the
            // remaining record projections, reusing the tuple for the last
            // field. A field prefers its outgoing register unless still live.
            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [source.Alias!.Name] = 0, [input.Selected] = 2 };
            var pending = data.Fields.Where(f => f.Key != input.Selected).OrderBy(f => f.Value).ToArray();
            var targetFields = source.Fields.Where(f => outgoing.ContainsKey(f.Key)).OrderBy(f => f.Value).ToArray();
            var free = new SortedSet<int>(Enumerable.Range(3, env - 3));
            foreach (var field in targetFields)
            {
                int register = outgoing[field.Key];
                if (!free.Remove(register))
                    return false;

                registers.Add(field.Key, register);
            }

            for (int i = 0; i < pending.Length; i++)
            {
                if (i == pending.Length - 1)
                    free.Add(1);

                var field = pending[i];
                int preferred = outgoing[field.Key];
                if (free.Count == 0)
                    return false;

                int chosen = free.Contains(preferred) ? preferred : free.Min;
                registers.Add(field.Key, chosen);
                free.Remove(chosen);
            }

            int bad = Label();
            EmitDetailRecordTest(
                0,
                source.Count,
                source.Tag,
                failure
            );
            EmitDetailRecordTest(
                1,
                data.Count,
                data.Tag,
                failure
            );
            owner.EmitTuplePart(1, input.Field, 2);
            if (input.NestedField is { } discriminator)
            {
                EmitDetailRecordTest(
                    2,
                    input.NestedWidth,
                    input.NestedTag!,
                    failure
                );
                owner.EmitTuplePart(2, discriminator, 3);
                owner.EmitAtomTest(3, input.Discriminator!.Name, failure);
            }
            else
                EmitProjectionTest(IsInteger, 2, failure);

            EmitWxEnvironmentCheck(3, bad);
            EmitFrameAllocation(4, 0);
            owner.EmitTuplePart(3, 1, env);
            foreach (var field in pending)
                owner.EmitTuplePart(1, field.Value, registers[field.Key]);

            foreach (var field in targetFields)
                owner.EmitTuplePart(0, field.Value, registers[field.Key]);

            var moves = outgoing.Where(p => p.Value != registers[p.Key]).Select(p => (p.Value, registers[p.Key])).ToList();
            owner.EmitOrderedTailMoves(moves, [(env + 1, id)]);
            var at = EmitBranchCall(command, location);
            owner.EmitConstant(again, 0);
            EmitBranchTail(receive, 0, at);
            Mark(bad);
            owner.EmitConstant(exception, 0);
            EmitPreparedTail(error, location);

            return true;
        }
    }
}
