using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Erlang;

internal static unsafe class WindowsAdapterChecks
{
    private static int count;
    private static nuint[]? expectedValues;
    private static bool valuesMatched;
    private static nuint formattedTerm;
    private static long formattedDepth;

    internal static void VerifyRuntimeBinding()
    {
        nint native = NifWindowsVariadic.SetOption;
        if (native == 0)
            throw new InvalidOperationException(NifPlatformValidationDiagnostics.MissingAdapter);
        nint* slots = stackalloc nint[NifNativeWindowsCallbackLayout.FunctionCount + NifNativeWindowsCallbackLayout.TailPointers];
        NifNativeOptionalRegistration.InstallWindows(slots);
        if (slots[NifNativeOptionalNames.SetOptionSlot] != native
            || ((delegate* unmanaged[Cdecl]<nint, int, int>)native)(0, 1) != NifNativeOptionalNames.InvalidArgument)
            throw new InvalidOperationException(NifPlatformValidationDiagnostics.MissingSlot);
    }

    internal static void Run(string path, string? probePath = null)
    {
        nint library = NativeLibrary.Load(path);
        try
        {
            var register = (delegate* unmanaged[Cdecl]<NifWindowsVariadicTable*, int>)NativeLibrary.GetExport(library, NifWindowsVariadicNames.Register);
            var table = new NifWindowsVariadicTable
            {
                Version = NifWindowsVariadicNames.Version,
                Size = (uint)sizeof(NifWindowsVariadicTable),
                MaximumTuple = 32,
                MaximumList = 32,
                Tuple = &Collect,
                List = &Collect,
                SystemLimit = &Limit,
                FormatTerm791 = &Format
            };
            if (register(&table) != 0 || register(&table) != 0)
                throw new InvalidOperationException(NifPlatformValidationDiagnostics.RegistrationFailed);
            var setOption = (delegate* unmanaged[Cdecl]<nint, int, int>)NativeLibrary.GetExport(library, NifWindowsVariadicNames.SetOption);
            if (setOption(0, 1) != NifNativeOptionalNames.InvalidArgument)
                throw new InvalidOperationException(NifPlatformValidationDiagnostics.UnexpectedOption);
            // Empty variadic calls contain only named arguments on both Windows ABIs.
            var tuple = (delegate* unmanaged[Cdecl]<nint, uint, nuint>)NativeLibrary.GetExport(library, NifWindowsVariadicNames.Tuple);
            if (tuple(0, 0) != 0 || count != 0 || tuple(0, 33) != nuint.MaxValue)
                throw new InvalidOperationException(NifPlatformValidationDiagnostics.TupleFailed);
            if (probePath is not null)
                VerifyVariadicValues(library, probePath);

            table.MaximumTuple = 1;
            if (register(&table) == 0)
                throw new InvalidOperationException(NifPlatformValidationDiagnostics.CallbackReplaced);
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }

    private static void VerifyVariadicValues(nint library, string probePath)
    {
        nint probe = NativeLibrary.Load(probePath);
        try
        {
            var invoke = (delegate* unmanaged[Cdecl]<nint, nint, uint, nuint*, nuint>)NativeLibrary.GetExport(probe, "nif_windows_variadic_probe");
            foreach (int length in new[] { 17, 9 })
            {
                expectedValues = Enumerable.Range(0, length).Select(index => nuint.MaxValue - (nuint)index).ToArray();
                valuesMatched = false;
                nint function = NativeLibrary.GetExport(library, length == 17 ? NifWindowsVariadicNames.Tuple : NifWindowsVariadicNames.List);
                fixed (nuint* values = expectedValues)
                    if (invoke(
                        function,
                        0,
                        (uint)length,
                        values
                    ) != (nuint)length || !valuesMatched)
                        throw new InvalidOperationException(NifPlatformValidationDiagnostics.VariadicProbe);
            }
            expectedValues = null;
            var format = (delegate* unmanaged[Cdecl]<nint, nuint, int>)NativeLibrary.GetExport(probe, "nif_windows_format_probe");
            nint printer = NativeLibrary.GetExport(library, NifWindowsVariadicNames.Snprintf791);
            if (format(printer, nuint.MaxValue) != 0 || formattedTerm != nuint.MaxValue || formattedDepth != 7)
                throw new InvalidOperationException(NifPlatformValidationDiagnostics.VariadicProbe);
        }
        finally
        {
            expectedValues = null;
            NativeLibrary.Free(probe);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint Collect(nint environment, nuint* values, uint length)
    {
        count = (int)length;
        if (expectedValues is not null)
        {
            valuesMatched = length == expectedValues.Length && values != null;
            if (valuesMatched)
                for (int index = 0; index < expectedValues.Length; index++)
                    valuesMatched &= values[index] == expectedValues[index];
        }

        return length;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint Limit(nint environment) => nuint.MaxValue;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Format(
        nuint term,
        long depth,
        nint writer,
        nint state
    )
    {
        formattedTerm = term;
        formattedDepth = depth;

        return 0;
    }
}
