using Erlang.Tests;
if (args.Length > 0 && args[0] == "--gc-binary818-child")
{
    await Erlang.NifNativeBackend.GcBinary818Entry.Run(args[1..]);

    return 0;
}

if (args.Length == 5 && args[0] == AckOriginalReplayNames.Command)
{
    await AckOriginalReplay.Run(
        args[1],
        args[2],
        args[3],
        args[4]
    );

    return 0;
}

if (args.Length == 5 && args[0] == AckTraceReplayNames.Command)
{
    await AckTraceReplay.Run(
        args[1],
        args[2],
        args[3],
        args[4]
    );

    return 0;
}

if (args.Length != 1) throw new ArgumentException("One exact control required");
Func<Task> body = args[0] switch
{
    HostCopyNames.Mode => HostCopyChecks.Run,
    FunctionUniqueNames.Mode => FunctionUniqueChecks.Run,
    ControlRootNames.Mode => ControlRoot826Checks.Run,
    EmptyLiteralProofNames.Mode => LiteralCaptureChecks.AllocationChildren,
    ImmediateLeafNames.Mode => ImmediateLeafChecks.Run,
    RegisterCapacityNames.Mode => RegisterCapacityChecks.Run,
    BeamLocationNames.Mode => BeamLocationChecks.Run,
    "literal800" => ModuleLiteralChecks.Run,
    "lifetime801" => ModuleLiteral801Checks.PhysicalCustody,
    "empty803" => EmptyTuple803Checks.PhysicalHeaderAndLifetime,
    "binary805" => ModuleBinaryChecks.Run,
    "halt811" => IntrinsicHalt811Checks.ActualHaltRetiresIntrinsic,
    "otpLiteral815" => OtpLiteralChecks.Run,
    "tokenMutable550" => Erlang.NifNativeBackend.MutableSequenceToken550Checks.ActualMutableTokenAndEnclosingRoots,
    "tokenLiteral814" => SequenceLiteralChecks.ActualTokenLiteralCustody,
    "trace817" => Erlang.NifNativeBackend.ReadonlyTrace817Checks.RealCellsLateShareDiscardAndCollectorImport,
    "prefix817" => Erlang.NifNativeBackend.ReadonlyTracePrefix817Checks.ActualAliasProcessInfoAliasOrder,
    "priority817" => Erlang.NifNativeBackend.ReadonlyTracePriority817Checks.ActualPriorityPlacementAndTraceOrder,
    "onheap817" => Erlang.NifNativeBackend.ReadonlyTraceOnHeap817Checks.ActualOnHeapSourceGcAndSelectedShares,
    "preparedNative810" => PreparedLoaderChecks.Run,
    "preparedBuilder810" => PreparedEntry.Builder,
    "preparedAdmission810" => PreparedEntry.Admission,
    "sourceLiteral819" => SourceLiteralChecks.Run,
    "sourceParser820" => ParserConstantChecks.Run,
    "sourceDeep820" => ParserConstantChecks.DeepPreparation,
    "suspensionRoot821" => SuspensionRootLeaseChecks.ReserveCommitCancel,
    SuspensionAckProfileNames.Mode => SuspensionAckProfileChecks.RunAll,
    "resource524Guest" => NativeResourceLifetimeChecks.ViewAndGuestCollection,
    "resource524Image" => NativeResourceLifetimeChecks.PhysicalDestructorPinsImage,
    BinaryInfoControlNames.Mode => BinaryInfoChecks.Run,
    BinaryOwnerNames.Mode => BinaryOwnerChecks.Run,
    "sourceObserver820" => ParserConstantChecks.OriginalObserver,
    _ => throw new ArgumentException("Unknown control")
};
try
{
    await body();
    Console.WriteLine("PASS " + args[0]);

    return 0;
}
catch (Exception error)
{
    Console.WriteLine("FAIL " + args[0]);
    Console.WriteLine(error);
    if (error is Erlang.ErlangException failure) Console.WriteLine(failure.StackTraceTerm);

    return 1;
}
