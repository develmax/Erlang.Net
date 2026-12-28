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

        void CheckNul(byte[] bytes)
        {
            var path = new BitString(bytes);
            var error = Term.A(ErlangErrorReasons.BadArgument);
            var driver = ErlDriverName.Parse(Term.A(NifNativeFilenameControlNames.AsciiStem), CancellationToken.None);
            NifNativeHarness.Guest(() => NifNativeFilename.Resolve(path), error);
            NifNativeHarness.Guest(() => ErlDriverPath.Parse(path, driver, CancellationToken.None), error);
        }

        byte[] nul = Encoding.UTF8.GetBytes(NifNativeFilenameControlNames.AsciiStem + "\0" + NifNativeFilenameControlNames.Ignored);
        CheckNul(nul);
        CheckNul([0]);
        CheckNul([(byte)'a', 0]);
        Require(
            NifNativeFilename.Resolve(Term.String(NifNativeFilenameControlNames.AsciiStem + suffix)),
            Expected(NifNativeFilenameControlNames.AsciiStem + suffix)
        );
        byte[] latin1 = Encoding.Latin1.GetBytes(NifNativeFilenameControlNames.Stem);
        CheckNul([.. latin1, 0, byte.MaxValue]);
        if (OperatingSystem.IsWindows())
        {
            Require(NifNativeFilename.Resolve(new BitString(latin1)), Expected(NifNativeFilenameControlNames.Stem));
            var missing = new NifNativeLoadStageException(NifNativeDefaultLoaderNames.BadLibrary, new EntryPointNotFoundException());
            string message = Encoding.Latin1.GetString(DdllErrorWindows.SystemMessage(NifNativeFilenameControlNames.MissingWindowsProcedure));
            Require(missing.Format(latin1), NifNativeFilenameControlNames.MissingInitializer + message + "'");
        }
        else
        {
            var path = NifNativeFilename.ResolveNative(new BitString(latin1));
            byte[] expected = latin1.Concat(Encoding.UTF8.GetBytes(suffix)).Append((byte)0).ToArray();
            NifNativeHarness.Require(path.UnixNullTerminated().SequenceEqual(expected));
        }
        var stem = Encoding.ASCII.GetBytes(NifNativeFilenameControlNames.AsciiStem);
        Require(
            NifNativeLoadStageException.OpenFailure(stem, NifNativeFilenameControlNames.LoaderDetail),
            NifNativeFilenameControlNames.WithoutDuplicate
        );
        NifNativeUnixPathControls.Run();
    }
}
