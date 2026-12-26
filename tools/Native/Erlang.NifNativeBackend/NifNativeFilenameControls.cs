using System.Text;

namespace Erlang.NifNativeBackend;

internal static class NifNativeFilenameControls
{
    internal static void Run()
    {
        string suffix = OperatingSystem.IsWindows()
            ? NifNativeDefaultLoaderNames.WindowsSuffix : NifNativeDefaultLoaderNames.UnixSuffix;

        string Expected(string stem) => Path.Combine(Environment.CurrentDirectory, stem + suffix);

        void Require(string actual, string expected) => NifNativeHarness.Require(actual == expected);

        Require(
            NifNativeFilename.Resolve(new BitString(Encoding.UTF8.GetBytes(NifNativeFilenameControlNames.Stem))),
            Expected(NifNativeFilenameControlNames.Stem)
        );
        Require(
            NifNativeFilename.Resolve(Term.List(Term.String(NifNativeFilenameControlNames.Stem), Nil.Value)),
            Expected(NifNativeFilenameControlNames.Stem)
        );
        void CheckNul(byte[] bytes, string prefix)
        {
            if (!OperatingSystem.IsWindows())
            {
                Require(NifNativeFilename.Resolve(new BitString(bytes)), Expected(prefix));
                return;
            }

            try
            {
                _ = NifNativeFilename.Resolve(new BitString(bytes));
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
            {
                return;
            }
            NifNativeHarness.Require(false);
        }

        byte[] nul = Encoding.UTF8.GetBytes(NifNativeFilenameControlNames.AsciiStem + "\0" + NifNativeFilenameControlNames.Ignored);
        CheckNul(nul, NifNativeFilenameControlNames.AsciiStem);
        CheckNul([0], string.Empty);
        Require(
            NifNativeFilename.Resolve(Term.String(NifNativeFilenameControlNames.AsciiStem + suffix)),
            Expected(NifNativeFilenameControlNames.AsciiStem + suffix)
        );
        byte[] latin1 = Encoding.Latin1.GetBytes(NifNativeFilenameControlNames.Stem);
        if (OperatingSystem.IsWindows())
        {
            Require(NifNativeFilename.Resolve(new BitString(latin1)), Expected(NifNativeFilenameControlNames.Stem));
            byte[] nativePrefix = latin1.Concat(new byte[] { 0, byte.MaxValue }).ToArray();
            CheckNul(nativePrefix, NifNativeFilenameControlNames.Stem);
        }
        else
        {
            var path = NifNativeFilename.ResolveNative(new BitString(latin1));
            byte[] expected = latin1.Concat(Encoding.UTF8.GetBytes(suffix)).Append((byte)0).ToArray();
            NifNativeHarness.Require(path.UnixNullTerminated().SequenceEqual(expected));
        }
        NifNativeUnixPathControls.Run();
    }
}
