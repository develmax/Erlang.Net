// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2025. All Rights Reserved.
// Modified: OTP-29.2.1 gen.erl translated to managed C#.
using static Erlang.GenNames;

namespace Erlang;

internal sealed partial class GenModule(ProcessContext context)
{
    private static readonly (string Function, int Arity)[] Exports =
    [
        (Start, 5), (Start, 6), (InitIt, 6), (InitIt, 7),
        (Call, 3), (Call, 4), (Reply, 2), (Stop, 1), (Stop, 3),
        (SendRequest, 3), (SendRequest, 5), (ReceiveOptimization, 3),
        (WaitResponse, 2), (WaitResponse, 3),
        (ReceiveResponse, 2), (ReceiveResponse, 3),
        (CheckResponse, 2), (CheckResponse, 3),
        (ReqidsNew, 0), (ReqidsSize, 1), (ReqidsAdd, 3), (ReqidsToList, 1),
        (Name, 1), (GetProcName, 1), (GetParent, 0), (UnregisterName, 1),
        (DebugOptions, 2), (HibernateAfter, 1), (FormatStatus, 4), (FormatStatusHeader, 2)
    ];

    internal static void RegisterModule(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity) in Exports)
            {
                target.Register(
                    GenLibraryNames.Module,
                    function,
                    arity,
                    (caller, arguments) => new GenModule(caller).Invoke(function, arguments.ToArray())
                );
            }
        }));

    private async ValueTask<Term> Invoke(string function, Term[] arguments)
    {
        using var tail = context.EnterSourceTailCall(GenLibraryNames.Module, function);

        return function switch
        {
            Start => await StartProcess(arguments),
            InitIt => await Initialize(arguments),
            Call => await CallProcess(arguments),
            Stop => await StopProcess(arguments),
            Reply => await SendReply(arguments),
            SendRequest => await Request(arguments),
            ReceiveOptimization => await ReceiveBoth(arguments),
            CheckResponse => await CheckMessage(arguments),
            ReceiveResponse or WaitResponse => await WaitForMessage(function, arguments),
            ReqidsNew => new MapTerm([]),
            ReqidsSize when arguments[0] is MapTerm ids => Term.I(ids.Entries.Count),
            ReqidsSize => throw BadArgument(ReqidsSize, 1, GenLines.InvalidSize),
            ReqidsAdd => await AddId(arguments),
            ReqidsToList when arguments[0] is MapTerm => await InvokeModule(Maps, ToList, arguments),
            ReqidsToList => throw BadArgument(ReqidsToList, 1, GenLines.InvalidToList),
            Name => ProcessName(arguments[0]),
            GetProcName => await RegisteredProcessName(arguments[0]),
            UnregisterName => await UnregisterProcess(arguments[0]),
            GetParent => await Parent(),
            HibernateAfter => await Option(HibernateAfter, arguments[0], A(Infinity)),
            DebugOptions => await DebugFlags(arguments[0], arguments[1]),
            FormatStatusHeader => await StatusHeader(arguments[0], arguments[1]),
            FormatStatus => await StatusMap(arguments),
            _ => throw new ErlangException(ErlangErrorReasons.UndefinedFunction)
        };
    }

    private ValueTask<Term> InvokeModule(string module, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            arguments
        );

    private ValueTask<Term> DynamicCall(Term module, string function, params Term[] arguments)
        => module is Atom atom
            ? InvokeModule(atom.Name, function, arguments)
            : Bif(
                Apply,
                module,
                A(function),
                Cons.From(arguments)
            );

    private ValueTask<Term> Bif(string function, params Term[] arguments)
        => InvokeModule(GenNames.Erlang, function, arguments);

    private static Atom A(string name) => Term.A(name);

    private static bool Is(Term value, string atom) => value is Atom name && name.Name == atom;

    private static bool IsTimeout(Term value) => Is(value, Infinity) || value is Integer { Value.Sign: >= 0 };
}
