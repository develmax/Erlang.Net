// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2013-2025. All Rights Reserved.
// Modified: lib/stdlib/src/maps.erl map/2, fold/3 and to_list/1 call sites from OTP-29.2.1 ported to C#.
namespace Erlang;

internal static class MapTransformSource
{
    private const string File = "maps.erl";
    private const string Helper = "map_1";
    private const string FoldHelper = "fold_1";
    private const int ToListArity = 1;
    private const int MapArity = 2;
    private const int FoldArity = 3;
    private const int FoldHelperArity = 4;
    private static readonly Term FoldIterator = Location(885);
    private static readonly Term FoldCallback = Location(894);
    private static readonly Term MapCall = Location(927);
    private static readonly Term IteratorCall = Location(930);
    private static readonly Term CallbackCall = Location(942);
    private static readonly Term BadArgument = Location(1300);
    private static readonly Term BadMap = Location(1303);
    private static readonly object Recursion = new();

    private static Term Location(int line) => Term.List(
        Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(File)),
        Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
    );

    private static MapTerm ErrorInfo() => new([
        new(Term.A(RuntimeExceptionNames.Module), Term.A(RuntimeExceptionNames.Formatter(MapModuleNames.Module)!))
    ]);

    // maps:to_list/1 converts an error from any next/1 step to a badmap
    // error with the original argument, including after valid entries.
    internal static Term ToList(ProcessContext context, Term source)
    {
        try
        {
            return MapOperations.ToList(source, context.Runtime);
        }
        catch (ErlangException error) when (error.Reason is TupleTerm { Items: [Atom { Name: ErlangErrorReasons.BadMap }, _] })
        {
            using var tail = context.EnterSourceTailCall(MapModuleNames.Module, MapModuleNames.ToList);
            using var frame = context.EnterGeneratedFunction(
                MapModuleNames.Module,
                MapModuleNames.ToList,
                ToListArity,
                BadMap,
                BadMap
            );
            throw error.WithCapturedStack(context.CaptureErrorStack(Term.List(source), ErrorInfo()));
        }
    }

    internal static ErlangException Error(
        ProcessContext context,
        Term function,
        Term source,
        bool badMap,
        Term? initial = null
    )
    {
        Term location = badMap ? BadMap : BadArgument;
        using var frame = context.EnterGeneratedFunction(
            MapModuleNames.Module,
            initial is null ? MapModuleNames.Map : MapModuleNames.Fold,
            initial is null ? MapArity : FoldArity,
            location,
            location
        );
        Term reason = badMap
            ? Term.Tuple(Term.A(ErlangErrorReasons.BadMap), source)
            : Term.A(ErlangErrorReasons.BadArgument);
        Term arguments = initial is null ? Term.List(function, source) : Term.List(function, initial, source);

        return new ErlangException(reason).WithCapturedStack(context.CaptureErrorStack(arguments, ErrorInfo()));
    }

    internal static async ValueTask<Term> Fold(
        ProcessContext context,
        FunctionTerm callback,
        Term source,
        TupleTerm pair,
        Term accumulator
    )
    {
        // The plain map entry tail-calls fold_1. An iterator keeps the
        // try continuation while only failures from next/1 are converted.
        using var iterator = source is MapTerm ? null : context.EnterGeneratedFunction(
            MapModuleNames.Module,
            MapModuleNames.Fold,
            FoldArity,
            FoldIterator,
            FoldIterator
        );
        using var current = context.EnterGeneratedFunction(
            MapModuleNames.Module,
            FoldHelper,
            FoldHelperArity,
            FoldCallback,
            FoldCallback
        );
        try
        {
            return await context.InvokeLibraryCallback(callback, [pair.Items[0], pair.Items[1], accumulator]);
        }
        catch (ErlangException error)
        {
            throw context.CaptureSourceFailure(error);
        }
    }

    internal static async ValueTask<Term> Invoke(
        ProcessContext context,
        FunctionTerm callback,
        Term source,
        TupleTerm pair,
        bool pending
    )
    {
        Term location = source is MapTerm ? MapCall : IteratorCall;
        using var caller = context.EnterGeneratedFunction(
            MapModuleNames.Module,
            MapModuleNames.Map,
            MapArity,
            location,
            location
        );
        // OTP coalesces repeated return addresses. The current callback and
        // the pending recursive call have distinct addresses on the same line.
        using var history = pending ? context.EnterGeneratedFunction(
            MapModuleNames.Module,
            Helper,
            3,
            CallbackCall,
            Recursion
        ) : null;
        using var current = context.EnterGeneratedFunction(
            MapModuleNames.Module,
            Helper,
            3,
            CallbackCall,
            CallbackCall
        );
        try
        {
            return await callback.Invoke(context, [pair.Items[0], pair.Items[1]]);
        }
        catch (ErlangException error)
        {
            throw context.CaptureSourceFailure(error);
        }
    }
}
