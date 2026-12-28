// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService
{
    // The pending open runs in a separate Erlang process. Rebinding the three
    // captured terms gives the worker its own references, including binary data.
    private sealed record OpenRecipe(RuntimeFunctionEntries Owner, LocalFunctionIdentity Identity)
        : IRuntimeStoredFunctionRecipe
    {
        public FunctionTerm Rebind(IReadOnlyList<Term> environment)
        {
            var code = new FunctionTerm(
                Identity,
                0,
                environment,
                (execution, _) => new DiskLogService((ProcessContext)execution).RunOpen(environment)
            );
            Owner.RegisterStoredSource(code, this);

            return code;
        }
    }

    private FunctionTerm OpenWorker(Term pid, Term options)
    {
        var owner = context.Runtime.Functions;
        var id = (BitString)context.Runtime.Modules.ModuleInformation(N.Server, ModuleInformationKeys.Md5);
        int legacy = (int)(BinaryPrimitives.ReadUInt32BigEndian(id.ToArray())
            >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits));
        var identity = new LocalFunctionIdentity(
            A(N.Server),
            A(S.OpenWorker),
            S.WorkerIndex,
            legacy,
            id
        );
        Term[] environment = [pid, options, context.Self];
        identity = owner.Register(
            identity,
            0,
            environment.Length,
            captures => new OpenRecipe(owner, identity).Rebind(captures)
        );

        return new OpenRecipe(owner, identity).Rebind(environment);
    }

    private async ValueTask<Term> RunOpen(IReadOnlyList<Term> environment)
    {
        var result = await Call(
            N.Log,
            S.InternalOpen,
            environment[0],
            environment[1]
        );

        return await Runtime(K.Send, environment[2], T(A(S.PendingReply), environment[0], result));
    }
}
