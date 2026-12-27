// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using static Erlang.CompressedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;
using Z = Erlang.ZlibNames;

namespace Erlang;

internal sealed partial class RawFileIoCompressed
{
    // Preserve the source closure's environment when sys:get_state/1 sends
    // state to another process. Codec resources remain owned by this worker.
    private sealed record CallbackRecipe(RuntimeFunctionEntries Owner, LocalFunctionIdentity Identity, int Arity)
        : IRuntimeStoredFunctionRecipe
    {
        public FunctionTerm Rebind(IReadOnlyList<Term> environment)
        {
            var callback = new FunctionTerm(
                Identity,
                Arity,
                environment,
                (execution, args) => new RawFileIoCompressed((ProcessContext)execution, Identity.Module.Name)
                    .Callback(Identity.Name!.Name, environment, args)
            );
            Owner.RegisterStoredSource(callback, this);

            return callback;
        }
    }

    private FunctionTerm Function(
        string name,
        int index,
        int arity,
        params Term[] environment
    )
    {
        var owner = context.Runtime.Functions;
        var md5 = (BitString)context.Runtime.Modules.ModuleInformation(module, ModuleInformationKeys.Md5);
        int legacy = (int)(BinaryPrimitives.ReadUInt32BigEndian(md5.ToArray())
            >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits));
        var identity = new LocalFunctionIdentity(
            Term.A(module),
            Term.A(name),
            index,
            legacy,
            md5
        );
        identity = owner.Register(
            identity,
            arity,
            environment.Length,
            captures => new CallbackRecipe(owner, identity, arity).Rebind(captures)
        );

        return new CallbackRecipe(owner, identity, arity).Rebind(environment);
    }

    private ValueTask<Term> Apply(Term function, params Term[] arguments)
        => function is FunctionTerm code ? code.Invoke(context, arguments)
            : throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function));

    private ValueTask<Term> Callback(string name, IReadOnlyList<Term> captures, IReadOnlyList<Term> args)
        => name switch
        {
            DeflateFun => Call(
                Z.Module,
                Z.Deflate,
                captures[0],
                args[0]
            ),
            FlushFun => Call(
                Z.Module,
                Z.Deflate,
                captures[0],
                Nil.Value,
                Term.A(Z.Finish)
            ),
            ChooseFun => ChooseState(args[0]),
            InflateFun => Call(
                Z.Module,
                Z.Inflate,
                captures[0],
                args[0]
            ),
            ResetFun => Call(Z.Module, Z.InflateReset, captures[0]),
            _ => throw new ErlangException(ErlangErrorReasons.FunctionClause)
        };

    private async ValueTask<Term> ChooseState(Term handle)
    {
        var header = await Device(handle, F.Read, [Term.I(MagicLength)]);
        bool compressed = header is TupleTerm { Items: [Atom { Name: F.Ok }, BitString { IsBinary: true } data] }
            && data.ToArray() is [ZlibFormat.GzipStart, ZlibFormat.GzipSecond];
        var position = await Device(handle, F.Seek, [Term.I(0)]);
        if (position is not TupleTerm { Items: [Atom { Name: F.Ok }, Integer value] } || !value.Value.IsZero)
            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), position));

        return Term.A(compressed ? Active : Passthrough);
    }
}
