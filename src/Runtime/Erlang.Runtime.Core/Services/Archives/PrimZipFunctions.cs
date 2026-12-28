// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using N = Erlang.PrimZipNames;

namespace Erlang;

// Retain the code identity separately from the archive. A copied closure is
// rebound to its actual Erlang environment in the destination heap.
internal sealed class PrimZipFunctions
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
                (execution, arguments) => new ManagedPrimZip((ProcessContext)execution)
                    .Callback(Identity.Name!.Name, environment, arguments)
            );
            Owner.RegisterStoredSource(function, this);

            return function;
        }
    }

    private static readonly ConditionalWeakTable<ProcessRuntime, PrimZipFunctions> Entries = new();
    private readonly Dictionary<string, Recipe> recipes = new(StringComparer.Ordinal);

    internal static PrimZipFunctions Register(ProcessRuntime runtime) => Entries.GetValue(runtime, value => new PrimZipFunctions(value));

    private PrimZipFunctions(ProcessRuntime runtime)
    {
        var owner = runtime.Functions;
        var fingerprint = (BitString)runtime.Modules.ModuleInformation(N.Module, ModuleInformationKeys.Md5);
        int legacy = (int)(BinaryPrimitives.ReadUInt32BigEndian(fingerprint.ToArray())
            >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits));
        for (int index = 0; index < N.Functions.Length; index++)
        {
            var (name, arity, count) = N.Functions[index];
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
