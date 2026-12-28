// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using N = Erlang.TarNames;

namespace Erlang;

// Retain the code identity separately from the archive. A copied closure is
// rebound to its actual Erlang environment in the destination heap.
internal sealed class TarFunctions
{
    private sealed record Recipe(RuntimeFunctionEntries Owner, LocalFunctionIdentity Identity, int Arity)
        : IRuntimeStoredFunctionRecipe
    {
        public FunctionTerm Rebind(IReadOnlyList<Term> environment)
        {
            var function = new FunctionTerm(
                Identity,
                Arity,
                environment,
                (execution, arguments) => new TarModule((ProcessContext)execution)
                    .FileOperation(arguments[0], arguments[1])
            );
            Owner.RegisterStoredSource(function, this);

            return function;
        }
    }

    private static readonly ConditionalWeakTable<ProcessRuntime, TarFunctions> Entries = new();
    private readonly Dictionary<string, Recipe> recipes = new(StringComparer.Ordinal);

    internal static TarFunctions Register(ProcessRuntime runtime) => Entries.GetValue(runtime, value => new TarFunctions(value));

    private TarFunctions(ProcessRuntime runtime)
    {
        var owner = runtime.Functions;
        var fingerprint = (BitString)runtime.Modules.ModuleInformation(N.Module, ModuleInformationKeys.Md5);
        int legacy = (int)(BinaryPrimitives.ReadUInt32BigEndian(fingerprint.ToArray())
            >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits));
        foreach (var (index, name, arity, count) in N.Functions)
        {
            var identity = new LocalFunctionIdentity(
                Term.A(N.Module),
                Term.A(name),
                index,
                legacy,
                fingerprint
            );
            var recipe = new Recipe(owner, identity, arity);
            owner.Register(
                identity,
                arity,
                count,
                recipe.Rebind
            );
            recipes.Add(name, recipe);
        }
    }

    internal FunctionTerm Bind(string name, params Term[] environment) => recipes[name].Rebind(environment);
}
