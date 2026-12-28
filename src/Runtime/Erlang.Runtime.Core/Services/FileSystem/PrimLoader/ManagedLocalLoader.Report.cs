// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using R = Erlang.LocalLoaderReportNames;
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    private async ValueTask<Term> CheckFile(string operation, Term target, Term value)
    {
        if (value is not TupleTerm { Items: [Atom { Name: F.Error }, var reason] }) return value;
        if (reason is not Atom code || code.Name is N.Missing or N.NotDirectory or N.Invalid) return Error;
        var registered = await Bif(N.ProcessInfo, context.Self, Term.A(N.Registered));
        var suffix = registered is TupleTerm { Items: [Atom { Name: N.Registered }, Atom name] }
            ? R.Process + name.Name + R.End : string.Empty;
        var item = target switch
        {
            Atom atom => Term.String(atom.Name),
            Cons => target,
            _ => Nil.Value
        };
        var report = Term.String(R.Function + operation + R.Separator + suffix);
        if (item is Cons) report = Append(Term.String(R.Target), Append(item, report));
        report = Append(Term.String(R.Prefix + code.Name), report);
        var label = Pair(Term.A(N.Module), Term.A(R.FileError));
        try
        {
            var message = new MapTerm(new Dictionary<Term, Term>
            {
                [Term.A(R.Label)] = label,
                [Term.A(R.Report)] = report
            });
            var legacy = new MapTerm(new Dictionary<Term, Term>
            {
                [Term.A(R.Tag)] = Term.A(R.ErrorReport),
                [Term.A(R.Type)] = Term.A(R.Standard)
            });
            var time = await InvokeModule(OsNativeNames.Module, OsNativeNames.SystemTime, Term.A(R.Microsecond));
            var metadata = new MapTerm(new Dictionary<Term, Term>
            {
                [Term.A(R.Pid)] = context.Self,
                [Term.A(R.Leader)] = context.GroupLeader,
                [Term.A(R.Time)] = time,
                [Term.A(R.Legacy)] = legacy
            });
            _ = await Bif(N.Send, Term.A(R.Logger), Term.Tuple(
                Term.A(R.Log),
                Error,
                message,
                metadata
            ));
        }
        catch (ErlangException)
        {
            _ = await Bif(N.Display, label);
            _ = await Bif(N.Display, report);
        }

        return Error;
    }
}
