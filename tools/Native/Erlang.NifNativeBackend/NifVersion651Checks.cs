using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Erlang.NifNativeBackend;

public static class NifVersion651Checks
{
    public static unsafe Task Run()
    {
        for (int minor = 0; minor <= NifNativeAbi.MinorVersion; minor++)
        {
            if (minor == NifNativeVersion.RejectedMapsMinor)
                continue;
            Check(minor, 0);
            Check(minor, NifNativeAbi.InitializerEntryOptions);
        }

        return Task.CompletedTask;
    }

    private static unsafe void Check(int minor, uint options)
    {
        int bytes = minor >= NifNativeVersion.MinimumErtsMinor ? NifNativeAbi.EntryBytes
            : minor >= NifNativeVersion.ResourceInitMinor ? NifVersionNames.PrefixWithResourceBytes
            : minor >= NifNativeVersion.FlagsMinor ? NifVersionNames.PrefixWithOptionsBytes
            : minor >= NifNativeVersion.VariantMinor ? NifVersionNames.PrefixWithVariantBytes
            : NifNativeVersion.PrefixBytes;
        int stride = minor >= NifNativeVersion.FlagsMinor ? NifNativeAbi.FunctionBytes : NifNativeVersion.LegacyFunctionBytes;
        nint pointer = 0, functions = 0, module = 0, variant = 0, first = 0, second = 0, minimum = 0;
        try
        {
            pointer = Marshal.AllocHGlobal(bytes);
            new Span<byte>((void*)pointer, bytes).Clear();
            functions = Marshal.AllocHGlobal(stride * NifVersionNames.FunctionCount);
            new Span<byte>((void*)functions, stride * NifVersionNames.FunctionCount).Clear();
            module = Marshal.StringToCoTaskMemUTF8(NifVersionNames.Module);
            variant = Marshal.StringToCoTaskMemUTF8(NifNativeNames.Variant);
            first = Marshal.StringToCoTaskMemUTF8(NifVersionNames.Identity);
            second = Marshal.StringToCoTaskMemUTF8(NifVersionNames.Second);
            minimum = Marshal.StringToCoTaskMemUTF8(NifVersionNames.MinimumErts);
            Marshal.StructureToPtr(
                new NifNativeAbiEntryPrefix
                {
                    Major = NifNativeAbi.MajorVersion,
                    Minor = minor,
                    Name = module,
                    FunctionCount = NifVersionNames.FunctionCount,
                    Functions = functions
                },
                pointer,
                false
            );
            if (minor >= NifNativeVersion.VariantMinor)
                Marshal.WriteIntPtr(pointer, NifNativeVersion.VariantOffset, variant);
            if (minor >= NifNativeVersion.FlagsMinor)
                Marshal.WriteInt32(pointer, NifNativeVersion.OptionsOffset, unchecked((int)options));
            if (minor >= NifNativeVersion.ResourceInitMinor)
                Marshal.WriteIntPtr(pointer, NifNativeVersion.ResourceInitOffset, (nint)NifNativeAbi.PointerBytes);
            if (minor >= NifNativeVersion.MinimumErtsMinor)
                Marshal.WriteIntPtr(pointer, NifNativeVersion.MinimumErtsOffset, minimum);
            for (int index = 0; index < NifVersionNames.FunctionCount; index++)
                Marshal.StructureToPtr(
                    new NifNativeAbiFunctionLegacy
                    {
                        Name = index == 0 ? first : second,
                        Arity = (uint)index,
                        Function = (nint)(index + 1)
                    },
                    functions + index * stride,
                    false
                );
            NifNativeAbiEntry entry = NifNativeEntryReader.Read(pointer, NifVersionNames.Module);
            NifNativeHarness.Require(entry.Minor == minor);
            NifNativeHarness.Require(entry.Options == (minor >= NifNativeVersion.FlagsMinor ? options : 0));
            NifNativeHarness.Require(entry.ResourceInitSize == (minor >= NifNativeVersion.ResourceInitMinor ? (nuint)NifNativeAbi.PointerBytes : 0));
            NifNativeHarness.Require(entry.MinimumErts == (minor >= NifNativeVersion.MinimumErtsMinor ? minimum : 0));
            var descriptor = new ModuleCodeDescriptor(
                [(NifVersionNames.Identity, 0), (NifVersionNames.Second, 1)],
                [],
                new BitString(new byte[MD5.HashSizeInBytes]),
                Nil.Value
            );
            NifNativeHarness.Require(NifNativeEntryFunctions.Read(entry, NifVersionNames.Module, descriptor).Count == NifVersionNames.FunctionCount);
        }
        finally
        {
            Marshal.FreeCoTaskMem(minimum);
            Marshal.FreeCoTaskMem(second);
            Marshal.FreeCoTaskMem(first);
            Marshal.FreeCoTaskMem(variant);
            Marshal.FreeCoTaskMem(module);
            Marshal.FreeHGlobal(functions);
            Marshal.FreeHGlobal(pointer);
        }
    }
}
