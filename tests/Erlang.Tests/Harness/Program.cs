extern alias NifNativeBackend;



using System.Diagnostics;

using System.Numerics;

using System.Text.Json;

using Erlang;

using Erlang.Compiler;

using Erlang.Otp;

if (args.Length > 0 && args[0] == Erlang.Tests.ResourceBootValidationNames.ChildSwitch)
    return await Erlang.Tests.ResourceBootChildMain.Run(args);

if (args.Length > 0 && args[0] == Erlang.Tests.ManagedContractBatchNames.ChildSwitch)
    return await Erlang.Tests.ManagedContractBatchChildMain.Run(args);





if (args is [Erlang.Tests.OriginalCountersNames.ChildSwitch, var countersRepository610,

    var countersAdmission610, var countersAdmissionSha610, var countersMetadata610, var countersMetadataSha610,

    var countersOwned610, var countersOutput610])

{

    try

    {

        await Erlang.Tests.OriginalReferenceReplay.RunCounters610(

            countersRepository610,

            countersAdmission610,

            countersAdmissionSha610,

            countersMetadata610,

            countersMetadataSha610,

            bool.Parse(countersOwned610),

            countersOutput610

        );



        return 0;

    }

    catch (Exception error)

    {

        Console.Error.WriteLine(error);



        return 1;

    }

}





if (args is [Erlang.Tests.AtomicsInternalSendNames.ChildSwitch, var send593Repository,

    var send593Admission, var send593AdmissionSha, var send593Metadata, var send593MetadataSha,

    var send593Beam])

{

    await Erlang.Tests.AtomicsInternalSendChecks.Run(

        send593Repository,

        send593Admission,

        send593AdmissionSha,

        send593Metadata,

        send593MetadataSha,

        bool.Parse(send593Beam)

    );



    return 0;

}



if (args is [Erlang.Tests.OriginalAtomicsIdentityNames.ChildSwitch, var ownRefRepository, var ownRefAdmission,

    var ownRefAdmissionSha, var ownRefMetadata, var ownRefMetadataSha, var ownRefOwned, var ownRefOutput])

{

    await Erlang.Tests.OriginalReferenceReplay.RunAtomics590(

        ownRefRepository,

        ownRefAdmission,

        ownRefAdmissionSha,

        ownRefMetadata,

        ownRefMetadataSha,

        bool.Parse(ownRefOwned),

        ownRefOutput

    );



    return 0;

}



if (args is [Erlang.Tests.OriginalAtomicsChildNames.ChildSwitch, var atomicsRepository,

    var atomicsAdmission, var atomicsAdmissionSha, var atomicsMetadata, var atomicsMetadataSha,

    var atomicsOwned, var atomicsOutput])

{

    await Erlang.Tests.OriginalReferenceReplay.RunAtomics588(

        atomicsRepository,

        atomicsAdmission,

        atomicsAdmissionSha,

        atomicsMetadata,

        atomicsMetadataSha,

        bool.Parse(atomicsOwned),

        atomicsOutput

    );



    return 0;

}





if (args.Length > 0 && args[0] == Erlang.Tests.TermOrderHostNames.ChildSwitch)

    return Erlang.Tests.TermOrderProbeHostMain.Run(args);



if (args.Length > 0 && args[0] == Erlang.Tests.PrimTtyOriginalNames.ChildSwitch)

    return await Erlang.Tests.PrimTtyOriginalChildMain.Run(args);



if (args.Length > 0 && args[0] == Erlang.Tests.StandardBootPersistentNames.ChildSwitch)

    return await Erlang.Tests.StandardBootPersistentChildMain.Run(args);



if (args.Length > 0 && args[0] == Erlang.Tests.StandardBootCollectorsNames.ChildSwitch)

    return await Erlang.Tests.StandardBootCollectorsChildMain.Run(args);



if (args.Length > 0 && args[0] == Erlang.Tests.CollectorHibernateNames.ChildSwitch)

    return await Erlang.Tests.CollectorHibernateChildMain.Run(args);



if (args.Length > 0 && args[0] == Erlang.Tests.StandardBootOriginalNames.ChildSwitch)

    return await Erlang.Tests.StandardBootOriginalChildMain.Run(args);



if (args.Length > 0 && args[0] == Erlang.Tests.AtomicsOriginalNames.ChildSwitch)

    return await Erlang.Tests.AtomicsOriginalChildMain.Run(args);



// Dedicated explicit-input child target; do not register artifact-dependent

// Ordinary/Private methods into the canonical checkout test list.

if (args is [Erlang.Tests.DynamicApplyBoundaryNames.ChildSwitch, var repository, var completion, var sha, var owned, var output])

{

    await Erlang.Tests.DynamicApplyBoundaryChecks.Run(

        repository,

        completion,

        sha,

        bool.Parse(owned),

        output

    );



    return 0;

}



if (args is [Erlang.Tests.MapRoutingTestNames.OriginalChildMode, var admission, var admissionSha])

{

    await Erlang.Tests.MapRoutingChecks.OriginalBeamProducer(admission, admissionSha);



    return 0;

}



if (args is [Erlang.Tests.SpawnResourceWorkerNames.ChildSwitch, var spawnRepository,

    var spawnAdmission, var spawnAdmissionSha, var spawnMetadata, var spawnMetadataSha,

    var spawnOwned, var spawnOutput])

{

    await Erlang.Tests.SpawnResourceReplay.Run(

        spawnRepository,

        spawnAdmission,

        spawnAdmissionSha,

        spawnMetadata,

        spawnMetadataSha,

        bool.Parse(spawnOwned),

        spawnOutput

    );



    return 0;

}



if (args is [Erlang.Tests.SpawnResourceBackendNames.ChildSwitch, var resourceRepository,

    var resourceAdmission, var resourceAdmissionSha, var resourceMetadata, var resourceMetadataSha,

    var resourceOwned, var resourceBackend, var resourceOutput])

{

    await Erlang.Tests.SpawnResourceReplay.Run(

        resourceRepository,

        resourceAdmission,

        resourceAdmissionSha,

        resourceMetadata,

        resourceMetadataSha,

        bool.Parse(resourceOwned),

        resourceOutput,

        resourceBackend

    );



    return 0;

}



if (args is [Erlang.Tests.OriginalFloatNames.ChildSwitch, var floatRepository,

    var floatAdmission, var floatAdmissionSha, var floatMetadata, var floatMetadataSha,

    var floatOwned, var floatOutput])

{

    await Erlang.Tests.OriginalFloatReplay.Run(

        floatRepository,

        floatAdmission,

        floatAdmissionSha,

        floatMetadata,

        floatMetadataSha,

        bool.Parse(floatOwned),

        floatOutput

    );



    return 0;

}



if (args is [Erlang.Tests.OriginalIntegerNames.ChildSwitch, var integerRepository,

    var integerAdmission, var integerAdmissionSha, var integerMetadata, var integerMetadataSha,

    var integerOwned, var integerOutput])

{

    await Erlang.Tests.OriginalIntegerReplay.Run(

        integerRepository,

        integerAdmission,

        integerAdmissionSha,

        integerMetadata,

        integerMetadataSha,

        bool.Parse(integerOwned),

        integerOutput

    );



    return 0;

}



if (args is [Erlang.Tests.OriginalReferenceNames.ChildSwitch, var referenceRepository,

    var referenceAdmission, var referenceAdmissionSha, var referenceMetadata, var referenceMetadataSha,

    var referenceOwned, var referenceOutput])

{

    await Erlang.Tests.OriginalReferenceReplay.Run(

        referenceRepository,

        referenceAdmission,

        referenceAdmissionSha,

        referenceMetadata,

        referenceMetadataSha,

        bool.Parse(referenceOwned),

        referenceOutput

    );



    return 0;

}



Erlang.Tests.TestRunSelection selection;

try

{

    selection = Erlang.Tests.TestRunSelection.Parse(args);

}

catch (ArgumentException failure)

{

    Console.Error.WriteLine(failure.Message);



    return Erlang.Tests.TestRunNames.InvalidArgumentsExitCode;

}



var tests = new List<(string Name, Func<Task> Body)>();
Test(Erlang.Tests.CodeBackendNames.Managed, () => Erlang.Tests.CodeBackendChecks.Run(true));
Test(Erlang.Tests.CodeBackendNames.Beam, () => Erlang.Tests.CodeBackendChecks.Run(false));
Test(Erlang.Tests.CodeBackendNames.Refusals, Erlang.Tests.CodeBackendChecks.CheckRefusals);
Test(Erlang.Tests.CodeBackendNames.Native, Erlang.Tests.CodeBackendChecks.CheckNativeProfile);
Test(Erlang.Tests.CalendarBackendNames.Managed, () => Erlang.Tests.CalendarBackendChecks.Paired(true));
Test(Erlang.Tests.CalendarBackendNames.Beam, () => Erlang.Tests.CalendarBackendChecks.Paired(false));
Test(Erlang.Tests.CalendarBackendNames.ManagedOnly, Erlang.Tests.CalendarBackendChecks.ManagedOnly);
Test(Erlang.Tests.CalendarBackendNames.ClockRule, Erlang.Tests.CalendarBackendChecks.ClockRules);
Test(Erlang.Tests.CalendarBackendNames.Refusals, Erlang.Tests.CalendarBackendChecks.Refusals);
Test(Erlang.Tests.UnicodeBackendNames.ManagedTest, () => Erlang.Tests.UnicodeBackendChecks.Run(true));
Test(Erlang.Tests.UnicodeBackendNames.BeamTest, () => Erlang.Tests.UnicodeBackendChecks.Run(false));
Test(Erlang.Tests.UnicodeBackendNames.RefusalTest, Erlang.Tests.UnicodeBackendChecks.Refusals);
Test(Erlang.Tests.UnicodeBackendNames.GrowthTest, Erlang.Tests.UnicodeGrowthChecks.Run);
Test(Erlang.Tests.UnicodeUtilUnalignedNames.Test, Erlang.Tests.UnicodeUtilUnalignedChecks.Run);
for (int unicodePartition = 0; unicodePartition < Erlang.Tests.UnicodeUtilBackendNames.Partitions; unicodePartition++)
{
    int partition = unicodePartition;
    Test(
        Erlang.Tests.UnicodeUtilBackendNames.Managed + "/part-" + (partition + 1),
        () => Erlang.Tests.UnicodeUtilBackendChecks.Run(true, partition)
    );
    Test(
        Erlang.Tests.UnicodeUtilBackendNames.Beam + "/part-" + (partition + 1),
        () => Erlang.Tests.UnicodeUtilBackendChecks.Run(false, partition)
    );
}
Test(Erlang.Tests.StringBackendNames.ManagedUnicodeTest, Erlang.Tests.StringBackendChecks.ManagedUnicode);
Test(Erlang.Tests.StringBackendNames.ManagedTest, () => Erlang.Tests.StringBackendChecks.Run(true));
Test(Erlang.Tests.StringBackendNames.BeamTest, () => Erlang.Tests.StringBackendChecks.Run(false));
Test(Erlang.Tests.StringBackendNames.RefusalTest, Erlang.Tests.StringBackendChecks.Refusals);
Test(Erlang.Tests.StringBackendNames.ManagedJaroTest, () => Erlang.Tests.StringBackendChecks.Jaro(true));
Test(Erlang.Tests.StringBackendNames.BeamJaroTest, () => Erlang.Tests.StringBackendChecks.Jaro(false));
Test(Erlang.Tests.StringCooperationNames.ListLength, () => Erlang.Tests.StringCooperationChecks.Run(false, false));
Test(Erlang.Tests.StringCooperationNames.BinaryLength, () => Erlang.Tests.StringCooperationChecks.Run(true, false));
Test(Erlang.Tests.StringCooperationNames.ListReverse, () => Erlang.Tests.StringCooperationChecks.Run(false, true));
Test(Erlang.Tests.StringCooperationNames.BinaryReverse, () => Erlang.Tests.StringCooperationChecks.Run(true, true));
Test(Erlang.Tests.StringCooperationNames.SliceDrop, () => Erlang.Tests.StringCooperationChecks.RunSlice(false));
Test(Erlang.Tests.StringCooperationNames.SliceKeep, () => Erlang.Tests.StringCooperationChecks.RunSlice(true));
Test(Erlang.Tests.StringCooperationNames.TrimSingle, () => Erlang.Tests.StringCooperationChecks.RunScan(true, false));
Test(Erlang.Tests.StringCooperationNames.TrimMultiple, () => Erlang.Tests.StringCooperationChecks.RunScan(true, true));
Test(Erlang.Tests.StringCooperationNames.TakeLeading, () => Erlang.Tests.StringCooperationChecks.RunScan(false, true));
Test(Erlang.Tests.StringCooperationNames.TakeTrailing, () => Erlang.Tests.StringCooperationChecks.RunScan(false, false));
Test(Erlang.Tests.StringCooperationNames.EqualTwo, () => Erlang.Tests.StringCooperationChecks.RunEqual(false));
Test(Erlang.Tests.StringCooperationNames.EqualThree, () => Erlang.Tests.StringCooperationChecks.RunEqual(true));
Test(Erlang.Tests.StringCooperationNames.TrimFragments, () => Erlang.Tests.StringCooperationChecks.RunFragments(true));
Test(Erlang.Tests.StringCooperationNames.LexemeFragments, () => Erlang.Tests.StringCooperationChecks.RunFragments(false));
Test(Erlang.Tests.DetsBackendChecks.ManagedTest, Erlang.Tests.DetsBackendChecks.Managed);
Test(Erlang.Tests.DetsBackendChecks.OriginalTest, Erlang.Tests.DetsBackendChecks.Original);
Test(Erlang.Tests.DetsBackendChecks.ManagedSuiteTest, Erlang.Tests.DetsBackendChecks.ManagedSuite);
Test(Erlang.Tests.DetsBackendChecks.OriginalSuiteTest, Erlang.Tests.DetsBackendChecks.OriginalSuite);
Test(Erlang.Tests.DetsMagicLifetimeChecks.Test, Erlang.Tests.DetsMagicLifetimeChecks.Run);
Test(Erlang.Tests.DetsReviewRegressionChecks.Test, Erlang.Tests.DetsReviewRegressionChecks.Run);
Test(Erlang.Tests.PrimFileDeleteContractNames.HostTest, Erlang.Tests.PrimFileDeletePlatformChecks.Host);
Test(Erlang.Tests.PrimFileDeleteContractNames.MappingTest, Erlang.Tests.PrimFileDeletePlatformChecks.Mapping);
Test(Erlang.Tests.MathBackendNames.ManagedWhole, Erlang.Tests.LibraryDependencyOriginalHostChecks.MathManagedWhole);
Test(Erlang.Tests.MathBackendNames.ManagedSelection, Erlang.Tests.MathBackendChecks.ManagedSelection);
Test(Erlang.Tests.MathLog2OtpNames.Test, Erlang.Tests.MathLog2OtpChecks.Run);
Test(Erlang.Tests.NativeBindingSelectionNames.Test, Erlang.Tests.NativeBindingSelectionChecks.Run);
Test(Erlang.Tests.NativeBindingSelectionNames.RaceTest, Erlang.Tests.NativeBindingSelectionChecks.Race);

Test(Erlang.Tests.StringPatternAllocationNames.Test, Erlang.Tests.StringPatternAllocationChecks.Run);
Test(Erlang.Tests.StringSeparatorAllocationNames.Test, Erlang.Tests.StringSeparatorAllocationChecks.Run);

foreach (int part in Enumerable.Range(0, Erlang.Tests.OrdsetsCompatibilityNames.PartCount))
{
    int selectedPart = part;
    Test(
        Erlang.Tests.OrdsetsCompatibilityNames.ManagedCase + "/" + selectedPart,
        () => Erlang.Tests.OrdsetsCompatibilityChecks.Run(false, selectedPart)
    );
    Test(
        Erlang.Tests.OrdsetsCompatibilityNames.BeamCase + "/" + selectedPart,
        () => Erlang.Tests.OrdsetsCompatibilityChecks.Run(true, selectedPart)
    );
}
Test(Erlang.Tests.BulkMapSourceNames.Case, Erlang.Tests.BulkMapSourceChecks.Run);
Erlang.Tests.MapFoldBoundaryChecks.Register(Test);
Erlang.Tests.MapToListChecks.Register(Test);
Test(Erlang.Tests.BulkMapPhysicalNames.Case, Erlang.Tests.BulkMapPhysicalChecks.Run);
foreach (int termShard in Enumerable.Range(0, Erlang.Tests.OrdsetsTermContractNames.ShardCount))
{
    Test(Erlang.Tests.OrdsetsTermContractNames.TestPrefix + termShard, () => Erlang.Tests.OrdsetsTermContractChecks.Run(termShard));
    Test(
        Erlang.Tests.OrdsetsTermContractNames.BeamTestPrefix + termShard,
        () => Erlang.Tests.OrdsetsTermContractChecks.Run(termShard, true)
    );
}
Test(
    Erlang.Tests.ManagedCaptureTraceNames.FailureTest,
    Erlang.Tests.ManagedCaptureTraceChecks.TraceFailuresNeverSkipRetirement
);
Test(
    Erlang.Tests.ManagedCaptureTraceNames.CleanTest,
    Erlang.Tests.ManagedCaptureTraceChecks.TraceFailureDoesNotMislabelCleanRetirement
);
Test(Erlang.Tests.BuildProfileNames.BuildTest, Erlang.Tests.BuildProfileChecks.OwnBuildProfile);
Test(Erlang.Tests.BuildProfileNames.SmpTest, Erlang.Tests.BuildProfileChecks.SmpAtOneOnline);
Test(
    Erlang.Tests.ManagedContractBatchNames.CleanupTest,
    Erlang.Tests.ManagedCaptureEvidenceChecks.CleanupFailuresRetainPrimary
);
Test(
    Erlang.Tests.ManagedContractBatchNames.WitnessTest,
    Erlang.Tests.ManagedCaptureEvidenceChecks.WitnessAttemptPrecedesFailure
);

Test(

    Erlang.Tests.MailboxOpaqueRemoveNames.Case,

    Erlang.Tests.MailboxOpaqueRemoveChecks.BulkCallbackHasNoLaterGuestOperations

);

Test(Erlang.Tests.MailboxSnapshotTestNames.SnapshotCase, Erlang.Tests.MailboxSnapshotChecks.PublicSnapshot);

Test(Erlang.Tests.SnapshotIdentityNames.PlainCase, Erlang.Tests.SnapshotIdentityChecks.Plain);

Test(Erlang.Tests.SnapshotIdentityNames.MixedCase, Erlang.Tests.SnapshotIdentityChecks.Mixed);

Test(Erlang.Tests.ProcessInfoMixedNames.Case, Erlang.Tests.ProcessInfoMixedChecks.Run);
Test(Erlang.Tests.ProcessMemoryContractNames.IdentityCase, Erlang.Tests.ProcessMemoryContractChecks.Identities);
Test(Erlang.Tests.ProcessMemoryContractNames.DictionaryCase, Erlang.Tests.ProcessMemoryContractChecks.Entries);
Test(
    Erlang.Tests.ProcessMemoryContractNames.HostDictionaryCase,
    Erlang.Tests.ProcessMemoryContractChecks.HostDictionaryOrder
);
Test(Erlang.Tests.DictionaryOrderNames.UpdatesCase, Erlang.Tests.ProcessMemoryContractChecks.DictionaryUpdates);
Test(Erlang.Tests.DictionaryOrderNames.AtomTableCase, Erlang.Tests.ProcessMemoryContractChecks.DictionaryAtoms);
Test(Erlang.Tests.ProcessMemoryContractNames.SnapshotCase, Erlang.Tests.ProcessMemoryContractChecks.Copy);
Test(Erlang.Tests.ProcessMemoryContractNames.EraseCase, Erlang.Tests.ProcessMemoryContractChecks.Remove);
Test(Erlang.Tests.ProcessMemoryContractNames.MagicCase, Erlang.Tests.ProcessMemoryContractChecks.MagicReferences);
Test(Erlang.Tests.ProcessMemoryContractNames.GarbageMajorCase, Erlang.Tests.ProcessMemoryContractChecks.GarbageMajor);
Test(Erlang.Tests.ProcessMemoryContractNames.GarbageMinorCase, Erlang.Tests.ProcessMemoryContractChecks.GarbageMinor);
Test(Erlang.Tests.ProcessMemoryContractNames.GarbageSelfCase, Erlang.Tests.ProcessMemoryContractChecks.GarbageSelf);
Test(Erlang.Tests.ProcessMemoryContractNames.EntryRootsCase, Erlang.Tests.ProcessMemoryContractChecks.EntryRoots);
Test(Erlang.Tests.ProcessMemoryContractNames.CallbackRootsCase, Erlang.Tests.ProcessMemoryContractChecks.CallbackRoots);
Test(Erlang.Tests.ProcessMemoryContractNames.CallbackCase, Erlang.Tests.ProcessMemoryContractChecks.Callback);
Test(Erlang.Tests.ProcessMemoryContractNames.TraceShortCase, Erlang.Tests.ProcessMemoryContractChecks.TraceShort);
Test(Erlang.Tests.ProcessMemoryContractNames.TraceBoundaryCase, Erlang.Tests.ProcessMemoryContractChecks.TraceBoundary);
Test(Erlang.Tests.ProcessMemoryContractNames.TraceRepeatedCase, Erlang.Tests.ProcessMemoryContractChecks.TraceRepeated);
Test(Erlang.Tests.ProcessMemoryContractNames.TraceOverflowCase, Erlang.Tests.ProcessMemoryContractChecks.TraceOverflow);
Test(Erlang.Tests.ProcessMemoryContractNames.TraceValuesCase, Erlang.Tests.ProcessMemoryContractChecks.TraceValues);
Test(Erlang.Tests.ProcessMemoryContractNames.TraceNestedCase, Erlang.Tests.ProcessMemoryContractChecks.TraceNested);
Test(Erlang.Tests.ProcessMemoryContractNames.TraceDeepCase, Erlang.Tests.ProcessMemoryContractChecks.TraceDeep);
Test(Erlang.Tests.ProcessMemoryContractNames.SpawnArgsCase, Erlang.Tests.ProcessMemoryContractChecks.SpawnArgs);
Test(Erlang.Tests.ProcessMemoryContractNames.InstructionCostsCase, Erlang.Tests.ProcessMemoryContractChecks.InstructionCosts);
Test(Erlang.Tests.ProcessMemoryContractNames.SliceCostsCase, Erlang.Tests.ProcessMemoryContractChecks.SliceCosts);
Test(Erlang.Tests.ProcessMemoryContractNames.ReceiveCostsCase, Erlang.Tests.ProcessMemoryContractChecks.ReceiveCosts);
Test(Erlang.Tests.ProcessMemoryContractNames.SpawnCostsCase, Erlang.Tests.ProcessMemoryContractChecks.SpawnCosts);
Test(Erlang.Tests.ProcessMemoryContractNames.GuestStackCase, Erlang.Tests.ProcessMemoryContractChecks.GuestStack);

Test(Erlang.Tests.ProcessInfoLateNames.CancelCase, Erlang.Tests.ProcessInfoLateChecks.CancelAfterPublication);

Test(Erlang.Tests.ProcessInfoLateNames.ExitBeforeCase, Erlang.Tests.ProcessInfoLateChecks.ExitBeforeCapture);

Test(Erlang.Tests.ProcessInfoLateNames.ExitAfterCase, Erlang.Tests.ProcessInfoLateChecks.ExitAfterCapture);

Test(Erlang.Tests.SchedulerRetirementNames.Case, Erlang.Tests.SchedulerRetirementChecks.Run);

Test(Erlang.Tests.ForeignRuntimeDrainNames.Case, Erlang.Tests.ForeignRuntimeDrainChecks.Run);

Test(Erlang.Tests.MailboxBulkCloseNames.Case, Erlang.Tests.MailboxBulkCloseChecks.Run);

Test(Erlang.Tests.MailboxReentrantExitNames.PendingCase, Erlang.Tests.MailboxReentrantExitChecks.Pending);

Test(Erlang.Tests.MailboxReentrantExitNames.DeferredCase, Erlang.Tests.MailboxReentrantExitChecks.Deferred);

Test(Erlang.Tests.MailboxReentrantExitNames.LateCase, Erlang.Tests.MailboxReentrantExitChecks.Late);

Test(Erlang.Tests.ProcessInfoStorageGapNames.Case, Erlang.Tests.ProcessInfoStorageGapChecks.Run);

Test(Erlang.Tests.OpaqueBoundaryNames.RejectionCase, Erlang.Tests.OpaqueBoundaryChecks.RejectionRollback);

Test(Erlang.Tests.OpaqueBoundaryNames.RetainedCase, Erlang.Tests.OpaqueBoundaryChecks.RetainedFalseAndThrow);

Test(Erlang.Tests.OpaqueBoundaryNames.CloseCase, Erlang.Tests.OpaqueBoundaryChecks.PredicateClosesVm);

Test(Erlang.Tests.MailboxSnapshotTestNames.SourceCase, Erlang.Tests.MailboxSnapshotChecks.SourceRemoteInfo);

Test(Erlang.Tests.MailboxSnapshotTestNames.SelfCase, Erlang.Tests.MailboxSnapshotChecks.SourceSelfInfo);

Test(Erlang.Tests.MailboxSnapshotTestNames.OverrideCase, Erlang.Tests.MailboxSnapshotChecks.PublicReregister);

Test(Erlang.Tests.MailboxSnapshotTestNames.DefaultCase, Erlang.Tests.MailboxSnapshotChecks.DefaultProfile);

Test(Erlang.Tests.MailboxSnapshotTestNames.MutualCase, Erlang.Tests.ProcessInfoProtocolChecks.Mutual);

Test(Erlang.Tests.MailboxSnapshotTestNames.OrderingCase, Erlang.Tests.ProcessInfoProtocolChecks.ReplyOrdering);

Test(Erlang.Tests.MailboxSnapshotTestNames.CancellationCase, Erlang.Tests.ProcessInfoProtocolChecks.Cancellation);



Test(Erlang.Tests.NativeStoreNames.EtsCase, Erlang.Tests.NativeStoreChecks.Ets);

Test(Erlang.Tests.NativeStoreNames.PersistentCase, Erlang.Tests.NativeStoreChecks.Persistent);



Test(

    Erlang.Tests.MailboxCustodyCaseNames.RecipientFallback,

    Erlang.Tests.MailboxRootRetirementChecks.RecipientFallbackAndErrors

);

Test(

    Erlang.Tests.MailboxCustodyCaseNames.RecipientIsolation,

    Erlang.Tests.MailboxRootRetirementChecks.RecipientDrainDoesNotJoinOtherMailbox

);

Test(

    Erlang.Tests.MailboxCustodyCaseNames.LastRecipient,

    Erlang.Tests.MailboxSnapshotSettlementChecks.SharedSnapshotFinalRecipientSettlesActualRoots

);

Test(

    Erlang.Tests.MailboxCustodyCaseNames.SpecificRootFallback,

    Erlang.Tests.MailboxSnapshotSettlementChecks.SpecificReadyRootFallbackRetainsFailure

);



Test(Erlang.Tests.OriginalAtomicsIdentityNames.IdentityCase, Erlang.Tests.OriginalAtomicsChecks.AliasDomainAndStackRefusal);

Test(

    Erlang.Tests.OriginalAtomicsChildNames.CoverageCase,

    Erlang.Tests.OriginalAtomicsCaseChecks.HiddenFailureAndMissingCoverage

);

Test(

    Erlang.Tests.AtomicsDictionaryHostNames.GetterCase,

    Erlang.Tests.AtomicsDictionaryHostChecks.GetterSurvivesEraseAndCollection

);

Test(

    Erlang.Tests.AtomicsDictionaryHostNames.SnapshotCase,

    Erlang.Tests.AtomicsDictionaryHostChecks.SnapshotSurvivesEraseAndCollection

);

Test(Erlang.Tests.AtomicsStoreNames.SendCase, Erlang.Tests.AtomicsStoreChecks.QueueHandoff);

Test(Erlang.Tests.AtomicsStoreNames.EtsCase, Erlang.Tests.AtomicsStoreChecks.EtsHandoff);

Test(Erlang.Tests.AtomicsStoreNames.PersistentCase, Erlang.Tests.AtomicsStoreChecks.PersistentHandoff);

Test(Erlang.Tests.AtomicsRetirementNames.Test, Erlang.Tests.AtomicsRetirementChecks.PhysicalFailureForgetsReference);

Test(

    Erlang.Tests.AtomicsPersistentSelectionNames.KeyCase,

    Erlang.Tests.AtomicsPersistentSelectionChecks.UnusedKeyDoesNotEscape

);

Test(

    Erlang.Tests.AtomicsPersistentSelectionNames.AliasCase,

    Erlang.Tests.AtomicsPersistentSelectionChecks.EscapingAliasRetainsBacking

);

Test(Erlang.Tests.AtomicsReservationNames.ValueCase, Erlang.Tests.AtomicsReservationChecks.PublicValueAndClose);

Test(Erlang.Tests.AtomicsReservationNames.PinCase, Erlang.Tests.AtomicsReservationChecks.ActivePinStillJoins);

Test(

    Erlang.Tests.AtomicsReservationNames.CloseCase,

    Erlang.Tests.AtomicsReservationChecks.RetainedReservationCloseOnly

);

Test(

    Erlang.Tests.AtomicsExportRollbackNames.RollbackCase,

    Erlang.Tests.AtomicsExportRollbackChecks.LateFailureReleasesActualBacking

);

Test(

    Erlang.Tests.AtomicsExportRollbackNames.CommitCase,

    Erlang.Tests.AtomicsExportRollbackChecks.SuccessfulCopyTransfersToWrappers

);

Test(Erlang.Tests.AtomicsAggregateNames.GetAllCase, Erlang.Tests.AtomicsAggregateChecks.GetAllLaterAreaFailure);

Test(Erlang.Tests.AtomicsAggregateNames.SnapshotCase, Erlang.Tests.AtomicsAggregateChecks.SnapshotLaterAreaFailure);

Test(Erlang.Tests.AtomicsAggregateNames.PairsCase, Erlang.Tests.AtomicsAggregateChecks.PairsLaterAreaFailure);

Test(Erlang.Tests.AtomicsEtsAggregateNames.Case, Erlang.Tests.AtomicsEtsAggregateChecks.LaterRowFailure);

Test(Erlang.Tests.AtomicsMagicNames.PhysicalTest, Erlang.Tests.AtomicsMagicChecks.PhysicalHeaders);

Test(Erlang.Tests.AtomicsMagicNames.GenerationsTest, Erlang.Tests.AtomicsMagicChecks.Generations);

Test(Erlang.Tests.AtomicsMagicNames.ForeignTest, Erlang.Tests.AtomicsMagicChecks.ForeignBeforeStale);

Test(Erlang.Tests.AtomicsP2aNames.GuestTest, Erlang.Tests.AtomicsP2aChecks.GuestRetirementIgnoresStaleClrEntry);

Test(Erlang.Tests.AtomicsP2aNames.PinTest, Erlang.Tests.AtomicsP2aChecks.ActivePinOutlivesLastGuestRoot);

Test(Erlang.Tests.AtomicsP2aNames.HostTest, Erlang.Tests.AtomicsP2aChecks.HostCustodyIndependentOfGuest);

Test(Erlang.Tests.AtomicsLifecycleNames.GateTest, Erlang.Tests.AtomicsLifecycleChecks.ShutdownWaitsOutsideRuntimeGate);

Test(

    Erlang.Tests.AtomicsLifecycleNames.HeapTest,

    Erlang.Tests.AtomicsLifecycleChecks.BackingSurvivesOwnedHeapRetirement

);

Test(

    Erlang.Tests.NativeResourceTypeRetirementNames.RepeatedCase,

    Erlang.Tests.NativeResourceTypeRetirementChecks.RepeatedEmptyRetirement

);

Test(

    Erlang.Tests.NativeResourceTypeRetirementNames.PendingCase,

    Erlang.Tests.NativeResourceTypeRetirementChecks.PendingRollbackAndNewOwner

);

Test(

    Erlang.Tests.NativeResourceTypeRetirementNames.HeldCase,

    Erlang.Tests.NativeResourceTypeRetirementChecks.HeldPayloadAndInvocation

);



Test(Erlang.Tests.NativeMagicCleanupNames.Test, Erlang.Tests.NativeMagicCleanupChecks.EarlyFailureRestoresAndDrains);



Test(

    Erlang.Tests.ResourceBinaryTestNames.NestedRecipeCase,

    Erlang.Tests.ResourceBinaryChecks.NestedRecipeRetainsOriginalBinRef

);



Test(Erlang.Tests.ResourceBinaryTestNames.HeaderCase, Erlang.Tests.ResourceBinaryChecks.HeaderReadersAndCorruption);

Test(Erlang.Tests.ResourceBinaryTestNames.SharingCase, Erlang.Tests.ResourceBinaryChecks.SliceSharingAndGenerations);

Test(Erlang.Tests.ResourceBinaryTestNames.EscapeCase, Erlang.Tests.ResourceBinaryChecks.RollbackAndHostEscape);

Test(

    Erlang.Tests.ResourceBinaryTestNames.BoundaryCase,

    Erlang.Tests.ResourceBinaryChecks.CanonicalPartAndOpaqueReregister

);



Test(Erlang.Tests.BeamMixedNativeNames.IdentityCase, Erlang.Tests.BeamMixedNativeChecks.IdentityAndCapture);

Test(Erlang.Tests.BeamMixedNativeNames.OpaqueCase, Erlang.Tests.BeamMixedNativeChecks.OpaqueDirectAndClosure);

Test(Erlang.Tests.BeamMixedNativeNames.PublicCase, Erlang.Tests.BeamMixedNativeChecks.PublicReregister);



Test(Erlang.Tests.BeamMixedNativeNames.PredicateCase, Erlang.Tests.BeamMixedNativeChecks.PublicPredicateReregister);



Test(Erlang.Tests.NativeResultNames.Case, Erlang.Tests.NativeResultChecks.RefusalsWithoutPublication);



Test(

    Erlang.Tests.NativeMagicReferenceNames.PhysicalCase,

    Erlang.Tests.NativeMagicReferenceChecks.PhysicalAliasAndReader

);

Test(

    Erlang.Tests.NativeMagicReferenceNames.RollbackCase,

    Erlang.Tests.NativeMagicReferenceChecks.GenerationsAndRollback

);

Test(

    Erlang.Tests.NativeMagicReferenceNames.HostCase,

    Erlang.Tests.NativeMagicReferenceChecks.HostEscapeAndForeignCustody

);



Test(Erlang.Tests.NativeRawAddressTestNames.LiveCase, Erlang.Tests.NativeRawAddressChecks.LiveCellsAndRanges);

Test(Erlang.Tests.BinaryMoveNames.ChainCase, Erlang.Tests.BinaryMoveChecks.Chain);
Test(Erlang.Tests.BinaryMoveNames.ReturnCase, Erlang.Tests.BinaryMoveChecks.PortableReturn);
Test(Erlang.Tests.BinaryMoveNames.ReturnAcrossCase, Erlang.Tests.BinaryMoveChecks.OtherActor);

Test(Erlang.Tests.BinaryMoveNames.PinCase, Erlang.Tests.BinaryMoveChecks.Pin);

Test(Erlang.Tests.BinaryMoveNames.NativeCase, Erlang.Tests.BinaryMoveChecks.Native);
Test(Erlang.Tests.BinaryMoveNames.HibernateCase, Erlang.Tests.BinaryMoveChecks.Hibernate);
Test(Erlang.Tests.BinaryMoveNames.HibernateMail, Erlang.Tests.BinaryMoveChecks.HibernateMail);

Test(

    Erlang.Tests.NativeRawAddressTestNames.RetirementCase,

    Erlang.Tests.NativeRawAddressChecks.ForeignStaleAndRetirement

);



Test(Erlang.Tests.SpawnWorkerNames.Test, Erlang.Tests.SpawnWorkerChecks.Run);

Test(Erlang.Tests.SpawnResourceValidationNames.ValidationTest, Erlang.Tests.SpawnResourceChecks.Validation);

Test(Erlang.Tests.SpawnResourceValidationNames.InternalTest, Erlang.Tests.SpawnResourceChecks.InternalErrors);

Test(Erlang.Tests.SpawnResourceValidationNames.MetadataTest, Erlang.Tests.SpawnResourceChecks.PublicMetadata);

Test(Erlang.Tests.SpawnPolicyNames.PhysicalCase, Erlang.Tests.SpawnPolicyChecks.Physical);

Test(Erlang.Tests.SpawnPolicyNames.MetadataCase, Erlang.Tests.SpawnPolicyChecks.Metadata);

Test(Erlang.Tests.SpawnPolicyNames.ConcurrentCase, Erlang.Tests.SpawnPolicyChecks.Concurrent);

Test(Erlang.Tests.SpawnCapacityNames.Test, Erlang.Tests.SpawnCapacityChecks.Capacity);

Test(Erlang.Tests.SpawnResourceComparisonChecks.TestName, Erlang.Tests.SpawnResourceComparisonChecks.Run);



Test(Erlang.Tests.EtsQueriesOriginalNames.Test, Erlang.Tests.EtsQueriesOriginalChecks.Run);

Test(Erlang.Tests.CollectorsOriginalNames.Test, Erlang.Tests.CollectorsOriginalChecks.Run);

Test(Erlang.Tests.InternalPortsOriginalNames.Test, Erlang.Tests.InternalPortsOriginalChecks.Run);

Test(Erlang.Tests.InternalPortsNames.AdmissionTest, Erlang.Tests.InternalPortsChecks.Admission);

Test(Erlang.Tests.InternalPortsNames.LiveTest, Erlang.Tests.InternalPortsChecks.Live);

Test(Erlang.Tests.InternalPortOrderNames.BadFlagsTest, Erlang.Tests.InternalPortOrderChecks.BadFlags);

Test(Erlang.Tests.InternalPortOrderNames.ConnectTest, Erlang.Tests.InternalPortOrderChecks.ConnectOrdering);

Test(Erlang.Tests.EtsTraversalHostNames.OrderedTest, Erlang.Tests.EtsTraversalHostChecks.Ordered);

Test(Erlang.Tests.EtsTraversalHostNames.HashTest, Erlang.Tests.EtsTraversalHostChecks.HashGroups);

Test(Erlang.Tests.EtsTraversalHostNames.RightsTest, Erlang.Tests.EtsTraversalHostChecks.RightsAndDetached);

Test(Erlang.Tests.EtsTraversalHostNames.RegistrationTest, Erlang.Tests.EtsTraversalHostChecks.Registration);

Test(Erlang.Tests.EtsTraversalOriginalNames.Test, Erlang.Tests.EtsTraversalOriginalChecks.Run);

Test(Erlang.Tests.ApplyTailOriginalNames.Test, Erlang.Tests.ApplyTailOriginalChecks.Run);

Test(Erlang.Tests.ApplyTailReturnNames.Test, Erlang.Tests.ApplyTailReturnChecks.Run);

Test(Erlang.Tests.DynamicApplyOriginalNames.Test, Erlang.Tests.DynamicApplyOriginalChecks.Run);

Test(Erlang.Tests.DynamicApplyOriginalNames.HostTest, Erlang.Tests.DynamicApplyOriginalChecks.HostBindings);

Test(Erlang.Tests.FloatStoreOriginalNames.Test, Erlang.Tests.FloatStoreOriginalChecks.Run);

Test(Erlang.Tests.ClosedWaitOriginalValidationNames.Test, Erlang.Tests.ClosedWaitOriginalValidationChecks.Run);

Test(Erlang.Tests.ClosedWaitOriginalValidationNames.AdmissionTest, Erlang.Tests.ClosedWaitOriginalValidationChecks.Admission);

Test(Erlang.Tests.FrameOriginalNames.ContextTest, Erlang.Tests.FrameOriginalChecks.Context);

Test(Erlang.Tests.FrameOriginalNames.RecordTest, Erlang.Tests.FrameOriginalChecks.Record);

Test(Erlang.Tests.FrameOriginalNames.TlsTest, Erlang.Tests.FrameOriginalChecks.Tls);

Test(Erlang.Tests.FrameOriginalNames.AdmissionTest, Erlang.Tests.FrameOriginalChecks.Admission);

Test(Erlang.Tests.ComparisonOriginalNames.ComparisonTest, Erlang.Tests.ComparisonOriginalChecks.Comparison);

Test(Erlang.Tests.ComparisonOriginalNames.CrashdumpTest, Erlang.Tests.ComparisonOriginalChecks.Crashdump);

Test(Erlang.Tests.ComparisonOriginalNames.AdmissionTest, Erlang.Tests.ComparisonOriginalChecks.Admission);

Test(Erlang.Tests.ReceiveLengthNames.Case, Erlang.Tests.ReceiveLengthChecks.Capture);

Test(Erlang.Tests.RegexCapturesNames.Test, Erlang.Tests.RegexCapturesChecks.Whole);

Test(Erlang.Tests.ReceiveLengthNames.AdmissionCase, Erlang.Tests.ReceiveLengthChecks.MegacoAdmission);

Test(Erlang.Tests.ReceiveLengthNames.HostPrefix + "progress", () => Erlang.Tests.ListLengthHostChecks.BeamReceiveBoundary());

Test(

    Erlang.Tests.ReceiveLengthNames.HostPrefix + "cancel",

    () => Erlang.Tests.ListLengthHostChecks.BeamReceiveBoundary(cancel: true)

);

Test(

    Erlang.Tests.ReceiveLengthNames.HostPrefix + "priority",

    () => Erlang.Tests.ListLengthHostChecks.BeamReceiveBoundary(priority: true)

);

Test(

    Erlang.Tests.ReceiveLengthNames.HostPrefix + "removal",

    () => Erlang.Tests.ListLengthHostChecks.BeamReceiveBoundary(removal: true)

);

Test(

    Erlang.Tests.ReceiveLengthNames.HostPrefix + "suspend",

    () => Erlang.Tests.ListLengthHostChecks.BeamReceiveBoundary(suspend: true)

);

Test(Erlang.Tests.ReceiveOriginalNames.Case, Erlang.Tests.ReceiveOriginalChecks.Capture);

Test(Erlang.Tests.ReceiveControlNames.SubjectTest, Erlang.Tests.ReceiveControlChecks.Subject);

Test(Erlang.Tests.ReceiveControlNames.ArityTest, Erlang.Tests.ReceiveControlChecks.Arity);

Test(Erlang.Tests.ReceiveControlNames.KindTest, Erlang.Tests.ReceiveControlChecks.Kind);

Test(Erlang.Tests.ReceiveControlNames.BranchTest, Erlang.Tests.ReceiveControlChecks.Branch);

foreach (string module483 in Erlang.Tests.ReceiveOriginalNames.Modules)

    Test(

        Erlang.Tests.ReceiveOriginalNames.AdmissionPrefix + module483,

        () => Erlang.Tests.ReceiveOriginalChecks.Admission(module483)

    );



Test(Erlang.Tests.ComparisonFrameNames.UninitializedTest, Erlang.Tests.ComparisonFrameChecks.Uninitialized);

Test(Erlang.Tests.ComparisonFrameNames.OpaqueTest, Erlang.Tests.ComparisonFrameChecks.Opaque);

Test(Erlang.Tests.ComparisonFrameNames.RootsTest, Erlang.Tests.ComparisonFrameChecks.Roots);

Test(Erlang.Tests.ComparisonFrameNames.FailableTest, Erlang.Tests.ComparisonFrameChecks.Failable);

Test(Erlang.Tests.ComparisonFrameNames.DestinationTest, Erlang.Tests.ComparisonFrameChecks.Destination);

Test(Erlang.Tests.BeamContextForwardTransportNames.Transport, Erlang.Tests.BeamContextForwardTransportChecks.Transport);

Test(Erlang.Tests.BeamContextForwardTransportNames.Refusals, Erlang.Tests.BeamContextForwardTransportChecks.Refusals);

Test(Erlang.Tests.BeamNoReturnSwapNames.Execution, Erlang.Tests.BeamNoReturnSwapChecks.Execution);

Test(Erlang.Tests.BeamNoReturnSwapNames.Refusals, Erlang.Tests.BeamNoReturnSwapChecks.Refusals);

Test(Erlang.Tests.BeamClosedWaitValidationNames.Valid, Erlang.Tests.BeamClosedWaitValidationChecks.Valid);

Test(Erlang.Tests.BeamClosedWaitValidationNames.Returning, Erlang.Tests.BeamClosedWaitValidationChecks.Returning);

Test(Erlang.Tests.BeamClosedWaitValidationNames.Foreign, Erlang.Tests.BeamClosedWaitValidationChecks.Foreign);

Test(Erlang.Tests.BeamClosedWaitValidationNames.Roots, Erlang.Tests.BeamClosedWaitValidationChecks.Roots);

Test(Erlang.Tests.BeamClosedWaitValidationNames.Unknown, Erlang.Tests.BeamClosedWaitValidationChecks.Unknown);

Test(Erlang.Tests.BeamFloatStoreNames.Store, Erlang.Tests.BeamFloatStoreChecks.Store);

Test(Erlang.Tests.BeamFloatStoreNames.Trimmed, Erlang.Tests.BeamFloatStoreChecks.Trim);

Test(Erlang.Tests.BeamFloatStoreNames.Gc, Erlang.Tests.BeamFloatStoreChecks.GcRoots);

Test(Erlang.Tests.BeamFloatStoreNames.YRead, Erlang.Tests.BeamFloatStoreChecks.UninitializedRead);

Test(Erlang.Tests.BeamFloatStoreNames.FloatRead, Erlang.Tests.BeamFloatStoreChecks.UninitializedFloat);

Test(Erlang.Tests.BeamFloatStoreNames.Bounds, Erlang.Tests.BeamFloatStoreChecks.DestinationBounds);

Test(Erlang.Tests.BeamFloatStoreNames.Handler, Erlang.Tests.BeamFloatStoreChecks.HandlerOwnership);

Test(Erlang.Tests.EtsCounterHostNames.Basics, Erlang.Tests.EtsCounterHostChecks.Basics);

Test(Erlang.Tests.EtsCounterHostNames.Atomic, Erlang.Tests.EtsCounterHostChecks.AtomicAndRollback);

Test(Erlang.Tests.EtsCounterHostNames.Admission, Erlang.Tests.EtsCounterHostChecks.Admission);

Test(Erlang.Tests.EtsCountersOriginalNames.Test, Erlang.Tests.EtsCountersOriginalChecks.Run);



if (OperatingSystem.IsWindows() && Environment.Is64BitProcess)

{

    Test(Erlang.Tests.DdllErrorOriginalNames.Test, Erlang.Tests.DdllErrorOriginalChecks.Run);

    Test(Erlang.Tests.DdllErrorHostNames.Test, Erlang.Tests.DdllErrorHostChecks.Run);

}



Test(Erlang.Tests.EtsMutationsOriginalNames.Test, Erlang.Tests.EtsMutationsOriginalChecks.Run);

Test(Erlang.Tests.EtsMutationsNames.ValuesTest, Erlang.Tests.EtsMutationsChecks.Values);

Test(Erlang.Tests.EtsMutationsNames.RaceTest, Erlang.Tests.EtsMutationsRaceChecks.SingleWinners);

Test(Erlang.Tests.EtsMutationsNames.UpdateRaceTest, Erlang.Tests.EtsMutationsRaceChecks.Updates);

Test(Erlang.Tests.EtsMutationsNames.ReaderTest, Erlang.Tests.EtsMutationsChecks.HeldReader);

Test(Erlang.Tests.EtsMutationsNames.RightsTest, Erlang.Tests.EtsMutationsAdmissionChecks.Rights);

Test(Erlang.Tests.EtsMutationsNames.RegistrationTest, Erlang.Tests.EtsMutationsAdmissionChecks.Registration);

Test(Erlang.Tests.EtsQueriesNames.ValuesTest, Erlang.Tests.EtsQueriesChecks.Values);

Test(Erlang.Tests.EtsQueriesNames.CallbackTest, Erlang.Tests.EtsQueriesCallbackChecks.ReverseBeforeCallback);

Test(Erlang.Tests.EtsQueriesNames.PermissionsTest, Erlang.Tests.EtsQueriesChecks.Permissions);

Test(Erlang.Tests.EtsQueriesNames.RegistrationTest, Erlang.Tests.EtsQueriesChecks.Registration);

Test(Erlang.Tests.ClockUnitNames.Test, Erlang.Tests.ClockUnitChecks.Run);

Test(Erlang.Tests.AtomicsHostNames.AdmissionTest, Erlang.Tests.AtomicsHostChecks.AdmissionAndValues);

Test(Erlang.Tests.AtomicsHostNames.ConcurrencyTest, Erlang.Tests.AtomicsHostChecks.ConcurrentTickets);

Test(Erlang.Tests.AtomicsHostNames.LifetimeTest, Erlang.Tests.AtomicsHostChecks.ResourceLifetime);

Test(Erlang.Tests.AtomicsHostNames.CloseTest, Erlang.Tests.AtomicsHostChecks.CloseBarriers);

Test(Erlang.Tests.AtomicsHostNames.RollbackTest, Erlang.Tests.AtomicsHostChecks.RollbackAndBinding);

Test(Erlang.Tests.AtomicsHostNames.GcTest, Erlang.Tests.AtomicsHostChecks.GcNoGuestRoots);

Test(Erlang.Tests.RegexThreeOriginalNames.Test, Erlang.Tests.RegexThreeOriginalChecks.Whole);

Test(Erlang.Tests.ReUnicodeOriginalNames.Test, Erlang.Tests.ReUnicodeOriginalChecks.Whole);

Test(Erlang.Tests.BeamTupleReceiveNames.Test, Erlang.Tests.BeamTupleReceiveChecks.Run);

Test(Erlang.Tests.NativeDistributionNames.Test, Erlang.Tests.NativeDistributionChecks.Run);

Test(Erlang.Tests.NodeMonitorConnectionNames.Test, Erlang.Tests.NodeMonitorConnectionChecks.Run);

Test(Erlang.Tests.NodeMonitorTraceNames.Test, Erlang.Tests.NodeMonitorTraceChecks.Run);

Test(Erlang.Tests.NodeAutoConnectNames.Test, Erlang.Tests.NodeAutoConnectChecks.Run);

Test(Erlang.Tests.NodeMonitorConnectionNames.SourceTest, Erlang.Tests.SourceMonitorChecks.Run);

Test(Erlang.Tests.DriverIndependentTurnNames.Test, Erlang.Tests.DriverIndependentTurnChecks.Run);
Test(Erlang.Tests.DriverIndependentTurnNames.Progress, Erlang.Tests.DriverIndependentTurnChecks.NewlyAvailableLane);

Test(Erlang.Tests.DriverExternalNames.Test, Erlang.Tests.DriverExternalChecks.Run);

Test(Erlang.Tests.DriverOwnTermNames.Test, Erlang.Tests.DriverOwnTermChecks.Run);

Test(Erlang.Tests.ReUnicodeOriginalNames.RefusalTest, Erlang.Tests.ReUnicodeTrapOwnerHostChecks.Run);

Test(Erlang.Tests.ReUnicodeCancellationNames.Test, Erlang.Tests.ReUnicodeCancellationChecks.Run);

Test(Erlang.Tests.KernelBootOriginalNames.Test, Erlang.Tests.KernelBootOriginalChecks.Run);

Test(Erlang.Tests.BootstrapOwnershipNames.Test, Erlang.Tests.BootstrapOwnershipChecks.Run);

Test(Erlang.Tests.InternalScalarOriginalNames.Test, Erlang.Tests.InternalScalarOriginalChecks.Whole);

Test(Erlang.Tests.InternalScalarNames.IntegerTest, Erlang.Tests.InternalScalarChecks.Integers);

Test(Erlang.Tests.InternalScalarNames.OwnerTest, Erlang.Tests.InternalScalarChecks.Ownership);

Test(Erlang.Tests.EtsDeleteOutsideNames.ReentryTest, Erlang.Tests.EtsDeleteOutsideChecks.ReentryAndUnchanged);

Test(Erlang.Tests.EtsDeleteOutsideNames.ReplaceTest, Erlang.Tests.EtsDeleteOutsideChecks.ReplacedPayload);

Test(Erlang.Tests.EtsDeletionOriginalNames.Test, Erlang.Tests.EtsDeletionOriginalChecks.Run);

Test(Erlang.Tests.EtsDeletionNames.KernelTest, Erlang.Tests.EtsDeletionChecks.Kernels);

Test(Erlang.Tests.EtsDeletionNames.InvalidTest, Erlang.Tests.EtsDeletionChecks.InvalidDoesNotMutate);

Test(Erlang.Tests.EtsDeletionNames.AccessTest, Erlang.Tests.EtsDeletionAccessChecks.Permissions);

Test(Erlang.Tests.EtsDeletionNames.RegistrationTest, Erlang.Tests.EtsDeletionAccessChecks.Registration);

Test(Erlang.Tests.BootstrapSchedulerOriginalNames.Test, Erlang.Tests.BootstrapSchedulerOriginalChecks.Run);

Test(Erlang.Tests.BootstrapSchedulerNames.BindingTest, Erlang.Tests.BootstrapSchedulerChecks.Binding);

Test(Erlang.Tests.BootstrapSchedulerNames.MeasurementTest, Erlang.Tests.BootstrapSchedulerChecks.Measurement);

Test(Erlang.Tests.BootstrapSchedulerNames.ValuesTest, Erlang.Tests.BootstrapSchedulerChecks.Values);

Test(Erlang.Tests.SystemLoggerOriginalNames.Test, Erlang.Tests.SystemLoggerOriginalChecks.Run);

Test(Erlang.Tests.SystemLoggerNames.ValuesTest, Erlang.Tests.SystemLoggerChecks.Values);

Test(Erlang.Tests.SystemLoggerNames.IdentityTest, Erlang.Tests.SystemLoggerChecks.Identity);

Test(Erlang.Tests.SystemLoggerNames.InvalidTest, Erlang.Tests.SystemLoggerChecks.Invalid);

Test(Erlang.Tests.RaiseEmptyOriginalNames.Test, Erlang.Tests.RaiseEmptyOriginalChecks.Run);

Test(Erlang.Tests.BeamRaiseEmptyNames.OverrideTest, Erlang.Tests.BeamRaiseEmptyChecks.ChangedBinding);

Test(Erlang.Tests.BeamRaiseEmptyNames.ValidTest, Erlang.Tests.BeamRaiseEmptyChecks.Valid);

Test(Erlang.Tests.BeamRaiseEmptyNames.NegativeTest, Erlang.Tests.BeamRaiseEmptyChecks.Negatives);

Test(Erlang.Tests.BeamRaiseEmptyNames.ReturnTest, Erlang.Tests.BeamRaiseEmptyChecks.OrdinaryReturn);

Test(Erlang.Tests.RegexNativeOriginalNames.Test, Erlang.Tests.RegexNativeOriginalChecks.Whole);

Test(Erlang.Tests.RegexNativeNames.NativeResultsTest, Erlang.Tests.RegexNativeChecks.NativeAndErrors);

Test(Erlang.Tests.RegexNativeNames.OwnershipTest, Erlang.Tests.RegexNativeChecks.OwnershipAndRollback);

Test(Erlang.Tests.RegexNativeNames.UnicodeTest, Erlang.Tests.RegexNativeConcurrencyChecks.LargeUnicodeResume);

Test(

    Erlang.Tests.RegexNativeNames.ConcurrentTest,

    Erlang.Tests.RegexNativeConcurrencyChecks.ConcurrentRunsAndHeldCapability

);

Test(Erlang.Tests.RegexNativeNames.CancellationTest, Erlang.Tests.RegexNativeLifecycleChecks.RealCancellation);

Test(Erlang.Tests.RegexNativeNames.DisposeTest, Erlang.Tests.RegexNativeLifecycleChecks.DisposeClose);

Test(Erlang.Tests.RegexNativeNames.HaltTest, Erlang.Tests.RegexNativeLifecycleChecks.HaltClose);

Test(Erlang.Tests.RegexNativeNames.InitializerTest, Erlang.Tests.RegexNativeLifecycleChecks.InitializerClose);

Test(Erlang.Tests.ClosedWaitOriginalExecutionNames.Test, Erlang.Tests.ClosedWaitOriginalExecutionChecks.Run);

Test(Erlang.Tests.ClosedWaitOriginalExecutionNames.AdmissionTest, Erlang.Tests.ClosedWaitOriginalAdmission.Run);

Test(Erlang.Tests.BeamClosedWaitExecutionNames.ExecutionTest, Erlang.Tests.BeamClosedWaitExecutionChecks.Execution);

Test(Erlang.Tests.BeamClosedWaitExecutionNames.ComponentTest, Erlang.Tests.BeamClosedWaitExecutionChecks.Component);

Test(Erlang.Tests.BeamClosedWaitExecutionNames.NegativeTest, Erlang.Tests.BeamClosedWaitExecutionChecks.Negatives);

Test(Erlang.Tests.NativeProviderMetadataOriginalNames.Test, Erlang.Tests.NativeProviderMetadataOriginalChecks.Run);

Test(Erlang.Tests.NativeProviderMetadataNames.ValuesTest, Erlang.Tests.NativeProviderMetadataChecks.Values);

Test(Erlang.Tests.NativeProviderMetadataNames.ErrorsTest, Erlang.Tests.NativeProviderMetadataChecks.Errors);

Test(Erlang.Tests.NativeProviderMetadataNames.OwnershipTest, Erlang.Tests.NativeProviderMetadataChecks.Ownership);

Test(Erlang.Tests.WritableReceiveOriginalNames.Test, Erlang.Tests.WritableReceiveOriginalChecks.Run);

Test(Erlang.Tests.WritableReceiveOriginalNames.AdmissionTest, Erlang.Tests.WritableReceiveOriginalAdmission.Run);

Test(Erlang.Tests.StandaloneTimeoutNames.Positive, Erlang.Tests.StandaloneTimeoutChecks.Positive);

Test(Erlang.Tests.StandaloneTimeoutNames.Refusal, Erlang.Tests.StandaloneTimeoutChecks.Refusal);



Test(Erlang.Tests.BeamWritableReceiveNames.AfterTest, Erlang.Tests.BeamWritableReceiveChecks.After);

Test(Erlang.Tests.BeamWritableReceiveNames.BeforeTest, Erlang.Tests.BeamWritableReceiveChecks.Before);

Test(Erlang.Tests.BeamWritableReceiveNames.RefuseTest, Erlang.Tests.BeamWritableReceiveChecks.Refuse);

Test(Erlang.Tests.DelayBinaryOriginalNames.Test, Erlang.Tests.DelayBinaryOriginalChecks.Run);

Test(Erlang.Tests.DelayBinaryOriginalNames.AdmissionTest, Erlang.Tests.DelayBinaryOriginalAdmission.Run);

Test(Erlang.Tests.BeamDelayBinaryNames.SafeTest, Erlang.Tests.BeamDelayBinaryChecks.Safe);

Test(Erlang.Tests.BeamDelayBinaryNames.OpaqueTest, Erlang.Tests.BeamDelayBinaryChecks.Opaque);

Test(Erlang.Tests.BeamDelayBinaryNames.JoinTest, Erlang.Tests.BeamDelayBinaryChecks.Join);

tests.Add((Erlang.Tests.EtsMatchOriginalNames.Test, Erlang.Tests.EtsMatchOriginalChecks.Run));



Test(Erlang.Tests.EtsMatchNames.ValuesTest, Erlang.Tests.EtsMatchChecks.Values);

Test(Erlang.Tests.EtsMatchNames.ErrorsTest, Erlang.Tests.EtsMatchChecks.Errors);

Test(Erlang.Tests.EtsMatchNames.ResourcesTest, Erlang.Tests.EtsMatchChecks.Resources);



tests.Add((Erlang.Tests.EtsLookupOriginalNames.Test, Erlang.Tests.EtsLookupOriginalChecks.Run));
tests.Add((Erlang.Tests.EtsTraversalOrderNames.Test, Erlang.Tests.EtsTraversalOrderChecks.Run));



tests.Add((Erlang.Tests.MessageQueueOriginalNames.Test, Erlang.Tests.MessageQueueOriginalChecks.Run));



Test(Erlang.Tests.EtsLookupElementNames.ValuesTest, Erlang.Tests.EtsLookupElementChecks.Values);

Test(Erlang.Tests.EtsLookupElementNames.ErrorsTest, Erlang.Tests.EtsLookupElementChecks.Errors);

Test(Erlang.Tests.EtsLookupElementNames.ResourcesTest, Erlang.Tests.EtsLookupElementChecks.Resources);

Test(Erlang.Tests.EtsLookupElementNames.BoundaryTest, Erlang.Tests.EtsLookupElementChecks.Boundary);

tests.Add((Erlang.Tests.UnicodeSkipOriginalNames.Test, Erlang.Tests.UnicodeSkipOriginalChecks.Run));



Test(Erlang.Tests.BeamUnicodeSkipNames.Success, Erlang.Tests.BeamUnicodeSkipChecks.Success);

Test(Erlang.Tests.BeamUnicodeSkipNames.Failure, Erlang.Tests.BeamUnicodeSkipChecks.Failure);

Test(Erlang.Tests.BeamUnicodeSkipNames.Admission, Erlang.Tests.BeamUnicodeSkipChecks.Admission);

tests.Add((Erlang.Tests.EtsConcurrencyOriginalNames.Test, Erlang.Tests.EtsConcurrencyOriginalChecks.Run));



Test(Erlang.Tests.EtsConcurrencyTestNames.FlagsTest, Erlang.Tests.EtsConcurrencyChecks.Flags);

Test(Erlang.Tests.EtsConcurrencyTestNames.InvalidTest, Erlang.Tests.EtsConcurrencyChecks.Invalid);

Test(Erlang.Tests.EtsCompressedTestNames.StorageTest, Erlang.Tests.EtsCompressedChecks.Storage);

Test(Erlang.Tests.EtsCompressedTestNames.LeaseTest, Erlang.Tests.EtsCompressedChecks.LeaseAndCancellation);

Test(Erlang.Tests.EtsCompressedTestNames.FunctionTest, Erlang.Tests.EtsCompressedChecks.FunctionsAndCensus);

Test(Erlang.Tests.EtsCompressedTestNames.CollectionTest, Erlang.Tests.EtsCompressedChecks.SourceRootsAndRelease);

Test(Erlang.Tests.EtsCodecCancellationNames.EncodeTest, Erlang.Tests.EtsCompressedChecks.MidEncodeCancellation442);

Test(Erlang.Tests.EtsCodecCancellationNames.DecodeTest, Erlang.Tests.EtsCompressedChecks.MidDecodeCancellation442);

Test(Erlang.Tests.EtsCodecCancellationNames.ForeignTest, Erlang.Tests.EtsCompressedChecks.ForeignOwners442);

Test(Erlang.Tests.EtsCompressedMutationsNames.Test, Erlang.Tests.EtsCompressedMutationsChecks.Run);

Test(Erlang.Tests.PortPumpTeardownNames.Test, Erlang.Tests.PortPumpTeardownChecks.Run);

Test(Erlang.Tests.EtsConcurrencyTestNames.ConcurrentTest, Erlang.Tests.EtsConcurrencyChecks.ConcurrentRoundTrip);

tests.Add((Erlang.Tests.CodeServerInteractiveNames.EmptyTest, Erlang.Tests.CodeServerInteractiveChecks.Empty));

tests.Add((Erlang.Tests.CodeServerInteractiveNames.AppTest, Erlang.Tests.CodeServerInteractiveChecks.App));



Test(Erlang.Tests.BeamLoaderDependenciesNames.Positive, Erlang.Tests.BeamLoaderDependenciesChecks.Declared);

Test(Erlang.Tests.BeamLoaderDependenciesNames.Undeclared, Erlang.Tests.BeamLoaderDependenciesChecks.Undeclared);

Test(Erlang.Tests.BeamLoaderDependenciesNames.Host, Erlang.Tests.BeamLoaderDependenciesChecks.Host);

Test(Erlang.Tests.BeamLoaderDependenciesNames.Foreign, Erlang.Tests.BeamLoaderDependenciesChecks.Foreign);

Test(Erlang.Tests.BeamLoaderDependenciesNames.Ended, Erlang.Tests.BeamLoaderDependenciesChecks.Ended);

Test(Erlang.Tests.BeamLoaderDependenciesNames.Nearest, Erlang.Tests.BeamLoaderDependenciesChecks.Nearest);



Test(Erlang.Tests.CodeServerBootstrapLifecycleNames.Test, Erlang.Tests.CodeServerBootstrapLifecycleChecks.Run);

Test(Erlang.Tests.BeamNifMarkersNames.ActualTest, Erlang.Tests.BeamNifMarkersChecks.ActualPrimFile);

Test(Erlang.Tests.BeamNifMarkersNames.VariantsTest, Erlang.Tests.BeamNifMarkersChecks.Variants);

Test(Erlang.Tests.BootstrapPidNames.Test, Erlang.Tests.BootstrapPidChecks.Run);

if (OperatingSystem.IsWindows())

    Test(Erlang.Tests.PrimFileEncodingOriginalNames.Test, Erlang.Tests.PrimFileEncodingOriginalChecks.Whole);

Test(Erlang.Tests.CodeServerRuntimeNames.Test, Erlang.Tests.CodeServerRuntimeChecks.Run);

Test(Erlang.Tests.MessageQueuePolicyNames.FlagsTest, Erlang.Tests.MessageQueuePolicyChecks.Flags);

Test(Erlang.Tests.MessageQueuePolicyNames.SpawnTest, Erlang.Tests.MessageQueuePolicyChecks.Spawn);

Test(Erlang.Tests.MessageQueuePolicyNames.InvalidTest, Erlang.Tests.MessageQueuePolicyChecks.Invalid);

Test(Erlang.Tests.InterpreterCodeNames.Test, Erlang.Tests.InterpreterCodeChecks.Run);

Test(Erlang.Tests.DebuggerDisabledTestNames.Test, Erlang.Tests.DebuggerDisabledChecks.Run);

Test(Erlang.Tests.ManagedCollectorsNames.AuthorityTest, Erlang.Tests.ManagedCollectorsChecks.Authority);

Test(Erlang.Tests.ManagedCollectorPrestartNames.Test, Erlang.Tests.ManagedCollectorPrestartChecks.Run);

Test(Erlang.Tests.ManagedCollectorsNames.ProtocolTest, Erlang.Tests.ManagedCollectorsChecks.Protocol);

Test(Erlang.Tests.ManagedCollectorsNames.ShutdownTest, Erlang.Tests.ManagedCollectorsChecks.Shutdown);

Test(Erlang.Tests.PersistentArenaHostNames.ValuesTest, Erlang.Tests.PersistentArenaValuesChecks.Run);

Test(Erlang.Tests.PersistentArenaHostNames.RetiredTest, Erlang.Tests.PersistentArenaRetirementChecks.Run);

Test(Erlang.Tests.PersistentArenaHostNames.RollbackTest, Erlang.Tests.PersistentArenaRollbackChecks.Run);

Test(Erlang.Tests.PersistentArenaHostNames.WeakTest, Erlang.Tests.PersistentArenaWeakChecks.Run);

Test(Erlang.Tests.PersistentArenaHostNames.WritersTest, Erlang.Tests.PersistentArenaWritersChecks.Run);

Test(Erlang.Tests.PersistentArenaHostNames.SlotsTest, Erlang.Tests.PersistentArenaSlotsChecks.Run);

Test(Erlang.Tests.PersistentEpochHostNames.PidTest, Erlang.Tests.PersistentEpochHostChecks.PidKey);

Test(Erlang.Tests.PersistentEpochHostNames.PortTest, Erlang.Tests.PersistentEpochHostChecks.PortKey);

Test(Erlang.Tests.PersistentEpochHostNames.ReferenceTest, Erlang.Tests.PersistentEpochHostChecks.ReferenceKey);

Test(Erlang.Tests.PersistentEpochHostNames.CreationTest, Erlang.Tests.PersistentEpochHostChecks.CreationReuse);

Test(Erlang.Tests.PersistentNativeNames.ImageTest, Erlang.Tests.PersistentNativeChecks.OriginalImage);

Test(Erlang.Tests.PersistentNativeNames.OwnerTest, Erlang.Tests.PersistentNativeChecks.Owner);

Test(Erlang.Tests.PersistentNativeNames.HaltHeldTest, Erlang.Tests.PersistentNativeChecks.HaltHeld);

Test(Erlang.Tests.PersistentNativeNames.InitHeldTest, Erlang.Tests.PersistentNativeChecks.InitializerHeld);

Test(Erlang.Tests.PersistentNativeNames.AmbientTest, Erlang.Tests.PersistentNativeAmbientChecks.Run);

Test(Erlang.Tests.BeamfileChunkNames.ValidTest, Erlang.Tests.BeamfileChunkChecks.Valid);

Test(Erlang.Tests.BeamfileChunkNames.MalformedTest, Erlang.Tests.BeamfileChunkChecks.Malformed);

Test(Erlang.Tests.BeamfileChunkNames.OwnerTest, Erlang.Tests.BeamfileChunkChecks.Owner);

Test(Erlang.Tests.BeamAtomOrderNames.Direct, Erlang.Tests.BeamAtomOrderChecks.Direct);
Test(Erlang.Tests.BeamAtomOrderNames.ErlangBif, Erlang.Tests.BeamAtomOrderChecks.ErlangBif);
Test(Erlang.Tests.BeamAtomOrderNames.InternalBif, Erlang.Tests.BeamAtomOrderChecks.InternalBif);
Test(Erlang.Tests.BeamAtomOrderNames.Policy, Erlang.Tests.BeamAtomOrderChecks.Policy);

Test(Erlang.Tests.CountersOriginalNames.Test, Erlang.Tests.CountersOriginalChecks.Run);

Test(Erlang.Tests.CountersHostNames.ValuesTest, Erlang.Tests.CountersHostChecks.Values);

Test(Erlang.Tests.CountersHostNames.UnusedInitializerTest, Erlang.Tests.CountersHostChecks.UnusedInitializer);

Test(Erlang.Tests.CountersHostNames.ConcurrencyTest, Erlang.Tests.CountersHostChecks.Concurrency);

Test(Erlang.Tests.CountersHostNames.GcTest, Erlang.Tests.CountersHostChecks.Gc);

Test(Erlang.Tests.CountersHostNames.CloseTest, Erlang.Tests.CountersHostChecks.Shutdown);

Test(Erlang.Tests.EtsReplaceTestNames.BindingTest, Erlang.Tests.EtsReplaceChecks.Binding);

Test(Erlang.Tests.EtsReplaceTestNames.BasicsTest, Erlang.Tests.EtsReplaceChecks.Basics);

Test(Erlang.Tests.EtsReplaceTestNames.MutableTest, Erlang.Tests.EtsReplaceChecks.Mutable);

Test(Erlang.Tests.EtsReplaceOriginalNames.Test, Erlang.Tests.EtsReplaceOriginalChecks.Run);

Test(Erlang.Tests.EtsInspectionTestNames.BindingTest, Erlang.Tests.EtsInspectionChecks.Binding);

Test(Erlang.Tests.EtsInspectionTestNames.PrivilegeTest, Erlang.Tests.EtsInspectionChecks.Privilege);

Test(Erlang.Tests.EtsInspectionTestNames.RawTest, Erlang.Tests.EtsInspectionChecks.Raw);

Test(Erlang.Tests.EtsInfoTestNames.BindingTest, Erlang.Tests.EtsInfoChecks.Binding);

Test(Erlang.Tests.EtsInfoTestNames.MemoryTest, Erlang.Tests.EtsInfoChecks.MemoryGraph);

Test(Erlang.Tests.EtsInfoTestNames.CensusTest, Erlang.Tests.EtsInfoChecks.CensusBoundaries);

Test(Erlang.Tests.EtsInfoOriginalNames.Test, Erlang.Tests.EtsInfoOriginalChecks.Run);

Test(Erlang.Tests.DirtyQueryOriginalNames.Test, Erlang.Tests.DirtyQueryOriginalChecks.Run);

Test(Erlang.Tests.CheckProcessCodeHostNames.BindingTest, Erlang.Tests.CheckProcessCodeHostChecks.Bindings);

Test(Erlang.Tests.CheckProcessCodeHostNames.OwnershipTest, Erlang.Tests.CheckProcessCodeHostChecks.Ownership);

Test(Erlang.Tests.CheckProcessCodeHostNames.ExitTest, Erlang.Tests.CheckProcessCodeHostChecks.Exit);

Test(Erlang.Tests.CheckProcessCodeOriginalNames.Test, Erlang.Tests.CheckProcessCodeOriginalChecks.Run);

Test(Erlang.Tests.ProcessAliveHostNames.BindingTest, Erlang.Tests.ProcessAliveHostChecks.Binding);

Test(Erlang.Tests.ProcessAliveHostNames.OrderingTest, Erlang.Tests.ProcessAliveHostChecks.Ordering);

Test(Erlang.Tests.ProcessAliveOriginalNames.Test, Erlang.Tests.ProcessAliveOriginalChecks.Run);

Test(Erlang.Tests.InternalProcessHostNames.StateTest, Erlang.Tests.InternalProcessHostChecks.StateAndReplies);

Test(Erlang.Tests.InternalProcessHostNames.SuspendTest, Erlang.Tests.InternalProcessHostChecks.Suspension);

Test(Erlang.Tests.InternalProcessHostNames.OwnerTest, Erlang.Tests.InternalProcessHostChecks.OwnersAndMonitor);

Test(Erlang.Tests.InternalProcessOriginalNames.Test, Erlang.Tests.InternalProcessOriginalChecks.Run);

Test(Erlang.Tests.InternalProcessHostNames.TerminationTest, Erlang.Tests.InternalProcessHostChecks.TerminationReplies);

Test(Erlang.Tests.InternalTraceOriginalNames.Test, Erlang.Tests.InternalTraceOriginalChecks.Run);

Test(Erlang.Tests.MailboxCompletionNames.Test, Erlang.Tests.MailboxCompletionChecks.Run);

Test(Erlang.Tests.ExportGlobalNames.Test, Erlang.Tests.ExportGlobalChecks.Run);

Test(Erlang.Tests.CodePurgerHostNames.TestRole, Erlang.Tests.CodePurgerHostChecks.RoleAndWindow);

Test(Erlang.Tests.CodePurgerHostNames.TestFence, Erlang.Tests.CodePurgerHostChecks.PrepareAbortFence);

Test(Erlang.Tests.CodePurgerHostNames.TestOnLoad, Erlang.Tests.CodePurgerHostChecks.OnLoadSavedOld);

Test(Erlang.Tests.CodePurgerHostNames.TestDeath, Erlang.Tests.CodePurgerHostChecks.OwnerDeath);

Test(Erlang.Tests.CodePurgerHostNames.TestShutdown, Erlang.Tests.CodePurgerHostChecks.Shutdown);

Test(Erlang.Tests.CodePurgerOriginalNames.Test, Erlang.Tests.CodePurgerOriginalChecks.Run);

Test(Erlang.Tests.DebugUniqueOriginalNames.Test, Erlang.Tests.DebugUniqueOriginalChecks.Run);

Test(Erlang.Tests.SpawnMonitorNames.LifeTest, Erlang.Tests.SpawnMonitorChecks.Lifetime);

Test(Erlang.Tests.SpawnMonitorNames.DemonitorTest, Erlang.Tests.SpawnMonitorChecks.Demonitor);

Test(Erlang.Tests.SpawnMonitorNames.AbandonTest, Erlang.Tests.SpawnMonitorChecks.Abandon);

Test(Erlang.Tests.SpawnMonitorOriginalNames.Test, Erlang.Tests.SpawnMonitorOriginalChecks.Run);

Test(Erlang.Tests.EtsCounterHintsOriginalNames.Test, Erlang.Tests.EtsCounterHintsOriginalChecks.Run);

Test(Erlang.Tests.EtsCompressedOriginalNames.Test, Erlang.Tests.EtsCompressedOriginalChecks.Run);

Test(Erlang.Tests.DebugUniqueHostNames.Isolation, Erlang.Tests.DebugUniqueHostChecks.Isolation);

Test(Erlang.Tests.DebugUniqueHostNames.Parallel, Erlang.Tests.DebugUniqueHostChecks.Parallel);

Test(Erlang.Tests.DistSpawnOriginalNames.Test, Erlang.Tests.DistSpawnOriginalChecks.Run);

Test(Erlang.Tests.AllocatorGatherOriginalNames.Test, Erlang.Tests.AllocatorGatherOriginalChecks.Run);

Test(Erlang.Tests.AllocatorGatherHostNames.HistTest, Erlang.Tests.AllocatorGatherHostChecks.NifSpans);

Test(Erlang.Tests.AllocatorGatherHostNames.ArrayTest, Erlang.Tests.AllocatorGatherHostChecks.ArrayAndPersistent);

Test(Erlang.Tests.AllocatorGatherHostNames.RetirementTest, Erlang.Tests.AllocatorGatherHostChecks.PhysicalRetirement);

Test(Erlang.Tests.DistChannelHostNames.SameTest, Erlang.Tests.DistChannelHostChecks.Same);

Test(Erlang.Tests.DistChannelHostNames.CrossTest, Erlang.Tests.DistChannelHostChecks.Cross);

Test(Erlang.Tests.DistChannelHostNames.GenerationTest, Erlang.Tests.DistChannelHostChecks.Generation);

Test(Erlang.Tests.DistChannelHostNames.LegacyTest, Erlang.Tests.DistChannelHostChecks.Legacy);

Test(Erlang.Tests.DistChannelOriginalNames.Test, Erlang.Tests.DistChannelOriginalChecks.Run);

Test(Erlang.Tests.DistSpawnHostNames.ErrorTest, Erlang.Tests.DistSpawnHostChecks.Errors);

Test(Erlang.Tests.DistSpawnHostNames.RoundTripTest, Erlang.Tests.DistSpawnHostChecks.RoundTrip);

Test(Erlang.Tests.DistSpawnHostNames.FrontierTest, Erlang.Tests.DistSpawnHostChecks.Frontier);

Test(Erlang.Tests.DistSpawnHostNames.AsyncTest, Erlang.Tests.DistSpawnHostChecks.AsyncBusy);

Test(Erlang.Tests.DistributionProfileOriginalNames.Test, Erlang.Tests.DistributionProfileOriginalChecks.Run);

Test(Erlang.Tests.DebugDispatchTestNames.Test, Erlang.Tests.DebugDispatchChecks.Run);

Test(Erlang.Tests.DebugDispatchOriginalNames.Test, Erlang.Tests.DebugDispatchOriginalChecks.Run);

Test(Erlang.Tests.DebugDispatchTestNames.CloseTest, Erlang.Tests.DebugDispatchLifecycleChecks.Run);

Test(Erlang.Tests.DistributionProfileNames.BindingTest, Erlang.Tests.DistributionProfileChecks.Binding);

Test(Erlang.Tests.DistributionProfileNames.CodecTest, Erlang.Tests.DistributionProfileChecks.Codec);

Test(Erlang.Tests.DistributionProfileNames.SourceTest, Erlang.Tests.DistributionProfileChecks.OriginalReaders);

Test(Erlang.Tests.HamtIndexHostNames.Graph, Erlang.Tests.HamtIndexHostChecks.Graph);

Test(Erlang.Tests.HamtIndexHostNames.Lifetime, Erlang.Tests.HamtIndexHostChecks.Lifetime);

Test(Erlang.Tests.HamtIndexHostNames.Close, Erlang.Tests.HamtIndexHostChecks.Close);

Test(Erlang.Tests.ActorControlOwnerNames.Test, Erlang.Tests.ActorControlOwnerChecks.Exclusion);

Test(Erlang.Tests.SystemTaskOwnerNames.BindingTest, Erlang.Tests.SystemTaskOwnerChecks.Binding);

Test(Erlang.Tests.SystemTaskOwnerNames.PriorityTest, Erlang.Tests.SystemTaskOwnerChecks.Priority);

Test(Erlang.Tests.SystemTaskOwnerNames.DeathTest, Erlang.Tests.SystemTaskOwnerChecks.Death);

Test(Erlang.Tests.SystemTaskOwnerNames.DirtyTest, Erlang.Tests.SystemTaskOwnerChecks.DirtySignals);

Test(Erlang.Tests.HamtNativeTestNames.Graph, Erlang.Tests.HamtNativeChecks.Graph);

Test(Erlang.Tests.HamtNativeTestNames.Types, Erlang.Tests.HamtNativeChecks.Types);

Test(Erlang.Tests.HamtOriginalNames.Test, Erlang.Tests.HamtOriginalChecks.Run);

Test(Erlang.Tests.InternalPortLoaderHostNames.StatusTest, Erlang.Tests.InternalPortLoaderHostChecks.StatusAndOwner);

Test(Erlang.Tests.InternalPortLoaderHostNames.PrepareTest, Erlang.Tests.InternalPortLoaderHostChecks.PreparedImage);

Test(Erlang.Tests.InternalSpawnRequestHostNames.StatusTest, Erlang.Tests.InternalSpawnRequestHostChecks.StatusAndOwner);

Test(Erlang.Tests.InternalSpawnRequestHostNames.AbandonTest, Erlang.Tests.InternalSpawnRequestHostChecks.Abandonment);

Test(Erlang.Tests.InternalSpawnRequestHostNames.OwnerTest, Erlang.Tests.InternalSpawnRequestHostChecks.OwnerDeath);

Test(Erlang.Tests.InternalSpawnOriginalNames.Test, Erlang.Tests.InternalSpawnOriginalChecks.Run);

Test(Erlang.Tests.InternalTextAuxHostNames.TextTest, Erlang.Tests.InternalTextAuxHostChecks.TextBudget);

Test(Erlang.Tests.InternalTextAuxHostNames.OwnerTest, Erlang.Tests.InternalTextAuxHostChecks.OwnerAndFailure);

Test(Erlang.Tests.InternalTextAuxHostNames.AuxiliaryTest, Erlang.Tests.InternalTextAuxHostChecks.AuxiliaryParticipants);

Test(Erlang.Tests.InternalTextAuxOriginalNames.Test, Erlang.Tests.InternalTextAuxOriginalChecks.Run);

Test(Erlang.Tests.InternalSystemCheckHostNames.StatusTest, Erlang.Tests.InternalSystemCheckHostChecks.StatusAndOwner);

Test(Erlang.Tests.InternalSystemCheckHostNames.AckTest, Erlang.Tests.InternalSystemCheckHostChecks.ActualAcks);

Test(Erlang.Tests.InternalSystemCheckHostNames.CancelTest, Erlang.Tests.InternalSystemCheckHostChecks.CallerExitJoin);

Test(Erlang.Tests.InternalSystemCheckOriginalNames.Test, Erlang.Tests.InternalSystemCheckOriginalChecks.Run);

Test(Erlang.Tests.SystemTasksOriginalNames.Test, Erlang.Tests.SystemTasksOriginalChecks.Run);

Test(Erlang.Tests.ExportGlobalOriginalNames.Test, Erlang.Tests.ExportGlobalOriginalChecks.Run);

Test(

    Erlang.Tests.InternalGarbageCollectionHostNames.KernelTest,

    Erlang.Tests.InternalGarbageCollectionHostChecks.Kernel

);

Test(

    Erlang.Tests.InternalGarbageCollectionHostNames.BindingTest,

    Erlang.Tests.InternalGarbageCollectionHostChecks.Binding

);

Test(Erlang.Tests.InternalGcOriginalNames.Test, Erlang.Tests.InternalGcOriginalChecks.Run);



Test(Erlang.Tests.InternalMonitorHostNames.Test, Erlang.Tests.InternalMonitorHostChecks.Run);



Test(Erlang.Tests.TraceOriginIdentityNames.IdentityTest, Erlang.Tests.TraceOriginIdentityChecks.Identity);

Test(Erlang.Tests.TraceOriginIdentityNames.OriginTest, Erlang.Tests.TraceOriginIdentityChecks.Origin);



Test(Erlang.Tests.InternalTraceHostNames.EventsTest, Erlang.Tests.InternalTraceHostChecks.Events);

Test(Erlang.Tests.InternalTraceHostNames.CallsTest, Erlang.Tests.InternalTraceHostChecks.Calls);

Test(Erlang.Tests.InternalTraceHostNames.LifetimeTest, Erlang.Tests.InternalTraceHostChecks.Lifetime);



Test(Erlang.Tests.MapKeysOriginalNames.StorageTest, Erlang.Tests.MapKeysHostChecks.Storage);

Test(Erlang.Tests.MapKeysOriginalNames.OwnerTest, Erlang.Tests.MapKeysHostChecks.Ownership);

Test(Erlang.Tests.MapKeysOriginalNames.Test, Erlang.Tests.MapKeysOriginalChecks.Run);

Test(

    Erlang.Tests.DebugDirtyAtomicsNames.ValueCase,

    Erlang.Tests.DebugDirtyAtomicsChecks.CopiedWrapperSurvivesSourceDrop

);

Test(Erlang.Tests.DebugDirtyAtomicsNames.ForeignCase, Erlang.Tests.DebugDirtyAtomicsChecks.ForeignBeforeStale);

Test(Erlang.Tests.DebugDirtyOriginalNames.Test, Erlang.Tests.DebugDirtyOriginalChecks.Run);

Test(Erlang.Tests.DebugDirtyTestNames.Values, Erlang.Tests.DebugDirtyChecks.Values);

Test(Erlang.Tests.DebugDirtyTestNames.Copies, Erlang.Tests.DebugDirtyChecks.Copies);

Test(Erlang.Tests.DebugDirtyTestNames.Reschedule, Erlang.Tests.DebugDirtyChecks.Reschedule);

Test(Erlang.Tests.DebugDirtyTestNames.Messages, Erlang.Tests.DebugDirtyChecks.Messages);

Test(Erlang.Tests.DebugDirtyTestNames.Exiting, Erlang.Tests.DebugDirtyChecks.Exiting);

Test(Erlang.Tests.DebugDirtyTestNames.Binding, Erlang.Tests.DebugDirtyChecks.Binding);

Test(Erlang.Tests.DebugSharingTestNames.Graph, Erlang.Tests.DebugSharingChecks.Graph);

Test(Erlang.Tests.DebugSharingTestNames.Storage, Erlang.Tests.DebugSharingChecks.Storage);

Test(Erlang.Tests.DebugSharingTestNames.Functions, Erlang.Tests.DebugSharingChecks.Functions);

Test(Erlang.Tests.DebugSharingTestNames.Source, Erlang.Tests.DebugSharingChecks.Source);

Test(Erlang.Tests.DebugSharingTestNames.Binding, Erlang.Tests.DebugSharingChecks.Binding);

Test(Erlang.Tests.DebugSharingOriginalNames.Test, Erlang.Tests.DebugSharingOriginalChecks.Run);

Test(Erlang.Tests.DebugCodeTestNames.Owner, Erlang.Tests.DebugCodeChecks.Owner);

Test(Erlang.Tests.DebugCodeTestNames.Values, Erlang.Tests.DebugCodeChecks.Values);

Test(Erlang.Tests.DebugCodeOriginalNames.Test, Erlang.Tests.DebugCodeOriginalChecks.Run);

Test(Erlang.Tests.DistDecodeTestNames.CacheTest, Erlang.Tests.DistDecodeChecks.Cache);

Test(Erlang.Tests.DistDecodeTestNames.EpochTest, Erlang.Tests.DistDecodeChecks.Epoch);

Test(Erlang.Tests.DistDecodeTestNames.LocalTest, Erlang.Tests.DistDecodeChecks.Local);

Test(Erlang.Tests.DistDecodeTestNames.OwnerTest, Erlang.Tests.DistDecodeChecks.Owner);

Test(Erlang.Tests.DistDecodeTestNames.RawAtomTest, Erlang.Tests.DistDecodeChecks.RawAtom);

Test(Erlang.Tests.LocalFunctionScalarsNames.LocalTest, Erlang.Tests.LocalFunctionScalarsChecks.Local);

Test(Erlang.Tests.LocalFunctionScalarsNames.ExportTest, Erlang.Tests.LocalFunctionScalarsChecks.Export);

Test(Erlang.Tests.BeamfileMd5HostNames.RawTest, Erlang.Tests.BeamfileMd5HostChecks.Raw);

Test(Erlang.Tests.BeamfileMd5HostNames.OwnerTest, Erlang.Tests.BeamfileMd5HostChecks.Owner);

Test(Erlang.Tests.BeamfileMd5HostNames.LiteralTest, Erlang.Tests.BeamfileMd5HostChecks.Literals);

Test(Erlang.Tests.BeamfileMd5WidthOriginalNames.Test, Erlang.Tests.BeamfileMd5WidthOriginalChecks.Run);

Test(Erlang.Tests.BeamfileMd5OriginalNames.Test, Erlang.Tests.BeamfileMd5OriginalChecks.Run);

Test(Erlang.Tests.DistDecodeOriginalNames.Test, Erlang.Tests.DistDecodeOriginalChecks.Run);

Test(Erlang.Tests.DirtyQueryTestNames.CpuTest, Erlang.Tests.DirtyQueryChecks.Cpu);

Test(Erlang.Tests.DirtyQueryTestNames.IoTest, Erlang.Tests.DirtyQueryChecks.Io);

Test(Erlang.Tests.DirtyQueryTestNames.BindingTest, Erlang.Tests.DirtyQueryChecks.Binding);

Test(Erlang.Tests.EtsCursorEndNames.Test, Erlang.Tests.EtsCursorEndChecks.Run);

Test(Erlang.Tests.EtsCursorsNames.Binding, Erlang.Tests.EtsCursorsChecks.Binding);

Test(Erlang.Tests.EtsCursorsNames.Tree, Erlang.Tests.EtsCursorsChecks.Tree);

Test(Erlang.Tests.EtsCursorsNames.Hash, Erlang.Tests.EtsCursorsChecks.Hash);

Test(Erlang.Tests.EtsCursorsNames.Mutable, Erlang.Tests.EtsCursorsChecks.Mutable);

Test(Erlang.Tests.EtsCursorsOriginalNames.Test, Erlang.Tests.EtsCursorsOriginalChecks.Run);

Test(Erlang.Tests.MatchSpecLeafOriginalNames.Test, Erlang.Tests.MatchSpecLeafOriginalChecks.Run);

Test(Erlang.Tests.EtsIndexTestNames.Binding, Erlang.Tests.EtsIndexChecks.Binding);

Test(Erlang.Tests.EtsIndexTestNames.Buckets, Erlang.Tests.EtsIndexChecks.Buckets);

Test(Erlang.Tests.EtsIndexTestNames.ExactIntegerKeys, Erlang.Tests.EtsIndexChecks.ExactIntegerKeys);

Test(Erlang.Tests.EtsIndexTestNames.Fixed, Erlang.Tests.EtsIndexChecks.Fixed);

Test(Erlang.Tests.EtsIndexTestNames.Death, Erlang.Tests.EtsIndexChecks.Death);

Test(Erlang.Tests.EtsIndexTestNames.Mutations, Erlang.Tests.EtsIndexChecks.Mutations);

Test(Erlang.Tests.EtsIndexOriginalNames.Test, Erlang.Tests.EtsIndexOriginalChecks.Run);

Test(Erlang.Tests.EtsAllTestNames.Binding, Erlang.Tests.EtsAllChecks.Binding);

Test(Erlang.Tests.EtsAllTestNames.Directory, Erlang.Tests.EtsAllChecks.Directory);

Test(Erlang.Tests.EtsAllTestNames.Auxiliary, Erlang.Tests.EtsAllChecks.Auxiliary);

Test(Erlang.Tests.EtsAllTestNames.Close, Erlang.Tests.EtsAllChecks.Close);

Test(Erlang.Tests.EtsAllOriginalNames.Test, Erlang.Tests.EtsAllOriginalChecks.Run);

Erlang.Tests.DirtyCpuOnlineChecks.Register(Test);
Test(Erlang.Tests.DirtyNativeTestNames.Lanes, Erlang.Tests.DirtyNativeChecks.Lanes);



Test(Erlang.Tests.DirtyNativeTestNames.Cancellation, Erlang.Tests.DirtyNativeChecks.Cancellation);



Test(Erlang.Tests.DirtyNativeTestNames.Close, Erlang.Tests.DirtyNativeChecks.Close);



Test(Erlang.Tests.DirtyNativeTestNames.Roots, Erlang.Tests.DirtyNativeChecks.Roots);



Test(Erlang.Tests.DirtyNativeTestNames.Shutdown, Erlang.Tests.DirtyNativeChecks.Shutdown);



Test(Erlang.Tests.DebugDirtyRoutingNames.Test, Erlang.Tests.DebugDirtyRoutingChecks.Run);



Test(Erlang.Tests.DebugLoggerLivenessNames.Test, Erlang.Tests.DebugLoggerLivenessChecks.Run);



Test(Erlang.Tests.DebugInternalTestNames.SourceTest, Erlang.Tests.DebugInternalChecks.Source);





Test(Erlang.Tests.DebugInternalTestNames.OwnerTest, Erlang.Tests.DebugInternalChecks.Owner);





Test(Erlang.Tests.DebugInternalTestNames.WarningTest, Erlang.Tests.DebugInternalChecks.Warning);





Test(Erlang.Tests.DebugInternalOriginalNames.Test, Erlang.Tests.DebugInternalOriginalChecks.Run);





Test(Erlang.Tests.DebugSameHostNames.SourceTest, Erlang.Tests.DebugSameHostChecks.Source);



Test(Erlang.Tests.DebugSameHostNames.OwnerTest, Erlang.Tests.DebugSameHostChecks.Owner);



Test(Erlang.Tests.DebugSameOriginalNames.Test, Erlang.Tests.DebugSameOriginalChecks.Run);



Test(Erlang.Tests.DebugUnalignedNames.SourceTest, Erlang.Tests.DebugUnalignedChecks.Source);



Test(Erlang.Tests.DebugUnalignedNames.OwnerTest, Erlang.Tests.DebugUnalignedChecks.Owner);



Test(Erlang.Tests.DebugUnalignedOriginalNames.Test, Erlang.Tests.DebugUnalignedOriginalChecks.Run);





Test(Erlang.Tests.DebugLocksNames.SourceTest, Erlang.Tests.DebugLocksChecks.Source);

Test(Erlang.Tests.DebugLocksNames.OwnerTest, Erlang.Tests.DebugLocksChecks.Owner);

Test(Erlang.Tests.DebugLocksOriginalNames.Test, Erlang.Tests.DebugLocksOriginalChecks.Run);

Test(Erlang.Tests.EtsCompiledOriginalNames.StrictTest, Erlang.Tests.EtsCompiledOriginalChecks.Strict);

Test(Erlang.Tests.EtsCompiledOriginalNames.OwnTest, Erlang.Tests.EtsCompiledOriginalChecks.Own);

Test(Erlang.Tests.InternalOwnerHostNames.ResetTest, Erlang.Tests.InternalOwnerHostChecks.Reset);

Test(Erlang.Tests.InternalOwnerHostNames.CursorTest, Erlang.Tests.InternalOwnerHostChecks.Cursor);

Test(Erlang.Tests.InternalOwnerOriginalNames.Test, Erlang.Tests.InternalOwnerOriginalChecks.Run);

Test(Erlang.Tests.EtsNewHeirOriginalNames.Test, Erlang.Tests.EtsNewHeirOriginalChecks.Run);

Test(Erlang.Tests.EtsNewHeirNames.Lifetime, Erlang.Tests.EtsNewHeirChecks.Lifetime);

Test(Erlang.Tests.EtsNewHeirNames.Rollback, Erlang.Tests.EtsNewHeirChecks.Rollback);

Test(Erlang.Tests.EtsCompiledTestNames.BasicTest, Erlang.Tests.EtsCompiledChecks.Basic);

Test(Erlang.Tests.EtsCompiledTestNames.CanonicalTest, Erlang.Tests.EtsCompiledChecks.Canonical);

Test(Erlang.Tests.EtsCompiledTestNames.TrapTest, Erlang.Tests.EtsCompiledChecks.Trap);

Test(Erlang.Tests.EtsCompiledTestNames.OwnerTest, Erlang.Tests.EtsCompiledOwnerChecks.Run);

Test(Erlang.Tests.EtsCompiledTestNames.LifetimeTest, Erlang.Tests.EtsCompiledLifetimeChecks.Run);

Test(Erlang.Tests.EtsHeirHostNames.Lifetime, Erlang.Tests.EtsHeirHostChecks.Lifetime);

Test(Erlang.Tests.EtsHeirHostNames.AtomicQueue, Erlang.Tests.EtsHeirHostChecks.AtomicQueue);

Test(Erlang.Tests.EtsHeirHostNames.DeadHeir, Erlang.Tests.EtsHeirHostChecks.DeadHeir);

Test(Erlang.Tests.EtsHeirHostNames.Options, Erlang.Tests.EtsHeirHostChecks.Options);

Test(Erlang.Tests.EtsHeirHostNames.Monitor, Erlang.Tests.EtsHeirMonitorChecks.Run);

Test(Erlang.Tests.EtsHeirHostNames.Lease, Erlang.Tests.EtsHeirLeaseChecks.Run);

Test(Erlang.Tests.EtsHeirHostNames.Deferred, Erlang.Tests.EtsHeirDeferredChecks.Run);

Test(Erlang.Tests.EtsHeirOriginalNames.Test, Erlang.Tests.EtsHeirOriginalChecks.Run);

Test(Erlang.Tests.EtsRenameHostNames.Basics, Erlang.Tests.EtsRenameHostChecks.Basics);

Test(Erlang.Tests.EtsRenameHostNames.Access, Erlang.Tests.EtsRenameHostChecks.Access);

Test(Erlang.Tests.EtsRenameHostNames.RetiredName, Erlang.Tests.EtsRenameHostChecks.RetiredName);

Test(Erlang.Tests.EtsRenameHostNames.Admission, Erlang.Tests.EtsRenameHostChecks.Admission);

Test(Erlang.Tests.EtsRenameOriginalNames.Test, Erlang.Tests.EtsRenameOriginalChecks.Run);

Test(Erlang.Tests.BeamfileChunkOriginalNames.Test, Erlang.Tests.BeamfileChunkOriginalChecks.Run);

Test(Erlang.Tests.DebuggerOriginalNames.Test, Erlang.Tests.DebuggerOriginalChecks.Default);

Test(Erlang.Tests.StrictChainNames.OrderTest, Erlang.Tests.StrictChainChecks.OrderAndMixedImports);

Test(Erlang.Tests.StrictChainNames.RefusalTest, Erlang.Tests.StrictChainChecks.Refusals);

Test(Erlang.Tests.StrictChainNames.PreCanceledTest, Erlang.Tests.StrictChainChecks.PreCanceled);

Test(Erlang.Tests.StrictChainNames.HeldTest, Erlang.Tests.StrictChainChecks.CancelActualBlockedCallback);

Test(Erlang.Tests.PrimFileEncodingTestNames.RoutingTest, Erlang.Tests.PrimFileEncodingChecks.Routing);

Test(Erlang.Tests.PrimFileEncodingTestNames.WordTest, Erlang.Tests.PrimFileEncodingChecks.Words);

Test(Erlang.Tests.PrimFileEncodingTestNames.NormalizeTest, Erlang.Tests.PrimFileEncodingChecks.NormalizeSource);

Test(Erlang.Tests.PrimFileWindowsHostNames.Test, Erlang.Tests.PrimFileWindowsHostChecks.Run);

tests.Add((Erlang.Tests.NativeProviderNames.DefaultTest, Erlang.Tests.NativeProviderChecks.DefaultUnchanged));

tests.Add((Erlang.Tests.NativeProviderNames.ActualTest, Erlang.Tests.NativeProviderChecks.ConfiguredActual));

tests.Add((Erlang.Tests.NativeProviderNames.InvalidTest, Erlang.Tests.NativeProviderChecks.InvalidAndForeign));

tests.Add((Erlang.Tests.NativeProviderNames.SourceTest, Erlang.Tests.NativeProviderChecks.ExistingSourceRefused));

tests.Add((Erlang.Tests.NativeProviderNames.DriftTest, Erlang.Tests.NativeProviderChecks.IdempotentAndDriftRefused));

tests.Add((Erlang.Tests.NativeProviderNames.RollbackTest, Erlang.Tests.NativeProviderChecks.OuterRollback));

tests.Add((Erlang.Tests.NativeProviderNames.StubTest, Erlang.Tests.NativeProviderChecks.WholeStubRefused));

tests.Add((Erlang.Tests.NativeProviderNames.LifecycleTest, Erlang.Tests.NativeProviderChecks.Lifecycle));

tests.Add((Erlang.Tests.NativeProviderNames.FactoryTest, Erlang.Tests.NativeProviderChecks.FactoryGuards));

tests.Add((Erlang.Tests.NativeProviderNames.ConsumerTest, Erlang.Tests.NativeProviderConsumerChecks.Run));



Test(Erlang.Tests.EtsSelectOriginalNames.Test, Erlang.Tests.EtsSelectOriginalChecks.Whole);

Test(Erlang.Tests.EtsSelectNames.GeneralTest, Erlang.Tests.EtsSelectChecks.General);

Test(Erlang.Tests.EtsSelectNames.ErrorTest, Erlang.Tests.EtsSelectChecks.Errors);

Test(Erlang.Tests.EtsSelectNames.CopyTest, Erlang.Tests.EtsSelectChecks.DetachedFunction);

Test(Erlang.Tests.PersistentLifecycleNames.Test, Erlang.Tests.PersistentLifecycleChecks.Whole);



Test(Erlang.Tests.EtsKernelOriginalNames.Test, Erlang.Tests.EtsKernelOriginalChecks.Whole);

Test(

    Erlang.Tests.PersistentTermHostNames.ValueTest,

    Erlang.Tests.PersistentTermHostChecks.ExactValues

);

Test(

    Erlang.Tests.PersistentTermHostNames.LifetimeTest,

    Erlang.Tests.PersistentTermHostChecks.ProcessIndependentAndAtomicNew

);

Test(

    Erlang.Tests.PersistentTermHostNames.LeaseTest,

    Erlang.Tests.PersistentTermHostChecks.RetiredReaderAndClose

);

Test(

    Erlang.Tests.FunEntryPublicationNames.HistoryTest,

    Erlang.Tests.FunEntryPublicationChecks.History

);

Test(

    Erlang.Tests.FunEntryPublicationNames.PreflightTest,

    Erlang.Tests.FunEntryPublicationChecks.Preflight

);

Test(

    Erlang.Tests.FunEntryPublicationNames.ConcurrencyTest,

    Erlang.Tests.FunEntryPublicationChecks.LockOrder

);

Test(Erlang.Tests.EtsKeyKernelNames.DefaultTest, Erlang.Tests.EtsKeyKernelChecks.CodeServerDefaultVectors);

Test(Erlang.Tests.EtsKeyKernelNames.KindsTest, Erlang.Tests.EtsKeyKernelChecks.FourFamiliesAndAtomicBatch);

Test(Erlang.Tests.EtsKeyKernelNames.AccessTest, Erlang.Tests.EtsKeyKernelChecks.ProtectionAndPublicDelete);



Test(

    Erlang.Tests.OwnedFunctionOriginalNames.Test,

    Erlang.Tests.OwnedFunctionOriginalChecks.Whole

);

Test(

    Erlang.Tests.GuestStoredFunctionNames.AstTest,

    Erlang.Tests.GuestStoredFunctionChecks.SourceAndExternal

);

Test(

    Erlang.Tests.GuestStoredFunctionNames.RestoredTest,

    Erlang.Tests.GuestStoredFunctionChecks.RestoredHasNoReadCallback

);

Test(

    Erlang.Tests.GuestStoredFunctionNames.BeamTest,

    Erlang.Tests.GuestStoredFunctionChecks.OriginalBeamRestored

);

Test(Erlang.Tests.EtsRetirementNames.OwnerTest, Erlang.Tests.EtsRetirementChecks.OwnerDown);

Test(Erlang.Tests.EtsRetirementNames.DeleteTest, Erlang.Tests.EtsRetirementChecks.ExplicitDelete);

Test(Erlang.Tests.EtsRetirementNames.LeaseTest, Erlang.Tests.EtsRetirementChecks.SparseAndReader);

Test(Erlang.Tests.EtsRetirementNames.ShutdownTest, Erlang.Tests.EtsRetirementChecks.GlobalShutdown);

Test(

    Erlang.Tests.BeamStoredFunctionNames.GraphTest,

    Erlang.Tests.BeamStoredFunctionChecks.GraphAndAuthenticity

);

Test(

    Erlang.Tests.BeamStoredFunctionNames.PurgeTest,

    Erlang.Tests.BeamStoredFunctionChecks.OriginalImageAndPurge

);

Test(Erlang.Tests.EtsPayloadDropNames.LeaseTest, Erlang.Tests.EtsPayloadDropChecks.LastReadLeaseRoots);

Test(Erlang.Tests.EtsPayloadDropNames.CopyTest, Erlang.Tests.EtsPayloadDropChecks.CopyOutRoots);

Test(

    Erlang.Tests.EtsFoundationNames.GraphTest,

    Erlang.Tests.EtsFoundationChecks.DetachedGraphAndRollback

);

Test(

    Erlang.Tests.EtsFoundationNames.LifetimeTest,

    Erlang.Tests.EtsFoundationChecks.IdentityAndOwnerDeath

);

Test(

    Erlang.Tests.EtsFoundationNames.ResourceTest,

    Erlang.Tests.EtsFoundationChecks.ResourceRetentionAndReadLease

);

Test(

    Erlang.Tests.EtsFoundationNames.CancellationTest,

    Erlang.Tests.EtsFoundationChecks.CancellationCloseAndHalt

);

Test(

    Erlang.Tests.IoPrintableOriginalNames.DefaultTest,

    Erlang.Tests.IoPrintableOriginalChecks.Default

);

Test(

    Erlang.Tests.IoPrintableOriginalNames.Latin1Test,

    Erlang.Tests.IoPrintableOriginalChecks.Latin1

);

Test(

    Erlang.Tests.IoPrintableOriginalNames.UnicodeTest,

    Erlang.Tests.IoPrintableOriginalChecks.Unicode

);

Test(

    Erlang.Tests.IoPrintableRangeNames.Test,

    Erlang.Tests.IoPrintableRangeChecks.Run

);

Test(

    Erlang.Tests.IdentifierLifetimeHostNames.PidTest,

    Erlang.Tests.IdentifierLifetimeHostChecks.PidLifetime

);



Test(

    Erlang.Tests.IdentifierLifetimeHostNames.PortTest,

    Erlang.Tests.IdentifierLifetimeHostChecks.PortLifetime

);



Test(

    Erlang.Tests.IdentifierLifetimeHostNames.ReferenceTest,

    Erlang.Tests.IdentifierLifetimeHostChecks.ReferenceLifetime

);



Test(

    Erlang.Tests.IdentifierLifetimeHostNames.FunctionTest,

    Erlang.Tests.IdentifierLifetimeHostChecks.NestedFunctionLifetime

);



Test(

    Erlang.Tests.IdentifierLifetimeHostNames.DomainTest,

    Erlang.Tests.IdentifierLifetimeHostChecks.LocalForeignAndClosedRoots

);



Test(

    Erlang.Tests.IdentifierLifetimeHostNames.ConcurrentTest,

    Erlang.Tests.IdentifierLifetimeHostChecks.ConcurrentIdentityAndImportChurn

);



Test(

    Erlang.Tests.IdentifierOriginalNames.PidTest,

    Erlang.Tests.IdentifierOriginalChecks.PidWhole

);

Test(

    Erlang.Tests.IdentifierOriginalNames.PortTest,

    Erlang.Tests.IdentifierOriginalChecks.PortWhole

);

Test(

    Erlang.Tests.IdentifierOriginalNames.ReferenceTest,

    Erlang.Tests.IdentifierOriginalChecks.ReferenceWhole

);

Test(

    Erlang.Tests.IdentifierOriginalNames.FunctionPidTest,

    Erlang.Tests.IdentifierOriginalChecks.FunctionPidWhole

);

Test(

    Erlang.Tests.IdentifierOriginalNames.NestedFunctionReferenceTest,

    Erlang.Tests.IdentifierOriginalChecks.NestedFunctionReferenceWhole

);

Test(

    Erlang.Tests.MapHashRetentionHostNames.ScalarTest,

    Erlang.Tests.MapHashRetentionHostChecks.ScalarsAndEpochs

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.NestedTest,

    Erlang.Tests.MapHashRetentionHostChecks.NormalOrderAndNestedEnvironment

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.ForeignTest,

    Erlang.Tests.MapHashRetentionHostChecks.LocalForeignAndCapturedSnapshot

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.ClosedTest,

    Erlang.Tests.MapHashRetentionHostChecks.CloseAndRelease

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.WeakTest,

    Erlang.Tests.MapHashRetentionHostChecks.WeakKeysAndChurn

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.ConcurrentTest,

    Erlang.Tests.MapHashRetentionHostChecks.ConcurrentScopes

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.PidTest,

    Erlang.Tests.MapHashRetentionHostChecks.HeldPid

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.PortTest,

    Erlang.Tests.MapHashRetentionHostChecks.HeldPort

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.ReferenceTest,

    Erlang.Tests.MapHashRetentionHostChecks.HeldReference

);



Test(

    Erlang.Tests.MapHashRetentionHostNames.FunctionTest,

    Erlang.Tests.MapHashRetentionHostChecks.HeldFunction

);





Test(

    Erlang.Tests.IdentifierObservationShutdownHostNames.DisposeWithMonitorAndLinkTest,

    Erlang.Tests.IdentifierObservationShutdownHostChecks.DisposeWithMonitorAndLink

);

Test(

    Erlang.Tests.IdentifierObservationShutdownHostNames.InitializerDeathWithMonitorAndLinkTest,

    Erlang.Tests.IdentifierObservationShutdownHostChecks.InitializerDeathWithMonitorAndLink

);

Test(

    Erlang.Tests.IdentifierObservationShutdownHostNames.HaltWithLiveCallbacksTest,

    Erlang.Tests.IdentifierObservationShutdownHostChecks.HaltWithLiveCallbacks

);

Test(

    Erlang.Tests.IdentifierObservationShutdownHostNames.ClosedPublicationRaceTest,

    Erlang.Tests.IdentifierObservationResolverHostChecks.ClosedPublicationRace

);

Test(

    Erlang.Tests.IdentifierObservationShutdownHostNames.UnexpectedOpenResolverErrorTest,

    Erlang.Tests.IdentifierObservationResolverHostChecks.UnexpectedOpenResolverError

);

Test(

    Erlang.Tests.DistributionOriginalNames.CoreTest,

    Erlang.Tests.DistributionOriginalChecks.CorePortable

);

Test(

    Erlang.Tests.DistributionOriginalNames.ConnectedTest,

    Erlang.Tests.DistributionOriginalChecks.ConnectedPortable

);

Test(

    Erlang.Tests.DistributionOriginalNames.ReuseTest,

    Erlang.Tests.DistributionOriginalChecks.CreationReuse

);



Test(

    Erlang.Tests.DistributionEntryCreationHostNames.FreshTest,

    Erlang.Tests.DistributionEntryCreationHostChecks.FreshAndLazyBudget

);

Test(

    Erlang.Tests.DistributionEntryCreationHostNames.UnsignedTest,

    Erlang.Tests.DistributionEntryCreationHostChecks.StartedUnsigned

);

Test(

    Erlang.Tests.DistributionEntryCreationHostNames.RetainedTest,

    Erlang.Tests.DistributionEntryCreationHostChecks.RetainedDormantAndGeneration

);

Test(

    Erlang.Tests.DistributionEntryCreationHostNames.ClosedTest,

    Erlang.Tests.DistributionEntryCreationHostChecks.ClosedReleasesRuntimeRoots

);

Test(

    Erlang.Tests.DistributionStateNames.PendingTest,

    Erlang.Tests.DistributionStateChecks.PendingIdleStaleAndForeign

);

Test(

    Erlang.Tests.DistributionStateNames.CreationTest,

    Erlang.Tests.DistributionStateChecks.CreationAndConnected

);

Test(

    Erlang.Tests.DistributionStateNames.ExitingTest,

    Erlang.Tests.DistributionStateChecks.RealExitingTransition

);

Test(

    Erlang.Tests.NativeStubShapeNames.Test,

    Erlang.Tests.NativeStubShapeChecks.Run

);

Test(

    Erlang.Tests.ExternalTermTraversalNames.Test,

    Erlang.Tests.ExternalTermTraversalChecks.Run

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.NewConnection400Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.NewConnection400Whole

);

Test(

    Erlang.Tests.NewConnectionHostNames.Test,

    Erlang.Tests.NewConnectionHostChecks.Run

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.NetKernel400Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.NetKernel400Whole

);

Test(

    Erlang.Tests.NetKernelHostNames.Test,

    Erlang.Tests.NetKernelHostChecks.Run

);

Test(

    Erlang.Tests.PortErrorStackNames.CompleteStacksTest,

    Erlang.Tests.PortErrorStackChecks.CompleteOpenAndUnchangedCloseStacks

);

Test(

    Erlang.Tests.PortErrorStackNames.SourceWrapperTest,

    Erlang.Tests.PortErrorStackChecks.OptionalPrefixPreservesSourceWrapperRule

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Callback399Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Callback399Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Nested399Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Nested399Whole

);

Test(

    Erlang.Tests.MailboxBeamCallbackTestNames.CurrentSavePriority,

    Erlang.Tests.MailboxBeamCallbackChecks.PriorityConsumesCurrentSave

);

Test(

    Erlang.Tests.MailboxBeamCallbackTestNames.PrioritySourceRepeats,

    Erlang.Tests.MailboxBeamCallbackChecks.PriorityRejectionRepeatsSourceAttempt

);

Test(

    Erlang.Tests.MailboxBeamCallbackTestNames.ExceptionNestedSave,

    Erlang.Tests.MailboxBeamCallbackChecks.ExceptionAndNestedShareCursor

);

Test(

    Erlang.Tests.MailboxBeamCallbackTestNames.CancellationReset,

    Erlang.Tests.MailboxBeamCallbackChecks.VisibilityCancellationAndReset

);

Test(

    Erlang.Tests.MailboxBeamCallbackTestNames.MarkerPriority,

    Erlang.Tests.MailboxBeamCallbackChecks.MarkerReferencePriorityComposition

);

Test(

    Erlang.Tests.BeamCallbackPlanTestNames.ShapeFrameOpaque,

    Erlang.Tests.BeamCallbackPlanChecks.ExactShapeAndFrameProof

);

Test(

    Erlang.Tests.MailboxBeamCallbackTestNames.DeferredPriority,

    Erlang.Tests.MailboxBeamCallbackChecks.DeferredPriorityRetainsAdmissionOwnership

);

Test(

    Erlang.Tests.MailboxBeamCallbackTestNames.NestedCurrentConsume,

    Erlang.Tests.MailboxBeamCallbackChecks.NestedConsumesCurrentBeforeOuterCommit

);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Sofs398Test, Erlang.Tests.LibraryDependencyOriginalHostChecks.Sofs398Whole);

Test(Erlang.Tests.LibraryPositionTestNames.TupleGuarded, Erlang.Tests.BeamGuardedTupleChecks.GuardedKernelAndRemoteOverride);

Test(

    Erlang.Tests.LibraryPositionTestNames.TupleRefusals,

    Erlang.Tests.BeamGuardedTupleChecks.UnprovedMutationEntryAndRootsRefuse

);

Test(

    Erlang.Tests.LibraryPositionTestNames.TupleIdentity,

    Erlang.Tests.BeamTupleProofIdentityChecks.WarmedCacheStillRejectsForeignInstruction

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Position398Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Position398Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Receive398Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Receive398Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.WarningDefault398Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.WarningDefault398Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.WarningInfo398Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.WarningInfo398Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.WarningError398Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.WarningError398Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.WarningWarning398Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.WarningWarning398Whole

);

Test(

    Erlang.Tests.LibraryPositionTestNames.PositionGuarded,

    Erlang.Tests.BeamGuardedTailChecks.AlignedTailAfterPositionOverwrite

);

Test(Erlang.Tests.LibraryPositionTestNames.PositionRealFailures, Erlang.Tests.BeamGuardedTailChecks.RealFailuresStillRefuse);

Test(Erlang.Tests.LibraryPositionTestNames.PositionOwner, Erlang.Tests.BeamPositionOwnerChecks.SourceIdentityStillRequired);

Test(
    Erlang.Tests.LibraryPositionTestNames.BinaryFresh,
    Erlang.Tests.BeamReceiveBinaryChecks.FreshContextAndCandidateRollback
);

Test(

    Erlang.Tests.LibraryPositionTestNames.BinaryOpaque,

    Erlang.Tests.BeamReceiveBinaryChecks.IncomingOpaqueContextAndPositionRefused

);

Test(

    Erlang.Tests.LibraryPositionTestNames.BinaryRefusals,

    Erlang.Tests.BeamReceiveBinaryChecks.UnconsumedAndMutatingPairsRefused

);

Test(

    Erlang.Tests.LibraryPositionTestNames.BinaryBoundary,

    Erlang.Tests.BeamReceiveBinaryBoundaryChecks.StandaloneLegacyOutsideMatcherRefused

);

Test(Erlang.Tests.LibraryPositionTestNames.WarningOwner, Erlang.Tests.LibraryDependencyOriginalHostChecks.WarningMap398Owner);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Os399Test, Erlang.Tests.LibraryDependencyOriginalHostChecks.Os399Whole);

Test(Erlang.Tests.CanonicalOsEnvNames.Case, Erlang.Tests.CanonicalOsEnvChecks.Run);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Port399Test, Erlang.Tests.LibraryDependencyOriginalHostChecks.Port399Whole);

Test(Erlang.Tests.OsHostNames.ClockTest, () =>

 {

     Erlang.Tests.OsClockHostChecks.Run();



     return Task.CompletedTask;

 });

Test(Erlang.Tests.OsHostNames.CodecTest, Erlang.Tests.OsHostChecks.Codec);

Test(Erlang.Tests.OsHostNames.StoreTest, Erlang.Tests.OsHostChecks.StoreCancelClose);

Test(Erlang.Tests.OsHostNames.TreeTest, Erlang.Tests.OsHostChecks.Tree);

Test(Erlang.Tests.OsHostNames.OwnerTest, Erlang.Tests.OsHostChecks.Owner);

Test(Erlang.Tests.OsHostNames.ImageTest, Erlang.Tests.OsImageHostChecks.Run);



Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Handler397Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Handler397Whole

);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Map397Test, Erlang.Tests.LibraryDependencyOriginalHostChecks.Map397Whole);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Context397Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Context397Whole

);

Test(Erlang.Tests.LibraryHandlerTestNames.HandlerAdmission, Erlang.Tests.BeamHandlerRoutingChecks.Admission);
Test(Erlang.Tests.BeamListHandlerNames.Admission, Erlang.Tests.BeamListHandlerChecks.Admission);
Test(Erlang.Tests.BeamListHandlerNames.Runtime, Erlang.Tests.BeamListHandlerChecks.CaughtAndOverride);

Test(Erlang.Tests.LibraryHandlerTestNames.HandlerRuntime, Erlang.Tests.BeamHandlerRoutingChecks.CaughtRuntime);

Test(

    Erlang.Tests.LibraryHandlerTestNames.HandlerOverride,

    Erlang.Tests.BeamHandlerRoutingChecks.ReturningImportCannotForgeHandler

);

Test(
    Erlang.Tests.LibraryHandlerTestNames.ContextTransport,
    Erlang.Tests.BeamContextForwardOptionalChecks.OptionalAndRequired
);

Test(Erlang.Tests.LibraryHandlerTestNames.ContextRefusals, Erlang.Tests.BeamContextForwardOptionalChecks.Refusals);

Test(Erlang.Tests.BeamContextTailNames.TransportTest, Erlang.Tests.BeamContextTailChecks.Transport);

Test(Erlang.Tests.BeamContextTailNames.RefusalsTest, Erlang.Tests.BeamContextTailChecks.Refusals);

Test(Erlang.Tests.BeamOpaqueJoinNames.TransportTest, Erlang.Tests.BeamOpaqueJoinChecks.Transport);

Test(Erlang.Tests.BeamOpaqueJoinNames.RefusalsTest, Erlang.Tests.BeamOpaqueJoinChecks.Refusals);

Test(Erlang.Tests.BeamOpaqueJoinNames.BudgetTest, Erlang.Tests.BeamOpaqueJoinChecks.Budget);

if (OperatingSystem.IsWindows())

{

    Test(Erlang.Tests.PrimTtyNativeNames.PureTest, Erlang.Tests.PrimTtyNativeChecks.Pure);

    Test(Erlang.Tests.PrimTtyNativeNames.ResourceTest, Erlang.Tests.PrimTtyNativeChecks.Resource);

    Test(Erlang.Tests.PrimTtyNativeNames.BarrierTest, Erlang.Tests.PrimTtyNativeChecks.Barrier);

    Test(Erlang.Tests.PrimTtyNativeNames.BlockedReadTest, Erlang.Tests.PrimTtyNativeChecks.BlockedRead);

}

Test(Erlang.Tests.LibraryHandlerTestNames.MapAlias, Erlang.Tests.BeamReceiveMapChecks.AliasAndCandidateRollback);

Test(

    Erlang.Tests.LibraryHandlerTestNames.MapAtomic,

    Erlang.Tests.BeamReceiveMapChecks.FailureWritesNoDestinationsAndOpaqueReadRefused

);

Test(

    Erlang.Tests.LibraryHandlerTestNames.MapRefusals,

    Erlang.Tests.BeamReceiveMapChecks.FrameDestinationAndCallbackRemainRefused

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Receive396Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Receive396Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Encoding396Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Encoding396Whole

);

Test(

    Erlang.Tests.BeamPureReceiveNames.CandidateRollbackAndOpaqueSlots,

    Erlang.Tests.BeamPureReceiveChecks.CandidateRollbackAndOpaqueSlots

);

Test(

    Erlang.Tests.BeamPureReceiveNames.PureBoundariesAndCallbackRefusal,

    Erlang.Tests.BeamPureReceiveChecks.PureBoundariesAndCallbackRefusal

);



Test(

    "runtime/library396/file-encoding-private-source-owner",

    Erlang.Tests.LibraryDependencyOriginalHostChecks.FileEncoding396Owner

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Binary395Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Binary395Whole

);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Bif395Test, Erlang.Tests.LibraryDependencyOriginalHostChecks.Bif395Whole);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Frame395Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Frame395Whole

);

Test(

    Erlang.Tests.BeamBinaryFlagsNames.IntegerEndianSignAndOffset,

    Erlang.Tests.BeamBinaryFlagsChecks.IntegerEndianSignAndOffset

);

Test(

    Erlang.Tests.BeamBinaryFlagsNames.NativeFlagsAndRefusals,

    Erlang.Tests.BeamBinaryFlagsChecks.NativeFlagsAndRefusals

);

Test(

    Erlang.Tests.BeamBinaryFlagsNames.DynamicFloatBytesAndHalfRounding,

    Erlang.Tests.BeamBinaryFlagsChecks.DynamicFloatBytesAndHalfRounding

);

Test(

    "runtime/library394/infallible-opcode-kernel-preserves-remote-overrides",

    Erlang.Tests.BeamInfallibleBifControlHostChecks.CanonicalOpcodeAndRemoteOverride

);

Test(

    "runtime/library394/infallible-bif-preserves-gc-fallible-opaque-refusals",

    Erlang.Tests.BeamInfallibleBifControlHostChecks.FallibleGcAndOpaqueRefusals

);

Test("runtime/library395/frame-Admission", Erlang.Tests.BeamFrameJoinChecks.Admission);

Test(Erlang.Tests.BeamLiteralFailureNames.AdmissionTest, Erlang.Tests.BeamLiteralFailureChecks.Admission);

Test("runtime/library395/frame-ActualBodyOverride", Erlang.Tests.BeamFrameJoinChecks.ActualBodyOverride);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Math394Test, Erlang.Tests.LibraryDependencyOriginalHostChecks.Math394Whole);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Math394OwnerTest,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Math394Owner

);

Test(Erlang.Tests.MathNativeTestNames.ErrorsAndConversion, Erlang.Tests.MathNativeChecks.ErrorsAndConversion);

Test(Erlang.Tests.MathNativeTestNames.SignedZeroUnderflowAndFmod, Erlang.Tests.MathNativeChecks.SignedZeroUnderflowAndFmod);

Test(Erlang.Tests.MathNativeTestNames.HostSpecialFunctions, Erlang.Tests.MathNativeChecks.HostSpecialFunctions);

Test(

    "runtime/library394/selection/ManagedRuntimeDependency",

    Erlang.Tests.LibrarySelectionPolicyControlChecks.ManagedRuntimeDependency

);

Test(

    "runtime/library394/selection/NativeBootstrapOwnership",

    Erlang.Tests.LibrarySelectionPolicyControlChecks.NativeBootstrapOwnership

);

Test("runtime/library394/selection/ExplicitPureCycle", Erlang.Tests.LibrarySelectionPolicyControlChecks.ExplicitPureCycle);

Test(

    "runtime/library394/selection/StrictMissingWrapperSelection",

    Erlang.Tests.LibrarySelectionPolicyControlChecks.StrictMissingWrapperSelection

);

Test("runtime/library394/selection/FactoryRefusals", Erlang.Tests.LibrarySelectionPolicyNegativeChecks.FactoryRefusals);

Test(

    "runtime/library394/selection/BootstrapBodyMutation",

    Erlang.Tests.LibrarySelectionPolicyNegativeChecks.BootstrapBodyMutation

);

Test(

    "runtime/library394/selection/ManagedWrapperUnbound",

    Erlang.Tests.LibrarySelectionPolicyNegativeChecks.ManagedWrapperUnbound

);

Test(

    "runtime/library394/selection/MissingCaptureAndExport",

    Erlang.Tests.LibrarySelectionPolicyNegativeChecks.MissingCaptureAndExport

);

Test(

    "runtime/library394/selection/SourceOwnerAndOldGeneration",

    Erlang.Tests.LibrarySelectionPolicyNegativeChecks.SourceOwnerAndOldGeneration

);

Test("runtime/library394/selection/NativeSourceOwner", Erlang.Tests.LibrarySelectionPolicyNegativeChecks.NativeSourceOwner);

Test("runtime/library394/selection/MissingSelectedMfa", Erlang.Tests.LibrarySelectionPolicyNegativeChecks.MissingSelectedMfa);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Small393Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.Small393Whole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.FloatString393Test,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.FloatString393Whole

);

Test(Erlang.Tests.BeamSmallOpcodeControlNames.NumericInequality, Erlang.Tests.BeamSmallOpcodeControlChecks.NumericInequality);

Test(

    Erlang.Tests.BeamSmallOpcodeControlNames.SelectiveReceiveNumericInequality,

    Erlang.Tests.BeamSmallOpcodeControlChecks.SelectiveReceiveNumericInequality

);

Test(Erlang.Tests.BeamSmallOpcodeControlNames.NegationBits, Erlang.Tests.BeamSmallOpcodeControlChecks.NegationBits);

Test(

    Erlang.Tests.BeamSmallOpcodeControlNames.NegationUninitialized,

    Erlang.Tests.BeamSmallOpcodeControlChecks.NegationUninitialized

);

Test(

    Erlang.Tests.BeamSmallOpcodeControlNames.NegationStaleAfterCall,

    Erlang.Tests.BeamSmallOpcodeControlChecks.NegationStaleAfterCall

);

Test(

    Erlang.Tests.BeamSmallOpcodeControlNames.NegationFreshAfterCall,

    Erlang.Tests.BeamSmallOpcodeControlChecks.NegationFreshAfterCall

);

Test(

    Erlang.Tests.BeamSmallOpcodeControlNames.NegationWrongDestination,

    Erlang.Tests.BeamSmallOpcodeControlChecks.NegationWrongDestination

);

Test(

    Erlang.Tests.BeamSmallOpcodeControlNames.InequalityUninitializedY,

    Erlang.Tests.BeamSmallOpcodeControlChecks.InequalityUninitializedY

);

Test(

    Erlang.Tests.BeamFloatStringTestNames.FloatWidthsEndianAndZero,

    Erlang.Tests.BeamFloatStringChecks.FloatWidthsEndianAndZero

);

Test(Erlang.Tests.BeamFloatStringTestNames.FloatFailuresAndFlags, Erlang.Tests.BeamFloatStringChecks.FloatFailuresAndFlags);

Test(

    Erlang.Tests.BeamFloatStringTestNames.StringOffsetBoundsAndFailure,

    Erlang.Tests.BeamFloatStringChecks.StringOffsetBoundsAndFailure

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.MetadataTest,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.MetadataWhole

);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.UnicodeFieldsTest,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.UnicodeFieldsWhole

);

Test(Erlang.Tests.UnicodeTraversalCancellationNames.Test, Erlang.Tests.UnicodeTraversalCancellationHostChecks.Run);

Test(Erlang.Tests.BeamUnicodeFieldTestNames.RoundTrip, Erlang.Tests.BeamUnicodeFieldChecks.RoundTrip);

Test(

    Erlang.Tests.BeamUnicodeFieldTestNames.IndependentBytesAndOffset,

    Erlang.Tests.BeamUnicodeFieldChecks.IndependentBytesAndOffset

);

Test(Erlang.Tests.BeamUnicodeFieldTestNames.InvalidAndFlags, Erlang.Tests.BeamUnicodeFieldChecks.InvalidAndFlags);



Test(Erlang.Tests.LibraryDependencyOriginalNames.Test0, Erlang.Tests.LibraryDependencyOriginalHostChecks.CatchWhole);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Test1, Erlang.Tests.LibraryDependencyOriginalHostChecks.Bif3Whole);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Test2, Erlang.Tests.LibraryDependencyOriginalHostChecks.WideWhole);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Test3, Erlang.Tests.LibraryDependencyOriginalHostChecks.PrettyWhole);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Test4, Erlang.Tests.LibraryDependencyOriginalHostChecks.UnicodeWhole);

Test(Erlang.Tests.LibraryDependencyOriginalNames.Test5, Erlang.Tests.LibraryDependencyOriginalHostChecks.ReceiveWhole);

Test(

    Erlang.Tests.LibraryDependencyOriginalNames.Test6,

    Erlang.Tests.LibraryDependencyOriginalHostChecks.ForeignAndMalformedNativeHelper

);

Test(Erlang.Tests.LibraryDependencyOriginalNames.FixedTest, Erlang.Tests.LibraryDependencyOriginalHostChecks.FixedWhole);

Test(Erlang.Tests.BeamFixedBinaryNames.LargeAndUnaligned, Erlang.Tests.BeamFixedBinaryChecks.LargeAndUnaligned);

Test(

    Erlang.Tests.BeamFixedBinaryNames.EmptyBitstringAndAlias,

    Erlang.Tests.BeamFixedBinaryChecks.EmptyBitstringAndAlias

);

Test(Erlang.Tests.BeamFixedBinaryNames.ShortFlagsAndOverflow, Erlang.Tests.BeamFixedBinaryChecks.ShortFlagsAndOverflow);



Test(Erlang.Tests.BeamPrettyEqualityNames.Width16, Erlang.Tests.BeamPrettyEqualityChecks.Width16);

Test(Erlang.Tests.BeamPrettyEqualityNames.Unaligned16, Erlang.Tests.BeamPrettyEqualityChecks.Unaligned16);

Test(Erlang.Tests.BeamPrettyEqualityNames.ParserBounds, Erlang.Tests.BeamPrettyEqualityChecks.ParserBounds);

Test(Erlang.Tests.BeamPrettyEqualityNames.WideHost, Erlang.Tests.BeamPrettyEqualityChecks.WideHost);

Test(Erlang.Tests.BeamWideIntegerNames.Values, Erlang.Tests.BeamWideIntegerChecks.Values);

Test(Erlang.Tests.BeamWideIntegerNames.OffsetAndUnit, Erlang.Tests.BeamWideIntegerChecks.OffsetAndUnit);

Test(Erlang.Tests.BeamWideIntegerNames.ShortAndBounds, Erlang.Tests.BeamWideIntegerChecks.ShortAndBounds);

Test(Erlang.Tests.BeamTailFailureNames.UnitOne, Erlang.Tests.BeamTailFailureChecks.UnitOne);

Test(

    Erlang.Tests.BeamTailFailureNames.RealFailuresStillRefuse,

    Erlang.Tests.BeamTailFailureChecks.RealFailuresStillRefuse

);

Test(Erlang.Tests.BeamCatchProtocolControlNames.Test0, Erlang.Tests.BeamCatchProtocolControlHostChecks.Refusals);

Test(Erlang.Tests.BeamCatchProtocolControlNames.Test1, Erlang.Tests.BeamCatchProtocolControlHostChecks.NormalAndExceptional);

Test(Erlang.Tests.BeamCatchProtocolControlNames.Test2, Erlang.Tests.BeamPureMailboxControlHostChecks.SelectionAndRetention);

Test(Erlang.Tests.BeamCatchProtocolControlNames.Test3, Erlang.Tests.BeamPureMailboxControlHostChecks.ImpureImportRefused);

Test(Erlang.Tests.LibraryProcessNames.ConstructionTest, Erlang.Tests.LibraryProcessHostChecks.Construction);

Test(Erlang.Tests.BeamBinaryFieldTestNames.Utf8Failures, Erlang.Tests.BeamBinaryFieldChecks.Utf8Failures);

Test(Erlang.Tests.BeamBinaryFieldTestNames.Utf8Unaligned, Erlang.Tests.BeamBinaryFieldChecks.Utf8Unaligned);

Test(Erlang.Tests.BeamBinaryFieldTestNames.IntegerWide, Erlang.Tests.BeamBinaryFieldChecks.IntegerWide);

Test(Erlang.Tests.BeamBinaryFieldTestNames.SkipBounds, Erlang.Tests.BeamBinaryFieldChecks.SkipBounds);

Test(Erlang.Tests.BeamBinaryFieldTestNames.RoleRefusals, Erlang.Tests.BeamBinaryFieldChecks.RoleRefusals);

Test(Erlang.Tests.BeamBinaryFieldTestNames.OpaqueContext, Erlang.Tests.BeamBinaryFieldChecks.OpaqueContext);



Test(Erlang.Tests.LibraryProcessNames.FieldsTest, Erlang.Tests.LibraryProcessHostChecks.Fields);

Test(Erlang.Tests.LibraryProcessNames.GenSysTest, Erlang.Tests.LibraryProcessHostChecks.GenSys);

Erlang.Tests.GenContractChecks.Register(Test);

Test(Erlang.Tests.LibraryProcessNames.ProcessTest, Erlang.Tests.LibraryProcessHostChecks.Process);

Test(Erlang.Tests.LibraryProcessNames.PidTest, Erlang.Tests.LibraryProcessHostChecks.OwnPid);

Test(Erlang.Tests.BeamInitializedRootNames.GcOnlyTest, Erlang.Tests.BeamInitializedRootChecks.GcOnly);

Test(Erlang.Tests.BeamInitializedRootNames.TrimGcTest, Erlang.Tests.BeamInitializedRootChecks.TrimGc);

Test(Erlang.Tests.BeamInitializedRootNames.TransportEscapeTest, Erlang.Tests.BeamInitializedRootChecks.TransportEscape);

Test(Erlang.Tests.BeamInitializedRootNames.TupleEscapeTest, Erlang.Tests.BeamInitializedRootChecks.TupleEscape);

Test(Erlang.Tests.BeamInitializedRootNames.TrimEscapeTest, Erlang.Tests.BeamInitializedRootChecks.TrimEscape);

Test(

    Erlang.Tests.BeamInitializedRootNames.ReallocateUninitializedTest,

    Erlang.Tests.BeamInitializedRootChecks.ReallocateUninitialized

);

Test(Erlang.Tests.BeamInitializedRootNames.OverwriteThenReadTest, Erlang.Tests.BeamInitializedRootChecks.OverwriteThenRead);



Test(Erlang.Tests.BeamMissingHeaderLineNames.Test, Erlang.Tests.BeamMissingHeaderLineHostChecks.Run);

Test(Erlang.Tests.BeamBinaryProtocolNames.PositionRoundtrip, Erlang.Tests.BeamBinaryProtocolChecks.PositionRoundtrip);

Test(

    Erlang.Tests.BeamBinaryProtocolNames.OpaquePositionEscape,

    Erlang.Tests.BeamBinaryProtocolChecks.OpaquePositionEscape

);

Test(

    Erlang.Tests.BeamBinaryProtocolNames.ResumeRejectsOrdinary,

    Erlang.Tests.BeamBinaryProtocolChecks.ResumeRejectsOrdinary

);

Test(

    Erlang.Tests.BeamBinaryProtocolNames.LocalContextTransport,

    Erlang.Tests.BeamBinaryProtocolChecks.LocalContextTransport

);

Test(Erlang.Tests.BeamBinaryProtocolNames.UnitTwo, Erlang.Tests.BeamBinaryProtocolChecks.UnitTwo);

Test(Erlang.Tests.BeamBinaryProtocolNames.LiteralNoFail, Erlang.Tests.BeamBinaryProtocolChecks.LiteralNoFail);

Test(Erlang.Tests.LibraryMapProtocolNames.Test, Erlang.Tests.LibraryMapProtocolHostChecks.RunIndependent);

Test(Erlang.Tests.LibraryMapProtocolNames.OwnState, Erlang.Tests.LibraryMapProtocolHostChecks.OwnLayout);

Test(Erlang.Tests.LibraryBinaryNames.Test, Erlang.Tests.LibraryBinaryHostChecks.Run);

Test(Erlang.Tests.LibraryCollectionsNames.Test, Erlang.Tests.LibraryCollectionsHostChecks.Run);

Erlang.Tests.BeamFloatConversionChecks.Register(Test);

Test(Erlang.Tests.LibraryCollectionsNames.Refusals, Erlang.Tests.LibraryCollectionsHostChecks.InvalidSelections);

Erlang.Tests.ManagedSetsChecks.Register(Test);

Erlang.Tests.ManagedDictChecks.Register(Test);

Erlang.Tests.ManagedGbTreesChecks.Register(Test);
Erlang.Tests.ManagedGbSetsChecks.Register(Test);
Erlang.Tests.ManagedArrayChecks.Register(Test);
Test(Erlang.Tests.DigraphContractNames.RefusalTest, Erlang.Tests.DigraphBackendChecks.Refusals);

Test(Erlang.Tests.DigraphContractNames.ManagedTest, Erlang.Tests.DigraphBackendChecks.Managed);

Test(Erlang.Tests.DigraphContractNames.BeamTest, Erlang.Tests.DigraphBackendChecks.Beam);

Test(Erlang.Tests.DigraphContractNames.MixedTest, Erlang.Tests.DigraphBackendChecks.Mixed);
Erlang.Tests.ManagedSofsChecks.Register(Test);
Erlang.Tests.ManagedCerlChecks.Register(Test);
Erlang.Tests.ManagedCerlTreesChecks.Register(Test);
Erlang.Tests.ManagedCerlClausesChecks.Register(Test);
Erlang.Tests.BeamTrimmedExceptionChecks.Register(Test);
Erlang.Tests.BeamExceptionProjectionChecks.Register(Test);


Test(Erlang.Tests.BeamCollectionFloatControlNames.LocalStale, Erlang.Tests.BeamCollectionFloatControlChecks.LocalCallStale);

Test(Erlang.Tests.BeamCollectionFloatControlNames.LocalFresh, Erlang.Tests.BeamCollectionFloatControlChecks.LocalCallFresh);

Test(Erlang.Tests.BeamCollectionFloatControlNames.NativeStale, Erlang.Tests.BeamCollectionFloatControlChecks.NativeCallStale);

Test(Erlang.Tests.BeamCollectionFloatControlNames.NativeFresh, Erlang.Tests.BeamCollectionFloatControlChecks.NativeCallFresh);

Test(Erlang.Tests.BeamCollectionFloatControlNames.Heap, Erlang.Tests.BeamCollectionFloatControlChecks.HeapRetains);

Test(Erlang.Tests.BeamCollectionFloatControlNames.Uninitialized, Erlang.Tests.BeamCollectionFloatControlChecks.InitialRead);

Erlang.Tests.SchedulingStatisticsChecks.Register(Test);
Erlang.Tests.SchedulerManagedChecks.Register(Test);
Erlang.Tests.TimeOffsetFlagChecks.Register(Test);
Erlang.Tests.SeqTraceManagedChecks.Register(Test);
Erlang.Tests.ErlTracerManagedChecks.Register(Test);
Erlang.Tests.SequenceTraceResetChecks.Register(Test);
Erlang.Tests.TraceControlWordChecks.Register(Test);
Erlang.Tests.ManagedOnlyChecks.Register(Test);
Erlang.Tests.ListFlatMapChecks.Register(Test);
Erlang.Tests.ListMapFoldLeftChecks.Register(Test);
Erlang.Tests.DirectOtpChecks.Register(Test);
Erlang.Tests.LinkedOtpChecks.Register(Test);
Erlang.Tests.TraversalOtpChecks.Register(Test);
Erlang.Tests.ControlOtpChecks.Register(Test);
Erlang.Tests.ServiceOtpChecks.Register(Test);
Erlang.Tests.ServerOtpChecks.Register(Test);
Erlang.Tests.DataOtpChecks.Register(Test);
Erlang.Tests.MarkupOtpChecks.Register(Test);
Erlang.Tests.AssemblerOtpChecks.Register(Test);
Erlang.Tests.FreadOtpChecks.Register(Test);
Erlang.Tests.SharingOtpChecks.Register(Test);
Erlang.Tests.SsaOtpChecks.Register(Test);
Erlang.Tests.TypeOtpChecks.Register(Test);
Erlang.Tests.ManagerOtpChecks.Register(Test);
Erlang.Tests.LibraryOtpChecks.Register(Test);
Erlang.Tests.CompilerOtpChecks.Register(Test);
Test(Erlang.Tests.StartupEnvironmentNames.Receipt, Erlang.Tests.StartupEnvironmentChecks.EnvironmentSelection);
Test(Erlang.Tests.StartupEnvironmentNames.WorkingDirectory, Erlang.Tests.StartupEnvironmentChecks.HostDirectory);
Test(Erlang.Tests.InitArgumentChecks.Name, Erlang.Tests.InitArgumentChecks.Check);
Test(Erlang.Tests.InitProtocolNames.ManagedTest, Erlang.Tests.InitProtocolChecks.Boundaries);
Test(Erlang.Tests.InitProtocolNames.OriginalTest, Erlang.Tests.InitProtocolChecks.Original);
Test(Erlang.Tests.StartupEnvironmentNames.Protocol, Erlang.Tests.StartupEnvironmentChecks.Controlled);
Test(Erlang.Tests.StartupEnvironmentNames.Refusal, Erlang.Tests.StartupEnvironmentChecks.Missing);
Test(Erlang.Tests.FilenameContractNames.Refusal, Erlang.Tests.FilenameBackendChecks.Missing);
Test(Erlang.Tests.FilenameContractNames.ManagedCase, Erlang.Tests.FilenameBackendChecks.Managed);
Test(Erlang.Tests.FilenameContractNames.OriginalCase, Erlang.Tests.FilenameBackendChecks.Original);
Test(Erlang.Tests.OsContractNames.Refusal, Erlang.Tests.OsContract.Refusals);
Test(Erlang.Tests.OsContractNames.Guard, Erlang.Tests.OsContract.CommandRefusal);
Test(Erlang.Tests.OsContractNames.ManagedCase, Erlang.Tests.OsBackendChecks.Managed);
Test(Erlang.Tests.OsContractNames.OriginalCase, Erlang.Tests.OsBackendChecks.Original);
Test(Erlang.Tests.OsContractNames.ManagedMetadata, Erlang.Tests.OsBackendChecks.ManagedFiles);
Test(Erlang.Tests.OsContractNames.OriginalMetadata, Erlang.Tests.OsBackendChecks.OriginalFiles);
Test(Erlang.Tests.FilelibContractNames.Refusal, Erlang.Tests.FilelibContract.Refusals);
Test(Erlang.Tests.FilelibContractNames.ManagedCase, Erlang.Tests.FilelibBackendChecks.Managed);
Test(Erlang.Tests.FilelibContractNames.OriginalCase, Erlang.Tests.FilelibBackendChecks.Original);
Test(Erlang.Tests.FilelibContractNames.ManagedFiles, Erlang.Tests.FilelibBackendChecks.ManagedPaths);
Test(Erlang.Tests.FilelibContractNames.OriginalFiles, Erlang.Tests.FilelibBackendChecks.OriginalPaths);
Test(Erlang.Tests.GlobalCaptureChecks.Name, Erlang.Tests.GlobalCaptureChecks.Run);
Test(Erlang.Tests.LocalFileContractNames.Refusal, Erlang.Tests.LocalFileContract.Refusals);
Test(Erlang.Tests.LocalFileContractNames.ManagedCase, Erlang.Tests.LocalFileBackendChecks.Managed);
Test(Erlang.Tests.LocalFileContractNames.OriginalCase, Erlang.Tests.LocalFileBackendChecks.Original);
Test(Erlang.Tests.LocalFileContractNames.ManagedOwner, Erlang.Tests.LocalFileBackendChecks.ManagedOwner);
Test(Erlang.Tests.LocalFileContractNames.OriginalOwner, Erlang.Tests.LocalFileBackendChecks.OriginalOwner);
Erlang.Tests.LocalFileBackendChecks.RegisterRelative(Test);
Erlang.Tests.IoFormatScanChecks.Register(Test);
Erlang.Tests.LocalFileBackendChecks.RegisterDirectoryTimes(Test);
Erlang.Tests.LocalFileBackendChecks.RegisterWorkingDirectory(Test);
Test(Erlang.Tests.LocalLoggerChecks.Name, Erlang.Tests.LocalLoggerChecks.Run);
Test(Erlang.Tests.LocalLevelNames.Managed, Erlang.Tests.LocalLevelChecks.Generated);
Test(Erlang.Tests.LocalLevelNames.Linked, Erlang.Tests.LocalLevelChecks.Original);
Test(Erlang.Tests.FileMessageNames.Managed, Erlang.Tests.FileMessageChecks.Managed);
Test(Erlang.Tests.FileMessageNames.Original, Erlang.Tests.FileMessageChecks.Linked);
Erlang.Tests.RandBackendChecks.Register(Test);
Erlang.Tests.DelayedFileBackendChecks.Register(Test);
Erlang.Tests.CompressedFileBackendChecks.Register(Test);
Erlang.Tests.RamFileBackendChecks.Register(Test);
Erlang.Tests.PrimZipBackendChecks.Register(Test);
Erlang.Tests.ZipBackendChecks.Register(Test);
Erlang.Tests.TarBackendChecks.Register(Test);
Erlang.Tests.LoaderBackendChecks.Register(Test);
Erlang.Tests.BootFileChecks.Register(Test);
Erlang.Tests.DiskStorageChecks.Register(Test);
Erlang.Tests.DiskReaderChecks.Register(Test);
Erlang.Tests.DiskServiceChecks.Register(Test);
Erlang.Tests.SafeSupervisorChecks.Register(Test);
Erlang.Tests.IoTextChecks.Register(Test);
Erlang.Tests.ZlibBackendChecks.Register(Test);

Erlang.Tests.KernelRefcChecks.Register(Test);

Test(

    Erlang.Tests.LibrarySelectionHostNames.Prefix + Erlang.Tests.LibrarySelectionHostNames.Defaults,

    Erlang.Tests.LibrarySelectionHostChecks.Defaults

);

Test(

    Erlang.Tests.LibrarySelectionHostNames.Prefix + Erlang.Tests.LibrarySelectionHostNames.Both,

    Erlang.Tests.LibrarySelectionHostChecks.BothOrders

);

Test(

    Erlang.Tests.LibrarySelectionHostNames.Prefix + Erlang.Tests.LibrarySelectionHostNames.Mixed,

    Erlang.Tests.LibrarySelectionHostChecks.Mixed

);

Test(

    Erlang.Tests.LibrarySelectionHostNames.Prefix + Erlang.Tests.LibrarySelectionHostNames.Immutable,

    Erlang.Tests.LibrarySelectionHostChecks.Immutable

);

Test(

    Erlang.Tests.LibrarySelectionHostNames.Prefix + Erlang.Tests.LibrarySelectionHostNames.Refusals,

    Erlang.Tests.LibrarySelectionHostChecks.Refusals

);

Test(

    Erlang.Tests.LibrarySelectionHostNames.Prefix + Erlang.Tests.LibrarySelectionHostNames.Reload,

    Erlang.Tests.LibrarySelectionHostChecks.Reload

);

Test(

    Erlang.Tests.LibrarySelectionHostNames.Prefix + Erlang.Tests.LibrarySelectionHostNames.Cancellation,

    Erlang.Tests.LibrarySelectionHostChecks.Cancellation

);

foreach (var signature in Erlang.Tests.ListsBeamSmokeCases.Create())

{

    var selected = signature;

    Test(

        Erlang.Tests.LibrarySelectionHostNames.ListsPrefix + selected.Function + "/" + selected.Arity,

        () => Erlang.Tests.ListBeamHostChecks.Export(selected.Function, selected.Arity, startupSelection: true)

    );

}

foreach (var signature in Erlang.Tests.QueueBeamFullSmokeCases.Exports)

{

    var selected = signature;

    Test(

        Erlang.Tests.LibrarySelectionHostNames.QueuePrefix + selected.Function + "/" + selected.Arity,

        () => Erlang.Tests.QueueBeamFullSmokeCases.Run(

            selected.Function,

            selected.Arity,

            beamBackend: true,

            originalLists: true,

            startupSelection: true

        )

    );

}

Test(

    Erlang.Tests.LibrarySelectionCancellationPhaseNames.Test,

    Erlang.Tests.LibrarySelectionCancellationPhaseHostChecks.Run

);

Test(

    Erlang.Tests.LibrarySelectionPublicCancellationNames.SetupTest,

    Erlang.Tests.LibrarySelectionPublicCancellationChecks.DuringSetup

);

Test(

    Erlang.Tests.LibrarySelectionPublicCancellationNames.PermitTest,

    Erlang.Tests.LibrarySelectionPublicCancellationChecks.AfterPurgerPermit

);

Test(Erlang.Tests.ProplistFlatExpectationNames.Test, Erlang.Tests.ProplistFlatExpectationHostChecks.Run);

Test(

    Erlang.Tests.ListBeamHostNames.QueuePrefix + Erlang.Tests.QueueBeamFullSmokeNames.LongSuffix,

    () => Erlang.Tests.QueueBeamEffectsHostChecks.Long(true, true)

);

Test(

    Erlang.Tests.ListBeamHostNames.QueuePrefix + Erlang.Tests.QueueBeamFullSmokeNames.CallbackSuffix,

    () => Erlang.Tests.QueueBeamEffectsHostChecks.CallbackFailures(true, true)

);

Test(

    Erlang.Tests.ListBeamHostNames.QueuePrefix + Erlang.Tests.QueueBeamFullSmokeNames.CancellationSuffix,

    () => Erlang.Tests.QueueBeamEffectsHostChecks.Cancellation(true, true)

);

Test(Erlang.Tests.ListBeamHostNames.NativeCallerTest, Erlang.Tests.ListBeamHostChecks.NativeCaller);

Test(

    Erlang.Tests.ListsOpcodeEdgeNames.Prefix + Erlang.Tests.ListsOpcodeEdgeNames.Bif,

    Erlang.Tests.ListsOpcodeEdgeHostChecks.BinaryBif

);

Test(

    Erlang.Tests.ListsOpcodeEdgeNames.Prefix + Erlang.Tests.ListsOpcodeEdgeNames.Fun,

    Erlang.Tests.ListsOpcodeEdgeHostChecks.DynamicFun

);

Test(

    Erlang.Tests.ListsOpcodeEdgeNames.Prefix + Erlang.Tests.ListsOpcodeEdgeNames.Equality,

    Erlang.Tests.ListsOpcodeEdgeHostChecks.Equality

);

Test(

    Erlang.Tests.ListsOpcodeEdgeNames.Prefix + Erlang.Tests.ListsOpcodeEdgeNames.Map,

    Erlang.Tests.ListsOpcodeEdgeHostChecks.Maps

);

Test(

    Erlang.Tests.ListsOpcodeEdgeNames.Prefix + Erlang.Tests.ListsOpcodeEdgeNames.MapReject,

    Erlang.Tests.ListsOpcodeEdgeHostChecks.MapRefusals

);

foreach (var signature in Erlang.Tests.ListsBeamSmokeCases.Create())

{

    string function = signature.Function;

    int arity = signature.Arity;

    Test(

        Erlang.Tests.ListBeamHostNames.ExportPrefix + function + "/" + arity,

        () => Erlang.Tests.ListBeamHostChecks.Export(function, arity)

    );

}



Test(Erlang.Tests.ListBeamHostNames.AdmissionTest, Erlang.Tests.ListBeamHostChecks.NativeAndPure);

foreach (var signature in Erlang.Tests.QueueBeamFullSmokeCases.Exports)

{

    var selected = signature;

    Test(

        Erlang.Tests.ListBeamHostNames.QueuePrefix + selected.Function,

        () => Erlang.Tests.QueueBeamFullSmokeCases.Run(

            selected.Function,

            selected.Arity,

            true,

            true

        )

    );

}



Test(Erlang.Tests.QueueBeamFullSmokeNames.PredicateInvalidTest, Erlang.Tests.QueueBeamEffectsHostChecks.PredicateInvalidList);

Test(Erlang.Tests.BeamOpcodeEdgeNames.AliasesTest, Erlang.Tests.BeamOpcodeEdgeHostChecks.GetListAliases);

Test(Erlang.Tests.BeamOpcodeEdgeNames.TrimTest, Erlang.Tests.BeamOpcodeEdgeHostChecks.TrimZeroTailContinuation);

Test(Erlang.Tests.BeamOpcodeEdgeNames.BifTest, Erlang.Tests.BeamOpcodeEdgeHostChecks.GuardBifDestination);

Test(Erlang.Tests.BeamOpcodeEdgeNames.SelectTest, Erlang.Tests.BeamOpcodeEdgeHostChecks.SelectTableAdmission);

foreach (bool beam in new[] { false, true })

{

    bool selected = beam;

    string prefix = selected ? Erlang.Tests.QueueBeamFullSmokeNames.BeamPrefix : Erlang.Tests.QueueBeamFullSmokeNames.CSharpPrefix;

    Test(prefix + Erlang.Tests.QueueBeamFullSmokeNames.LongSuffix, () => Erlang.Tests.QueueBeamEffectsHostChecks.Long(selected));

    Test(

        prefix + Erlang.Tests.QueueBeamFullSmokeNames.CallbackSuffix,

        () => Erlang.Tests.QueueBeamEffectsHostChecks.CallbackFailures(selected)

    );

    Test(

        prefix + Erlang.Tests.QueueBeamFullSmokeNames.CancellationSuffix,

        () => Erlang.Tests.QueueBeamEffectsHostChecks.Cancellation(selected)

    );

}

foreach (var entry in Erlang.Tests.QueueBeamFullSmokeCases.Exports)

{

    var selected = entry;

    Test(

        Erlang.Tests.QueueBeamFullSmokeNames.CSharpPrefix + selected.Function,

        () => Erlang.Tests.QueueBeamFullSmokeCases.Run(selected.Function, selected.Arity, false)

    );

    Test(

        Erlang.Tests.QueueBeamFullSmokeNames.BeamPrefix + selected.Function,

        () => Erlang.Tests.QueueBeamFullSmokeCases.Run(selected.Function, selected.Arity, true)

    );

}

Test(Erlang.Tests.QueueBeamAdmissionHostNames.DirectTest, Erlang.Tests.QueueBeamAdmissionHostChecks.Direct);

Test(Erlang.Tests.QueueBeamAdmissionHostNames.PublishedTest, Erlang.Tests.QueueBeamAdmissionHostChecks.Published);

Test(Erlang.Tests.ProplistGetValueHostNames.ParseTest, Erlang.Tests.ProplistGetValueHostChecks.ParseAll);

Test(Erlang.Tests.ProplistGetValueHostNames.IdentityTest, Erlang.Tests.ProplistGetValueHostChecks.Identity);

Test(Erlang.Tests.ProplistGetValueHostNames.ProgressTest, Erlang.Tests.ProplistGetValueHostChecks.Progress);

Test(Erlang.Tests.ProplistGetValueHostNames.CancellationTest, Erlang.Tests.ProplistGetValueHostChecks.Cancellation);

Test(Erlang.Tests.TermOrderHostNames.DeepCompareTest, Erlang.Tests.TermOrderHostChecks.DeepCompare);

Test(Erlang.Tests.TermOrderHostNames.DeepHashTest, Erlang.Tests.TermOrderHostChecks.DeepHash);

Test(Erlang.Tests.TermOrderHostNames.ShallowTest, Erlang.Tests.TermOrderHostChecks.Shallow);

Test(Erlang.Tests.TermOrderHostNames.SnapshotTest, Erlang.Tests.TermOrderHostChecks.Snapshot);

foreach (var fixture in Erlang.Differential.SourceCallBindingCases.Controls)

    Test(fixture.Name, () => Erlang.Tests.SourceCallBindingHostChecks.Check(fixture.Name));

Test(

    Erlang.Differential.SourceCallBindingCaseNames.MetadataRoundtrip,

    Erlang.Tests.SourceCallBindingHostChecks.GeneratedBindingRoundtrip

);

Test(Erlang.Tests.MfaCompatibilityHostNames.Test, Erlang.Tests.MfaCompatibilityHostChecks.Run);

Test("proc-lib-node-captured-spawn", Erlang.Tests.RemoteSourceFunHostChecks.SpawnCaptured);

Test("proc-lib-node-captured-spawn-link", Erlang.Tests.RemoteSourceFunHostChecks.SpawnLinkCaptured);

Test("proc-lib-node-captured-spawn-opt", Erlang.Tests.RemoteSourceFunHostChecks.SpawnOptCaptured);

Test(

    "source-fun-current-old-purged-sibling-captures",

    Erlang.Tests.RemoteSourceFunImageHostChecks.CurrentOldPurgedAndSiblingCaptures

);

Test(

    "source-fun-fresh-receiver-lexical-boundaries",

    Erlang.Tests.RemoteSourceFunLexicalHostChecks.FreshReceiverLexicalCaptureBoundaries

);

Test("runtime/length-parse-all", Erlang.Tests.ListLengthHostChecks.ParseAll);

Test("runtime/length-ordinary-progress", Erlang.Tests.ListLengthHostChecks.OrdinaryProgress);

Test(Erlang.Tests.ListLengthHostNames.OrdsetSizeProgressTest, Erlang.Tests.ListLengthHostChecks.OrdsetSizeProgress);

Test(Erlang.Tests.ListLengthHostNames.OrdsetSizeCancellationTest, Erlang.Tests.ListLengthHostChecks.OrdsetSizeCancellation);

Test(Erlang.Tests.ListLengthHostNames.OrdsetSizeSuspendResumeTest, Erlang.Tests.ListLengthHostChecks.OrdsetSizeSuspendResume);

Test(

    Erlang.Tests.ListLengthHostNames.LateImproperOriginalArgumentTest,

    Erlang.Tests.ListLengthHostChecks.LateImproperOriginalArgument

);

Test("runtime/length-ordinary-cancellation", Erlang.Tests.ListLengthHostChecks.OrdinaryCancellation);

Test("runtime/length-guard-progress", Erlang.Tests.ListLengthHostChecks.GuardProgress);

Test("runtime/length-guard-cancellation", Erlang.Tests.ListLengthHostChecks.GuardCancellation);

Test("runtime/length-receive-progress", Erlang.Tests.ListLengthHostChecks.ReceiveProgress);

Test("runtime/length-receive-cancellation", Erlang.Tests.ListLengthHostChecks.ReceiveCancellation);

Test("runtime/length-dynamic-map-key-progress", Erlang.Tests.ListLengthHostChecks.DynamicMapKeyProgress);

Test("runtime/length-dynamic-bit-size-progress", Erlang.Tests.ListLengthHostChecks.DynamicBitSizeProgress);

Test("runtime/length-receive-priority-revalidation", Erlang.Tests.ListLengthHostChecks.ReceivePriorityRevalidation);

Test("runtime/length-receive-candidate-removal", Erlang.Tests.ListLengthHostChecks.ReceiveCandidateRemoval);

Test("runtime/length-ordinary-suspend-resume", Erlang.Tests.ListLengthHostChecks.OrdinarySuspendResume);

Test("runtime/length-guard-suspend-resume", Erlang.Tests.ListLengthHostChecks.GuardSuspendResume);

Test("runtime/length-receive-suspend-resume", Erlang.Tests.ListLengthHostChecks.ReceiveSuspendResume);

Test(

    "runtime/length-resolved-budget-excludes-guard-suspension",

    Erlang.Tests.ListLengthReceiveTimerHostChecks.ResolvedBudgetExcludesGuardSuspension

);

Test(Erlang.Tests.ProcLibLifecycleHostNames.ParseAll, Erlang.Tests.ProcLibLifecycleMfaContracts.ParseAll);

Test(Erlang.Tests.ErrorLoggerTermLimitHostNames.Test, Erlang.Tests.ErrorLoggerTermLimitHostChecks.Run);

Test(Erlang.Tests.ProcLibLifecycleHostNames.Isolation, Erlang.Tests.ProcLibLifecycleHostChecks.IsolatedConfiguration);

Test(Erlang.Tests.ProcLibLifecycleHostNames.Await, Erlang.Tests.ProcLibLifecycleHostChecks.AwaitHandler);

Test(Erlang.Tests.ProcLibLifecycleHostNames.Streams, Erlang.Tests.ProcLibLifecycleHostChecks.ActualStandardOutput);

Test(Erlang.Tests.ProcLibLifecycleHostNames.Cancellation, Erlang.Tests.ProcLibLifecycleHostChecks.CancelHandler);

Test(Erlang.Tests.ProcLibLifecycleHostNames.Observations, Erlang.Tests.ProcLibLifecycleObservationChecks.Run);

Test(Erlang.Tests.ProcLibReportProbeNames.PrimitiveTest, Erlang.Tests.ProcLibReportProbeChecks.CapturePrimitives);

Test(Erlang.Tests.ProcLibReportProbeNames.PrettyTest, Erlang.Tests.ProcLibReportProbeChecks.PrettySourceContracts);

Test(Erlang.Tests.ProcLibReportProbeNames.CallbackTest, Erlang.Tests.ProcLibReportProbeChecks.CallbackAwaitControl);

Test(Erlang.Tests.ProcLibReportProbeNames.DeepUnicodeTest, Erlang.Tests.ProcLibUnicodeContinuationHostChecks.Run);

Test(Erlang.Tests.HaltLifecycleHostNames.Test, Erlang.Tests.HaltLifecycleHostChecks.Run);

Test(Erlang.Tests.HaltPlatformHostNames.Test, Erlang.Tests.HaltPlatformHostChecks.Run);

Test(Erlang.Tests.HaltPortHostNames.Test, Erlang.Tests.HaltPortHostChecks.Run);

Test(Erlang.Tests.HaltSubprocessHostNames.Test, Erlang.Tests.HaltSubprocessHostChecks.Run);

Test(Erlang.Tests.CpuTopologyStateHostNames.Test, Erlang.Tests.CpuTopologyStateHostChecks.Run);
Erlang.Tests.CpuTopologyFlagChecks.Register(Test);

Test(Erlang.Tests.RuntimeStatisticsHostParameters.Test, Erlang.Tests.RuntimeStatisticsHostChecks.Run);
Erlang.Tests.StatisticsProtocolChecks.Register(Test);
Erlang.Tests.ReductionBoundaryChecks.Register(Test);
Erlang.Tests.ProcessReductionSnapshotChecks.Register(Test);
Erlang.Tests.StatisticsIoTrapChecks.Register(Test);

Test(Erlang.Tests.MatchSpecHostNames.Test, Erlang.Tests.MatchSpecHostChecks.Run);

Test(Erlang.Tests.ProcessTraceHostParameters.Test, Erlang.Tests.ProcessTraceHostChecks.Run);

Test(Erlang.Tests.SequenceTraceHostParameters.Test, Erlang.Tests.SequenceTraceHostChecks.Run);

Test(Erlang.Tests.SystemMonitorHostNames.Test, Erlang.Tests.SystemMonitorHostChecks.Run);

Test(Erlang.Tests.SystemProfileHostParameters.Test, Erlang.Tests.SystemProfileHostChecks.Run);

Test(Erlang.Tests.ProcessDisplayHostNames.Test, Erlang.Tests.ProcessDisplayHostChecks.Run);

Test(Erlang.Tests.SequenceExitHostParameters.Test, Erlang.Tests.SequenceExitHostChecks.Run);

Test(Erlang.Tests.JointPlatformHostNames.Test, Erlang.Tests.JointPlatformHostChecks.Run);

Test(Erlang.Tests.SpawnRequestHostParameters.Test, Erlang.Tests.SpawnRequestHostChecks.Run);

Test(Erlang.Tests.SpawnRequestHostParameters.PendingTest, Erlang.Tests.PendingSpawnRequestChecks.Run);

Test(Erlang.Tests.NativeRecordHostNames.Test, Erlang.Tests.NativeRecordHostChecks.Run);

Test(Erlang.Tests.NativeRecordDefinitionHostNames.Test, Erlang.Tests.NativeRecordDefinitionHostChecks.Run);

Test(Erlang.Tests.NativeRecordCompletionHostNames.Test, Erlang.Tests.NativeRecordCompletionHostChecks.Run);

Test(Erlang.Tests.ModuleLoadingHostNames.TestName, Erlang.Tests.ModuleLoadingHostChecks.Run);

Test(Erlang.Tests.ProcessTableHostNames.TestName, Erlang.Tests.ProcessTableHostChecks.Run);

Test(Erlang.Tests.ReferenceTextHostNames.TestName, Erlang.Tests.ReferenceTextHostChecks.Run);

Test(Erlang.Tests.FunctionResolutionHostNames.TestName, Erlang.Tests.FunctionResolutionHostChecks.Run);

Test(Erlang.Tests.PreloadedModuleHostNames.TestName, Erlang.Tests.PreloadedModuleHostChecks.Run);

Test(Erlang.Tests.ModuleInformationHostNames.Test, Erlang.Tests.ModuleInformationHostChecks.Run);

Test(Erlang.Tests.ModuleAttributeHostNames.Test, Erlang.Tests.ModuleAttributeHostChecks.Run);

Test(Erlang.Tests.NifDeclarationHostNames.Test, Erlang.Tests.NifDeclarationHostChecks.Run);

Test(Erlang.Tests.NifImageBindingHostNames.Test, Erlang.Tests.NifImageBindingHostChecks.Run);

Test(Erlang.Tests.CodeModificationHostNames.Test, Erlang.Tests.CodeModificationHostChecks.Run);

Test(Erlang.Tests.BeamOnLoadCallbackFaultHostNames.Test, Erlang.Tests.BeamOnLoadCallbackFaultHostChecks.Run);

Test(Erlang.Tests.NifAdmissionHostNames.Test, Erlang.Tests.NifAdmissionHostChecks.Run);

Test(Erlang.Tests.NormalBarrierNames.ActualTest, Erlang.Tests.NormalBarrierChecks.ActualTurnsAuxiliaryAndDirty);

Test(Erlang.Tests.NormalBarrierNames.CancellationTest, Erlang.Tests.NormalBarrierChecks.ConcurrentCancellation);

Test(Erlang.Tests.NormalBarrierNames.RetirementTest, Erlang.Tests.NormalBarrierChecks.ReentrantAndRetirement);

Test(Erlang.Tests.NifAdmissionNames.GateExit, Erlang.Tests.NifAdmissionChecks.GateActorExit);

Test(Erlang.Tests.NifAdmissionNames.Scoped, Erlang.Tests.NifAdmissionChecks.ClaimedScope);

Test(Erlang.Tests.NifAdmissionNames.BarrierExit, Erlang.Tests.NifAdmissionChecks.BarrierActorExit);

Test(Erlang.Tests.NifAdmissionNames.BarrierPending, Erlang.Tests.NifAdmissionChecks.PendingBarrierCancellation);

Test(Erlang.Tests.NormalNativeNames.HostTest, Erlang.Tests.NormalNativeChecks.CountedHostAndSameContext);

Test(Erlang.Tests.NormalNativeNames.AuxiliaryTest, Erlang.Tests.NormalNativeChecks.PendingAuxiliaryContinuation);

Test(Erlang.Tests.NormalNativeNames.CloseTest, Erlang.Tests.NormalNativeChecks.QueuedCancellationAndEarlyClose);

Test(Erlang.Tests.NifSourceEntryHostNames.Test, Erlang.Tests.NifSourceEntryHostChecks.Run);

Test(Erlang.Tests.SourceLoadNifHostNames.Test, Erlang.Tests.SourceLoadNifHostChecks.Run);

Test(Erlang.Tests.SourcePurgeStageHostNames.Test, Erlang.Tests.SourcePurgeStageHostChecks.Run);

Test(Erlang.Tests.BeamClosurePurgeHostNames.Test, Erlang.Tests.BeamClosurePurgeHostChecks.Run);

Test(Erlang.Tests.RawOnLoadExportsHostNames.Test, Erlang.Tests.RawOnLoadExportsHostChecks.Run);

Test(Erlang.Tests.NifBeamEntryHostNames.Test, Erlang.Tests.NifBeamEntryHostChecks.Run);

Test(Erlang.Tests.NifInventoryHostNames.Test, Erlang.Tests.NifInventoryHostChecks.Run);

Test(Erlang.Tests.NifAllocationLedgerHostNames.Test, Erlang.Tests.NifAllocationLedgerHostChecks.Run);

Test(Erlang.Tests.NifAllocationDomainHostNames.Test, Erlang.Tests.NifAllocationDomainHostChecks.Run);

Test(Erlang.Tests.NifReallocationHostNames.Test, Erlang.Tests.NifReallocationHostChecks.Run);

Test(Erlang.Tests.NifLifetimeHostNames.Test, Erlang.Tests.NifLifetimeHostChecks.Run);

Test(Erlang.Tests.DistributionExitLifecycleHostNames.Test, Erlang.Tests.DistributionExitLifecycleHostChecks.Run);

Test(Erlang.Tests.DistributionSystemOutputHostNames.Test, Erlang.Tests.DistributionSystemOutputHostChecks.Run);

Test(

    Erlang.Tests.DistributionPublicationLifecycleHostNames.Test,

    Erlang.Tests.DistributionPublicationLifecycleHostChecks.Run

);

Test(Erlang.Tests.DistributionOutputAdmissionHostNames.Test, Erlang.Tests.DistributionOutputAdmissionHostChecks.Run);

Test(Erlang.Tests.DistributionGroupLeaderOutputHostNames.Test, Erlang.Tests.DistributionGroupLeaderOutputHostChecks.Run);

Test(Erlang.Tests.DistributionGuestSendHostNames.Test, Erlang.Tests.DistributionGuestSendHostChecks.Run);



Test(

    Erlang.Tests.DistributionGuestLinkHostNames.LinkTest,

    Erlang.Tests.DistributionGuestLinkPublicRouteHostChecks.LinkPublishes

);



Test(

    Erlang.Tests.DistributionGuestLinkHostNames.UnlinkTest,

    Erlang.Tests.DistributionGuestLinkPublicRouteHostChecks.InboundUnlinkPublishes

);



Test(Erlang.Tests.DistributionGuestLinkHostNames.LifecycleTest, Erlang.Tests.DistributionGuestLinkHostChecks.Run);

Test(

    Erlang.Tests.DistributionGuestExitHostNames.PublicTwoTest,

    Erlang.Tests.DistributionGuestExitPublicRouteHostChecks.ExitTwoPublishes

);



Test(

    Erlang.Tests.DistributionGuestExitHostNames.PublicThreeTest,

    Erlang.Tests.DistributionGuestExitPublicRouteHostChecks.ExitThreePublishes

);



Test(Erlang.Tests.DistributionGuestExitHostNames.LifecycleTest, Erlang.Tests.DistributionGuestExitHostChecks.Run);

Test(

    Erlang.Tests.DistributionControlWaitHostNames.QueryTest,

    Erlang.Tests.DistributionControlWaitPublicRouteHostChecks.RunQueries

);

Test(

    Erlang.Tests.DistributionControlWaitHostNames.KillTest,

    Erlang.Tests.DistributionControlWaitPublicRouteHostChecks.RunKills

);

Test(Erlang.Tests.DistributionControlWaitHostNames.ContractsTest, Erlang.Tests.DistributionControlWaitHostChecks.Run);

Test(Erlang.Tests.DistributionRetainedLinkHostNames.Test, Erlang.Tests.DistributionRetainedLinkHostChecks.Run);

Test(Erlang.Tests.ActualMinimalBeamGuestSendHostNames.Test, Erlang.Tests.ActualMinimalBeamGuestSendHostChecks.Run);

Test(Erlang.Tests.AsyncDistributionHostNames.Test, Erlang.Tests.AsyncDistributionHostChecks.Run);

Test(Erlang.Tests.ProcessInfoAsyncDistributionHostNames.Test, Erlang.Tests.ProcessInfoAsyncDistributionHostChecks.Run);

Test(Erlang.Tests.SpawnAsyncDistributionHostNames.Test, Erlang.Tests.SpawnAsyncDistributionHostChecks.Run);

Test(Erlang.Tests.ProcessErrorHandlerHostNames.Test, Erlang.Tests.ProcessErrorHandlerHostChecks.Run);

Test(Erlang.Tests.UndefinedLambdaPublicationHostNames.Test, Erlang.Tests.UndefinedLambdaPublicationHostChecks.Run);

Test(Erlang.Tests.NonTailStackLifecycleHostNames.Test, Erlang.Tests.NonTailStackLifecycleHostChecks.Run);

Test(Erlang.Tests.ModuleDeletionHostNames.Test, Erlang.Tests.ModuleDeletionHostChecks.Run);

Test(Erlang.Tests.SourceTailHostNames.Test, Erlang.Tests.SourceTailHostChecks.Run);

Test(Erlang.Tests.RuntimeTailHostNames.Test, Erlang.Tests.RuntimeTailHostChecks.Run);

Test(Erlang.Tests.CodeImageHostNames.Test, Erlang.Tests.CodeImageHostChecks.Run);

Test(Erlang.Tests.ProcessCodeHostNames.Test, Erlang.Tests.ProcessCodeHostChecks.Run);

Test(Erlang.Tests.ProcessGarbageCollectionHostNames.Test, Erlang.Tests.ProcessGarbageCollectionHostChecks.Run);

Test(Erlang.Tests.ProcessInfoObservableHostNames.Test, Erlang.Tests.ProcessInfoObservableHostChecks.Run);

Test(Erlang.Tests.FunctionReloadHostNames.Test, Erlang.Tests.FunctionReloadHostChecks.Run);

Test(Erlang.Tests.CodePurgeHostNames.Test, Erlang.Tests.CodePurgeHostChecks.Run);

Test(Erlang.Tests.CodePurgeOutcomeNames.Test, Erlang.Tests.CodePurgeOutcomeChecks.Run);

Test(Erlang.Tests.ExactImageCodeHostNames.Test, Erlang.Tests.ExactImageCodeHostChecks.Run);

Test(Erlang.Tests.StandardStreamHostNames.Test, Erlang.Tests.StandardStreamHostChecks.Run);

Test(Erlang.Tests.ProcessSuspensionHostNames.Test, Erlang.Tests.ProcessSuspensionHostChecks.Run);

Test(Erlang.Tests.TermDisplayHostNames.Test, Erlang.Tests.TermDisplayHostChecks.Run);

Test(Erlang.Tests.RuntimeNodeQueryHostNames.Test, Erlang.Tests.RuntimeNodeQueryHostChecks.Run);

Test(Erlang.Tests.NodeSpawnHostNames.Test, Erlang.Tests.NodeSpawnHostChecks.Run);

Test(Erlang.Tests.RuntimeNodeControlHostNames.Test, Erlang.Tests.RuntimeNodeControlHostChecks.Run);

Test(Erlang.Tests.ProcessSavedCallHostNames.Test, Erlang.Tests.ProcessSavedCallHostChecks.Run);

Test(Erlang.Tests.PortHostParameters.Test, Erlang.Tests.PortHostChecks.Run);

Test(Erlang.Tests.PortDrainHostParameters.Test, Erlang.Tests.PortDrainHostChecks.Run);

Test(Erlang.Differential.DescriptorIoNames.CancellationTest, Erlang.Differential.DescriptorIoContracts.RunCancellation);

foreach (var fixture in Erlang.Differential.DescriptorIoCases.All)

    Test("runtime/port-fd-io/" + fixture.Name, async () => await Erlang.Differential.DescriptorIoContracts.RunSdk(fixture));

Test(Erlang.Tests.StandardStreamHostNames.ProtocolTest, Erlang.Tests.StandardStreamProtocolChecks.Run);

Test("runtime/exit-pending-kill-cleans-concurrent-alias-signals", Erlang.Tests.ProcessExitHostChecks.PendingKillCleanup);

Test("runtime/io-monitored-group-leader-concurrent-output", Erlang.Tests.IoProtocolHostChecks.ConcurrentOutput);

Test("runtime/monitor-concurrent-termination-and-cancellation", Erlang.Tests.ProcessMonitorHostChecks.ConcurrentTermination);

Test(

    "runtime/alias-pending-signal-selective-wakeup-and-reply-consumption",

    Erlang.Tests.ProcessAliasHostChecks.PendingWakeups

);

Test("runtime/alias-priority-mailbox-removal-and-wakeup", Erlang.Tests.ProcessAliasHostChecks.Mailbox);

Test("runtime/alias-concurrent-reply-wire-identity-owner-cleanup", Erlang.Tests.ProcessAliasHostChecks.Lifecycle);

Test("erlang/hash-iterative-deep-terms-and-no-binary-payload-copy", Erlang.Tests.ErlangHashHostChecks.Resources);

Test("serialization/zero-word-references-reject-out-of-packet-first-word", EtfHostChecks.ZeroWordReferences);

Test("serialization/iovec-borrowing-immutable-fragments-size-and-patching", EtfHostChecks.IoVec);

Test("serialization/decoded-function-environment-and-local-runtime-domains", EtfHostChecks.FunctionsAndLocalDomains);

Test("terms/reference-words-equality-hash-and-allocation-rollover", EtfHostChecks.References);

Test(

    "serialization/physical-zlib-boundaries-trailing-and-truncation",

    () =>

{

    EtfHostChecks.CompressionBoundary();



    return Task.CompletedTask;

}

);

Test(

    "runtime/initialization-ownership-atomic-registry-lifecycle",

    async () => Check(await InitializationLifecycleChecks.Run() == 0)

);

Test("terms/local-function-code-environment-hash-ownership", async () => Check(await LocalFunctionIdentityChecks.Run() == 0));

Test(

    "runtime/external-function-late-binding-context-and-hash",

    async () =>

{

    await using var origin = new ProcessRuntime("function_origin");

    await using var target = new ProcessRuntime("function_target");

    FunctionTerm? function = null;

    var first = origin.Spawn(async context =>

    {

        function = (FunctionTerm)await origin.Modules.Call(

            context,

            "erlang",

            "make_fun",

            Term.A("late_function"),

            Term.A("current"),

            Term.I(0)

        );

        Check(!origin.Modules.HasExport("late_function", "current", 0));

        origin.Modules.Register(

            "late_function",

            "current",

            0,

            (caller, _) => ValueTask.FromResult<Term>(caller.Self)

        );

        Equal(await function.Invoke(context, []), context.Self);

        Term same = await origin.Modules.Call(

            context,

            "erlang",

            "make_fun",

            Term.A("late_function"),

            Term.A("current"),

            Term.I(0)

        );

        Equal(function, same);

        Check(function.GetHashCode() == same.GetHashCode());

        Check(new HashSet<Term> { function }.Contains(same));



        return Term.A("done");

    });

    Equal(await first.Completion, Term.A("normal"));

    Check(function is not null);

    target.Modules.Register(

        "late_function",

        "current",

        0,

        (caller, _) => ValueTask.FromResult<Term>(caller.Self)

    );

    var second = target.Spawn(async context =>

    {

        Equal(await function!.Invoke(context, []), context.Self);



        return Term.A("done");

    });

    Equal(await second.Completion, Term.A("normal"));

}

);

Test(

    "runtime/md5-forged-pending-length-safety",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    int rejected = 0;

    var process = runtime.Spawn(async context =>

    {

        var initial = (BitString)await runtime.Modules.Call(context, "erlang", "md5_init");

        byte[] corrupted = initial.ToArray();

        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(corrupted.AsSpan(24), 65);

        foreach (string operation in new[] { "md5_update", "md5_final" })

        {

            Term[] arguments = operation == "md5_update" ? [new BitString(corrupted), Nil.Value] : [new BitString(corrupted)];

            try

            {

                await runtime.Modules.Call(

                    context,

                    "erlang",

                    operation,

                    arguments

                );

            }

            catch (ErlangException exception)

            {

                Equal(exception.Reason, Term.A("badarg"));

                rejected++;

            }

        }



        return Term.A("done");

    });

    Equal(await process.Completion, Term.A("normal"));

    Check(rejected == 2);

}

);

Test("oracle/prefetch-order-and-bound", Erlang.Tests.OracleExecutionPipelineTests.OrderingAndBound);

Test("oracle/prefetch-failure-provenance", Erlang.Tests.OracleExecutionPipelineTests.OrderedFailureAndCleanup);

Test("oracle/prefetch-early-dispose", Erlang.Tests.OracleExecutionPipelineTests.EarlyDisposeCleanup);

Test("oracle/prefetch-callback-cleanup", Erlang.Tests.OracleExecutionPipelineTests.CallbackFailureCleanup);

Test(

    "terms/atom-name-registry-observation",

    () =>

    {

        string name = "host_observed_atom_name_115";

        var first = new Atom(name);

        Check(AtomNameRegistry.Exists(name));

        var second = Term.A(name);

        Check(!ReferenceEquals(first, second));

        Equal(first, second);

        Check(AtomNameRegistry.Exists(ProcessExitReasons.Normal));



        return Task.CompletedTask;

    }

);

Test(

    "terms/atom-name-registry-concurrent-insertion",

    () =>

    {

        string name = "concurrent_atom_115_" + Guid.NewGuid().ToString("N");

        int before = AtomNameRegistry.Count;

        Parallel.For(0, 500, _ => AtomNameRegistry.Observe(name));

        Check(AtomNameRegistry.Exists(name));

        Check(AtomNameRegistry.Count == before + 1);



        return Task.CompletedTask;

    }

);

Test(

    "terms/identity-deep-reuse",

    () =>

{

    Term value = Nil.Value;

    for (int depth = 0; depth < 20000; depth++)

        value = new Cons(value, Nil.Value);

    Check(value.Equals(value));

    Check(value.NumericEquals(value));

    Check(value.CompareTo(value) == 0);



    return Task.CompletedTask;

}

);

void AddComparatorSortTests()

{

    Test(

        "lists/sort-permutations-stability",

        async () =>

    {

        await using var runtime = new ProcessRuntime();

        var completed = new TaskCompletionSource();

        runtime.Spawn(async context =>

        {

            try

            {

                var random = new Random(791);

                var comparer = new FunctionTerm(

                    2,

                    (_, arguments) => ValueTask.FromResult<Term>(

                    ((TupleTerm)arguments[0]).Items[0].CompareTo(((TupleTerm)arguments[1]).Items[0]) <= 0 ? Term.A(ErlangBooleanAtoms.True) : Term.A(ErlangBooleanAtoms.False))

                );

                for (int sample = 0; sample < 200; sample++)

                {

                    var input = Enumerable.Range(0, sample).Select(index => Term.Tuple(Term.I(random.Next(12)), Term.I(index))).ToArray();

                    var expected = input.OrderBy(value => (int)((Integer)value.Items[0]).Value).Cast<Term>();

                    Equal(await ComparatorSort.Sort(comparer, Cons.From(input), context), Cons.From(expected));

                }

                completed.SetResult();

            }

            catch (Exception error)

            {

                completed.SetException(error);

            }



            return Term.A(ErlangBooleanAtoms.True);

        });

        await completed.Task.WaitAsync(TimeSpan.FromSeconds(30));

    }

    );

    Test(

        "lists/sort-async-large-stack",

        async () =>

    {

        await using var runtime = new ProcessRuntime();

        var completed = new TaskCompletionSource();

        runtime.Spawn(async context =>

        {

            try

            {

                int calls = 0;

                var comparer = new FunctionTerm(

                    2,

                    async (_, arguments) =>

                {

                    if (++calls % 1024 == 0)

                        await Task.Yield();



                    return arguments[0].CompareTo(arguments[1]) <= 0 ? Term.A(ErlangBooleanAtoms.True) : Term.A(ErlangBooleanAtoms.False);

                }

                );

                var values = Enumerable.Range(0, 20000).Select(value => Term.I(20000 - value));

                var sorted = await ComparatorSort.Sort(comparer, Cons.From(values), context);

                Equal(sorted, Cons.From(Enumerable.Range(1, 20000).Select(value => Term.I(value))));

                Check(calls == 19999);

                completed.SetResult();

            }

            catch (Exception error)

            {

                completed.SetException(error);

            }



            return Term.A(ErlangBooleanAtoms.True);

        });

        await completed.Task.WaitAsync(TimeSpan.FromSeconds(30));

    }

    );

}

AddComparatorSortTests();

void Test(string name, Func<Task> body) => tests.Add((name, body));

void TestSynchronous(string name, Action body) => Test(name, () =>
{
    body();

    return Task.CompletedTask;
});

void Check(bool value, string message = "Assertion failed")

{

    if (!value)

        throw new InvalidOperationException(message);

}

void Equal(Term a, Term b) => Check(a.Equals(b), $"Expected {b}, got {a}");

void Throws<T>(Action action) where T : Exception

{

    try

    {

        action();

    }

    catch (T)

    {

        return;

    }

    throw new InvalidOperationException("Expected " + typeof(T).Name);

}

Test(

    "patterns/alias-mismatch-transaction",

    () =>

{

    var bindings = new Dictionary<string, Term> { ["incoming"] = Term.I(7) };

    var pattern = new AliasPattern(new Pattern.Variable("fresh"), new Pattern.Literal(Term.I(2)));

    Check(!pattern.Match(Term.I(1), bindings));

    Check(bindings.Count == 1 && !bindings.ContainsKey("fresh"));

    Equal(bindings["incoming"], Term.I(7));



    return Task.CompletedTask;

}

);

Test(

    "patterns/alias-same-term-and-bindings",

    () =>

{

    var bindings = new Dictionary<string, Term>();

    var pattern = new AliasPattern(new Pattern.Variable("whole"), new Pattern.Tuple([new Pattern.Variable("part")]));

    var value = Term.Tuple(Term.I(42));

    Check(pattern.Match(value, bindings));

    Check(ReferenceEquals(bindings["whole"], value));

    Equal(bindings["part"], Term.I(42));



    return Task.CompletedTask;

}

);

foreach (string source in new[] { "1 ?= 1", "maybe end", "maybe ok else end", "maybe ok ?= wrong ?= nope end", "maybe (ok ?= ok) end", "maybe ok ?= wrong else _ -> ok ?= wrong end" })

{

    Test(

        "compiler/maybe/invalid-grammar/" + source,

        () =>

    {

        Throws<CompileException>(() => new Parser(source).ParseExpression());



        return Task.CompletedTask;

    }

    );

}

Test(

    "compiler/maybe/illegal-guard",

    () =>

{

    try

    {

        new Parser("-module(maybe_guard). -export([run/0]). run()->if maybe true end -> ok end.").ParseModule();

        Check(false);

    }

    catch (CompileException exception)

    {

        Check(exception.Code == "ERL007" && exception.Message == "maybe is not legal in a guard");

    }



    return Task.CompletedTask;

}

);

Test(

    "hybrid/maybe/csharp-method-preserved",

    () =>

{

    string source = "class C { int maybe() => 1; int M() { return maybe(); } }";

    string result = CodeGeneration.Preprocess(source, "maybe-method.cs");

    Check(result.EndsWith(source, StringComparison.Ordinal));



    return Task.CompletedTask;

}

);

Test(

    "hybrid/maybe/nested-and-following-csharp",

    () =>

{

    string result = CodeGeneration.Preprocess("var x = maybe ok ?= maybe ok end,42 else _ -> 0 end. var y = 7;", "maybe.cs");

    Check(result.Contains("Expr.Maybe(", StringComparison.Ordinal) && result.EndsWith(" var y = 7;", StringComparison.Ordinal));



    return Task.CompletedTask;

}

);

Test(

    "oracle/unicode-source-ascii-transport",

    () =>

{

    string source = "try ('𐀀' > '\uffff') of X -> {ok,X} end";

    string command = Erlang.Differential.OracleProtocol.EvaluationCommand(source);

    Check(command.All(c => c <= 127));

    string encoded = command.Split("base64:decode(\"", StringSplitOptions.None)[1].Split('"')[0];

    Check(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(encoded)) == source + ".");

    Check(command.Contains("unicode:characters_to_list") && command.Contains("erl_scan:string") && command.Contains("erl_eval:exprs"));



    return Task.CompletedTask;

}

);

Test(

    "oracle/source-quoting-roundtrip",

    () =>

{

    string source = "{\"quote\\\" slash\\\\\", 'Привет 🌍',\n42}";

    string command = Erlang.Differential.OracleProtocol.EvaluationCommand(source);

    Check(command.All(c => c <= 127) && !command.Contains('\n'));

    string encoded = command.Split("base64:decode(\"", StringSplitOptions.None)[1].Split('"')[0];

    Check(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(encoded)) == source + ".");



    return Task.CompletedTask;

}

);

Test(

    "style/documentation-comment-boundary",

    () =>

{

    string source = "class Example { public void First() {}\n/// <summary>Preserve this text.</summary>\npublic void Second() {} }";

    string formatted = SourceLayout.Apply(source);

    Check(formatted.Contains("/// <summary>Preserve this text.</summary>"));

    Check(formatted.Contains("}\n\n    ///"));

    Check(SourceLayout.Apply(formatted) == formatted);



    return Task.CompletedTask;

}

);

Test(

    "style/multiline-documentation-comment",

    () =>

{

    string source = "class Example { public void First() {}\n/// <summary>\n/// Preserve both lines.\n/// </summary>\npublic void Second() {} }";

    string formatted = SourceLayout.Apply(source);

    Check(formatted.Contains("/// <summary>\n    /// Preserve both lines.\n    /// </summary>"));

    Check(SourceLayout.Apply(formatted) == formatted);



    return Task.CompletedTask;

}

);

async Task<Term> Eval(string source)

{

    await using var runtime = new ProcessRuntime();

    Term? result = null;

    var e = new Parser(source).ParseExpression();

    Semantics.Validate(e);

    var p = runtime.Spawn(async c =>

 {

     result = await Execution.EvaluateAsync(e, c);



     return Term.A("ok");

 });

    Equal(await p.Completion.WaitAsync(TimeSpan.FromSeconds(3)), Term.A("normal"));



    return result!;

}

Test(

    "terms/common-atoms-reused",

    () =>

{

    string[] names = ["ok", "error", "true", "false", "undefined", "normal", "timeout", "badarg", "noproc", "shutdown"];

    foreach (string name in names)

    {

        var first = Term.A(name);

        var second = Term.A(new string(name.ToCharArray()));

        Check(ReferenceEquals(first, second));

        Equal(first, new Atom(name));

        Check(first.GetHashCode() == new Atom(name).GetHashCode());

    }



    return Task.CompletedTask;

}

);

Test(

    "terms/common-atoms-concurrent",

    () =>

{

    var expected = Term.A("ok");

    var results = new Atom[1024];

    Parallel.For(0, results.Length, index => results[index] = Term.A("ok"));

    Check(results.All(atom => ReferenceEquals(atom, expected)));



    return Task.CompletedTask;

}

);

Test(

    "terms/common-atoms-no-per-call-allocation",

    () =>

{

    var expected = Term.A("ok");

    long before = GC.GetAllocatedBytesForCurrentThread();

    bool same = true;

    for (int index = 0; index < 1024; index++)

        same &= ReferenceEquals(expected, Term.A("ok"));

    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

    Check(same && allocated == 0);



    return Task.CompletedTask;

}

);

Test(

    "terms/arbitrary-atoms-not-retained",

    () =>

{

    foreach (string name in new[] { "application_specific_atom", "OK", "", "𐀀", "ok\0" })

    {

        var first = Term.A(name);

        var second = Term.A(name);

        Check(!ReferenceEquals(first, second));

        Equal(first, second);

        Check(first.GetHashCode() == second.GetHashCode());

    }



    return Task.CompletedTask;

}

);

Test(

    "terms/atom-factory-null-contract",

    () =>

{

    try

    {

        Term.A(null!);

        Check(false);

    }

    catch (ArgumentNullException exception)

    {

        Check(exception.ParamName == "name");

    }



    return Task.CompletedTask;

}

);

Test(

    "terms/atom-reuse-parser-etf",

    () =>

{

    var atom = Term.A("ok");

    var parsed = new Parser("ok").ParseExpression();

    Check(parsed is Expr.Literal literal && ReferenceEquals(literal.Value, atom));

    Check(ReferenceEquals(ExternalTermFormat.Decode(ExternalTermFormat.Encode(atom)), atom));



    return Task.CompletedTask;

}

);

Test(

    "terms/exact-numeric-equality",

    () =>

 {

     Check(!Term.I(1).Equals(new FloatTerm(1)));

     Check(Term.I(1).NumericEquals(new FloatTerm(1)));



     return Task.CompletedTask;

 }

);

Test(

    "terms/large-integer-double-comparison",

    () =>

 {

     Check(new Integer(BigInteger.Parse("9007199254740993")).CompareTo(new FloatTerm(9007199254740992)) > 0);

     Check(new Integer(BigInteger.One << 2000).CompareTo(new FloatTerm(double.MaxValue)) > 0);



     return Task.CompletedTask;

 }

);

Test(

    "terms/integer-double-nearest-even",

    () =>

 {

     foreach ((string source, double expected) in new[] { ("9007199254740993", 9007199254740992.0), ("9007199254740995", 9007199254740996.0), ("-9007199254740995", -9007199254740996.0), ("18014398509481983", 18014398509481984.0) })

     {

         Check(new Integer(BigInteger.Parse(source)).TryToDouble(out double actual));

         Check(actual == expected);

     }



     return Task.CompletedTask;

 }

);

Test(

    "terms/integer-double-overflow",

    () =>

 {

     Check(!new Integer(BigInteger.One << 2000).TryToDouble(out _));

     BigInteger max = (BigInteger.One << 1024) - (BigInteger.One << 971);

     Check(new Integer(max + (BigInteger.One << 970) - 1).TryToDouble(out double value) && value == double.MaxValue);

     Check(!new Integer(max + (BigInteger.One << 970)).TryToDouble(out _));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/numeric-mixed-nearest-even",

    async () => Equal(

        await Eval("{9007199254740995+0.0,0.0+9007199254740995,9007199254740995*1.0,9007199254740995-9007199254740996.0}"),

        Term.Tuple(

            new FloatTerm(9007199254740996.0),

            new FloatTerm(9007199254740996.0),

            new FloatTerm(9007199254740996.0),

            new FloatTerm(0.0)

        )

    )

);

Test(

    "compiler/numeric-integer-division-rounding",

    async () =>

 {

     Equal(await Eval("9007199254740995/1"), new FloatTerm(9007199254740996.0));

     Equal(await Eval("1/9007199254740995"), new FloatTerm(1.0 / 9007199254740996.0));

 }

);

Test(

    "compiler/numeric-conversion-overflow-badarith",

    async () =>

 {

     string huge = (BigInteger.One << 2000).ToString(System.Globalization.CultureInfo.InvariantCulture);

     foreach (string source in new[] { "1/" + huge, huge + "*0.0", "0.0/" + huge })

         Equal(await MapError(source), Term.A("badarith"));

 }

);

Test(

    "compiler/numeric-conversion-guard-failure",

    async () =>

 {

     string huge = (BigInteger.One << 2000).ToString(System.Globalization.CultureInfo.InvariantCulture);

     Equal(await Eval("case " + huge + " of X when 0.0/X =:= 0.0 -> wrong; _ -> ok end"), Term.A("ok"));

 }

);

Test(

    "terms/negative-fraction-comparison",

    () =>

 {

     Check(Term.I(-1).CompareTo(new FloatTerm(-1.5)) > 0);

     Check(Term.I(0).CompareTo(new FloatTerm(double.Epsilon)) < 0);



     return Task.CompletedTask;

 }

);

Test(

    "terms/type-order",

    () =>

 {

     Term[] terms = [Term.I(1), Term.A("a"), new ReferenceTerm("n", 1), new FunctionTerm(0, (c, a) => ValueTask.FromResult<Term>(Term.A("ok"))), new PortTerm("n", 1), new Pid("n", 1), Term.Tuple(), new MapTerm([]), Nil.Value, Term.List(Term.I(0)), new BitString([])];

     for (int i = 1; i < terms.Length; i++)

         Check(terms[i - 1].CompareTo(terms[i]) < 0);



     return Task.CompletedTask;

 }

);

Test(

    "terms/tuple-arity-first",

    () =>

 {

     Check(Term.Tuple(Term.I(999)).CompareTo(Term.Tuple(Term.I(0), Term.I(0))) < 0);



     return Task.CompletedTask;

 }

);

Test(

    "terms/improper-list",

    () =>

 {

     var l = new Cons(Term.I(1), Term.A("tail"));

     Equal(l, new Cons(Term.I(1), Term.A("tail")));

     Throws<ErlangException>(() => Cons.Items(l).ToArray());



     return Task.CompletedTask;

 }

);

Test(

    "terms/map-exact-keys",

    () =>

 {

     var m = new MapTerm([new(Term.I(1), Term.A("int")), new(new FloatTerm(1), Term.A("float"))]);

     Check(m.Entries.Count == 2);

     Equal(m.Get(Term.I(1)), Term.A("int"));

     Equal(m.Get(new FloatTerm(1)), Term.A("float"));



     return Task.CompletedTask;

 }

);

Test(

    "terms/map-integer-before-all-floats",

    () =>

 {

     var m = new MapTerm([new(new FloatTerm(-100), Term.A("float")), new(Term.I(100), Term.A("integer"))]);

     Check(m.Entries[0].Key is Integer);



     return Task.CompletedTask;

 }

);

Test(

    "terms/signed-zero-otp29",

    () =>

 {

     Term positive = new FloatTerm(0.0), negative = new FloatTerm(-0.0);

     Check(!positive.Equals(negative));

     Check(positive.NumericEquals(negative));

     Equal(ExternalTermFormat.Decode(ExternalTermFormat.Encode(negative)), negative);



     return Task.CompletedTask;

 }

);

Test("terms/atom-codepoint-order", () =>

 {

     Check(Term.A("\U00010000").CompareTo(Term.A("\uffff")) > 0);



     return Task.CompletedTask;

 });

Test("compiler/quoted-unicode-valid-codepoint-order", async () => Equal(await Eval("'𐀀' > '\ufffd'"), Term.A("true")));

Test(

    "compiler/quoted-unicode-illegal-character",

    () =>

{

    foreach (string invalid in new[] { "\ufffe", "\uffff", "\ud800", "\udfff" })

        foreach (string quote in new[] { "'", "\"" })

            Throws<CompileException>(() => new Parser(quote + invalid + quote).ParseExpression());



    return Task.CompletedTask;

}

);

Test(

    "terms/structural-hash",

    () =>

 {

     Term[] a = [Term.Tuple(Term.I(1), Term.List(Term.A("a"))), new FloatTerm(-0.0), new BitString([255], 3), new MapTerm([new(Term.A("x"), Term.I(2))])];

     foreach (var t in a)

         Check(t.GetHashCode() == ExternalTermFormat.Decode(ExternalTermFormat.Encode(t)).GetHashCode());



     return Task.CompletedTask;

 }

);

Test("terms/unicode-list", () =>

 {

     string s = "Привет 🌍";

     Check(Term.Text(Term.String(s)) == s);



     return Task.CompletedTask;

 });

Test(

    "terms/immutable-binary",

    () =>

 {

     byte[] bytes = [255];

     var b = new BitString(bytes, 3);

     bytes[0] = 0;

     Check(b.ToArray()[0] == 224);

     var copy = b.ToArray();

     copy[0] = 0;

     Check(b.ToArray()[0] == 224);



     return Task.CompletedTask;

 }

);

Test(

    "patterns/repeated-variable",

    () =>

 {

     var p = new Pattern.Tuple([new Pattern.Variable("X"), new Pattern.Variable("X")]);

     var b = new Dictionary<string, Term>();

     Check(!p.Match(Term.Tuple(Term.I(1), Term.I(2)), b));

     Check(b.Count == 0);

     Check(p.Match(Term.Tuple(Term.I(1), Term.I(1)), b));

     Equal(b["X"], Term.I(1));



     return Task.CompletedTask;

 }

);

Test(

    "patterns/already-bound",

    () =>

 {

     var b = new Dictionary<string, Term> { { "X", Term.I(1) } };

     Check(!new Pattern.Variable("X").Match(new FloatTerm(1), b));

     Equal(b["X"], Term.I(1));



     return Task.CompletedTask;

 }

);

Test(

    "patterns/list-tail",

    () =>

 {

     var p = new Pattern.List([new Pattern.Variable("H")], new Pattern.Variable("T"));

     var b = new Dictionary<string, Term>();

     Check(p.Match(Term.List(Term.I(1), Term.I(2)), b));

     Equal(b["T"], Term.List(Term.I(2)));



     return Task.CompletedTask;

 }

);

Test(

    "mailbox/later-match-preserves-order",

    async () =>

 {

     var m = new Mailbox();

     m.Send(Term.I(1));

     m.Send(Term.A("pick"));

     m.Send(Term.I(2));

     Equal((await m.ReceiveAsync(t => t is Atom ? t : null, TimeSpan.Zero))!, Term.A("pick"));

     Equal((await m.ReceiveAsync(t => t, TimeSpan.Zero))!, Term.I(1));

     Equal((await m.ReceiveAsync(t => t, TimeSpan.Zero))!, Term.I(2));

 }

);

Test(

    "mailbox/zero-timeout-retains",

    async () =>

 {

     var m = new Mailbox();

     m.Send(Term.I(1));

     Check(await m.ReceiveAsync(t => t is Atom ? t : null, TimeSpan.Zero) == null);

     Check(m.Count == 1);

 }

);

Test(

    "mailbox/timeout",

    async () =>

 {

     var m = new Mailbox();

     var sw = Stopwatch.StartNew();

     Check(await m.ReceiveAsync(t => t, TimeSpan.FromMilliseconds(25)) == null);

     Check(sw.ElapsedMilliseconds >= 15);

 }

);

Test(

    "mailbox/concurrent-arrival",

    async () =>

 {

     var m = new Mailbox();

     var receive = m.ReceiveAsync(t => t, TimeSpan.FromSeconds(2));

     await Task.Yield();

     m.Send(Term.I(42));

     Equal((await receive)!, Term.I(42));

 }

);

Test(

    "mailbox/cancel",

    async () =>

 {

     var m = new Mailbox();

     using var cancel = new CancellationTokenSource();

     var task = m.ReceiveAsync(t => t, null, cancel.Token).AsTask();

     cancel.Cancel();

     try

     {

         await task;

         throw new InvalidOperationException();

     }

     catch (OperationCanceledException) { }

 }

);

Test(

    "mailbox/sender-order-stress",

    async () =>

 {

     var m = new Mailbox();

     await Task.WhenAll(Enumerable.Range(0, 4).Select(sender => Task.Run(() =>

     {

         for (int i = 0; i < 250; i++)

             m.Send(Term.Tuple(Term.I(sender), Term.I(i)));

     })));

     for (int sender = 0; sender < 4; sender++)

         for (int i = 0; i < 250; i++)

         {

             int s = sender;

             var v = (TupleTerm)(await m.ReceiveAsync(t => t is TupleTerm x && x.Items[0].Equals(Term.I(s)) ? x : null, TimeSpan.Zero))!;

             Equal(v.Items[1], Term.I(i));

         }

     Check(m.Count == 0);

 }

);

Test(

    "runtime/process-self-and-dictionary",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var p = r.Spawn(async c =>

     {

         Equal(await r.Modules.Call(c, "erlang", "self"), c.Self);

         Equal(await r.Modules.Call(

             c,

             "erlang",

             "put",

             Term.A("key"),

             Term.I(42)

         ), Term.A("undefined"));

         Equal(await r.Modules.Call(

             c,

             "erlang",

             "get",

             Term.A("key")

         ), Term.I(42));

         Equal(await r.Modules.Call(

             c,

             "erlang",

             "erase",

             Term.A("key")

         ), Term.I(42));



         return Term.A("ok");

     });

     Equal(await p.Completion, Term.A("normal"));

 }

);

Test(

    "runtime/registration-cleanup",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

     var p = r.Spawn(async c =>

     {

         await gate.Task;



         return Term.A("ok");

     });

     r.Register("test", p.Pid);

     Equal(r.WhereIs("test"), p.Pid);

     Throws<ErlangException>(() => r.Register("other", p.Pid));

     gate.SetResult();

     Equal(await p.Completion, Term.A("normal"));

     Equal(r.WhereIs("test"), Term.A("undefined"));

 }

);

Test(

    "runtime/monitor-down",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

     var target = r.Spawn(async c =>

     {

         await release.Task;

         throw new ErlangException(Term.A("boom"), "exit");

     });

     Term? down = null;

     var observer = r.Spawn(async c =>

     {

         var reference = r.Monitor(c, target.Pid);

         release.TrySetResult();

         down = await c.ReceiveAsync(t => t is TupleTerm x && x.Items[0].Equals(Term.A("DOWN")) && x.Items[1].Equals(reference) ? x : null, TimeSpan.FromSeconds(2));



         return Term.A("ok");

     });

     Equal(await observer.Completion, Term.A("normal"));

     Check(down is TupleTerm { Items.Count: 5 } d && d.Items[4].Equals(Term.A("boom")));

 }

);

Test(

    "runtime/monitor-noproc-and-flush",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var observer = r.Spawn(c =>

     {

         var reference = r.Monitor(c, new Pid(r.Node, 999));

         Check(c.Mailbox.Count == 1);

         r.Demonitor(c, reference, true);

         Check(c.Mailbox.Count == 0);



         return ValueTask.FromResult<Term>(Term.A("ok"));

     });

     Equal(await observer.Completion, Term.A("normal"));

 }

);

Test(

    "runtime/link-trap-exit",

    async () =>

 {

     await using var r = new ProcessRuntime();

     Term? signal = null;

     var parent = r.Spawn(async c =>

     {

         c.TrapExits = true;

         var child = r.Spawn(x => throw new ErlangException(Term.A("boom"), "exit"), c, true);

         signal = await c.ReceiveAsync(t => t is TupleTerm x && x.Items[0].Equals(Term.A("EXIT")) ? x : null, TimeSpan.FromSeconds(2));



         return Term.A("ok");

     });

     Equal(await parent.Completion, Term.A("normal"));

     Check(signal is TupleTerm x && x.Items[2].Equals(Term.A("boom")));

 }

);

Test(

    "runtime/link-propagation",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var parent = r.Spawn(async c =>

     {

         r.Spawn(x => throw new ErlangException(Term.A("boom"), "exit"), c, true);

         await c.ReceiveAsync(t => t);



         return Term.A("unreachable");

     });

     Equal(await parent.Completion, Term.A("boom"));

 }

);

Test(

    "runtime/normal-link-exit-ignored",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var parent = r.Spawn(async c =>

     {

         var child = r.Spawn(x => ValueTask.FromResult<Term>(Term.A("ok")), c, true);

         await child.Completion;

         Check(r.IsAlive(c.Self));



         return Term.A("ok");

     });

     Equal(await parent.Completion, Term.A("normal"));

 }

);

Test(

    "runtime/kill-untrappable",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

     var target = r.Spawn(async c =>

     {

         c.TrapExits = true;

         ready.SetResult();

         await c.ReceiveAsync(t => t);



         return Term.A("unreachable");

     });

     await ready.Task;

     var sender = r.Spawn(c =>

     {

         r.Exit(c, target.Pid, Term.A("kill"));



         return ValueTask.FromResult<Term>(Term.A("ok"));

     });

     await sender.Completion;

     Equal(await target.Completion, Term.A("killed"));

     Check(!r.IsAlive(target.Pid));

 }

);

Test(

    "runtime/1000-waiting-processes",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var ps = Enumerable.Range(0, 1000).Select(_ => r.Spawn(async c =>

     {

         Equal((await c.ReceiveAsync(t => t, TimeSpan.FromSeconds(5)))!, Term.A("go"));



         return Term.A("ok");

     })).ToArray();

     foreach (var p in ps)

         r.Send(p.Pid, Term.A("go"));

     var reasons = await Task.WhenAll(ps.Select(p => p.Completion));

     Check(reasons.All(x => x.Equals(Term.A("normal"))));

 }

);

Test("compiler/arithmetic-precedence", async () => Equal(await Eval("1 + 2 * 3"), Term.I(7)));

Test(

    "compiler/exact-equality",

    async () => Equal(await Eval("{1 == 1.0, 1 =:= 1.0}"), Term.Tuple(Term.A("true"), Term.A("false")))

);

Test(

    "compiler/case-pattern-guard",

    async () => Equal(await Eval("case {hello, 42} of {hello, X} when is_integer(X), X > 0 -> X; _ -> bad end"), Term.I(42))

);

Test(

    "compiler/guard-error-rejects",

    async () => Equal(await Eval("case a of X when hd(X) == 1 -> bad; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/guard-alternative",

    async () => Equal(await Eval("case a of X when hd(X) == 1; is_atom(X) -> ok end"), Term.A("ok"))

);

Test(

    "compiler/list-fun-map",

    async () => Equal(await Eval("lists:map(fun(X) -> X * 2 end, [1,2,3])"), Term.List(Term.I(2), Term.I(4), Term.I(6)))

);

Test(

    "compiler/receive-after-zero",

    async () => Equal(await Eval("receive {hello, X} -> X after 0 -> timeout end"), Term.A("timeout"))

);

Test("compiler/binding-and-repeat", async () => Equal(await Eval("case {1,1} of {X,X} -> X; _ -> bad end"), Term.I(1)));

Test(

    "compiler/single-assignment-mismatch",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var e = new Parser("case ok of ok -> X = 1, X = 2 end").ParseExpression();

     Semantics.Validate(e);

     var p = r.Spawn(c => Execution.EvaluateAsync(e, c));

     Check((await p.Completion) is TupleTerm t && t.Items[0] is TupleTerm error && error.Items[0].Equals(Term.A("badmatch")));

 }

);

Test(

    "compiler/unbound-diagnostic",

    () =>

 {

     Throws<CompileException>(() => Semantics.Validate(new Parser("X + 1").ParseExpression()));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/unsafe-variable-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("-module(a). -export([f/1]). f(A) -> case A of 1 -> X = 1; _ -> ok end, X.").ParseModule());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/illegal-guard-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("-module(a). -export([f/1]). f(X) when io:format(\"~p\", [X]) -> ok.").ParseModule());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/quoted-keyword-atom",

    async () => Equal(await Eval("{'receive', 'end'}"), Term.Tuple(Term.A("receive"), Term.A("end")))

);

Test(

    "compiler/module-clauses-private-function",

    async () =>

 {

     var m = new Parser("-module(a). -export([f/1]). f(0) -> zero; f(X) when is_integer(X) -> g(X). g(X) -> X + 1.").ParseModule();

     await using var r = new ProcessRuntime();

     m.Register(r.Modules);

     Term? result = null;

     var p = r.Spawn(async c =>

     {

         result = await r.Modules.Call(

             c,

             "a",

             "f",

             Term.I(2)

         );



         return Term.A("ok");

     });

     Equal(await p.Completion, Term.A("normal"));

     Equal(result!, Term.I(3));

     Check(!r.Modules.Exports.Contains(("a", "g", 1)));

 }

);

Test(

    "compiler/spawn-fun-child-self",

    async () =>

 {

     await using var r = new ProcessRuntime();

     Term? result = null;

     var e = new Parser("spawn(fun() -> self() end)").ParseExpression();

     var p = r.Spawn(async c =>

     {

         result = await Execution.EvaluateAsync(e, c);

         Check(result is Pid child && !child.Equals(c.Self));



         return Term.A("ok");

     });

     Equal(await p.Completion, Term.A("normal"));

 }

);

Test(

    "compiler/selective-receive-clause-order",

    async () =>

 {

     await using var r = new ProcessRuntime();

     Term? result = null;

     var e = new Parser("receive {n, X} when X > 10 -> high; {n, X} -> X after 1000 -> timeout end").ParseExpression();

     var p = r.Spawn(async c =>

     {

         result = await Execution.EvaluateAsync(e, c);



         return Term.A("ok");

     });

     r.Send(p.Pid, Term.Tuple(Term.A("other"), Term.I(0)));

     r.Send(p.Pid, Term.Tuple(Term.A("n"), Term.I(1)));

     r.Send(p.Pid, Term.Tuple(Term.A("n"), Term.I(20)));

     Equal(await p.Completion, Term.A("normal"));

     Equal(result!, Term.I(1));

 }

);

Test(

    "hybrid/csharp-strings-comments-raw-preserved",

    () =>

 {

     string source = "class A { string s = \"receive {a} -> ok end.\"; string r = \"\"\"case x of a -> b end.\"\"\"; /* receive {a} -> ok end. */ int receive() => 1; }";

     string generated = CodeGeneration.Preprocess(source, "a.cs");

     Check(generated.EndsWith(source, StringComparison.Ordinal));



     return Task.CompletedTask;

 }

);

Test(

    "hybrid/source-map-and-lowering",

    () =>

 {

     string source = "using Erlang; class A { async Task<Term> Run(ProcessContext erlangProcess) { return receive {hello, Name} -> Name after 0 -> ok end. } }";

     string generated = CodeGeneration.Preprocess(source, "a.cs");

     Check(generated.Contains("#line 1"));

     Check(generated.Contains("await global::Erlang.Compiler.Execution.EvaluateAsync"));

     Check(!generated.Contains("return receive"));



     return Task.CompletedTask;

 }

);

Test(

    "hybrid/nested-case-and-fun",

    () =>

 {

     string source = "class A { async Task Run(ProcessContext erlangProcess) { var result = case 1 of X -> fun(Y) -> X + Y end end. } }";

     string generated = CodeGeneration.Preprocess(source, "a.cs");

     Check(generated.Contains("Expr.Case"));

     Check(generated.Contains("Expr.Fun"));



     return Task.CompletedTask;

 }

);

Test(

    "etf/reference-vectors",

    () =>

 {

     Equal(ExternalTermFormat.Decode([131, 97, 42]), Term.I(42));

     Equal(ExternalTermFormat.Decode([131, 100, 0, 2, 111, 107]), Term.A("ok"));

     Equal(ExternalTermFormat.Decode([131, 104, 2, 119, 2, 111, 107, 97, 42]), Term.Tuple(Term.A("ok"), Term.I(42)));

     Check(ExternalTermFormat.Encode(Term.I(42)).SequenceEqual(new byte[] { 131, 97, 42 }));



     return Task.CompletedTask;

 }

);

Test(

    "etf/roundtrip-all-supported-kinds",

    () =>

 {

     Term[] terms = [new Integer(BigInteger.One << 300), new Integer(-(BigInteger.One << 300)), Term.I(-42), new FloatTerm(1.5), Term.A("世界"), Term.List(Term.I(1)), new Cons(Term.A("x"), Term.A("tail")), Term.Tuple(Term.A("ok"), Nil.Value), new BitString([128], 1), new BitString([0, 255]), new Pid("n@h", ulong.MaxValue, 42), new PortTerm("n@h", ulong.MaxValue, 42), new ReferenceTerm("n@h", ulong.MaxValue, 42), new MapTerm([new(Term.I(1), Term.A("a")), new(new FloatTerm(1), Term.A("b"))])];

     foreach (var t in terms)

         Equal(ExternalTermFormat.Decode(ExternalTermFormat.Encode(t)), t);



     return Task.CompletedTask;

 }

);

Test(

    "etf/malformed-input-limits",

    () =>

 {

     Throws<ErlangException>(() => ExternalTermFormat.Decode([131, 108, 255, 255, 255, 255]));

     Throws<ErlangException>(() => ExternalTermFormat.Decode([131, 97]));

     Throws<ErlangException>(() => ExternalTermFormat.Decode([131, 97, 1, 0]));

     Throws<ErlangException>(() => ExternalTermFormat.Decode([131, 119, 1, 255]));

     Throws<ErlangException>(() => ExternalTermFormat.Decode([131, 112]));



     return Task.CompletedTask;

 }

);

Test(

    "etf/random-integer-property",

    () =>

 {

     var random = new Random(42);

     for (int i = 0; i < 200; i++)

     {

         byte[] bytes = new byte[random.Next(1, 128)];

         random.NextBytes(bytes);

         Term n = new Integer(new BigInteger(bytes));

         Equal(ExternalTermFormat.Decode(ExternalTermFormat.Encode(n)), n);

     }



     return Task.CompletedTask;

 }

);

Test("modules/lists-member-exact", async () => Equal(await Eval("lists:member(1, [1.0])"), Term.A("false")));

Test(

    "modules/lists-and-maps",

    async () =>

 {

     Equal(

         await Eval("{length([1,2]), lists:reverse([1,2]), lists:sum([1,2,3]), hd([ok])}"),

         Term.Tuple(

             Term.I(2),

             Term.List(Term.I(2), Term.I(1)),

             Term.I(6),

             Term.A("ok")

         )

     );

 }

);

Test(

    "compiler/tail-recursion-50000",

    async () =>

 {

     var m = new Parser("-module(loop). -export([run/1]). run(0) -> ok; run(N) -> case N > 0 of true -> run(N - 1) end.").ParseModule();

     await using var r = new ProcessRuntime();

     m.Register(r.Modules);

     Term? result = null;

     var p = r.Spawn(async c =>

     {

         result = await r.Modules.Call(

             c,

             "loop",

             "run",

             Term.I(50000)

         );



         return Term.A("ok");

     });

     Equal(await p.Completion.WaitAsync(TimeSpan.FromSeconds(10)), Term.A("normal"));

     Equal(result!, Term.A("ok"));

 }

);

Test(

    "hybrid/ordinary-fun-call",

    () =>

 {

     string source = "class C { int fun(int x)=>x; int F()=>fun(1); int G(){return fun(2);} }";

     Check(CodeGeneration.Preprocess(source, "c.cs").EndsWith(source, StringComparison.Ordinal));



     return Task.CompletedTask;

 }

);

Test(

    "hybrid/csharp-switch-and-erlang-case",

    () =>

 {

     string source = "class C { async Task F(ProcessContext erlangProcess) { switch(1){case 1: break; case 2: break; default: break;} var result = case 2 of X -> X end. } }";

     var generated = CodeGeneration.Preprocess(source, "c.cs");

     Check(generated.Contains("switch(1){case 1: break; case 2: break; default: break;}"));

     Check(generated.Contains("Expr.Case"));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/unsafe-variable-rebinding-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("-module(a). -export([f/1]). f(A) -> case A of 1 -> X = 1; _ -> ok end, X = 2.").ParseModule());



     return Task.CompletedTask;

 }

);

Test("compiler/signed-zero-pattern", async () => Equal(await Eval("case -0.0 of 0.0 -> wrong; -0.0 -> ok end"), Term.A("ok")));

Test(

    "host_proc_lib_stop_bare_runtime_ack_consumed",

    Erlang.Tests.ProcLibStopHostChecks.Run

);

Test(

    "otp/gen-server-call-cast-info-stop",

    async () =>

{

    await using var r = new ProcessRuntime();

    var callback = new CounterServer();

    var server = await GenServer.Start(r, callback, Term.I(0));

    var client = r.Spawn(async c =>

 {

     GenServer.Cast(c, server.Pid, Term.I(2));

     r.Send(server.Pid, Term.I(3));

     Equal(await GenServer.Call(c, server.Pid, Term.A("get")), Term.I(5));

     Equal(await GenServer.Call(c, server.Pid, Term.A("stop")), Term.A("ok"));



     return Term.A("ok");

 });

    Equal(await client.Completion, Term.A("normal"));

    Equal(await server.Completion, Term.A("normal"));

    Check(callback.Terminated);

}

);

Test(

    "otp/gen-server-crash-monitor",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var server = await GenServer.Start(r, new CounterServer(), Term.I(0));

     var client = r.Spawn(async c =>

     {

         try

         {

             await GenServer.Call(c, server.Pid, Term.A("crash"));

             throw new InvalidOperationException("Expected crash");

         }

         catch (ErlangException ex)

         {

             Check(ex.ExceptionClass == "exit");

         }



         return Term.A("ok");

     });

     Equal(await client.Completion, Term.A("normal"));

     Check(!r.IsAlive(server.Pid));

 }

);

Test(

    "otp/gen-server-timeout",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var server = await GenServer.Start(r, new CounterServer(), Term.I(0));

     var client = r.Spawn(async c =>

     {

         try

         {

             await GenServer.Call(

                 c,

                 server.Pid,

                 Term.A("noreply"),

                 TimeSpan.FromMilliseconds(20)

             );

             throw new InvalidOperationException("Expected timeout");

         }

         catch (ErlangException ex)

         {

             Equal(ex.Reason, Term.A("timeout"));

         }



         return Term.A("ok");

     });

     Equal(await client.Completion, Term.A("normal"));

 }

);

Test(

    "otp/gen-server-init-error",

    async () =>

 {

     await using var r = new ProcessRuntime();

     try

     {

         await GenServer.Start(r, new CounterServer(), Term.A("fail"));

         throw new InvalidOperationException("Expected init failure");

     }

     catch (ErlangException ex)

     {

         Equal(ex.Reason, Term.A("init_failed"));

     }

 }

);

foreach (var strategy in new[] { RestartStrategy.OneForOne, RestartStrategy.OneForAll, RestartStrategy.RestForOne })

    Test(

        "otp/supervisor-" + strategy,

        async () =>

    {

        await using var r = new ProcessRuntime();

        int[] starts = [0, 0, 0];

        var restartObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);



        ChildSpec Spec(int index) => new(

            Term.I(index),

            c =>

 {

     if (Interlocked.Increment(ref starts[index]) == 2 && index == 1)

         restartObserved.TrySetResult();



     return ValueTask.FromResult(r.Spawn(async child =>

     {

         await child.ReceiveAsync(t => t);



         return Term.A("ok");

     }, c, true));

 }

        );

        var supervisor = await Supervisor.Start(

            r,

            [Spec(0), Spec(1), Spec(2)],

            strategy,

            5

        );

        var initial = supervisor.Children.Select(x => x.Pid).ToArray();

        var killer = r.Spawn(c =>

 {

     r.Exit(c, initial[1], Term.A("boom"));



     return ValueTask.FromResult<Term>(Term.A("ok"));

 });

        await killer.Completion;

        await restartObserved.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Wait for the restart batch to finish publishing its complete child list.

        var deadline = Stopwatch.StartNew();

        while (supervisor.Children.Count != 3 && deadline.Elapsed < TimeSpan.FromSeconds(2))

            await Task.Delay(1);

        Check(starts[0] == (strategy == RestartStrategy.OneForAll ? 2 : 1));

        Check(starts[1] == 2);

        Check(starts[2] == (strategy == RestartStrategy.OneForOne ? 1 : 2));

        await Supervisor.Stop(r, supervisor);

        Equal(await supervisor.Process.Completion, Term.A("shutdown"));

        Check(supervisor.Children.Count == 0);

    }

    );

Test(

    "otp/supervisor-simple-host-template-required",

    async () =>

    {

        await using var runtime = new ProcessRuntime();

        try

        {

            await Supervisor.Start(runtime, [], RestartStrategy.SimpleOneForOne);

            throw new InvalidOperationException("Expected missing simple MFA template rejection");

        }

        catch (ErlangException error)

        {

            Equal(error.Reason, Term.A("badarg"));

        }

    }

);

Test(

    "otp/supervisor-transient-temporary-normal",

    async () =>

 {

     await using var r = new ProcessRuntime();

     int starts = 0;

     var childReady = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);

     var supervisor = await Supervisor.Start(

         r,

         [new ChildSpec(

             Term.A("t"),

             c =>

 {

 starts++;

 var p = r.Spawn(async x =>

 {

 await x.ReceiveAsync(t => t);



 return Term.A("ok");

 }, c, true);

 childReady.SetResult(p.Pid);



 return ValueTask.FromResult(p);

 },

             RestartPolicy.Transient

         )]

     );

     var pid = await childReady.Task;

     r.Send(pid, Term.A("finish"));

     var deadline = Stopwatch.StartNew();

     while (supervisor.Children.Count != 0 && deadline.Elapsed < TimeSpan.FromSeconds(2))

         await Task.Delay(1);

     Check(starts == 1 && supervisor.Children.Count == 0);

     await Supervisor.Stop(r, supervisor);

 }

);

Test(

    "otp/supervisor-restart-intensity",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var trigger = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);

     var supervisor = await Supervisor.Start(

         r,

         [new ChildSpec(

             Term.A("child"),

             c =>

 {

 var p = r.Spawn(async x =>

 {

 await x.ReceiveAsync(t => t);

 x.Exit(Term.A("boom"));



 return Term.A("ok");

 }, c, true);

 trigger.TrySetResult(p.Pid);



 return ValueTask.FromResult(p);

 }

         )],

         intensity: 0

     );

     r.Send(await trigger.Task, Term.A("crash"));

     Equal(await supervisor.Process.Completion.WaitAsync(TimeSpan.FromSeconds(2)), Term.A("shutdown"));

     Check(supervisor.Children.Count == 0);

 }

);

Test(

    "otp/supervisor-temporary-abnormal-no-restart",

    async () =>

 {

     await using var r = new ProcessRuntime();

     int starts = 0;

     var supervisor = await Supervisor.Start(

         r,

         [new ChildSpec(

             Term.A("child"),

             c =>

 {

 starts++;



 return ValueTask.FromResult(r.Spawn(async x =>

 {

 await x.ReceiveAsync(t => t);

 x.Exit(Term.A("boom"));



 return Term.A("ok");

 }, c, true));

 },

             RestartPolicy.Temporary

         )],

         intensity: 0

     );

     r.Send(supervisor.Children[0].Pid, Term.A("crash"));

     var deadline = Stopwatch.StartNew();

     while (supervisor.Children.Count != 0 && deadline.Elapsed < TimeSpan.FromSeconds(2))

         await Task.Delay(1);

     Check(starts == 1 && supervisor.Children.Count == 0);

     Check(r.IsAlive(supervisor.Process.Pid));

     await Supervisor.Stop(r, supervisor);

 }

);

Test(

    "runtime/link-cascade-10000",

    async () =>

 {

     await using var r = new ProcessRuntime();

     ProcessContext? previous = null;

     var processes = new List<ProcessHandle>();

     for (int i = 0; i < 10000; i++)

     {

         var ready = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);

         var p = r.Spawn(async c =>

         {

             ready.SetResult(c);

             await c.ReceiveAsync(t => t);



             return Term.A("ok");

         }, previous, previous is not null);

         processes.Add(p);

         previous = await ready.Task;

     }

     var killer = r.Spawn(c =>

     {

         r.Exit(c, processes[0].Pid, Term.A("boom"));



         return ValueTask.FromResult<Term>(Term.A("ok"));

     });

     await killer.Completion;

     var reasons = await Task.WhenAll(processes.Select(p => p.Completion));

     Check(reasons.All(x => x.Equals(Term.A("boom"))));

 }

);

Test(

    "runtime/spawn-monitor-immediate-exit-atomic",

    async () =>

 {

     await using var r = new ProcessRuntime();

     var parent = r.Spawn(async c =>

     {

         for (int i = 0; i < 200; i++)

         {

             var spawn = r.SpawnMonitor(c, x => throw new ErlangException(Term.A("boom"), "exit"));

             var down = await c.ReceiveAsync(t => t is TupleTerm x && x.Items.Count == 5 && x.Items[1].Equals(spawn.Reference) ? x : null, TimeSpan.FromSeconds(1));

             Check(down is not null && down.Items[4].Equals(Term.A("boom")));

         }



         return Term.A("ok");

     });

     Equal(await parent.Completion, Term.A("normal"));

 }

);

Test("terms/bitstring-format", () =>

 {

     Check(new BitString([224], 3).ToString() == "<<7:3>>");



     return Task.CompletedTask;

 });

Test(

    "compiler/large-literal-codegeneration",

    () =>

 {

     var term = Term.String(new string('a', 10000));

     var generated = CodeGeneration.TermCode(term);

     Check(generated.StartsWith("global::Erlang.Cons.From", StringComparison.Ordinal));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/reserved-keywords-rejected",

    () =>

 {

     Throws<CompileException>(() => new Parser("end").ParseExpression());

     Throws<CompileException>(() => new Parser("try ok end").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/unsupported-escape-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("\"\\x{110000}\"").ParseExpression());



     return Task.CompletedTask;

 }

);

Test("compiler/quoted-operator-atom", async () => Equal(await Eval("{'not', 'div'}"), Term.Tuple(Term.A("not"), Term.A("div"))));

Test(

    "hybrid/nullable-context",

    () =>

 {

     Check(CodeGeneration.Preprocess("class C { string? value; }", "c.cs").StartsWith("#nullable enable", StringComparison.Ordinal));

     Check(CodeGeneration.Preprocess("class C {}", "c.cs", "disable").StartsWith("#nullable disable", StringComparison.Ordinal));



     return Task.CompletedTask;

 }

);



Test(Erlang.Tests.ProcLibMonitorHostNames.Test, Erlang.Tests.ProcLibMonitorHostChecks.Run);

Test(Erlang.Tests.ProcLibGuardNames.Test, Erlang.Tests.ProcLibGuardChecks.Run);

Test(Erlang.Tests.ProcLibGuardNames.StartupTest, Erlang.Tests.ProcLibStartupSourceChecks.Run);

Test(Erlang.Tests.ProcLibHibernateNames.Test, Erlang.Tests.ProcLibHibernateChecks.Run);

Test(Erlang.Tests.ProcLibSleepHeapNames.Test, Erlang.Tests.ProcLibSleepHeapChecks.Run);

Test(Erlang.Tests.ProcLibQueuedHibernateNames.Test, Erlang.Tests.ProcLibQueuedHibernateChecks.Run);

Test(Erlang.Tests.ProcLibHibernateLimitNames.Test, Erlang.Tests.ProcLibHibernateLimitChecks.Run);

Test(Erlang.Tests.ProcLibHibernateLimitNames.SafetyTest, Erlang.Tests.ProcLibHibernateLimitChecks.Safety);

Test(Erlang.Tests.ProcLibHibernateLimitNames.AdmissionTest, Erlang.Tests.ProcLibHibernateAdmissionChecks.Run);

Test(Erlang.Tests.ProcLibHibernateLimitNames.WarningTest, Erlang.Tests.ProcLibHibernateLimitChecks.Warning);
Test(Erlang.Tests.ProcLibHibernateLimitNames.BinaryTest, Erlang.Tests.ProcLibHibernateLimitChecks.ReadonlyBinary);

Test(Erlang.Tests.TraceNewProcessNames.Test, Erlang.Tests.TraceNewProcessChecks.Run);

Test(Erlang.Tests.LocalTraceNames.Test, Erlang.Tests.LocalTraceChecks.Run);
Test(Erlang.Tests.LocalTraceNames.GenerationTest, Erlang.Tests.LocalTraceChecks.Generation);
Test(Erlang.Tests.LocalTraceNames.ManagedTest, Erlang.Tests.LocalTraceChecks.Managed);
Test(Erlang.Tests.InPlaceHibernateNames.Test, Erlang.Tests.InPlaceHibernateChecks.Run);
Test(Erlang.Tests.InPlaceHibernateNames.QueuedTest, Erlang.Tests.InPlaceHibernateChecks.Queued);
Test(Erlang.Tests.HibernateFramesNames.Test, Erlang.Tests.HibernateFramesChecks.Run);
Test(Erlang.Tests.HibernateFramesNames.LoanTest, Erlang.Tests.HibernateFramesChecks.Loans);
Test(Erlang.Tests.ResumeApplyNames.Test, Erlang.Tests.HibernateFramesChecks.ResumeApply);
Test(Erlang.Tests.HibernateLiteralNames.Preparation, Erlang.Tests.HibernateFramesChecks.LiteralPreparation);
Test(Erlang.Tests.HibernateLiteralNames.Purge, Erlang.Tests.HibernateFramesChecks.LiteralPurge);
Test(Erlang.Tests.IntegerIdentityNames.Identity, Erlang.Tests.IntegerIdentityChecks.LiteralAndPrivate);
Test(Erlang.Tests.IntegerIdentityNames.Override, Erlang.Tests.IntegerIdentityChecks.Opaque);
Test(Erlang.Tests.ListSequenceNames.Values, Erlang.Tests.ListSequenceChecks.Strict);
Test(Erlang.Tests.ListSequenceNames.Owned, Erlang.Tests.ListSequenceChecks.ManagedHeap);
Test(Erlang.Tests.ListSequenceNames.Live, Erlang.Tests.ListSequenceChecks.GenerationsFromBeam);
Test(Erlang.Tests.ListSequenceNames.Edges, Erlang.Tests.ListSequenceChecks.BoundariesFromBeam);
Test(Erlang.Tests.ListSequenceNames.Sites, Erlang.Tests.ListSequenceChecks.SitesFromBeam);
Test(Erlang.Tests.ListIntegerFragmentNames.Physical, Erlang.Tests.ListIntegerFragmentChecks.Lifetime);
Test(Erlang.Tests.IntegerArithmeticNames.Physical, Erlang.Tests.IntegerArithmeticChecks.Operators);
Test(Erlang.Tests.BoxedSequenceNames.Physical, Erlang.Tests.IntegerArithmeticChecks.Ranges);
Test(Erlang.Tests.IntegerPairNames.Physical, Erlang.Tests.IntegerArithmeticChecks.Pairs);
Test(Erlang.Tests.IntegerPairNames.Boundaries, Erlang.Tests.IntegerPairChecks.Fallback);
Test(Erlang.Tests.IntegerPairNames.Observers, Erlang.Tests.IntegerPairChecks.Observed);
Test(Erlang.Tests.UnevenSequenceNames.Physical, Erlang.Tests.IntegerArithmeticChecks.UnevenRanges);
Test(Erlang.Tests.IntegerDivisionPairNames.Physical, Erlang.Tests.IntegerArithmeticChecks.Divisions);
Test(Erlang.Tests.IntegerDivisionPairNames.Boundaries, Erlang.Tests.IntegerDivisionPairChecks.Fallback);
Test(Erlang.Tests.IntegerDivisionPairNames.Observers, Erlang.Tests.IntegerDivisionPairChecks.Observed);
foreach (var integerProfile in Erlang.Tests.IntegerWorkNames.Profiles)
    Test(
        Erlang.Tests.IntegerWorkNames.Arithmetic + integerProfile.Profile,
        () => Erlang.Tests.IntegerWorkChecks.Operators(integerProfile)
    );
Test(Erlang.Tests.IntegerWorkNames.Branches, Erlang.Tests.IntegerWorkChecks.Guards);
Test(Erlang.Tests.IntegerWorkNames.Observers, Erlang.Tests.IntegerWorkChecks.Observed);
foreach (var specProfile in Erlang.Tests.IntegerSpecNames.Profiles)
    Test(Erlang.Tests.IntegerSpecNames.CheckPrefix + specProfile.Profile, () => Erlang.Tests.IntegerSpecChecks.Verify(specProfile));
foreach (var etsBudgetProfile in Erlang.Tests.EtsBudgetNames.Profiles)
    Test(
        Erlang.Tests.EtsBudgetNames.Prefix + etsBudgetProfile.Profile,
        () => Erlang.Tests.IntegerSpecChecks.VerifyBudget(etsBudgetProfile)
    );
foreach (var etsReverseProfile in Erlang.Tests.EtsReverseNames.Profiles)
    Test(
        Erlang.Tests.EtsReverseNames.Prefix + etsReverseProfile.Profile,
        () => Erlang.Tests.IntegerSpecChecks.VerifyReverse(etsReverseProfile)
    );

Test(Erlang.Tests.ProcLibStartupWaitHostNames.Test, Erlang.Tests.ProcLibStartupWaitHostChecks.Run);

Test(Erlang.Tests.ProcLibStartupWaitHostNames.InterpretedTest, Erlang.Tests.ProcLibStartupWaitHostChecks.RunInterpreted);



Test(Erlang.Tests.ProcLibInitialCallHostNames.Test, Erlang.Tests.ProcLibInitialCallHostChecks.Run);



Test(Erlang.Tests.ConnectedDependencyHostNames.ParseAll, Erlang.Tests.ConnectedDependencyMfaContracts.ParseAll);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host1, Erlang.Tests.ConnectedSpawnHostChecks.CodecFrames);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host2, Erlang.Tests.ConnectedSpawnHostChecks.RealRequestReplyAndDeath);

Test(Erlang.Tests.ConnectedRegisteredSendHostNames.Test, Erlang.Tests.ConnectedRegisteredSendHostChecks.Run);

Test(Erlang.Tests.ConnectedRemoteEpochHostNames.Test, Erlang.Tests.ConnectedRemoteEpochHostChecks.Run);

Test(Erlang.Tests.ConnectedCandidateHostNames.Test, Erlang.Tests.ConnectedCandidateHostChecks.Run);

Test(Erlang.Tests.PendingCandidateHostNames.Test, Erlang.Tests.PendingCandidateHostChecks.Run);

Test(Erlang.Tests.RetiredCandidateHostNames.Test, Erlang.Tests.RetiredCandidateHostChecks.Run);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host3, Erlang.Tests.ConnectedSpawnRetirementHostChecks.StaleReplyCannotRebind);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host4, Erlang.Tests.ConnectedSpawnCleanupHostChecks.ParentDeathBeforeReply);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host5, Erlang.Tests.ConnectedSpawnCleanupHostChecks.AbandonBeforeReply);

Test(

    Erlang.Tests.ConnectedDependencyHostNames.Host6,

    Erlang.Tests.ConnectedSpawnCleanupHostChecks.ParentDeathAfterReplyBeforeSelection

);

Test(

    Erlang.Tests.ConnectedDependencyHostNames.Host7,

    Erlang.Tests.ConnectedSpawnCapacityHostChecks.ProducerDeathDuringCapacityWait

);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host8, Erlang.Tests.ConnectedSpawnTraceHostChecks.TracedSuccess);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host9, Erlang.Tests.ConnectedSpawnTraceHostChecks.TracedCreatorError);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host10, Erlang.Tests.ConnectedSpawnMonitorOptionHostChecks.ExplicitAlias);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host11, Erlang.Tests.ConnectedSpawnMonitorOptionHostChecks.DemonitorAlias);

Test(

    Erlang.Tests.ConnectedDependencyHostNames.Host12,

    Erlang.Tests.ConnectedSpawnMonitorOptionHostChecks.ReplyDemonitorAlias

);

Test(

    Erlang.Tests.ConnectedDependencyHostNames.Host13,

    Erlang.Tests.ConnectedSpawnMonitorOptionHostChecks.DemonitorAfterSuccess

);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host14, Erlang.Tests.ConnectedSpawnPriorityLinkHostChecks.PriorityLinkedExit);

Test(

    Erlang.Tests.ConnectedDependencyHostNames.Host15,

    Erlang.Tests.ConnectedSpawnWireOptionHostChecks.WireOrderAndLastTuplePrecedence

);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host16, Erlang.Tests.ConnectedSpawnAliasWireHostChecks.PlainSend2);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host17, Erlang.Tests.ConnectedSpawnAliasWireHostChecks.TracedSend2);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host18, Erlang.Tests.ConnectedSpawnAliasWireHostChecks.PlainSend3);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host19, Erlang.Tests.ConnectedSpawnAliasWireHostChecks.AlternativeTracedSend3);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host20, Erlang.Tests.ConnectedRpcLocalHostChecks.LocalCallerAndExceptions);

Test(

    Erlang.Tests.ConnectedDependencyHostNames.Host21,

    Erlang.Tests.ConnectedRpcLabelHostChecks.VisibleLabelDeathAndNodeRetirement

);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host22, Erlang.Tests.ConnectedRpcTimeoutHostChecks.QueuedDownBeforeZeroWait);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host23, Erlang.Tests.ConnectedRpcTimeoutHostChecks.TimeoutLosesToAdmittedDown);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host24, Erlang.Tests.ConnectedProcLibNodeHostChecks.SpawnFun);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host25, Erlang.Tests.ConnectedProcLibNodeHostChecks.SpawnMfa);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host26, Erlang.Tests.ConnectedProcLibNodeHostChecks.SpawnLinkFun);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host27, Erlang.Tests.ConnectedProcLibNodeHostChecks.SpawnLinkMfa);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host28, Erlang.Tests.ConnectedProcLibNodeHostChecks.SpawnOptFun);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host29, Erlang.Tests.ConnectedProcLibNodeHostChecks.SpawnOptMfa);

Test(Erlang.Tests.ConnectedDependencyHostNames.Host30, Erlang.Tests.RuntimeConnectedNodeQueryHostChecks.Run);



Test(

    Erlang.Tests.ConnectedDependencyHostNames.NativeAliases,

    Erlang.Tests.ConnectedSpawnNativeAliasHostChecks.ThreeMonitorAliasModes

);

Test(

    Erlang.Tests.ConnectedDependencyHostNames.LegacyTracedSend,

    Erlang.Tests.ConnectedSpawnAliasWireHostChecks.LegacyTracedSend3

);



// Every registered MFA has a direct contract smoke test. Error/option completeness still needs OTP differential coverage.

var exportRegistry = new ModuleRegistry();

CoreModules.Register(exportRegistry);

OtpModules.Register(exportRegistry);

foreach (var export in exportRegistry.Exports.Where(export => Erlang.Tests.FunctionalMfaContracts.SubprocessContract(export.Module, export.Function, export.Arity) is null && !Erlang.Tests.BeamLoaderMfaChecks.Owns(export.Module, export.Function, export.Arity)).OrderBy(x => x.Module).ThenBy(x => x.Function).ThenBy(x => x.Arity))

    Test(

        $"mfa/{export.Module}:{export.Function}/{export.Arity}",

        async () =>

    {
        if (export.Module == Erlang.Tests.MathBackendNames.Module)
        {
            await Erlang.Tests.MathBackendChecks.Mfa(export.Function, export.Arity);

            return;
        }


        if (Erlang.Tests.LibraryStringFloatMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.LibraryStringFloatMfaContracts.Run();



            return;

        }

        if (Erlang.Tests.DistributionStateMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.DistributionStateMfaContracts.Run(export.Function);



            return;

        }

        if (Erlang.Tests.NewConnectionMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.NewConnectionMfaContracts.Run();



            return;

        }

        if (Erlang.Tests.LibraryRuntimePrimitiveMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.LibraryRuntimePrimitiveMfaContracts.Run(export.Module, export.Function);



            return;

        }

        if (Erlang.Tests.BinarySearchMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.BinarySearchMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.BinaryWrappersMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.BinaryWrappersMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.BinaryPrimitiveMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.BinaryPrimitiveMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.QueueEndsMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.QueueEndsMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.QueueHigherMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.QueueHigherMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.OrdsetFullMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.OrdsetFullMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.OrdsetCoreMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.OrdsetCoreMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.QueueCoreMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.QueueCoreMfaContracts.Run(export.Function, export.Arity);



            return;

        }



        if (Erlang.Tests.ProplistGetValueMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ProplistGetValueMfaContracts.Run(export.Arity);



            return;

        }

        if (Erlang.Tests.ProplistFamilyHostChecks.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ProplistFamilyHostChecks.Mfa(export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ConnectedDependencyMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ConnectedDependencyMfaContracts.Run(export.Module, export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ProcLibMetadataMfaContracts.Owns(export.Module, export.Function))

        {

            await Erlang.Tests.ProcLibMetadataMfaContracts.Run(export.Function);



            return;

        }

        if (Erlang.Tests.ProcLibStopMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ProcLibStopMfaContracts.Run(export.Module, export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ProcLibOptionMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ProcLibOptionMfaContracts.Run(export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ProcLibStartupMfaContracts.Owns(export.Module, export.Function))

        {

            await Erlang.Tests.ProcLibStartupMfaContracts.Run(export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ProcLibLifecycleMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ProcLibLifecycleMfaContracts.Run(export.Module, export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ProcLibReportMfaContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ProcLibReportMfaContracts.Run(export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ProcLibMfaContracts.Owns(export.Module))

        {

            await Erlang.Tests.ProcLibMfaContracts.Run(export.Function, export.Arity);



            return;

        }

        if (export.Module is "gen_server" or "supervisor")

        {

            await Erlang.Tests.OtpMfaContracts.Run(export.Module, export.Function, export.Arity);



            return;

        }

        if (Erlang.Tests.ClrMemoryPublicHostChecks.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.ClrMemoryPublicHostChecks.RunMfa(export.Arity);



            return;

        }

        if (Erlang.Tests.SystemAllocatorPublicHostChecks.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.SystemAllocatorPublicHostChecks.RunMfa(export.Function);



            return;

        }

        if (Erlang.Tests.FunctionalMfaContracts.FixtureName(export.Module, export.Function, export.Arity) is { } functional)

        {

            await Erlang.Tests.FunctionalMfaContracts.Run(functional);



            return;

        }

        if (Erlang.Tests.GarbageCollectionResultSmokeContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.GarbageCollectionResultSmokeContracts.Run();



            return;

        }

        if (Erlang.Tests.DistributionMfaSmokeContracts.Owns(export.Module, export.Function, export.Arity))

        {

            await Erlang.Tests.DistributionMfaSmokeContracts.Run(export.Module, export.Function, export.Arity);



            return;

        }

        using var output = new StringWriter();

        await using var runtime = new ProcessRuntime(output: output);

        if (export.Module is "application" or "application_controller")
            OtpModules.Register(runtime.Modules);

        var process = runtime.Spawn(async c =>

        {

            async ValueTask<Term> Call(params Term[] a) => await runtime.Modules.Call(

                c,

                export.Module,

                export.Function,

                a

            );

            (Term[] Args, Term Expected)? pure = (export.Module, export.Function, export.Arity) switch

            {

                ("application", "load", 1) or ("application_controller", "load_application", 1) =>
                    ([Term.Tuple(Term.A("application"), Term.A("sample"), Nil.Value)], Term.A("ok")),

                ("application", "start" or "ensure_started" or "unload", 1) or ("application_controller", "unload_application", 1) =>
                    ([Term.A("sample")], Term.Tuple(Term.A("error"), Term.Tuple(Term.A("not_loaded"), Term.A("sample")))),

                ("application_controller", "start_application", 2) =>
                    ([Term.A("sample"), Term.A("temporary")], Term.Tuple(Term.A("error"), Term.Tuple(Term.A("not_loaded"), Term.A("sample")))),

                ("application", "stop", 1) or ("application_controller", "stop_application", 1) =>
                    ([Term.A("sample")], Term.Tuple(Term.A("error"), Term.Tuple(Term.A("not_started"), Term.A("sample")))),

                ("application_controller", "get_env", 2) => ([Term.A("sample"), Term.A("key")], Term.A("undefined")),

                ("application_controller", "get_env", 3) => ([Term.A("sample"), Term.A("key"), Term.I(42)], Term.I(42)),

                ("erlang", "length", 1) => ([Term.List(Term.I(1), Term.I(2))], Term.I(2)),

                ("erlang", "hd", 1) => ([Term.List(Term.A("x"))], Term.A("x")),

                ("erlang", "tl", 1) => ([Term.List(Term.I(1), Term.I(2))], Term.List(Term.I(2))),

                ("erlang", "element", 2) => ([Term.I(2), Term.Tuple(Term.A("a"), Term.A("b"))], Term.A("b")),

                ("erlang", "tuple_size", 1) => ([Term.Tuple(Term.A("a"))], Term.I(1)),

                ("erlang", "is_atom", 1) => ([Term.A("a")], Term.A("true")),

                ("erlang", "is_integer", 1) => ([new FloatTerm(1)], Term.A("false")),

                ("erlang", "is_float", 1) => ([new FloatTerm(1)], Term.A("true")),

                ("erlang", "is_number", 1) => ([Term.I(1)], Term.A("true")),

                ("erlang", "is_tuple", 1) => ([Term.Tuple()], Term.A("true")),

                ("erlang", "is_binary", 1) => ([new BitString([128], 1)], Term.A("false")),

                ("erlang", "is_bitstring", 1) => ([new BitString([128], 1)], Term.A("true")),

                ("erlang", "bit_size", 1) => ([new BitString([128, 128], 9)], Term.I(9)),

                ("erlang", "byte_size", 1) => ([new BitString([128, 128], 9)], Term.I(2)),

                ("erlang", "is_list", 1) => ([new Cons(Term.I(1), Term.A("tail"))], Term.A("true")),

                ("erlang", "is_pid", 1) => ([c.Self], Term.A("true")),

                ("erlang", "is_map", 1) => ([new MapTerm([])], Term.A("true")),

                ("erlang", "map_size", 1) => ([new MapTerm([new(Term.A("a"), Term.I(1))])], Term.I(1)),

                ("erlang", "map_get", 2) => ([Term.A("a"), new MapTerm([new(Term.A("a"), Term.I(42))])], Term.I(42)),

                ("erlang", "is_map_key", 2) => ([Term.I(1), new MapTerm([new(new FloatTerm(1), Term.A("float"))])], Term.A("false")),

                ("lists", "keyfind", 3) => ([Term.I(1), Term.I(1), Term.List(Term.Tuple(new FloatTerm(1), Term.A("found")))], Term.Tuple(new FloatTerm(1), Term.A("found"))),

                ("lists", "keymember", 3) => ([Term.A("a"), Term.I(1), Term.List(Term.Tuple(Term.A("a")))], Term.A("true")),

                ("lists", "keysearch", 3) => ([Term.A("a"), Term.I(1), Term.List(Term.Tuple(Term.A("a")))], Term.Tuple(Term.A("value"), Term.Tuple(Term.A("a")))),

                ("lists", "nth", 2) => ([Term.I(2), Term.List(Term.A("a"), Term.A("b"))], Term.A("b")),

                ("lists", "nthtail", 2) => ([Term.I(1), new Cons(Term.A("a"), Term.A("tail"))], Term.A("tail")),

                ("lists", "last", 1) => ([Term.List(Term.I(1), Term.A("last"))], Term.A("last")),

                ("lists", "split", 2) => ([Term.I(1), Term.List(Term.A("a"), Term.A("b"))], Term.Tuple(Term.List(Term.A("a")), Term.List(Term.A("b")))),

                ("lists", "seq", 2) => ([Term.I(1), Term.I(3)], Term.List(Term.I(1), Term.I(2), Term.I(3))),

                ("lists", "seq", 3) => ([Term.I(5), Term.I(1), Term.I(-2)], Term.List(Term.I(5), Term.I(3), Term.I(1))),

                ("lists", "reverse", 1) => ([Term.List(Term.I(1), Term.I(2))], Term.List(Term.I(2), Term.I(1))),

                ("lists", "reverse", 2) => ([Term.List(Term.I(1), Term.I(2)), Term.A("tail")], new Cons(Term.I(2), new Cons(Term.I(1), Term.A("tail")))),

                ("lists", "append", 2) => ([Term.List(Term.I(1)), Term.A("tail")], new Cons(Term.I(1), Term.A("tail"))),

                ("lists", "append", 1) => ([Term.List(Term.List(Term.I(1)), Term.A("tail"))], new Cons(Term.I(1), Term.A("tail"))),

                ("lists", "duplicate", 2) => ([Term.I(2), Term.A("a")], Term.List(Term.A("a"), Term.A("a"))),

                ("lists", "flatten", 1) => ([Term.List(Term.List(Term.A("a")), Term.A("b"))], Term.List(Term.A("a"), Term.A("b"))),

                ("lists", "flatten", 2) => ([Term.List(Term.List(Term.A("a"))), new Cons(Term.A("b"), Term.A("tail"))], new Cons(Term.A("a"), new Cons(Term.A("b"), Term.A("tail")))),

                ("lists", "member", 2) => ([Term.I(1), Term.List(new FloatTerm(1))], Term.A("false")),

                ("lists", "sort", 2) => ([new FunctionTerm(2, (_, a) => ValueTask.FromResult<Term>(Term.A(a[0].CompareTo(a[1]) <= 0 ? "true" : "false"))), Term.List(Term.I(2), Term.I(1))], Term.List(Term.I(1), Term.I(2))),

                ("lists", "sum", 1) => ([Term.List(Term.I(1), new FloatTerm(2.5))], new FloatTerm(3.5)),

                ("erts_internal", Erlang.Tests.LibraryRuntimePrimitiveNames.Compare, 4) => ([Term.I(1), new FloatTerm(1), Term.A("false"), Term.A("false")], Term.I(0)),

                ("maps", "get", 2) => ([Term.A("k"), new MapTerm([new(Term.A("k"), Term.I(42))])], Term.I(42)),

                ("maps", "iterator", 1) => ([new MapTerm([])], new Cons(Term.I(0), new MapTerm([]))),

                ("maps", "iterator", 2) => ([new MapTerm([]), Term.A("ordered")], new Cons(Nil.Value, new MapTerm([]))),

                ("maps", "next", 1) => ([Term.A("none")], Term.A("none")),

                ("maps", "size", 1) => ([new MapTerm([new(Term.A("k"), Term.I(42))])], Term.I(1)),

                _ => null

            };

            if (pure is { } test)

            {

                Equal(await Call(test.Args), test.Expected);



                return Term.A("ok");

            }

            switch (export.Function)

            {

                case "self":

                    Equal(await Call(), c.Self);

                    break;

                case "make_ref":

                    var first = await Call();

                    var second = await Call();

                    Check(first is ReferenceTerm && !first.Equals(second));

                    break;

                case "register":

                    Equal(await Call(Term.A("name"), c.Self), Term.A("true"));

                    Equal(runtime.WhereIs("name"), c.Self);

                    break;

                case "whereis":

                    runtime.Register("name", c.Self);

                    Equal(await Call(Term.A("name")), c.Self);

                    Equal(await Call(Term.A("absent")), Term.A("undefined"));

                    break;

                case "unregister":

                    runtime.Register("name", c.Self);

                    Equal(await Call(Term.A("name")), Term.A("true"));

                    Equal(runtime.WhereIs("name"), Term.A("undefined"));

                    break;

                case "link":

                    c.TrapExits = true;

                    Equal(await Call(new Pid(runtime.Node, 999999)), Term.A("true"));

                    var exit = await c.ReceiveAsync(t => t is TupleTerm x && x.Items[0].Equals(Term.A("EXIT")) ? x : null, TimeSpan.Zero);

                    Check(exit is not null && exit.Items[2].Equals(Term.A("noproc")));

                    break;

                case "unlink":

                    var linked = runtime.Spawn(async x =>

 {

     await x.ReceiveAsync(t => t);



     return Term.A("ok");

 }, c, true);

                    Equal(await Call(linked.Pid), Term.A("true"));

                    runtime.Exit(c, linked.Pid, Term.A("boom"));

                    Equal(await linked.Completion, Term.A("boom"));

                    Check(runtime.IsAlive(c.Self));

                    break;

                case "monitor":

                    var reference = await Call(Term.A("process"), new Pid(runtime.Node, 999999));

                    Check(reference is ReferenceTerm);

                    var down = await c.ReceiveAsync(t => t is TupleTerm x && x.Items[0].Equals(Term.A("DOWN")) ? x : null, TimeSpan.Zero);

                    Check(down is not null && down.Items[1].Equals(reference) && down.Items[4].Equals(Term.A("noproc")));

                    break;

                case "demonitor":

                    var monitored = runtime.Spawn(async x =>

 {

     await x.ReceiveAsync(t => t);



     return Term.A("ok");

 });

                    var monitor = runtime.Monitor(c, monitored.Pid);

                    Equal(await Call(monitor), Term.A("true"));

                    runtime.Exit(c, monitored.Pid, Term.A("kill"));

                    await monitored.Completion;

                    Check(c.Mailbox.Count == 0);

                    break;

                case "process_flag":

                    Equal(await Call(Term.A("trap_exit"), Term.A("true")), Term.A("false"));

                    Check(c.TrapExits);

                    break;

                case "exit" when export.Arity == 2:

                    var target = runtime.Spawn(async x =>

 {

     await x.ReceiveAsync(t => t);



     return Term.A("ok");

 });

                    Equal(await Call(target.Pid, Term.A("kill")), Term.A("true"));

                    Equal(await target.Completion, Term.A("killed"));

                    break;

                case "exit":

                case "error":

                case "throw":

                    try

                    {

                        await Call(Term.A("reason"));

                        throw new InvalidOperationException("Expected exception");

                    }

                    catch (ErlangException ex)

                    {

                        Equal(ex.Reason, Term.A("reason"));

                        Check(ex.ExceptionClass == export.Function);

                    }

                    break;

                case "put":

                    Equal(await Call(Term.A("k"), Term.I(1)), Term.A("undefined"));

                    Equal(await Call(Term.A("k"), Term.I(2)), Term.I(1));

                    break;

                case "get":

                    c.Dictionary[Term.A("k")] = Term.I(42);

                    Equal(await Call(Term.A("k")), Term.I(42));

                    Equal(await Call(Term.A("missing")), Term.A("undefined"));

                    break;

                case "erase":

                    c.Dictionary[Term.A("k")] = Term.I(42);

                    Equal(await Call(Term.A("k")), Term.I(42));

                    Check(!c.Dictionary.ContainsKey(Term.A("k")));

                    break;

                case "spawn":

                case "spawn_link":

                    var selfObserved = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);

                    var fun = new FunctionTerm(

                        0,

                        (execution, a) =>

 {

     selfObserved.SetResult(((ProcessContext)execution).Self);



     return ValueTask.FromResult<Term>(Term.A("ok"));

 }

                    );

                    var spawned = await Call(fun);

                    Equal(await selfObserved.Task, spawned);

                    Check(!spawned.Equals(c.Self));

                    break;

                case "spawn_monitor":

                    var instant = new FunctionTerm(0, (execution, a) => ValueTask.FromResult<Term>(Term.A("ok")));

                    var pair = (TupleTerm)await Call(instant);

                    Check(pair.Items[0] is Pid && pair.Items[1] is ReferenceTerm);

                    var notification = await c.ReceiveAsync(t => t is TupleTerm x && x.Items.Count == 5 && x.Items[1].Equals(pair.Items[1]) ? x : null, TimeSpan.FromSeconds(1));

                    Check(notification is not null && notification.Items[4].Equals(Term.A("normal")));

                    break;

                case "map":

                    var doubleFun = new FunctionTerm(1, (execution, a) => ValueTask.FromResult(CoreModules.Arithmetic("*", a[0], Term.I(2))));

                    Equal(await Call(doubleFun, Term.List(Term.I(1), Term.I(2))), Term.List(Term.I(2), Term.I(4)));

                    break;

                case "format":

                    Equal(await Call(Term.String("~s ~p~~ ~n"), Term.List(Term.String("hi"), Term.I(42))), Term.A("ok"));

                    Check(output.ToString() == "hi 42~ \n");

                    break;

                default:

                    throw new InvalidOperationException("Missing direct MFA test for " + export);

            }



            return Term.A("ok");

        });

        Equal(await process.Completion.WaitAsync(TimeSpan.FromSeconds(3)), Term.A("normal"));

    }

    );





async Task<Term> MapError(string source)

{

    await using var runtime = new ProcessRuntime();

    Term? reason = null;

    var expression = new Parser(source).ParseExpression();

    Semantics.Validate(expression);

    var process = runtime.Spawn(async c =>

    {

        try

        {

            await Execution.EvaluateAsync(expression, c);

            throw new InvalidOperationException("Expected map error");

        }

        catch (ErlangException ex)

        {

            Check(ex.ExceptionClass == "error");

            reason = ex.Reason;

        }



        return Term.A("ok");

    });

    Equal(await process.Completion, Term.A("normal"));



    return reason!;

}

Test(

    "compiler/map-empty-and-nonmap-pattern",

    async () => Equal(await Eval("case #{a => 1} of #{} -> case a of #{} -> wrong; _ -> ok end end"), Term.A("ok"))

);

Test("compiler/map-duplicate-last-wins", async () => Equal(await Eval("maps:get(a, #{a => 1, a => 42})"), Term.I(42)));

Test(

    "compiler/map-exact-numeric-keys",

    async () => Equal(

        await Eval("case #{1 => integer, 1.0 => float, 0.0 => positive, -0.0 => negative} of #{1 := A, 1.0 := B, 0.0 := C, -0.0 := D} -> {A,B,C,D} end"),

        Term.Tuple(

            Term.A("integer"),

            Term.A("float"),

            Term.A("positive"),

            Term.A("negative")

        )

    )

);

Test(

    "compiler/map-assoc-and-exact-update",

    async () => Equal(

        await Eval("case #{a => 1} of M -> N = M#{a := 2, b => 42}, {maps:get(a,M),maps:get(a,N),maps:get(b,N)} end"),

        Term.Tuple(Term.I(1), Term.I(2), Term.I(42))

    )

);

Test("compiler/map-mixed-duplicate-update", async () => Equal(await Eval("maps:get(a, #{}#{a => 1, a := 2, a => 3})"), Term.I(3)));

Test("compiler/map-chained-update", async () => Equal(await Eval("maps:get(a, #{}#{a => 1}#{a := 42})"), Term.I(42)));

Test(

    "compiler/map-badkey",

    async () => Equal(await MapError("#{}#{missing := 1}"), Term.Tuple(Term.A("badkey"), Term.A("missing")))

);

Test(

    "compiler/map-exact-before-assoc-fails",

    async () => Equal(await MapError("#{}#{a := 1, a => 2}"), Term.Tuple(Term.A("badkey"), Term.A("a")))

);

Test(

    "compiler/map-badmap-empty-update",

    async () => Equal(await MapError("atom#{}"), Term.Tuple(Term.A("badmap"), Term.A("atom")))

);

Test(

    "compiler/map-error-expression-before-badmap",

    async () => Equal(await MapError("atom#{a := error(blurf)}"), Term.A("blurf"))

);

Test("compiler/map-error-expression-before-badkey", async () => Equal(await MapError("#{}#{a := error(blurf)}"), Term.A("blurf")));

Test(

    "compiler/map-subset-nested-repeat",

    async () => Equal(await Eval("case #{a => {7,7}, extra => ok} of #{a := {X,X}} -> X; _ -> no end"), Term.I(7))

);

Test(

    "compiler/map-repeated-variable-reject",

    async () => Equal(await Eval("case #{a => 1,b => 1.0} of #{a := X,b := X} -> wrong; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/map-duplicate-pattern-keys",

    async () => Equal(await Eval("case #{a => 42} of #{a := X,a := Y} -> {X,Y} end"), Term.Tuple(Term.I(42), Term.I(42)))

);

Test(

    "compiler/map-bound-key-and-guard-expression",

    async () => Equal(await Eval("case 1 of K -> case #{2 => 42} of #{K + 1 := V} -> V end end"), Term.I(42))

);

Test(

    "compiler/map-structured-key",

    async () => Equal(await Eval("case #{{a,[1]} => 42} of #{{a,[1]} := X} -> X end"), Term.I(42))

);

Test(

    "compiler/map-guard-key-error-rejects",

    async () => Equal(await Eval("case #{a => 1} of #{hd(atom) := X} -> wrong; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/map-construction-in-guard",

    async () => Equal(await Eval("case ok of X when #{a => 1} =:= #{a => 1} -> X end"), Term.A("ok"))

);

Test(

    "compiler/map-update-guard-error-rejects",

    async () => Equal(await Eval("case #{} of M when M#{a := 1} =:= #{} -> wrong; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/map-unbound-key-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("-module(m). -export([f/2]). f(K, #{K := V}) -> V.").ParseModule());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/map-sibling-binding-key-diagnostic",

    () =>

 {

     Throws<CompileException>(() => Semantics.Validate(new Parser("case #{a => b,b => 1} of #{a := K,K := V} -> V end").ParseExpression()));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/map-assoc-pattern-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("case #{} of #{a => X} -> X end").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/map-exact-construction-diagnostic",

    () =>

 {

     Throws<CompileException>(() => Semantics.Validate(new Parser("#{a := 1}").ParseExpression()));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/map-illegal-key-call-diagnostic",

    () =>

 {

     Throws<CompileException>(() => Semantics.Validate(new Parser("case #{} of #{put(k,1) := X} -> X end").ParseExpression()));



     return Task.CompletedTask;

 }

);

Test(

    "patterns/map-rollback",

    () =>

 {

     var p = Parser.ToPattern(new Parser("#{a := X,b := X}").ParseExpression());

     var b = new Dictionary<string, Term>();

     Check(!p.Match(new MapTerm([new(Term.A("a"), Term.I(1)), new(Term.A("b"), Term.I(2))]), b));

     Check(b.Count == 0);



     return Task.CompletedTask;

 }

);

Test(

    "compiler/map-receive-preserves-unmatched",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    Term? value = null;

    var expression = new Parser("receive #{a := X,b := X} -> X after 1000 -> timeout end").ParseExpression();

    Semantics.Validate(expression);

    var p = runtime.Spawn(async c =>

 {

     value = await Execution.EvaluateAsync(expression, c);

     Check(c.Mailbox.Count == 1);



     return Term.A("ok");

 });

    runtime.Send(p.Pid, new MapTerm([new(Term.A("a"), Term.I(1)), new(Term.A("b"), Term.I(2))]));

    runtime.Send(p.Pid, new MapTerm([new(Term.A("a"), Term.I(42)), new(Term.A("b"), Term.I(42))]));

    Equal(await p.Completion, Term.A("normal"));

    Equal(value!, Term.I(42));

}

);

Test(

    "hybrid/map-case-directive-trivia",

    () =>

 {

     var generated = CodeGeneration.Preprocess("class C { async Task F(ProcessContext erlangProcess) { var x = case #{a => 1} of #{a := X} -> X end. } }", "m.cs");

     Check(generated.Contains("Expr.Map"));

     Check(generated.Contains("MapPatternField"));



     return Task.CompletedTask;

 }

);



Test(

    "compiler/map-closure-captured-key",

    async () => Equal(await Eval("case a of K -> F = fun(#{K := V}) -> V end, F(#{a => 42}) end"), Term.I(42))

);

Test(

    "compiler/map-closure-key-value-shadow",

    async () => Equal(await Eval("case a of K -> F = fun(#{K := K}) -> K end, F(#{a => 42}) end"), Term.I(42))

);

Test(

    "compiler/map-context-guard-key",

    async () => Equal(await Eval("case #{self() => 42} of #{self() := V} -> V end"), Term.I(42))

);

Test(

    "hybrid/map-inline-receive",

    () =>

 {

     var generated = CodeGeneration.Preprocess("class C { async Task F(ProcessContext erlangProcess) { var x = receive #{a := X} -> X end. } }", "m.cs");

     Check(generated.Contains("MapPatternField"));



     return Task.CompletedTask;

 }

);

Test(

    "hybrid/map-case-remote-call",

    () =>

 {

     var generated = CodeGeneration.Preprocess("class C { async Task F(ProcessContext erlangProcess) { var x = case maps:get(a,#{a => 42}) of X -> X end. } }", "m.cs");

     Check(generated.Contains("Expr.Case"));

     Check(generated.Contains("Expr.Map"));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/map-bifs-positive-negative-types",

    async () => Equal(

        await Eval("{is_map(#{}),is_map([]),map_size(#{a => 1,b => 2}),is_map_key(a,#{a => 1}),is_map_key(b,#{a => 1})}"),

        Term.Tuple(

            Term.A("true"),

            Term.A("false"),

            Term.I(2),

            Term.A("true"),

            Term.A("false")

        )

    )

);

Test(

    "compiler/map-get-exact-key-badkey",

    async () => Equal(await MapError("map_get(1.0,#{1 => value})"), Term.Tuple(Term.A("badkey"), new FloatTerm(1)))

);

Test(

    "compiler/map-get-badmap",

    async () => Equal(await MapError("map_get(key,not_map)"), Term.Tuple(Term.A("badmap"), Term.A("not_map")))

);

Test("compiler/map-size-badmap", async () => Equal(await MapError("map_size([])"), Term.Tuple(Term.A("badmap"), Nil.Value)));

Test(

    "compiler/is-map-key-badmap",

    async () => Equal(await MapError("is_map_key(key,42)"), Term.Tuple(Term.A("badmap"), Term.I(42)))

);

Test(

    "compiler/map-key-signed-zero",

    async () => Equal(

        await Eval("{is_map_key(-0.0,#{0.0 => a}),is_map_key(0.0,#{0.0 => a}),map_get(-0.0,#{-0.0 => b})}"),

        Term.Tuple(Term.A("false"), Term.A("true"), Term.A("b"))

    )

);

Test(

    "compiler/map-guard-bifs-qualified",

    async () => Equal(

        await Eval("case #{a => 42} of M when erlang:is_map(M), erlang:map_size(M) =:= 1, erlang:is_map_key(a,M), erlang:map_get(a,M) =:= 42 -> ok; _ -> no end"),

        Term.A("ok")

    )

);

Test(

    "compiler/map-guard-missing-key-alternative",

    async () => Equal(await Eval("case #{} of M when map_get(a,M) =:= 42; map_size(M) =:= 0 -> ok; _ -> no end"), Term.A("ok"))

);

Test(

    "compiler/map-guard-nonmap-rejection",

    async () => Equal(

        await Eval("case atom of M when map_size(M) =:= 0; is_map_key(a,M); map_get(a,M) =:= 1 -> no; _ -> ok end"),

        Term.A("ok")

    )

);

Test(

    "compiler/map-pattern-key-map-get",

    async () => Equal(await Eval("case #{a => key} of Keys -> case #{key => 42} of #{map_get(a,Keys) := Value} -> Value end end"), Term.I(42))

);

Test(

    "compiler/map-pattern-key-map-get-failure",

    async () => Equal(await Eval("case #{} of Keys -> case #{key => 42} of #{map_get(a,Keys) := Value} -> no; _ -> ok end end"), Term.A("ok"))

);

Test(

    "compiler/maps-module-not-guard-legal",

    () =>

 {

     Throws<CompileException>(() => Semantics.Validate(new Parser("case #{} of M when maps:get(a,M) =:= 42 -> ok end").ParseExpression()));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-empty-default-bytes",

    async () =>

 {

     Equal(await Eval("<<>>"), new BitString([]));

     Equal(await Eval("<<1,2,255>>"), new BitString([1, 2, 255]));

 }

);

Test("compiler/bits-truncate-negative", async () => Equal(await Eval("<<511,-1,16:4,31:4>>"), new BitString([255, 255, 15])));

Test("compiler/bits-unaligned-concatenation", async () => Equal(await Eval("<<5:3,17:5,3:2>>"), new BitString([177, 192], 10)));

Test(

    "compiler/bits-big-little-native",

    async () =>

 {

     Equal(await Eval("<<4660:16/big>>"), new BitString([18, 52]));

     Equal(await Eval("<<4660:16/little>>"), new BitString([52, 18]));

     Equal(await Eval("<<4660:16/native>>"), new BitString(BitConverter.IsLittleEndian ? [52, 18] : [18, 52]));

 }

);

Test("compiler/bits-little-partial-octet", async () => Equal(await Eval("<<291:12/little>>"), new BitString([35, 16], 12)));

Test("compiler/bits-explicit-unit", async () => Equal(await Eval("<<4660:2/unit:8>>"), new BitString([18, 52])));

Test("compiler/bits-string-literal", async () => Equal(await Eval("<<\"abc\">>"), new BitString([97, 98, 99])));

Test(

    "compiler/bits-bound-expression-size",

    async () => Equal(await Eval("case 4 of S -> <<(2+3):(S+1)>> end"), new BitString([40], 5))

);

Test("compiler/bits-binary-prefix", async () => Equal(await Eval("<<(<<1,2,3>>):2/binary>>"), new BitString([1, 2])));

Test(

    "compiler/bits-bitstring-interpolation",

    async () => Equal(await Eval("<<1:1,(<<2:2>>)/bitstring,3:2>>"), new BitString([216], 5))

);

Test("compiler/bits-binary-unit-one", async () => Equal(await Eval("<<(<<1:1>>)/binary-unit:1>>"), new BitString([128], 1)));

Test("compiler/bits-zero-size", async () => Equal(await Eval("<<-123:0,42:8>>"), new BitString([42])));

Test("compiler/bits-bad-value", async () => Equal(await MapError("<<atom>>"), Term.A("badarg")));

Test("compiler/bits-negative-size", async () => Equal(await MapError("<<1:(-1)>>"), Term.A("badarg")));

Test(

    "compiler/bits-size-prefix-requires-parentheses",

    async () =>

{

    foreach (string source in new[] { "<<1:-1>>", "<<1:+8>>", "<<1:bnot 1>>", "<<1:not true>>" })

        Throws<CompileException>(() => new Parser(source).ParseExpression());

    Equal(await Eval("<<1:(+8)>>"), new BitString([1]));

    Equal(await Eval("<<-1>>"), new BitString([255]));

}

);

Test("compiler/bits-float-size", async () => Equal(await MapError("<<1:1.0>>"), Term.A("badarg")));

Test("compiler/bits-short-binary", async () => Equal(await MapError("<<(<<1>>):2/binary>>"), Term.A("badarg")));

Test("compiler/bits-binary-unit-alignment", async () => Equal(await MapError("<<(<<1:1>>)/binary>>"), Term.A("badarg")));

Test(

    "compiler/bits-invalid-unit-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("<<1:8/unit:0>>").ParseExpression());

     Throws<CompileException>(() => new Parser("<<1:8/unit:257>>").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-utf-size-unit-diagnostic",

    () =>

 {

     foreach (string type in new[] { "utf8", "utf16", "utf32" })

         foreach (string source in new[] { "<<65:8/" + type + ">>", "<<65/" + type + "-unit:1>>" })

             Throws<CompileException>(() => new Parser(source).ParseExpression());



     return Task.CompletedTask;

 }

);

Test("compiler/bits-float16-vector", async () => Equal(await Eval("<<1.5:16/float>>"), new BitString([62, 0])));

Test("compiler/bits-float32-vector", async () => Equal(await Eval("<<1.5:32/float>>"), new BitString([63, 192, 0, 0])));

Test("compiler/bits-float64-default", async () => Equal(await Eval("<<1.5/float>>"), new BitString([63, 248, 0, 0, 0, 0, 0, 0])));

Test(

    "compiler/bits-float-little-native",

    async () =>

 {

     Equal(await Eval("<<1.5:16/float-little,1.5:32/float-little>>"), new BitString([0, 62, 0, 0, 192, 63]));

     Equal(await Eval("<<1.5:16/float-native>>"), new BitString(BitConverter.IsLittleEndian ? [0, 62] : [62, 0]));

 }

);

Test(

    "compiler/bits-float-integer-coercion",

    async () => Equal(await Eval("<<1:16/float,2:32/float>>"), new BitString([60, 0, 64, 0, 0, 0]))

);

Test("compiler/bits-float-unit", async () => Equal(await Eval("<<1.5:2/float-unit:8>>"), new BitString([62, 0])));

Test(

    "compiler/bits-float-bad-size",

    async () =>

 {

     foreach (string source in new[] { "<<1.0:0/float>>", "<<1.0:8/float>>", "<<1.0:128/float>>" })

         Equal(await MapError(source), Term.A("badarg"));

 }

);

Test(

    "compiler/bits-float-bad-value",

    async () =>

 {

     Equal(await MapError("<<atom/float>>"), Term.A("badarg"));

     Equal(

         await MapError("<<" + (BigInteger.One << 2000).ToString(System.Globalization.CultureInfo.InvariantCulture) + "/float>>"),

         Term.A("badarg")

     );

 }

);

Test(

    "compiler/bits-float16-round-once",

    async () =>

 {

     Equal(await Eval("<<1.00048828125:16/float>>"), new BitString([60, 0]));

     Equal(await Eval("<<1.000488282181322574615478515625:16/float>>"), new BitString([60, 1]));

     Equal(await Eval("<<1.00048840045928955078125:16/float>>"), new BitString([60, 1]));

 }

);

Test(

    "compiler/bits-float16-subnormal-vectors",

    async () =>

 {

     Equal(await Eval("<<3.039836883544921875e-6:16/float>>"), new BitString([0, 51]));

     Equal(await Eval("<<2.98023223876953125e-7:16/float>>"), new BitString([0, 5]));

     Equal(await Eval("<<3.0517578125e-5:16/float>>"), new BitString([2, 0]));

 }

);

Test(

    "compiler/bits-float-narrow-overflow",

    async () =>

 {

     Equal(await Eval("<<1000000000:16/float>>"), new BitString([124, 0]));

     Equal(await Eval("<<1.0e100:32/float>>"), new BitString([127, 128, 0, 0]));

 }

);

Test(

    "compiler/bits-float-pattern16-rounded",

    async () => Equal(await Eval("case <<0.1:16/float>> of <<F:16/float>> -> F end"), new FloatTerm(0.0999755859375))

);

Test(

    "compiler/bits-float-integer-rounding",

    async () =>

{

    Equal(

        await Eval("case <<9007199254740995/float,-9007199254740995/float,9007199254740993/float>> of <<A/float,B/float,C/float>> -> {A,B,C} end"),

        Term.Tuple(new FloatTerm(9007199254740996.0), new FloatTerm(-9007199254740996.0), new FloatTerm(9007199254740992.0))

    );

    Equal(await Eval("case <<9007199254740995/float>> of <<9007199254740995/float>> -> ok; _ -> no end"), Term.A("ok"));

    BigInteger anchor = BigInteger.One << 100;

    Equal(

        await Eval("case <<" + (anchor + (BigInteger.One << 47) + 1) + "/float>> of <<F/float>> -> F end"),

        new FloatTerm(Math.ScaleB(1.0, 100) + Math.ScaleB(1.0, 48))

    );

}

);

Test(

    "compiler/bits-float-integer-max-boundary",

    async () =>

{

    BigInteger max = (BigInteger.One << 1024) - (BigInteger.One << 971), halfway = max + (BigInteger.One << 970);

    Equal(await Eval("case <<" + (halfway - 1) + "/float>> of <<F/float>> -> F end"), new FloatTerm(double.MaxValue));

    Equal(await MapError("<<" + halfway + "/float>>"), Term.A("badarg"));

}

);

Test(

    "compiler/bits-float-pattern32",

    async () => Equal(await Eval("case <<1.5:32/float>> of <<F:32/float>> -> F end"), new FloatTerm(1.5))

);

Test(

    "compiler/bits-float-pattern64-default",

    async () => Equal(await Eval("case <<1.5/float>> of <<F/float>> -> F end"), new FloatTerm(1.5))

);

Test(

    "compiler/bits-float-pattern-unaligned",

    async () => Equal(

        await Eval("case <<1:1,1.5:16/float-little,5:3>> of <<_:1,F:16/float-little,T:3>> -> {F,T} end"),

        Term.Tuple(new FloatTerm(1.5), Term.I(5))

    )

);

Test("compiler/bits-float-pattern-zero", async () => Equal(await Eval("case <<>> of <<F:0/float>> -> F end"), new FloatTerm(0.0)));

Test(

    "compiler/bits-float-pattern-nonfinite-reject",

    async () =>

 {

     foreach (string bits in new[] { "<<31744:16>>", "<<32256:16>>", "<<2139095040:32>>", "<<2143289344:32>>", "<<9218868437227405312:64>>", "<<9221120237041090560:64>>" })

     {

         int size = bits.Contains(":16") ? 16 : bits.Contains(":32") ? 32 : 64;

         Equal(await Eval("case " + bits + " of <<F:" + size + "/float>> -> wrong; _ -> ok end"), Term.A("ok"));

     }

 }

);

Test(

    "compiler/bits-float-pattern-invalid-short",

    async () =>

 {

     Equal(await Eval("case <<0:8>> of <<F:8/float>> -> wrong; _ -> ok end"), Term.A("ok"));

     Equal(await Eval("case <<0:8>> of <<F:16/float>> -> wrong; _ -> ok end"), Term.A("ok"));

 }

);

Test(

    "compiler/bits-float-pattern-numeric-literal",

    async () => Equal(await Eval("case <<1:32/float>> of <<1:32/float>> -> ok; _ -> no end"), Term.A("ok"))

);

Test(

    "compiler/bits-float-pattern-bound-integer",

    async () => Equal(await Eval("case 1 of X -> case <<1:32/float>> of <<X:32/float>> -> wrong; _ -> ok end end"), Term.A("ok"))

);

Test(

    "compiler/bits-float-signed-zero",

    async () =>

 {

     Equal(await Eval("<<-0.0:16/float>>"), new BitString([128, 0]));

     Equal(await Eval("case <<-0.0:32/float>> of <<F:32/float>> -> F end"), new FloatTerm(-0.0));

     Equal(await Eval("case <<-0.0:16/float>> of <<0.0:16/float>> -> wrong; <<-0.0:16/float>> -> ok end"), Term.A("ok"));

 }

);

Test(

    "compiler/bits-float-pattern-prior-width",

    async () => Equal(await Eval("case <<16,1.5:16/float>> of <<N,F:N/float>> -> F end"), new FloatTerm(1.5))

);

Test(

    "compiler/bits-float-guard-and-map-key",

    async () => Equal(

        await Eval("case #{<<1.5:16/float>> => 42} of #{<<1.5:16/float>> := X} when <<1:16/float>> =:= <<1.0:16/float>> -> X end"),

        Term.I(42)

    )

);

Test(

    "compiler/bits-float-unit-without-size-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("<<1.0/float-unit:8>>").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-float16-all-finite-roundtrip",

    async () =>

{

    var pattern = Parser.ToPattern(new Parser("<<F:16/float>>").ParseExpression());

    await using var runtime = new ProcessRuntime();

    var process = runtime.Spawn(async ctx =>

    {

        for (int bits = 0; bits <= ushort.MaxValue; bits++)

        {

            if ((bits & 0x7c00) == 0x7c00)

                continue;

            var input = new BitString([(byte)(bits >> 8), (byte)bits]);

            var bindings = new Dictionary<string, Term>();

            Check(pattern.Match(input, bindings, ctx));

            var expression = new Expr.Bits([new BitSegment(new Expr.Literal(bindings["F"]), new Expr.Literal(Term.I(16)), "float")]);

            Equal(await Execution.EvaluateAsync(expression, ctx), input);

        }



        return Term.A("ok");

    });

    Equal(await process.Completion, Term.A("normal"));

}

);

Test(

    "compiler/bits-duplicate-spec-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("<<1:8/big-little>>").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-utf8-boundary-vectors",

    async () =>

{

    (int Code, byte[] Bytes)[] vectors = [(0, [0]), (127, [127]), (128, [194, 128]), (2047, [223, 191]), (2048, [224, 160, 128]), (55295, [237, 159, 191]), (57344, [238, 128, 128]), (65535, [239, 191, 191]), (65536, [240, 144, 128, 128]), (1114111, [244, 143, 191, 191])];

    foreach (var vector in vectors)

        Equal(await Eval("<<" + vector.Code + "/utf8>>"), new BitString(vector.Bytes));

}

);

Test(

    "compiler/bits-utf16-surrogate-vector",

    async () =>

 {

     Equal(await Eval("<<128512/utf16>>"), new BitString([216, 61, 222, 0]));

     Equal(await Eval("<<128512/utf16-little>>"), new BitString([61, 216, 0, 222]));

 }

);

Test(

    "compiler/bits-utf32-vector",

    async () =>

 {

     Equal(await Eval("<<128512/utf32>>"), new BitString([0, 1, 246, 0]));

     Equal(await Eval("<<128512/utf32-little>>"), new BitString([0, 246, 1, 0]));

 }

);

Test(

    "compiler/bits-utf-endian-native",

    async () =>

 {

     foreach (string type in new[] { "utf16", "utf32" })

         Equal(

             await Eval("<<128512/" + type + "-native>>"),

             await Eval("<<128512/" + type + (BitConverter.IsLittleEndian ? "-little" : "-big") + ">>")

         );

     Equal(await Eval("<<128512/utf8-little>>"), await Eval("<<128512/utf8-big>>"));

 }

);

Test(

    "compiler/bits-utf-invalid-values",

    async () =>

 {

     foreach (string type in new[] { "utf8", "utf16", "utf32" })

         foreach (string value in new[] { "-1", "55296", "57343", "1114112", "9007199254740993", "1.0", "atom", "[65]" })

             Equal(await MapError("<<(" + value + ")/" + type + ">>"), Term.A("badarg"));

 }

);

Test(

    "compiler/bits-utf-undefined-size-diagnostic",

    () =>

 {

     foreach (string type in new[] { "utf8", "utf16", "utf32" })

         foreach (string source in new[] { "<<65:undefined/" + type + ">>", "case <<65>> of <<X:undefined/" + type + ">> -> X end" })

             Throws<CompileException>(() => new Parser(source).ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-utf-noncharacters",

    async () =>

 {

     foreach (string type in new[] { "utf8", "utf16", "utf32" })

         Equal(

             await Eval("case <<65534/" + type + ",65535/" + type + ">> of <<A/" + type + ",B/" + type + ">> -> {A,B} end"),

             Term.Tuple(Term.I(65534), Term.I(65535))

         );

 }

);

Test(

    "compiler/bits-utf8-prefix-rest",

    async () => Equal(

        await Eval("case <<240,159,152,128,42>> of <<X/utf8,Rest/binary>> -> {X,Rest} end"),

        Term.Tuple(Term.I(128512), new BitString([42]))

    )

);

Test(

    "compiler/bits-utf16-pattern-pair",

    async () => Equal(await Eval("case <<216,61,222,0>> of <<X/utf16>> -> X end"), Term.I(128512))

);

Test(

    "compiler/bits-utf32-pattern",

    async () => Equal(await Eval("case <<0,246,1,0>> of <<X/utf32-little>> -> X end"), Term.I(128512))

);

Test(

    "compiler/bits-utf8-invalid-sequences",

    async () =>

 {

     foreach (string bytes in new[] { "128", "192,175", "193,191", "224,128,128", "237,160,128", "240,128,128,128", "244,144,128,128", "245,128,128,128", "254", "255", "226,130", "194,65" })

         Equal(await Eval("case <<" + bytes + ">> of <<X/utf8,Rest/binary>> -> wrong; _ -> ok end"), Term.A("ok"));

 }

);

Test(

    "compiler/bits-utf16-invalid-sequences",

    async () =>

 {

     foreach (string bytes in new[] { "216,0", "220,0", "216,0,0,65", "220,0,216,0", "0" })

         Equal(await Eval("case <<" + bytes + ">> of <<X/utf16,Rest/binary>> -> wrong; _ -> ok end"), Term.A("ok"));

 }

);

Test(

    "compiler/bits-utf32-invalid-scalars",

    async () =>

 {

     foreach (string value in new[] { "55296", "57343", "1114112", "4294967295" })

         Equal(await Eval("case <<" + value + ":32>> of <<X/utf32>> -> wrong; _ -> ok end"), Term.A("ok"));

     Equal(await Eval("case <<0,0,65>> of <<X/utf32>> -> wrong; _ -> ok end"), Term.A("ok"));

 }

);

Test(

    "compiler/bits-utf-unaligned",

    async () =>

 {

     foreach (string type in new[] { "utf8", "utf16-little", "utf32-big" })

         for (int offset = 1; offset <= 7; offset++)

             Equal(

                 await Eval("case <<1:" + offset + ",128512/" + type + ",5:3>> of <<_:" + offset + ",X/" + type + ",T:3>> -> {X,T} end"),

                 Term.Tuple(Term.I(128512), Term.I(5))

             );

 }

);

Test(

    "compiler/bits-utf-truncated-bit-tail",

    async () => Equal(await Eval("case <<240,159,152,64:7>> of <<X/utf8>> -> wrong; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/bits-utf-binding-rollback",

    async () => Equal(await Eval("case <<65,128>> of <<X/utf8,Y/utf8>> -> wrong; <<X:16>> -> X end"), Term.I(16768))

);

Test("compiler/bits-utf-size-binding", async () => Equal(await Eval("case <<3/utf8,5:3>> of <<N/utf8,X:N>> -> X end"), Term.I(5)));

Test(

    "compiler/bits-utf-literal-and-bound",

    async () =>

 {

     Equal(await Eval("case <<128512/utf8>> of <<128512/utf8>> -> ok; _ -> no end"), Term.A("ok"));

     Equal(await Eval("case 128512 of X -> case <<128512/utf16>> of <<X/utf16>> -> X end end"), Term.I(128512));

 }

);

Test(

    "compiler/bits-utf-string-construction",

    async () =>

 {

     Equal(await Eval("<<\"A😀\"/utf8>>"), new BitString([65, 240, 159, 152, 128]));

     Equal(await Eval("<<\"A😀\"/utf16-little>>"), new BitString([65, 0, 61, 216, 0, 222]));

     Equal(await Eval("<<\"\"/utf32>>"), new BitString([]));

 }

);

Test(

    "compiler/bits-utf-string-pattern",

    async () => Equal(await Eval("case <<\"A😀\"/utf8,42>> of <<\"A😀\"/utf8,X>> -> X end"), Term.I(42))

);

Test(

    "compiler/bits-utf-guard-map-key",

    async () => Equal(await Eval("case #{<<128512/utf8>> => 42} of #{<<128512/utf8>> := X} when <<65/utf8>> =:= <<65>> -> X end"), Term.I(42))

);

Test(

    "compiler/bits-utf-deterministic-roundtrips",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    var process = runtime.Spawn(async ctx =>

    {

        var random = new Random(14014);

        foreach (string type in new[] { "utf8", "utf16", "utf16-little", "utf32", "utf32-little" })

        {

            Pattern pattern = Parser.ToPattern(new Parser("<<_:3,X/" + type + ",T:2>>").ParseExpression());

            for (int i = 0; i < 256; i++)

            {

                int scalar = random.Next(0x110000);

                if (scalar is >= 0xd800 and <= 0xdfff)

                {

                    i--;

                    continue;

                }

                var input = await Execution.EvaluateAsync(new Parser("<<5:3," + scalar + "/" + type + ",2:2>>").ParseExpression(), ctx);

                var bindings = new Dictionary<string, Term>();

                Check(pattern.Match(input, bindings, ctx));

                Equal(bindings["X"], Term.I(scalar));

                Equal(bindings["T"], Term.I(2));

            }

        }



        return Term.A("ok");

    });

    Equal(await process.Completion, Term.A("normal"));

}

);

Test("compiler/bits-pattern-default", async () => Equal(await Eval("case <<42>> of <<X>> -> X end"), Term.I(42)));

Test("compiler/bits-pattern-signed", async () => Equal(await Eval("case <<255>> of <<X:8/signed>> -> X end"), Term.I(-1)));

Test("compiler/bits-pattern-unsigned", async () => Equal(await Eval("case <<255>> of <<X:8/unsigned>> -> X end"), Term.I(255)));

Test(

    "compiler/bits-pattern-signed-little",

    async () => Equal(await Eval("case <<-257:16/little>> of <<X:16/signed-little>> -> X end"), Term.I(-257))

);

Test(

    "compiler/bits-pattern-little-partial",

    async () => Equal(await Eval("case <<291:12/little>> of <<X:12/little>> -> X end"), Term.I(291))

);

Test(

    "compiler/bits-pattern-native",

    async () => Equal(await Eval("case <<4660:16/native>> of <<X:16/native>> -> X end"), Term.I(4660))

);

Test(

    "compiler/bits-pattern-prior-size",

    async () => Equal(

        await Eval("case <<3,5:3,2:2>> of <<N, X:N, Rest/bitstring>> -> {X,Rest} end"),

        Term.Tuple(Term.I(5), new BitString([128], 2))

    )

);

Test(

    "compiler/bits-pattern-bound-size-expression",

    async () => Equal(await Eval("case 3 of N -> case <<17:5>> of <<X:(N+2)>> -> X end end"), Term.I(17))

);

Test(

    "compiler/bits-pattern-shadow-size",

    async () => Equal(await Eval("case 8 of L -> F = fun(<<L:L,B:L>>) -> B end, F(<<16:8,7:16>>) end"), Term.I(7))

);

Test(

    "compiler/bits-pattern-shadow-repeat",

    async () => Equal(await Eval("case 8 of L -> F = fun(<<L:L,B:L,L:L>>) -> B; (_) -> no end, F(<<16:8,7:16,16:16>>) end"), Term.I(7))

);

Test(

    "compiler/fun-clause-local-shadow-capture",

    async () => Equal(await Eval("case 42 of X -> F = fun({X}) -> X; (_) -> X end, F(atom) end"), Term.I(42))

);

Test(

    "compiler/fun-guard-fallback-capture",

    async () => Equal(await Eval("case 42 of X -> F = fun(X) when is_integer(X) -> X; (_) -> X end, F(atom) end"), Term.I(42))

);

Test(

    "compiler/fun-bit-clause-fallback-capture",

    async () => Equal(

        await Eval("case {8,42} of {L,B} -> F = fun(<<L:L,B:L>>) -> {L,B}; (_) -> {L,B} end, F(atom) end"),

        Term.Tuple(Term.I(8), Term.I(42))

    )

);

Test(

    "compiler/bits-pattern-repeat-mismatch",

    async () => Equal(await Eval("case <<1,2>> of <<X,X>> -> wrong; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/bits-pattern-bound-value",

    async () => Equal(await Eval("case 42 of X -> case <<42>> of <<X>> -> ok; _ -> no end end"), Term.A("ok"))

);

Test(

    "compiler/bits-pattern-short-extra-nonbits",

    async () =>

 {

     foreach (string source in new[] { "<<1:7>>", "<<1,2>>", "atom" })

         Equal(await Eval("case " + source + " of <<X:8>> -> wrong; _ -> ok end"), Term.A("ok"));

 }

);

Test("compiler/bits-pattern-zero-signed", async () => Equal(await Eval("case <<>> of <<X:0/signed>> -> X end"), Term.I(0)));

Test(

    "compiler/bits-pattern-binary-prefix",

    async () => Equal(await Eval("case <<1,2,3>> of <<B:2/binary,T/binary>> -> {B,T} end"), Term.Tuple(new BitString([1, 2]), new BitString([3])))

);

Test(

    "compiler/bits-pattern-unaligned-prefix",

    async () => Equal(await Eval("case <<1:1,5:3>> of <<_:1,B:3/bitstring>> -> B end"), new BitString([160], 3))

);

Test("compiler/bits-pattern-unit", async () => Equal(await Eval("case <<1,2>> of <<X:2/unit:8>> -> X end"), Term.I(258)));

Test(

    "compiler/bits-pattern-rest-unit-mismatch",

    async () => Equal(await Eval("case <<1:1>> of <<B/binary>> -> wrong; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/bits-pattern-invalid-size-alternative",

    async () =>

 {

     foreach (string size in new[] { "(-1)", "atom", "1.0", "999999999999999999999999", "(hd(atom))" })

         Equal(await Eval("case <<1>> of <<X:" + size + ">> -> wrong; _ -> ok end"), Term.A("ok"));

 }

);

Test(

    "compiler/bits-pattern-string-prefix",

    async () => Equal(await Eval("case <<\"OK\",42>> of <<\"OK\",X>> -> X end"), Term.I(42))

);

Test(

    "compiler/bits-pattern-literal-no-truncation",

    async () => Equal(await Eval("case <<0>> of <<256>> -> wrong; _ -> ok end"), Term.A("ok"))

);

Test(

    "compiler/bits-pattern-signed-literal",

    async () => Equal(await Eval("case <<255>> of <<-1:8/signed>> -> ok; _ -> no end"), Term.A("ok"))

);

Test("compiler/bits-pattern-empty", async () => Equal(await Eval("case <<>> of <<>> -> ok; _ -> no end"), Term.A("ok")));

Test(

    "compiler/bits-pattern-rollback",

    () =>

 {

     var p = Parser.ToPattern(new Parser("<<N,1>>").ParseExpression());

     var b = new Dictionary<string, Term>();

     Check(!p.Match(new BitString([42, 2]), b));

     Check(b.Count == 0);



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-pattern-forward-size-diagnostic",

    () =>

 {

     Throws<CompileException>(() => Semantics.Validate(new Parser("case <<1>> of <<X:N,N>> -> X end").ParseExpression()));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-pattern-nonlast-rest-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("case <<1>> of <<B/binary,X>> -> X end").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-pattern-size-call-diagnostic",

    () =>

 {

     Throws<CompileException>(() => Semantics.Validate(new Parser("case <<1>> of <<X:(lists:sum([8]))>> -> X end").ParseExpression()));



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-pattern-nested-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("case <<1>> of <<(<<X>>)/binary>> -> X end").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-pattern-map-value",

    async () => Equal(await Eval("case #{a => <<3,5:3>>} of #{a := <<N,X:N>>} -> X end"), Term.I(5))

);

Test(

    "compiler/bits-pattern-match-badmatch",

    async () => Equal(await MapError("<<X:16>> = <<1>>"), Term.Tuple(Term.A("badmatch"), new BitString([1])))

);

Test(

    "compiler/bits-pattern-receive-preserves-unmatched",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    var process = runtime.Spawn(async ctx =>

    {

        ctx.Mailbox.Send(Term.A("earlier"));

        ctx.Mailbox.Send(new BitString([2, 42]));

        ctx.Mailbox.Send(new BitString([1, 7]));

        var expression = new Parser("receive <<1,X>> -> X after 0 -> no end").ParseExpression();

        Semantics.Validate(expression);

        Equal(await Execution.EvaluateAsync(expression, ctx), Term.I(7));

        Equal((await ctx.ReceiveAsync(t => t, TimeSpan.Zero))!, Term.A("earlier"));

        Equal((await ctx.ReceiveAsync(t => t, TimeSpan.Zero))!, new BitString([2, 42]));



        return Term.A("ok");

    });

    Equal(await process.Completion, Term.A("normal"));

}

);

Test(

    "compiler/bits-guard-and-map-key",

    async () => Equal(await Eval("case #{<<1,2>> => 42} of #{<<1,2>> := V} when <<1:3>> =:= <<1:3>> -> V end"), Term.I(42))

);

Test(

    "compiler/bits-unit-without-size-diagnostic",

    () =>

 {

     Throws<CompileException>(() => new Parser("<<1/unit:8>>").ParseExpression());



     return Task.CompletedTask;

 }

);

Test(

    "compiler/bits-string-little-per-codepoint",

    async () => Equal(await Eval("<<\"ab\":16/little>>"), new BitString([97, 0, 98, 0]))

);

Test("compiler/bits-string-unit-per-codepoint", async () => Equal(await Eval("<<\"AB\":2/unit:8>>"), new BitString([0, 65, 0, 66])));

Test("compiler/bits-string-unaligned", async () => Equal(await Eval("<<1:1,\"AB\":4,3:2>>"), new BitString([137, 96], 11)));

Test("compiler/bits-string-unicode-integer-truncation", async () => Equal(await Eval("<<\"Ā😀\"/integer>>"), new BitString([0, 0])));

Test("compiler/bits-string-float-half", async () => Equal(await Eval("<<\"AB\":16/float>>"), new BitString([84, 16, 84, 32])));

Test(

    "compiler/bits-string-float-single-little",

    async () => Equal(await Eval("<<\"A\":32/float-little>>"), new BitString([0, 0, 130, 66]))

);

Test("compiler/bits-string-float-default", async () => Equal(await Eval("<<\"A\"/float>>"), new BitString([64, 80, 64, 0, 0, 0, 0, 0])));

Test(

    "compiler/bits-string-size-evaluated-once",

    async () => Equal(

        await Eval("case ok of ok -> put(counter,0),B = <<\"ab\":(put(counter,get(counter)+1))>>, {B,get(counter)} end"),

        Term.Tuple(new BitString([], 0), Term.I(1))

    )

);

Test(

    "compiler/bits-string-size-binding",

    async () => Equal(await Eval("case ok of ok -> B = <<\"ab\":(S = 8)>>,{B,S} end"), Term.Tuple(new BitString([97, 98]), Term.I(8)))

);

Test(

    "compiler/bits-empty-string-valid-modifiers",

    async () => Equal(await Eval("<<\"\":16/little,\"\":32/float,42>>"), new BitString([42]))

);

Test("compiler/bits-empty-string-size-evaluation", async () => Equal(await MapError("<<\"\":(error(boom))>>"), Term.A("boom")));

Test("compiler/bits-string-zero-width", async () => Equal(await Eval("<<\"abc\":0,42>>"), new BitString([42])));

Test(

    "compiler/bits-string-invalid-sizes",

    async () =>

{

    foreach (string source in new[] { "<<\"ab\":(-1)>>", "<<\"\":(-1)>>", "case all of S -> <<\"\":S>> end", "<<\"ab\":1.0>>", "<<\"\":1/float>>", "<<\"ab\":0/float>>", "<<\"a\"/binary>>", "<<\"\"/binary>>", "<<[65,66]:8>>", "<<[]:8>>" })

        Equal(await MapError(source), Term.A("badarg"));

}

);

Test(

    "compiler/bits-string-modifier-pattern-diagnostic",

    () =>

{

    foreach (string source in new[] { "case <<0,97>> of <<\"a\":16>> -> yes end", "case <<97>> of <<\"a\"/integer>> -> yes end", "case <<>> of <<\"\":0>> -> yes end", "fun(<<\"a\"/float>>) -> ok end" })

    {

        try

        {

            new Parser(source).ParseExpression();

            Check(false);

        }

        catch (CompileException exception)

        {

            Check(exception.Code == "ERL004");

        }

    }



    return Task.CompletedTask;

}

);

Test(

    "compiler/bits-string-guard-and-map-key",

    async () => Equal(

        await Eval("case #{<<\"ab\":16/little>> => 42} of #{<<\"ab\":16/little>> := X} when <<\"A\":16/float>> =:= <<84,16>> -> X end"),

        Term.I(42)

    )

);

Test(

    "compiler/bits-numeric-literal-all-diagnostic",

    () =>

{

    foreach (string source in new[] { "<<\"\":all>>", "<<\"ab\":all>>", "<<1:all>>", "<<1:all/float>>", "<<1.0:all/float>>", "<<\"\":(all)/float>>" })

    {

        try

        {

            new Parser(source).ParseExpression();

            Check(false);

        }

        catch (CompileException exception)

        {

            Check(exception.Code == "ERL002");

        }

    }



    return Task.CompletedTask;

}

);

Test(

    "compiler/bits-identical-specifiers",

    async () => Equal(await Eval("<<1:8/integer-integer-big-big-unit:1-unit:1>>"), new BitString([1]))

);

Test(

    "compiler/bits-alias-specifier-unit-conflict",

    () =>

 {

     Throws<CompileException>(() => new Parser("<<(<<1>>)/bytes-unit:1>>").ParseExpression());

     Throws<CompileException>(() => new Parser("<<(<<1>>)/unit:8-bits>>").ParseExpression());



     return Task.CompletedTask;

 }

);

Test("compiler/bits-explicit-all-binary", async () => Equal(await Eval("<<(<<1,2>>):all/binary>>"), new BitString([1, 2])));

Test(

    "compiler/bit-size-byte-rounding",

    async () => Equal(

        await Eval("{bit_size(<<>>),byte_size(<<>>),bit_size(<<1:1>>),byte_size(<<1:1>>),bit_size(<<1:8>>),byte_size(<<1:8>>),bit_size(<<1:9>>),byte_size(<<1:9>>)}"),

        Term.Tuple(

            Term.I(0),

            Term.I(0),

            Term.I(1),

            Term.I(1),

            Term.I(8),

            Term.I(1),

            Term.I(9),

            Term.I(2)

        )

    )

);

Test(

    "compiler/bitstring-predicate-distinction",

    async () => Equal(

        await Eval("{is_bitstring(<<>>),is_binary(<<>>),is_bitstring(<<1:1>>),is_binary(<<1:1>>),is_bitstring([])}"),

        Term.Tuple(

            Term.A("true"),

            Term.A("true"),

            Term.A("true"),

            Term.A("false"),

            Term.A("false")

        )

    )

);

Test("compiler/bit-size-invalid-badarg", async () => Equal(await MapError("bit_size(atom)"), Term.A("badarg")));

Test("compiler/byte-size-invalid-badarg", async () => Equal(await MapError("byte_size([1,2])"), Term.A("badarg")));

Test(

    "compiler/bit-bifs-qualified-guard",

    async () => Equal(

        await Eval("case <<1:9>> of Bits when erlang:is_bitstring(Bits), erlang:bit_size(Bits) =:= 9, erlang:byte_size(Bits) =:= 2 -> ok; _ -> no end"),

        Term.A("ok")

    )

);

Test(

    "compiler/bit-bif-guard-failure-alternative",

    async () => Equal(await Eval("case atom of X when bit_size(X) =:= 0; byte_size(X) =:= 0; is_atom(X) -> ok end"), Term.A("ok"))

);

Test(

    "compiler/bit-bif-map-pattern-key",

    async () => Equal(await Eval("case <<1:9>> of B -> case #{2 => 42} of #{byte_size(B) := X} -> X end end"), Term.I(42))

);

var results = new List<object>();

foreach (var sample in new (string Name, string Source, Term Expected)[]

{

    ("duplicate-zero", "lists:duplicate(0,anything)", Nil.Value),

    ("duplicate-one", "lists:duplicate(1,a)", Term.List(Term.A("a"))),

    ("duplicate-value", "lists:duplicate(3,{a,1})", Term.List(Term.Tuple(Term.A("a"), Term.I(1)), Term.Tuple(Term.A("a"), Term.I(1)), Term.Tuple(Term.A("a"), Term.I(1)))),

    ("duplicate-improper-element", "lists:duplicate(2,[a|tail])", Term.List(new Cons(Term.A("a"), Term.A("tail")), new Cons(Term.A("a"), Term.A("tail")))),

    ("flatten-empty", "lists:flatten([])", Nil.Value),

    ("flatten-flat", "lists:flatten([a,b,c])", Term.List(Term.A("a"), Term.A("b"), Term.A("c"))),

    ("flatten-nested-empty", "lists:flatten([[],[[],[]],[]])", Nil.Value),

    ("flatten-mixed-opaque-leaves", "lists:flatten([a,[[b],[]],{[c]},<<1>>])", Term.List(

        Term.A("a"),

        Term.A("b"),

        Term.Tuple(Term.List(Term.A("c"))),

        new BitString([1])

    )),

    ("flatten-unicode-list", "lists:flatten([\"A😀\",[66]])", Term.List(Term.I(65), Term.I(128512), Term.I(66))),

    ("flatten-two-empty-keeps-tail", "lists:flatten([],[[]])", Term.List(Nil.Value)),

    ("flatten-two-preserves-nested-tail", "lists:flatten([[a],b],[[c]])", Term.List(Term.A("a"), Term.A("b"), Term.List(Term.A("c")))),

    ("flatten-two-improper-tail", "lists:flatten([[a],b],[c|tail])", new Cons(Term.A("a"), new Cons(Term.A("b"), new Cons(Term.A("c"), Term.A("tail")))))

})

    Test($"lists/{sample.Name}", async () => Equal(await Eval(sample.Source), sample.Expected));



foreach (var sample in new (string Name, string Source)[]

{

    ("duplicate-negative", "lists:duplicate(-1,a)"),

    ("duplicate-big-negative", "lists:duplicate(-999999999999999999999999,a)"),

    ("duplicate-float-count", "lists:duplicate(0.0,a)"),

    ("duplicate-atom-count", "lists:duplicate(atom,a)"),

    ("duplicate-list-count", "lists:duplicate([],a)"),

    ("flatten-nonlist", "lists:flatten(atom)"),

    ("flatten-tuple-input", "lists:flatten({a})"),

    ("flatten-improper-outer", "lists:flatten([a|tail])"),

    ("flatten-improper-nested", "lists:flatten([[a|tail]])"),

    ("flatten-two-invalid-tail", "lists:flatten([],atom)"),

    ("flatten-two-invalid-input", "lists:flatten(atom,[])"),

    ("flatten-two-improper-input", "lists:flatten([a|tail],[])"),

    ("flatten-two-improper-nested", "lists:flatten([[a|tail]],[b|tail])")

})

    Test($"lists/{sample.Name}", async () => Equal(await MapError(sample.Source), Term.A("function_clause")));



Test(

    "lists/duplicate-local-length-limit",

    async () =>

{

    Equal(await MapError("lists:duplicate(2147483648,a)"), Term.A("system_limit"));

    Equal(await MapError("lists:duplicate(999999999999999999999999,a)"), Term.A("system_limit"));

}

);

Test(

    "lists/duplicate-flatten-deep-wide-identity",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    Term marker = Term.Tuple(Term.List(Term.A("marker")));

    Term deep = marker;

    Term wide = Nil.Value;

    for (int i = 0; i < 100000; i++)

    {

        deep = Term.List(deep);

        wide = new Cons(marker, wide);

    }

    Term suffix = new Cons(Term.List(Term.A("tail-value")), Term.A("tail"));

    var process = runtime.Spawn(async context =>

    {

        Term copies = await runtime.Modules.Call(

            context,

            "lists",

            "duplicate",

            [Term.I(100000), marker]

        );

        Check(Cons.Items(copies).Count() == 100000);

        Check(Cons.Items(copies).All(value => ReferenceEquals(value, marker)));

        var flattened = (Cons)await runtime.Modules.Call(

            context,

            "lists",

            "flatten",

            [deep, suffix]

        );

        Check(ReferenceEquals(flattened.Head, marker));

        Check(ReferenceEquals(flattened.Tail, suffix));

        Term flatWide = await runtime.Modules.Call(

            context,

            "lists",

            "flatten",

            [wide]

        );

        Check(Cons.Items(flatWide).Count() == 100000);

        Check(Cons.Items(flatWide).All(value => ReferenceEquals(value, marker)));



        return Term.A("ok");

    });

    Equal(await process.Completion, Term.A("normal"));

}

);

foreach (var sample in new (string Name, string Source, Term Expected)[]

{

    ("append-empty", "lists:append([])", Nil.Value),

    ("append-singleton-atom", "lists:append([tail])", Term.A("tail")),

    ("append-singleton-number", "lists:append([42])", Term.I(42)),

    ("append-singleton-improper", "lists:append([[a|tail]])", new Cons(Term.A("a"), Term.A("tail"))),

    ("append-many", "lists:append([[a,b],[],[c,d]])", Term.List(

        Term.A("a"),

        Term.A("b"),

        Term.A("c"),

        Term.A("d")

    )),

    ("append-arbitrary-final-tail", "lists:append([[a],[b],tail])", new Cons(Term.A("a"), new Cons(Term.A("b"), Term.A("tail")))),

    ("append-empty-prefix-arbitrary-tail", "lists:append([[],42])", Term.I(42)),

    ("append-improper-final-list", "lists:append([[a],[b|tail]])", new Cons(Term.A("a"), new Cons(Term.A("b"), Term.A("tail")))),

    ("member-empty", "lists:member(a,[])", Term.A("false")),

    ("member-found-before-improper", "lists:member(a,[a|tail])", Term.A("true")),

    ("member-found-later-before-improper", "lists:member(b,[a,b|tail])", Term.A("true")),

    ("member-tuple-exact", "lists:member({1},[{1.0}])", Term.A("false")),

    ("member-map-exact-keys", "lists:member(#{1=>a},[#{1.0=>a}])", Term.A("false")),

    ("member-map-equal", "lists:member(#{a=>1,b=>2},[#{b=>2,a=>1}])", Term.A("true")),

    ("member-bits-exact", "lists:member(<<1:1>>,[<<1:2>>])", Term.A("false")),

    ("member-improper-value-equal", "lists:member([a|tail],[[a|tail]])", Term.A("true")),

    ("member-signed-zero", "lists:member(0.0,[-0.0])", Term.A("false"))

})

    Test($"lists/{sample.Name}", async () => Equal(await Eval(sample.Source), sample.Expected));



foreach (var sample in new (string Name, string Source, string Reason)[]

{

    ("append-nonlist", "lists:append(atom)", "function_clause"),

    ("append-improper-outer", "lists:append([[a]|tail])", "function_clause"),

    ("append-invalid-prefix", "lists:append([atom,[]])", "badarg"),

    ("append-improper-prefix", "lists:append([[a|tail],[]])", "badarg"),

    ("append-outer-error-before-prefix", "lists:append([atom|tail])", "function_clause"),

    ("append-outer-error-after-prefix", "lists:append([atom,[a]|tail])", "function_clause"),

    ("member-nonlist", "lists:member(a,atom)", "badarg"),

    ("member-absent-improper", "lists:member(b,[a|tail])", "badarg"),

    ("member-numeric-inexact-improper", "lists:member(1,[1.0|tail])", "badarg")

})

    Test($"lists/{sample.Name}", async () => Equal(await MapError(sample.Source), Term.A(sample.Reason)));



Test(

    "lists/append-long-outer-suffix-identity",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    Term suffix = new Cons(Term.A("marker"), Term.A("tail"));

    Term lists = Term.List(suffix);

    for (int i = 0; i < 100000; i++)

        lists = new Cons(Nil.Value, lists);

    var process = runtime.Spawn(async context =>

    {

        Term result = await runtime.Modules.Call(

            context,

            "lists",

            "append",

            [lists]

        );

        Check(ReferenceEquals(result, suffix));

        var copied = (Cons)await runtime.Modules.Call(

            context,

            "lists",

            "append",

            [Term.List(Term.List(Term.I(1)), suffix)]

        );

        Check(ReferenceEquals(copied.Tail, suffix));



        return Term.A("ok");

    });

    Equal(await process.Completion, Term.A("normal"));

}

);

foreach (var sample in new (string Name, string Source, Term Expected)[]

{

    ("last-singleton", "lists:last([a])", Term.A("a")),

    ("last-nested", "lists:last([a,[],{b,2}])", Term.Tuple(Term.A("b"), Term.I(2))),

    ("split-empty", "lists:split(0,[])", Term.Tuple(Nil.Value, Nil.Value)),

    ("split-zero", "lists:split(0,[a,b])", Term.Tuple(Nil.Value, Term.List(Term.A("a"), Term.A("b")))),

    ("split-middle", "lists:split(1,[a,b,c])", Term.Tuple(Term.List(Term.A("a")), Term.List(Term.A("b"), Term.A("c")))),

    ("split-exact", "lists:split(2,[a,b])", Term.Tuple(Term.List(Term.A("a"), Term.A("b")), Nil.Value)),

    ("split-improper-zero", "lists:split(0,[a|tail])", Term.Tuple(Nil.Value, new Cons(Term.A("a"), Term.A("tail")))),

    ("split-improper-middle", "lists:split(1,[a,b|tail])", Term.Tuple(Term.List(Term.A("a")), new Cons(Term.A("b"), Term.A("tail")))),

    ("split-improper-exact", "lists:split(2,[a,b|tail])", Term.Tuple(Term.List(Term.A("a"), Term.A("b")), Term.A("tail"))),

    ("split-integer-tail", "lists:split(1,[a|42])", Term.Tuple(Term.List(Term.A("a")), Term.I(42)))

})

    Test($"lists/{sample.Name}", async () => Equal(await Eval(sample.Source), sample.Expected));



foreach (var sample in new (string Name, string Source, string Reason)[]

{

    ("last-empty", "lists:last([])", "function_clause"),

    ("last-nonlist", "lists:last(atom)", "function_clause"),

    ("last-improper", "lists:last([a,b|tail])", "function_clause"),

    ("split-negative", "lists:split(-1,[a])", "badarg"),

    ("split-float-count", "lists:split(1.0,[a])", "badarg"),

    ("split-atom-count", "lists:split(atom,[a])", "badarg"),

    ("split-nonlist-zero", "lists:split(0,atom)", "badarg"),

    ("split-empty-overrun", "lists:split(1,[])", "badarg"),

    ("split-proper-overrun", "lists:split(3,[a,b])", "badarg"),

    ("split-improper-overrun", "lists:split(3,[a,b|tail])", "function_clause"),

    ("split-huge-proper", "lists:split(999999999999999999999999,[a])", "badarg"),

    ("split-huge-improper", "lists:split(999999999999999999999999,[a|tail])", "function_clause")

})

    Test($"lists/{sample.Name}", async () => Equal(await MapError(sample.Source), Term.A(sample.Reason)));



Test(

    "lists/last-split-long-list-identity",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    Term marker = Term.Tuple(Term.A("marker"));

    Term suffix = Term.List(marker);

    Term list = suffix;

    for (int i = 0; i < 100000; i++)

        list = new Cons(Term.I(i), list);

    var process = runtime.Spawn(async context =>

    {

        Term last = await runtime.Modules.Call(

            context,

            "lists",

            "last",

            [list]

        );

        Check(ReferenceEquals(last, marker));

        var split = (TupleTerm)await runtime.Modules.Call(

            context,

            "lists",

            "split",

            [Term.I(100000), list]

        );

        Check(ReferenceEquals(split.Items[1], suffix));

        Check(Cons.Items(split.Items[0]).Count() == 100000);

        Check(Cons.Items(list).Count() == 100001);



        return Term.A("ok");

    });

    Equal(await process.Completion, Term.A("normal"));

}

);

Test(

    "lists/nth-improper-prefix",

    async () => Equal(await Eval("{lists:nth(1,[a|tail]),lists:nth(2,[a,b|tail])}"), Term.Tuple(Term.A("a"), Term.A("b")))

);

Test(

    "lists/nth-invalid-function-clause",

    async () =>

{

    foreach (string source in new[] { "lists:nth(0,[a])", "lists:nth(-1,[a])", "lists:nth(1.0,[a])", "lists:nth(2,[a|tail])", "lists:nth(1,[])", "lists:nth(1,atom)", "lists:nth(999999999999999999999999,[a])" })

        Equal(await MapError(source), Term.A("function_clause"));

}

);

Test(

    "lists/nthtail-empty-and-improper",

    async () => Equal(

        await Eval("{lists:nthtail(0,[]),lists:nthtail(0,[a|tail]),lists:nthtail(2,[a,b|tail])}"),

        Term.Tuple(Nil.Value, new Cons(Term.A("a"), Term.A("tail")), Term.A("tail"))

    )

);

Test(

    "lists/nthtail-invalid-function-clause",

    async () =>

{

    foreach (string source in new[] { "lists:nthtail(0,atom)", "lists:nthtail(-1,[a])", "lists:nthtail(1.0,[a])", "lists:nthtail(3,[a,b|tail])", "lists:nthtail(1,[])" })

        Equal(await MapError(source), Term.A("function_clause"));

}

);

Test(

    "lists/seq-default-empty-and-negative",

    async () => Equal(

        await Eval("{lists:seq(2,1),lists:seq(-2,1)}"),

        Term.Tuple(Nil.Value, Term.List(

            Term.I(-2),

            Term.I(-1),

            Term.I(0),

            Term.I(1)

        ))

    )

);

Test(

    "lists/seq-two-arg-error-contract",

    async () =>

{

    foreach (string source in new[] { "lists:seq(3,1)", "lists:seq(1.0,3)", "lists:seq(1,atom)" })

        Equal(await MapError(source), Term.A("function_clause"));

}

);

Test(

    "lists/seq-step-boundaries",

    async () => Equal(

        await Eval("{lists:seq(1,6,2),lists:seq(6,1,-2),lists:seq(3,1,2),lists:seq(3,5,-2)}"),

        Term.Tuple(

            Term.List(Term.I(1), Term.I(3), Term.I(5)),

            Term.List(Term.I(6), Term.I(4), Term.I(2)),

            Nil.Value,

            Nil.Value

        )

    )

);

Test("lists/seq-zero-step", async () => Equal(await Eval("lists:seq(7,7,0)"), Term.List(Term.I(7))));

Test(

    "lists/seq-three-arg-error-contract",

    async () =>

{

    foreach (string source in new[] { "lists:seq(1,2,0)", "lists:seq(4,1,2)", "lists:seq(3,6,-2)", "lists:seq(1,3,1.0)", "lists:seq(1.0,3,1)", "lists:seq(1,atom,1)" })

        Equal(await MapError(source), Term.A("badarg"));

}

);

Test(

    "lists/seq-big-integer-values",

    async () => Equal(

        await Eval("lists:seq(9223372036854775808,9223372036854775812,2)"),

        Term.List(

            new Integer(BigInteger.Parse("9223372036854775808")),

            new Integer(BigInteger.Parse("9223372036854775810")),

            new Integer(BigInteger.Parse("9223372036854775812"))

        )

    )

);

Test("lists/seq-length-system-limit", async () => Equal(await MapError("lists:seq(0,2147483647)"), Term.A("system_limit")));



Test(

    "lists/reverse-short-error-contract",

    async () =>

 {

     foreach (string source in new[] { "lists:reverse(atom)", "lists:reverse([a|tail])" })

         Equal(await MapError(source), Term.A("function_clause"));

 }

);

Test(

    "lists/reverse-long-improper-badarg",

    async () =>

 {

     foreach (string source in new[] { "lists:reverse([a,b|tail])", "lists:reverse([a,b,c|tail])", "lists:reverse(atom,tail)", "lists:reverse([a|tail],[])" })

         Equal(await MapError(source), Term.A("badarg"));

 }

);

Test(

    "lists/reverse-tail-and-empty",

    async () =>

 {

     Equal(await Eval("lists:reverse([],tail)"), Term.A("tail"));

     Equal(await Eval("lists:reverse([a,b],tail)"), new Cons(Term.A("b"), new Cons(Term.A("a"), Term.A("tail"))));

 }

);

Test(

    "lists/keyfind-skip-and-first",

    async () => Equal(

        await Eval("lists:keyfind(a,2,[atom,{}, {a},{x,a,first},{y,a,second}])"),

        Term.Tuple(Term.A("x"), Term.A("a"), Term.A("first"))

    )

);

Test(

    "lists/keyfind-improper-prefix",

    async () => Equal(await Eval("lists:keyfind(a,1,[{a,found}|tail])"), Term.Tuple(Term.A("a"), Term.A("found")))

);

Test(

    "lists/keysearch-missing",

    async () =>

 {

     foreach (string source in new[] { "lists:keyfind(a,2,[{},atom,{a}])", "lists:keymember(a,1,[])", "lists:keysearch(a,1,[{b}])" })

         Equal(await Eval(source), Term.A("false"));

 }

);

Test(

    "lists/keysearch-invalid-position",

    async () =>

 {

     foreach (string source in new[] { "lists:keyfind(a,0,[])", "lists:keymember(a,-1,[{a}])", "lists:keysearch(a,1.0,[])", "lists:keyfind(a,576460752303423488,[])" })

         Equal(await MapError(source), Term.A("badarg"));

 }

);

Test(

    "lists/keysearch-improper-missing",

    async () =>

 {

     foreach (string source in new[] { "lists:keyfind(a,1,[{b}|tail])", "lists:keymember(a,1,atom)", "lists:keysearch(a,1,[atom|tail])" })

         Equal(await MapError(source), Term.A("badarg"));

 }

);

Test(

    "lists/keysearch-large-position",

    async () => Equal(await Eval("lists:keyfind(a,576460752303423487,[{a}])"), Term.A("false"))

);

Test(

    "lists/keysearch-small-integer-rounded-float",

    async () => Equal(await Eval("lists:keyfind(9007199254740993,1,[{9007199254740992.0}])"), Term.Tuple(new FloatTerm(9007199254740992d)))

);

Test(

    "lists/keysearch-float-key-exact-rational",

    async () => Equal(await Eval("lists:keyfind(9007199254740992.0,1,[{9007199254740993}])"), Term.A("false"))

);

Test(

    "lists/keysearch-nested-numeric-key",

    async () => Equal(

        await Eval("lists:keysearch({[1],#{a=>2}},1,[{{[1.0],#{a=>2.0}},found}])"),

        Term.Tuple(

            Term.A("value"),

            Term.Tuple(

                Term.Tuple(Term.List(new FloatTerm(1)), new MapTerm(new[] { new KeyValuePair<Term, Term>(Term.A("a"), new FloatTerm(2)) })),

                Term.A("found")

            )

        )

    )

);



Test(

    "terms/map-index-exact-and-structural-keys",

    () =>

{

    var map = new MapTerm([

        new(Term.I(1), Term.A("integer")),

        new(new FloatTerm(1), Term.A("float")),

        new(Term.Tuple(Term.List(Term.I(2))), Term.A("nested")),

        new(new FloatTerm(0), Term.A("first")),

        new(new FloatTerm(-0d), Term.A("last"))

    ]);

    Equal(map.Get(Term.I(1)), Term.A("integer"));

    Equal(map.Get(new FloatTerm(1)), Term.A("float"));

    Equal(map.Get(Term.Tuple(Term.List(Term.I(2)))), Term.A("nested"));

    Equal(map.Get(new FloatTerm(0)), Term.A("first"));

    Equal(map.Get(new FloatTerm(-0d)), Term.A("last"));

    Check(!map.TryGet(Term.I(0), out var missing) && missing is null);

    Check(map.Entries.Count == 5);



    return Task.CompletedTask;

}

);

Test(

    "terms/map-index-owned-input-and-readonly-entries",

    () =>

{

    var input = new Dictionary<Term, Term> { [Term.A("a")] = Term.I(1) };

    var map = new MapTerm(input);

    input[Term.A("a")] = Term.I(2);

    Equal(map.Get(Term.A("a")), Term.I(1));

    var entries = (IList<KeyValuePair<Term, Term>>)map.Entries;

    Throws<NotSupportedException>(() => entries[0] = new(Term.A("a"), Term.I(3)));

    Equal(map.Get(Term.A("a")), Term.I(1));



    return Task.CompletedTask;

}

);

Test(

    "terms/map-index-nested-map-key-order",

    () =>

{

    var key1 = new MapTerm([new(Term.A("a"), Term.I(1)), new(Term.A("b"), Term.I(2))]);

    var key2 = new MapTerm([new(Term.A("b"), Term.I(2)), new(Term.A("a"), Term.I(1))]);

    var map = new MapTerm([new(key1, Term.A("found"))]);

    Equal(map.Get(key2), Term.A("found"));

    Check(map.TryGet(key2, out var value));

    Equal(value!, Term.A("found"));



    return Task.CompletedTask;

}

);

Test(

    "compiler/comprehension/binary-invalid-patterns",

    () =>

    {

        foreach (string source in new[] { "[X || X <= <<1>>]", "[X || <<X/binary>> <= <<1>>]", "[X || <<X:all/bits>> <:= <<1>>]", "[1 || <<>> <= <<1>>]", "<< <<X>> || >>" })

            Throws<CompileException>(() => new Parser(source).ParseExpression());



        return Task.CompletedTask;

    }

);

Test(

    "compiler/comprehension/map-invalid-syntax",

    () =>

    {

        foreach (string source in new[] { "#{K=>V || K=>V <- #{}}", "#{K=>V || K := V <= <<1>>}", "M#{a=>1 || true}" })

            Throws<CompileException>(() => new Parser(source).ParseExpression());



        return Task.CompletedTask;

    }

);

Test(

    "compiler/comprehension/map-exact-template-rejected",

    () =>

    {

        Throws<CompileException>(() => Semantics.Validate(new Parser("#{a:=1 || true}").ParseExpression()));



        return Task.CompletedTask;

    }

);

Test(

    "compiler/comprehension/map-illegal-guard",

    () =>

    {

        Throws<CompileException>(() => Semantics.Validate(new Parser("if #{a=>1 || true} =:= #{} -> ok end").ParseExpression()));



        return Task.CompletedTask;

    }

);

Test(

    "hybrid/comprehension/map-ast-emission",

    () =>

    {

        string source = "class A { async Task F(ProcessContext erlangProcess) { var x = begin #{K=>V+1 || K := V <:- #{a=>1}} end. } }";

        string generated = CodeGeneration.Preprocess(source, "map.cs");

        Check(generated.Contains("Expr.MapComprehension") && generated.Contains("ComprehensionQualifier.MapGenerator"));



        return Task.CompletedTask;

    }

);

Test(

    "compiler/comprehension/binary-illegal-guard",

    () =>

    {

        Throws<CompileException>(() => Semantics.Validate(new Parser("if << <<1>> || true >> =:= <<1>> -> ok end").ParseExpression()));



        return Task.CompletedTask;

    }

);

Test(

    "compiler/comprehension/binary-zero-progress-resource-policy",

    async () =>

    {

        var value = await Eval("try [X || <<X:0>> <= <<1>>] catch error:R -> R end");

        Equal(value, Term.A(ErlangErrorReasons.SystemLimit));

    }

);

Test(

    "hybrid/comprehension/binary-ast-emission",

    () =>

    {

        string source = "class A { async Task F(ProcessContext erlangProcess) { var x = begin Encoded= << <<N:3>> || N <- [1,2] >>,[N || <<N:3>> <:= Encoded] end. } }";

        string generated = CodeGeneration.Preprocess(source, "binary.cs");

        Check(generated.Contains("Expr.BinaryComprehension") && generated.Contains("ComprehensionQualifier.BinaryGenerator"));



        return Task.CompletedTask;

    }

);

Test(

    "compiler/zip/invalid-group",

    () =>

{

    foreach (string source in new[] { "[X || X <- [1] && true]", "[X || true && X <- [1]]", "[X || X <- [1] &&]", "1 && 2" })

        Throws<CompileException>(() => new Parser(source).ParseExpression());



    return Task.CompletedTask;

}

);

Test(

    "compiler/zip/illegal-guard",

    () =>

{

    Throws<CompileException>(() => Semantics.Validate(new Parser("case ok of X when [Y || Y <- [] && Z <- []] =:= [] -> X end").ParseExpression()));



    return Task.CompletedTask;

}

);

Test(

    "compiler/zip/large-iterative",

    async () =>

{

    var result = await Eval("[X+Y || X <- lists:seq(1,20000) && Y <- lists:seq(1,20000)]");

    Equal(result, Cons.From(Enumerable.Range(1, 20000).Select(value => Term.I(value * 2))));

}

);

Test(

    "compiler/zip/no-progress-local-policy",

    async () =>

{

    await using var runtime = new ProcessRuntime();

    var expression = new Parser("[X+Y || <<X:0>> <= <<>> && <<Y:0>> <= <<>>]").ParseExpression();

    Semantics.Validate(expression);

    var process = runtime.Spawn(async context =>

    {

        try

        {

            await Execution.EvaluateAsync(expression, context);

            throw new InvalidOperationException("Expected local zero-progress failure");

        }

        catch (ErlangException exception)

        {

            Equal(exception.Reason, Term.A("system_limit"));

        }



        return Term.A("ok");

    });

    Equal(await process.Completion.WaitAsync(TimeSpan.FromSeconds(3)), Term.A("normal"));

}

);

Test(

    "hybrid/comprehension/zip-ast-emission",

    () =>

{

    string source = "class A { async Task F(ProcessContext erlangProcess) { var value = begin [X+Y || X <- [1] && Y <- [2]] end. if (true && false) { } } }";

    string generated = CodeGeneration.Preprocess(source, "zip.cs");

    Check(generated.Contains("ComprehensionQualifier.Zip") && generated.Contains("true && false"));



    return Task.CompletedTask;

}

);

foreach (var fixture in Erlang.Differential.BeginOperatorCases.All.Concat(Erlang.Differential.ExpressionListCases.All).Concat(Erlang.Differential.MapBindingCases.All).Concat(Erlang.Differential.BitEvaluationCases.All).Concat(Erlang.Differential.BitEmptyStringCases.All).Concat(Erlang.Differential.MatchTimingCases.All).Concat(Erlang.Differential.TryExpressionCases.All).Concat(Erlang.Differential.CatchPatternCases.All).Concat(Erlang.Differential.StackGuardScopeCases.All).Concat(Erlang.Differential.MaybeExpressionCases.All).Concat(Erlang.Differential.AliasPatternCases.All).Concat(Erlang.Differential.ListComprehensionCases.All).Concat(Erlang.Differential.BinaryComprehensionCases.All).Concat(Erlang.Differential.MapComprehensionCases.All).Concat(Erlang.Differential.MapTemplateOrderCases.All).Concat(Erlang.Differential.ComparatorSortCases.All).Concat(Erlang.Differential.ZipGeneratorCases.All))

{

    Test(

        "compiler/operators/" + fixture.Name,

        async () =>

    {

        var expression = new Parser(fixture.Source).ParseExpression();

        Semantics.Validate(expression);

        await using var runtime = new ProcessRuntime();

        Term? outcome = null;

        var process = runtime.Spawn(async context =>

        {

            try

            {

                outcome = Term.Tuple(Term.A("ok"), await Execution.EvaluateAsync(expression, context));

            }

            catch (ErlangException exception)

            {

                outcome = Term.Tuple(Term.A("error"), Term.A(exception.ExceptionClass), exception.Reason);

            }



            return Term.A("ok");

        });

        Equal(await process.Completion, Term.A("normal"));

        Equal(outcome!, fixture.Expected);

    }

    );

}

Test(

    "compiler/operators/chained-comparison-diagnostic",

    () =>

{

    foreach (string source in new[] { "1 < 2 < 3", "1 == 1 =:= true", "1 >= 0 /= false" })

        Throws<CompileException>(() => new Parser(source).ParseExpression());



    return Task.CompletedTask;

}

);

Test(

    "compiler/operators/empty-block-diagnostic",

    () =>

{

    Throws<CompileException>(() => new Parser("begin end").ParseExpression());



    return Task.CompletedTask;

}

);

Test(

    "compiler/operators/block-catch-illegal-guard",

    () =>

{

    foreach (string source in new[] { "if (begin true end) -> yes end", "if (catch true) -> yes end" })

    {

        try

        {

            Semantics.Validate(new Parser(source).ParseExpression());

            Check(false);

        }

        catch (CompileException exception)

        {

            Check(exception.Code == "ERL007");

        }

    }



    return Task.CompletedTask;

}

);

Test(

    "hybrid/operators/begin-and-catch",

    () =>

{

    string source = "class A { async Task F(ProcessContext erlangProcess) { var x = begin X=40,if X>0 -> begin X+2 end end end. var y = catch throw(done). } }";

    string generated = CodeGeneration.Preprocess(source, "a.cs");

    Check(generated.Contains("Expr.Block") && generated.Contains("Expr.Catch"));

    Check(!generated.Contains("var y = catch"));



    return Task.CompletedTask;

}

);

Test(

    "hybrid/operators/csharp-try-catch-preserved",

    () =>

{

    string source = "class A { void F() { try { throw new Exception(); } catch(Exception e) { Console.WriteLine(e); } catch { } } string s=\"begin catch value end.\"; int begin()=>42; }";

    Check(CodeGeneration.Preprocess(source, "a.cs").EndsWith(source, StringComparison.Ordinal));



    return Task.CompletedTask;

}

);

Test(

    "compiler/operators/catch-logical-stack-frame",

    async () =>

{

    var value = await Eval("catch error(boom)");

    Check(value is TupleTerm { Items.Count: 2 } outer && outer.Items[0].Equals(Term.A("EXIT")));

    var reasonAndStack = (TupleTerm)((TupleTerm)value).Items[1];

    var frame = (TupleTerm)Cons.Items(reasonAndStack.Items[1]).First();

    Equal(frame.Items[0], Term.A("erlang"));

    Equal(frame.Items[1], Term.A("error"));

    Equal(frame.Items[2], Term.List(Term.A("boom")));

}

);

foreach (var fixture in Erlang.Differential.IfExpressionCases.All)

{

    Test(

        "compiler/if/" + fixture.Name,

        async () =>

    {

        var expression = new Parser(fixture.Source).ParseExpression();

        Semantics.Validate(expression);

        await using var runtime = new ProcessRuntime();

        Term? outcome = null;

        var process = runtime.Spawn(async context =>

        {

            try

            {

                outcome = Term.Tuple(Term.A("ok"), await Execution.EvaluateAsync(expression, context));

            }

            catch (ErlangException exception)

            {

                outcome = Term.Tuple(Term.A("error"), Term.A(exception.ExceptionClass), exception.Reason);

            }



            return Term.A("ok");

        });

        Equal(await process.Completion, Term.A("normal"));

        Equal(outcome!, fixture.Expected);

    }

    );

}

Test(

    "compiler/if/empty-syntax",

    () =>

{

    Throws<CompileException>(() => new Parser("if end").ParseExpression());



    return Task.CompletedTask;

}

);

Test(

    "compiler/if/illegal-guards",

    () =>

{

    foreach (string source in new[] { "if put(key,value) -> ok end", "if X=1 -> ok end", "if lists:member(a,[]) -> ok end", "if (if true -> true end) -> ok end", "if self() ! message -> ok end" })

    {

        try

        {

            Semantics.Validate(new Parser(source).ParseExpression());

            Check(false);

        }

        catch (CompileException exception)

        {

            Check(exception.Code == "ERL007");

        }

    }



    return Task.CompletedTask;

}

);

Test(

    "compiler/if/unsafe-rematch",

    () =>

{

    try

    {

        Semantics.Validate(new Parser("case ok of ok -> if true -> X=1; false -> no end,X=2 end").ParseExpression());

        Check(false);

    }

    catch (CompileException exception)

    {

        Check(exception.Code == "ERL006" && exception.Message == "Unsafe match variable 'X'");

    }



    return Task.CompletedTask;

}

);

Test(

    "hybrid/if/csharp-statements-preserved",

    () =>

{

    string source = "class A { int F(bool x) { if(x) { return 1; } else if(!x) return 2; return 3; } string s=\"if true -> no end.\"; /* if false -> no end. */ }";

    Check(CodeGeneration.Preprocess(source, "a.cs").EndsWith(source, StringComparison.Ordinal));



    return Task.CompletedTask;

}

);

Test(

    "hybrid/if/nested-and-following-csharp",

    () =>

{

    string source = "class A { async Task F(ProcessContext erlangProcess) { var x = if true -> if false -> no; true -> 42 end end. if(x.Equals(Term.I(42))) return; var y = case ok of ok -> if true -> 7 end end. } }";

    string generated = CodeGeneration.Preprocess(source, "a.cs");

    Check(generated.Contains("Expr.If") && generated.Contains("Expr.Case"));

    Check(generated.Contains("if(x.Equals(Term.I(42))) return;"));

    Check(!generated.Contains("var x = if"));



    return Task.CompletedTask;

}

);

Test(

    "hybrid/if/parenthesized-guard-alternatives",

    () =>

{

    string source = "class A { async Task<Term> F(ProcessContext erlangProcess) { return if (false); (true) -> 42 end. } }";

    string generated = CodeGeneration.Preprocess(source, "a.cs");

    Check(generated.Contains("Expr.GuardAlternatives") && !generated.Contains("return if"));



    return Task.CompletedTask;

}

);

Test(

    "hybrid/if/missing-terminator",

    () =>

{

    Throws<CompileException>(() => CodeGeneration.Preprocess("class A { async Task F(ProcessContext erlangProcess) { var x = if true -> ok end; } }", "a.cs"));



    return Task.CompletedTask;

}

);

foreach (string source in new[]

{

    "try ok end",

    "try ok of catch _ -> no end",

    "try error(reason) catch error:R:[] -> R end"

})

{

    Test(

        "compiler/try/invalid-grammar/" + source,

        () =>

    {

        Throws<CompileException>(() => new Parser(source).ParseExpression());



        return Task.CompletedTask;

    }

    );

}

foreach (var fixture in new (string Source, string Code, string Message)[]

{

    ("begin S=[],try error(reason) catch error:R:S -> R end end", "ERL006", "Stacktrace variable 'S' must be fresh"),

    ("try throw(reason) catch C:S:S -> C end", "ERL006", "Stacktrace variable 'S' must be fresh"),

    ("try error(reason) catch error:R:S when is_list(S) -> R end", "ERL007", "Stacktrace variable 'S' is not legal in a guard")

})

{

    Test(

        "compiler/try/stack-diagnostic/" + fixture.Source,

        () =>

    {

        try

        {

            Semantics.Validate(new Parser(fixture.Source).ParseExpression());

            Check(false);

        }

        catch (CompileException exception)

        {

            Check(exception.Code == fixture.Code && exception.Message == fixture.Message);

        }



        return Task.CompletedTask;

    }

    );

}

Test(

    "hybrid/try/csharp-statements-preserved",

    () =>

{

    string source = "class A { int F() { try { return 1; } catch (Exception) { return 2; } finally { G(); } } void G() {} }";

    Check(CodeGeneration.Preprocess(source, "a.cs").EndsWith(source, StringComparison.Ordinal));



    return Task.CompletedTask;

}

);

Test(

    "hybrid/try/nested-and-following-csharp",

    () =>

{

    string source = "class A { async Task F(ProcessContext erlangProcess) { var x = try try throw(7) catch N -> N end after ignored end. try { G(); } finally { G(); } } }";

    string generated = CodeGeneration.Preprocess(source, "a.cs");

    Check(generated.Contains("Expr.Try") && !generated.Contains("var x = try"));

    Check(generated.Contains("try { G(); } finally { G(); }"));



    return Task.CompletedTask;

}

);

Test(

    "oracle/result-frame-noisy-output",

    () =>

{

    Term expected = Term.Tuple(Term.A("ok"), Term.Tuple(Term.A("error"), Term.A("failed")));

    string encoded = Convert.ToBase64String(ExternalTermFormat.Encode(expected));

    string frame = Erlang.Differential.OracleResultProtocol.Begin + encoded + Erlang.Differential.OracleResultProtocol.End;

    Equal(

        Erlang.Differential.OracleResultProtocol.Decode("=CRASH REPORT=\nstartup error\n" + frame + "\n=WARNING REPORT=\nlate log"),

        expected

    );



    return Task.CompletedTask;

}

);

Test(

    "oracle/result-frame-reject-ambiguous",

    () =>

{

    string begin = Erlang.Differential.OracleResultProtocol.Begin, end = Erlang.Differential.OracleResultProtocol.End;

    foreach (string output in new[] { "no frame", begin + "missing end", end + begin, begin + end + begin + end })

    {

        Throws<InvalidOperationException>(() => Erlang.Differential.OracleResultProtocol.Decode(output));

    }



    return Task.CompletedTask;

}

);

Test(

    "oracle/result-frame-reject-invalid-payload",

    () =>

{

    try

    {

        Erlang.Differential.OracleResultProtocol.Decode(Erlang.Differential.OracleResultProtocol.Begin + "not base64!" + Erlang.Differential.OracleResultProtocol.End);

        Check(false);

    }

    catch (FormatException) { }



    return Task.CompletedTask;

}

);

Test(

    "oracle/map-display-output-contract-keeps-exact-byte-boundaries",

    () =>

{

    var map = Erlang.Differential.TermDisplayCases.Modules.Single(fixture => fixture.Name == "erlang-term-display-map");

    Check(Erlang.Differential.CompiledStandardOutputContract.Matches(map, map.ExpectedStandardOutputHex!, ""));

    Check(Erlang.Differential.CompiledStandardOutputContract.Matches(map, map.ExpectedStandardOutputAlternatives!.Single(), ""));

    foreach (string output in new[] { "", map.ExpectedStandardOutputHex![..^4] + "0A", map.ExpectedStandardOutputHex + "00", map.ExpectedStandardOutputAlternatives!.Single() + "0A" })

        Check(!Erlang.Differential.CompiledStandardOutputContract.Matches(map, output, ""));

    Check(!Erlang.Differential.CompiledStandardOutputContract.Matches(map, map.ExpectedStandardOutputHex!, "00"));

    var atom = Erlang.Differential.TermDisplayCases.Modules.Single(fixture => fixture.Name == "erlang-term-display-atom");

    Check(atom.ExpectedStandardOutputAlternatives is null);

    Check(!Erlang.Differential.CompiledStandardOutputContract.Matches(atom, map.ExpectedStandardOutputAlternatives!.Single(), ""));



    return Task.CompletedTask;

}

);

Test(Erlang.Tests.BeamCompactWriterChecks.TestName, Erlang.Tests.BeamCompactWriterChecks.Run);
Test(Erlang.Tests.BeamRepeatedBinaryContextLoadChecks.TestName, Erlang.Tests.BeamRepeatedBinaryContextLoadChecks.Run);

Test(Erlang.Tests.BeamModuleEmissionChecks.TestName, Erlang.Tests.BeamModuleEmissionChecks.Run);
Test(Erlang.Tests.BeamGeneralTryEmissionChecks.TestName, Erlang.Tests.BeamGeneralTryEmissionChecks.Check);
Test(Erlang.Tests.BeamClosedBindingChecks.TestName, Erlang.Tests.BeamClosedBindingChecks.Run);
Test(Erlang.Tests.BeamCheckedListReturnChecks.TestName, Erlang.Tests.BeamCheckedListReturnChecks.Run);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.SplitTaggedCaseTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareSplitTaggedCase
);
Test(Erlang.Tests.BeamSingletonCallTupleChecks.TestName, Erlang.Tests.BeamSingletonCallTupleChecks.Run);
Test(Erlang.Tests.BeamGcBifCallResultChecks.TestName, Erlang.Tests.BeamGcBifCallResultChecks.Run);
Test(Erlang.Tests.BeamMapCallResultChecks.TestName, Erlang.Tests.BeamMapCallResultChecks.Run);
Test(Erlang.Tests.BeamMapRootFrameOrderChecks.TestName, Erlang.Tests.BeamMapRootFrameOrderChecks.Compare);
Test(Erlang.Tests.BeamPreCallTransientSlotChecks.TestName, Erlang.Tests.BeamPreCallTransientSlotChecks.Compare);
Test(Erlang.Tests.BeamInPlaceTupleHeapChecks.TestName, Erlang.Tests.BeamInPlaceTupleHeapChecks.Run);
Test(Erlang.Tests.BeamEntryCheckedProjectionPairChecks.TestName, Erlang.Tests.BeamEntryCheckedProjectionPairChecks.Compare);
Test(Erlang.Tests.BeamDirectNamedSelfChecks.TestName, Erlang.Tests.BeamDirectNamedSelfChecks.Run);
Test(Erlang.Tests.BeamCallResultLiteralMoveChecks.TestName, Erlang.Tests.BeamCallResultLiteralMoveChecks.Compare);
Test(Erlang.Tests.BeamDeferredConsHeadChecks.TestName, Erlang.Tests.BeamDeferredConsHeadChecks.Run);
Test(Erlang.Tests.BeamTerminalCaseTupleChecks.TestName, Erlang.Tests.BeamTerminalCaseTupleChecks.Run);
Test(Erlang.Tests.BeamFreshReferenceReceiveChecks.TestName, Erlang.Tests.BeamFreshReferenceReceiveChecks.Run);
Test(Erlang.Tests.BeamZeroSelectiveTimeoutChecks.TestName, Erlang.Tests.BeamZeroSelectiveTimeoutChecks.Run);
Test(Erlang.Tests.BeamSharedReceiveTailChecks.TestName, Erlang.Tests.BeamSharedReceiveTailChecks.Run);
Test(Erlang.Tests.BeamReceiveLiteralBeforeBoundChecks.TestName, Erlang.Tests.BeamReceiveLiteralBeforeBoundChecks.Run);
Test(Erlang.Tests.BeamAdjacentNumericResultChecks.TestName, Erlang.Tests.BeamAdjacentNumericResultChecks.Run);
Test(Erlang.Tests.BeamLocalAtomTupleResultChecks.TestName, Erlang.Tests.BeamLocalAtomTupleResultChecks.Run);
Test(Erlang.Tests.BeamNumericRecordOperandChecks.TestName, Erlang.Tests.BeamNumericRecordOperandChecks.Run);
Test(Erlang.Tests.BeamTerminalListMatchSlotChecks.TestName, Erlang.Tests.BeamTerminalListMatchSlotChecks.Run);
Test(Erlang.Tests.BeamProperListEntryChecks.TestName, Erlang.Tests.BeamProperListEntryChecks.Run);
Test(Erlang.Tests.BeamIncludeProvenanceChecks.TestName, Erlang.Tests.BeamIncludeProvenanceChecks.Run);
Test(Erlang.Tests.BeamTailArgumentCopyChecks.TestName, Erlang.Tests.BeamTailArgumentCopyChecks.Run);
Test(Erlang.Tests.BeamKernelIncludeProfileChecks.TestName, Erlang.Tests.BeamKernelIncludeProfileChecks.Run);
Test(Erlang.Tests.BeamInetsIncludeProfileChecks.TestName, Erlang.Tests.BeamInetsIncludeProfileChecks.Run);
Test(Erlang.Tests.BeamEntryArgumentClobberChecks.TestName, Erlang.Tests.BeamEntryArgumentClobberChecks.Run);
Test(Erlang.Tests.BeamProjectedCallArgumentCopyChecks.TestName, Erlang.Tests.BeamProjectedCallArgumentCopyChecks.Run);
Test(Erlang.Tests.BeamOverwrittenHandlerSlotChecks.TestName, Erlang.Tests.BeamOverwrittenHandlerSlotChecks.Run);
Test(Erlang.Tests.BeamSharedSavedReturnRootChecks.TestName, Erlang.Tests.BeamSharedSavedReturnRootChecks.Run);
Test(Erlang.Tests.BeamOrdinaryScratchCopyChecks.TestName, Erlang.Tests.BeamOrdinaryScratchCopyChecks.Run);
Test(Erlang.Tests.BeamStdlibIncludeProfileChecks.TestName, Erlang.Tests.BeamStdlibIncludeProfileChecks.Run);
Test(Erlang.Tests.BeamMappedIncludeReturnChecks.TestName, Erlang.Tests.BeamMappedIncludeReturnChecks.Run);
Test(Erlang.Tests.BeamAbstractFirstAnnotationChecks.TestName, Erlang.Tests.BeamAbstractFirstAnnotationChecks.Run);
Test(Erlang.Tests.BeamParseTransformRunnerChecks.TestName, Erlang.Tests.BeamParseTransformRunnerChecks.Run);
Test(Erlang.Tests.BeamSendArgumentConstructionChecks.TestName, Erlang.Tests.BeamSendArgumentConstructionChecks.Run);
Test(Erlang.Tests.BeamQuotedFeatureAtomChecks.TestName, Erlang.Tests.BeamQuotedFeatureAtomChecks.Run);
Test(Erlang.Tests.BeamBitstringTypeAnnotationChecks.TestName, Erlang.Tests.BeamBitstringTypeAnnotationChecks.Run);
Test(Erlang.Tests.BeamConstructedBitMatchChecks.TestName, Erlang.Tests.BeamConstructedBitMatchChecks.Run);
Test(Erlang.Tests.BeamGenericMapInputTypesChecks.TestName, Erlang.Tests.BeamGenericMapInputTypesChecks.Run);
Test(Erlang.Tests.BeamSingleMapLeafFrameChecks.TestName, Erlang.Tests.BeamSingleMapLeafFrameChecks.Run);
Test(Erlang.Tests.BeamLeafMapAssociationChecks.TestName, Erlang.Tests.BeamLeafMapAssociationChecks.Run);
Test(Erlang.Tests.BeamUnusedMapFieldPresenceChecks.TestName, Erlang.Tests.BeamUnusedMapFieldPresenceChecks.Run);
Test(
    Erlang.Tests.BeamFinalLineOrderChecks.TestName,
    Erlang.Tests.BeamFinalLineOrderChecks.Run
);
Test(
    Erlang.Tests.BeamGuardedFloatRecursionChecks.TestName,
    Erlang.Tests.BeamGuardedFloatRecursionChecks.Run
);
Test(
    Erlang.Tests.BeamProtectedListResultRootChecks.TestName,
    Erlang.Tests.BeamProtectedListResultRootChecks.Run
);
Test(Erlang.Tests.BeamCoalescedMapScratchChecks.TestName, Erlang.Tests.BeamCoalescedMapScratchChecks.Run);
Test(Erlang.Tests.BeamMapJoinRegisterChecks.TestName, Erlang.Tests.BeamMapJoinRegisterChecks.Run);
Test(Erlang.Tests.BeamCompactCatchEntryChecks.TestName, Erlang.Tests.BeamCompactCatchEntryChecks.Run);
Test(Erlang.Tests.BeamZeroFramePathChecks.TestName, Erlang.Tests.BeamZeroFramePathChecks.Run);
Test(Erlang.Tests.BeamGuardProvenLiteralMoveChecks.TestName, Erlang.Tests.BeamGuardProvenLiteralMoveChecks.Run);
Test(Erlang.Tests.BeamNestedListPredicateChecks.TestName, Erlang.Tests.BeamNestedListPredicateChecks.Run);
Test(Erlang.Tests.BeamRetainedCallResultOrderChecks.TestName, Erlang.Tests.BeamRetainedCallResultOrderChecks.Run);
Test(Erlang.Tests.BeamSafeBifArgumentSlotChecks.TestName, Erlang.Tests.BeamSafeBifArgumentSlotChecks.Run);
Test(Erlang.Tests.BeamSafeCallLineBifChecks.TestName, Erlang.Tests.BeamSafeCallLineBifChecks.Run);
Test(Erlang.Tests.BeamTaggedGuardRetryChecks.TestName, Erlang.Tests.BeamTaggedGuardRetryChecks.Run);
Test(Erlang.Tests.BeamClosedTaggedAtomGuardChecks.TestName, Erlang.Tests.BeamClosedTaggedAtomGuardChecks.Run);
Test(Erlang.Tests.BeamAdjacentFrameInitializationChecks.TestName, Erlang.Tests.BeamAdjacentFrameInitializationChecks.Run);
Test(Erlang.Tests.BeamOwnedFrameSuffixChecks.TestName, Erlang.Tests.BeamOwnedFrameSuffixChecks.Run);
Test(Erlang.Tests.BeamSiblingTrimFrameChecks.TestName, Erlang.Tests.BeamSiblingTrimFrameChecks.Run);
Test(Erlang.Tests.BeamFramePlacementChecks.TestName, Erlang.Tests.BeamFramePlacementChecks.Run);
Test(Erlang.Tests.BeamLiteralRecordLeafChecks.TestName, Erlang.Tests.BeamLiteralRecordLeafChecks.Run);
Test(Erlang.Tests.BeamUnchangedCallSpillChecks.TestName, Erlang.Tests.BeamUnchangedCallSpillChecks.Run);
Test(
    Erlang.Tests.BeamMapIteratorBranchFrameChecks.TestName,
    Erlang.Tests.BeamMapIteratorBranchFrameChecks.Run
);
Test(
    Erlang.Tests.BeamTaggedEntryTryFrameChecks.TestName,
    Erlang.Tests.BeamTaggedEntryTryFrameChecks.Run
);
Test(
    Erlang.Tests.BeamSharedLiteralMapCaseChecks.TestName,
    Erlang.Tests.BeamSharedLiteralMapCaseChecks.Run
);
Test(Erlang.Tests.BeamListConversionResultChecks.TestName, Erlang.Tests.BeamListConversionResultChecks.Run);
Test(Erlang.Tests.BeamDominatingHelperConstantChecks.TestName, Erlang.Tests.BeamDominatingHelperConstantChecks.Run);
Test(Erlang.Tests.BeamRecordUpdateFailureLocationChecks.TestName, Erlang.Tests.BeamRecordUpdateFailureLocationChecks.Run);
Test(Erlang.Tests.BeamFusedComprehensionTailChecks.TestName, Erlang.Tests.BeamFusedComprehensionTailChecks.Run);
Test(Erlang.Tests.BeamGroupedListGuardChecks.TestName, Erlang.Tests.BeamGroupedListGuardChecks.Run);
Test(Erlang.Tests.BeamTupleSizeComparisonChecks.TestName, Erlang.Tests.BeamTupleSizeComparisonChecks.Run);
Test(Erlang.Tests.BeamNumberRecordGuardChecks.TestName, Erlang.Tests.BeamNumberRecordGuardChecks.Run);
Test(Erlang.Tests.BeamCrossCallNumericComparisonChecks.TestName, Erlang.Tests.BeamCrossCallNumericComparisonChecks.Run);
Test(Erlang.Tests.BeamAtomOrTupleEntryChecks.TestName, Erlang.Tests.BeamAtomOrTupleEntryChecks.Run);
Test(Erlang.Tests.BeamProvenAtomEntryChecks.TestName, Erlang.Tests.BeamProvenAtomEntryChecks.Run);
Test(Erlang.Tests.BeamCheckedConversionFrameChecks.TestName, Erlang.Tests.BeamCheckedConversionFrameChecks.Run);
Test(Erlang.Tests.BeamZeroFrameArithmeticResultChecks.TestName, Erlang.Tests.BeamZeroFrameArithmeticResultChecks.Run);
Test(Erlang.Tests.BeamCheckedCatchArgumentChecks.TestName, Erlang.Tests.BeamCheckedCatchArgumentChecks.Run);
Test(Erlang.Tests.BeamDisjointTaggedEntryFrameChecks.TestName, Erlang.Tests.BeamDisjointTaggedEntryFrameChecks.Run);
Test(Erlang.Tests.BeamValidatedCallValueChecks.TestName, Erlang.Tests.BeamValidatedCallValueChecks.Run);
Test(Erlang.Tests.BeamIfFailureLocationChecks.TestName, Erlang.Tests.BeamIfFailureLocationChecks.Run);
Test(Erlang.Tests.BeamRecordConstructionHeapChecks.TestName, Erlang.Tests.BeamRecordConstructionHeapChecks.Run);
Test(Erlang.Tests.BeamOwnedRecordUpdateChecks.TestName, Erlang.Tests.BeamOwnedRecordUpdateChecks.Run);
Test(Erlang.Tests.BeamTerminalCaseConstantChecks.TestName, Erlang.Tests.BeamTerminalCaseConstantChecks.Run);
Test(Erlang.Tests.BeamCheckedRecordCallFrameChecks.TestName, Erlang.Tests.BeamCheckedRecordCallFrameChecks.Run);
Test(Erlang.Tests.BeamJoinedRecordCallFrameChecks.TestName, Erlang.Tests.BeamJoinedRecordCallFrameChecks.Run);
Test(Erlang.Tests.BeamCheckedListGuardFrameChecks.TestName, Erlang.Tests.BeamCheckedListGuardFrameChecks.Run);
Test(Erlang.Tests.BeamClosedFactoryFrameChecks.TestName, Erlang.Tests.BeamClosedFactoryFrameChecks.Run);
Test(Erlang.Tests.BeamFiniteAtomCallDispatchChecks.TestName, Erlang.Tests.BeamFiniteAtomCallDispatchChecks.Run);
Test(Erlang.Tests.BeamSingletonListCallResultChecks.TestName, Erlang.Tests.BeamSingletonListCallResultChecks.Run);
Test(Erlang.Tests.BeamSizeCheckedChoiceChecks.TestName, Erlang.Tests.BeamSizeCheckedChoiceChecks.Run);
Test(Erlang.Tests.BeamSharedNamedClauseChecks.TestName, Erlang.Tests.BeamSharedNamedClauseChecks.Run);
Test(Erlang.Tests.BeamGuardedBinaryMeasurementChecks.TestName, Erlang.Tests.BeamGuardedBinaryMeasurementChecks.Run);
Test(Erlang.Tests.BeamClosedAtomListTailChecks.TestName, Erlang.Tests.BeamClosedAtomListTailChecks.Run);
Test(Erlang.Tests.BeamEntryCatchOperandChecks.TestName, Erlang.Tests.BeamEntryCatchOperandChecks.Run);
Test(Erlang.Tests.BeamRecordFieldCallOperandChecks.TestName, Erlang.Tests.BeamRecordFieldCallOperandChecks.Run);
Test(Erlang.Tests.BeamTerminalRecordFieldChecks.TestName, Erlang.Tests.BeamTerminalRecordFieldChecks.Run);
Test(Erlang.Tests.BeamCheckedTupleGuardProjectionChecks.TestName, Erlang.Tests.BeamCheckedTupleGuardProjectionChecks.Run);
Test(Erlang.Tests.BeamSharedCheckedEntryRecordChecks.TestName, Erlang.Tests.BeamSharedCheckedEntryRecordChecks.Run);
Test(Erlang.Tests.BeamNestedSavedRecordChecks.TestName, Erlang.Tests.BeamNestedSavedRecordChecks.Run);
Test(Erlang.Tests.BeamSharedCheckedRecordFrameOrderChecks.TestName, Erlang.Tests.BeamSharedCheckedRecordFrameOrderChecks.Run);
Test(Erlang.Tests.BeamTerminalTupleProjectionChecks.TestName, Erlang.Tests.BeamTerminalTupleProjectionChecks.Run);
Test(Erlang.Tests.BeamGuardedCallTupleProjectionChecks.TestName, Erlang.Tests.BeamGuardedCallTupleProjectionChecks.Run);
Test(Erlang.Tests.BeamPrivateTupleCallResultChecks.TestName, Erlang.Tests.BeamPrivateTupleCallResultChecks.Run);
Test(Erlang.Tests.BeamTerminalSingletonListCaseChecks.TestName, Erlang.Tests.BeamTerminalSingletonListCaseChecks.Run);
Test(Erlang.Tests.BeamCheckedEntryProjectionChecks.TestName, Erlang.Tests.BeamCheckedEntryProjectionChecks.Run);
Test(Erlang.Tests.BeamInclusiveSizeBoundsChecks.TestName, Erlang.Tests.BeamInclusiveSizeBoundsChecks.Run);
Test(Erlang.Tests.BeamTwoAtomDispatchChecks.TestName, Erlang.Tests.BeamTwoAtomDispatchChecks.Run);
Test(Erlang.Tests.BeamOwnedCallResultTrimChecks.TestName, Erlang.Tests.BeamOwnedCallResultTrimChecks.Run);
Test(Erlang.Tests.BeamCheckedListDecoderChecks.TestName, Erlang.Tests.BeamCheckedListDecoderChecks.Run);
Test(Erlang.Tests.BeamMatchedTupleArgumentEffectChecks.TestName, Erlang.Tests.BeamMatchedTupleArgumentEffectChecks.Run);
Test(Erlang.Tests.BeamBinaryArgumentFrameChecks.TestName, Erlang.Tests.BeamBinaryArgumentFrameChecks.Run);
Test(Erlang.Tests.BeamLocalTailLocationChecks.TestName, Erlang.Tests.BeamLocalTailLocationChecks.Run);
Test(Erlang.Tests.BeamTerminalClosureCaptureChecks.TestName, Erlang.Tests.BeamTerminalClosureCaptureChecks.Run);
Test(Erlang.Tests.BeamCallArithmeticCorridorChecks.TestName, Erlang.Tests.BeamCallArithmeticCorridorChecks.Run);
Test(Erlang.Tests.BeamConditionalBifResultChecks.TestName, Erlang.Tests.BeamConditionalBifResultChecks.Run);
Test(Erlang.Tests.BeamPublicKeyIncludeProfileChecks.TestName, Erlang.Tests.BeamPublicKeyIncludeProfileChecks.Run);
Test(Erlang.Tests.BeamTypeOperatorAnnotationChecks.TestName, Erlang.Tests.BeamTypeOperatorAnnotationChecks.Run);
Test(Erlang.Tests.BeamTextAssemblyChecks.TestName, Erlang.Tests.BeamTextAssemblyChecks.Run);
Test(Erlang.Tests.BeamRecordResultComprehensionChecks.TestName, Erlang.Tests.BeamRecordResultComprehensionChecks.Run);
Test(Erlang.Tests.BeamOwnedLeafBranchChecks.TestName, Erlang.Tests.BeamOwnedLeafBranchChecks.Run);
Test(Erlang.Tests.BeamCommonTestIncludeProfileChecks.TestName, Erlang.Tests.BeamCommonTestIncludeProfileChecks.Run);
Test(
    Erlang.Tests.BeamConstructorColumnComprehensionChecks.TestName,
    Erlang.Tests.BeamConstructorColumnComprehensionChecks.Run
);
Test(Erlang.Tests.BeamListPatternGeneratorHelperChecks.TestName, Erlang.Tests.BeamListPatternGeneratorHelperChecks.Run);
Test(Erlang.Tests.BeamDocsSharedSignatureChecks.TestName, Erlang.Tests.BeamDocsSharedSignatureChecks.Run);
Test(Erlang.Tests.BeamEmptyTailDispatchFrameChecks.TestName, Erlang.Tests.BeamEmptyTailDispatchFrameChecks.Run);
Test(Erlang.Tests.BeamDocsEquivalenceFormattingChecks.TestName, Erlang.Tests.BeamDocsEquivalenceFormattingChecks.Run);
Test(Erlang.Tests.BeamAtomColumnComprehensionChecks.TestName, Erlang.Tests.BeamAtomColumnComprehensionChecks.Run);
Test(
    Erlang.Tests.BeamSeparatedTupleOwnerDefinitionsChecks.TestName,
    Erlang.Tests.BeamSeparatedTupleOwnerDefinitionsChecks.Run
);
Test(Erlang.Tests.BeamRecordCallArgumentChecks.TestName, Erlang.Tests.BeamRecordCallArgumentChecks.Run);
Test(Erlang.Tests.BeamRecordListSiblingHelperChecks.TestName, Erlang.Tests.BeamRecordListSiblingHelperChecks.Run);
Test(Erlang.Tests.BeamTupleChoiceListSiblingHelperChecks.TestName, Erlang.Tests.BeamTupleChoiceListSiblingHelperChecks.Run);
Test(Erlang.Tests.BeamInterCallFrameSlotChecks.TestName, Erlang.Tests.BeamInterCallFrameSlotChecks.Run);
Test(Erlang.Tests.BeamDiameterAccessorDocsChecks.TestName, Erlang.Tests.BeamDiameterAccessorDocsChecks.Run);
Test(Erlang.Tests.BeamDocsRecordTypeChecks.TestName, Erlang.Tests.BeamDocsRecordTypeChecks.Run);
Test(Erlang.Tests.BeamOwnedEntryFrameChecks.TestName, Erlang.Tests.BeamOwnedEntryFrameChecks.Run);
Test(Erlang.Tests.BeamWxReleaseIncludeChecks.TestName, Erlang.Tests.BeamWxReleaseIncludeChecks.Run);
Test(Erlang.Tests.BeamExhaustiveLocalCaseChecks.TestName, Erlang.Tests.BeamExhaustiveLocalCaseChecks.Run);
Test(Erlang.Tests.BeamDominatingRecordGuardChecks.TestName, Erlang.Tests.BeamDominatingRecordGuardChecks.Run);
Test(Erlang.Tests.BeamCheckedRecordConstructionChecks.TestName, Erlang.Tests.BeamCheckedRecordConstructionChecks.Run);
Test(Erlang.Tests.BeamAtomicProjectionFrameChecks.TestName, Erlang.Tests.BeamAtomicProjectionFrameChecks.Run);
Test(Erlang.Tests.BeamPartialTrimListTailChecks.TestName, Erlang.Tests.BeamPartialTrimListTailChecks.Run);
Test(Erlang.Tests.BeamPartialTrimCallExchangeChecks.TestName, Erlang.Tests.BeamPartialTrimCallExchangeChecks.Run);
Test(Erlang.Tests.BeamListTailAnnotationChecks.TestName, Erlang.Tests.BeamListTailAnnotationChecks.Run);
Test(Erlang.Tests.BeamOverwrittenTupleProjectionChecks.TestName, Erlang.Tests.BeamOverwrittenTupleProjectionChecks.Run);
Test(Erlang.Tests.BeamCheckedEntryListHeadChecks.TestName, Erlang.Tests.BeamCheckedEntryListHeadChecks.Run);
Test(Erlang.Tests.BeamTerminalMixedCaseChecks.TestName, Erlang.Tests.BeamTerminalMixedCaseChecks.Run);
Test(Erlang.Tests.BeamCheckedCallArgumentFieldsChecks.TestName, Erlang.Tests.BeamCheckedCallArgumentFieldsChecks.Run);
Test(Erlang.Tests.BeamFunctionClauseEntryFrameChecks.TestName, Erlang.Tests.BeamFunctionClauseEntryFrameChecks.Run);
Test(Erlang.Tests.BeamGeneratedListResultChecks.TestName, Erlang.Tests.BeamGeneratedListResultChecks.Run);
Test(Erlang.Tests.BeamCallResultExchangeChecks.TestName, Erlang.Tests.BeamCallResultExchangeChecks.Run);
Test(
    Erlang.Tests.BeamConstructedListGeneratorHelperChecks.TestName,
    Erlang.Tests.BeamConstructedListGeneratorHelperChecks.Run
);
Test(Erlang.Tests.BeamBootstrapLibraryIncludeChecks.TestName, Erlang.Tests.BeamBootstrapLibraryIncludeChecks.Run);
Test(Erlang.Tests.BeamStrictListSiblingHelperChecks.TestName, Erlang.Tests.BeamStrictListSiblingHelperChecks.Run);
Test(Erlang.Tests.BeamRelaxedTupleAliasHelperChecks.TestName, Erlang.Tests.BeamRelaxedTupleAliasHelperChecks.Run);
Test(Erlang.Tests.BeamCheckedAttemptCarrierChecks.TestName, Erlang.Tests.BeamCheckedAttemptCarrierChecks.Run);
Test(Erlang.Tests.BeamSharedListHeadArityChecks.TestName, Erlang.Tests.BeamSharedListHeadArityChecks.Run);
Test(Erlang.Tests.BeamPositionedBinaryTailChecks.TestName, Erlang.Tests.BeamPositionedBinaryTailChecks.Run);
Test(Erlang.Tests.BeamPositionedStrictMatchChecks.TestName, Erlang.Tests.BeamPositionedStrictMatchChecks.Run);
Test(Erlang.Tests.BeamPositionedBinaryCasePlanChecks.TestName, Erlang.Tests.BeamPositionedBinaryCasePlanChecks.Run);
Test(Erlang.Tests.BeamCaseFailureLocationChecks.TestName, Erlang.Tests.BeamCaseFailureLocationChecks.Run);
Test(Erlang.Tests.BeamLiteralIdentityDispatchChecks.TestName, Erlang.Tests.BeamLiteralIdentityDispatchChecks.Run);
Test(Erlang.Tests.BeamReleaseLeafInliningChecks.TestName, Erlang.Tests.BeamReleaseLeafInliningChecks.Run);
Test(Erlang.Tests.BeamReleaseZipInliningChecks.TestName, Erlang.Tests.BeamReleaseZipInliningChecks.Run);
Test(Erlang.Tests.BeamCompiledPassChecks.TestName, Erlang.Tests.BeamCompiledPassChecks.Run);
Test(Erlang.Tests.BeamCompiledProofChecks.TestName, Erlang.Tests.BeamCompiledProofChecks.Run);
Test(Erlang.Tests.BeamPassDiscoveryChecks.TestName, Erlang.Tests.BeamPassDiscoveryChecks.Run);
Test(Erlang.Tests.BeamPassTransformChecks.TestName, Erlang.Tests.BeamPassTransformChecks.Run);
Test(Erlang.Tests.BeamTransformLocationChecks.TestName, Erlang.Tests.BeamTransformLocationChecks.Run);
Test(Erlang.Tests.BeamManagedTransformChecks.TestName, Erlang.Tests.BeamManagedTransformChecks.Run);
Test(Erlang.Tests.BeamRelocatedDocumentationChecks.TestName, Erlang.Tests.BeamRelocatedDocumentationChecks.Run);
Test(Erlang.Tests.BeamCompilerInputChecks.TestName, Erlang.Tests.BeamCompilerInputChecks.Run);
Test(Erlang.Tests.BeamUnmappedIncludeChecks.TestName, Erlang.Tests.BeamUnmappedIncludeChecks.Run);
Test(Erlang.Tests.BeamOtpImageChecks.TestName, Erlang.Tests.BeamOtpImageChecks.Run);
Test(Erlang.Tests.BeamEppLintChecks.TestName, Erlang.Tests.BeamEppLintChecks.Run);
Test(Erlang.Tests.BeamNestedIncludeResolutionChecks.TestName, Erlang.Tests.BeamNestedIncludeResolutionChecks.Run);
Test(Erlang.Tests.BeamReleaseInputChecks.TestName, Erlang.Tests.BeamReleaseInputChecks.Run);
Test(Erlang.Tests.BeamEppSourceFileChecks.TestName, Erlang.Tests.BeamEppSourceFileChecks.Run);
Test(Erlang.Tests.BeamEvaluationPassChecks.TestName, Erlang.Tests.BeamEvaluationPassChecks.Run);
Test(Erlang.Tests.BeamCompiledFoldingChecks.TestName, Erlang.Tests.BeamCompiledFoldingChecks.Run);
Test(Erlang.Tests.BeamRetainedConstructorAliasChecks.TestName, Erlang.Tests.BeamRetainedConstructorAliasChecks.Run);
Test(Erlang.Tests.BeamCheckedTupleHeapChecks.TestName, Erlang.Tests.BeamCheckedTupleHeapChecks.Run);
Test(Erlang.Tests.BeamFlatTupleListHelperChecks.TestName, Erlang.Tests.BeamFlatTupleListHelperChecks.Run);
Test(Erlang.Tests.BeamDirectTupleStoreChecks.TestName, Erlang.Tests.BeamDirectTupleStoreChecks.Run);
Test(Erlang.Tests.BeamRetainedTupleConstructionChecks.TestName, Erlang.Tests.BeamRetainedTupleConstructionChecks.Run);
Test(Erlang.Tests.BeamCheckedTupleJoinFieldChecks.TestName, Erlang.Tests.BeamCheckedTupleJoinFieldChecks.Run);
Test(Erlang.Tests.BeamArityTagFrameChecks.TestName, Erlang.Tests.BeamArityTagFrameChecks.Run);
Test(Erlang.Tests.BeamClosedSelectReturnChecks.TestName, Erlang.Tests.BeamClosedSelectReturnChecks.Run);
Test(Erlang.Tests.BeamEntryListKindOrderChecks.TestName, Erlang.Tests.BeamEntryListKindOrderChecks.Run);
Test(Erlang.Tests.BeamCheckedTagZeroFrameFallbackChecks.TestName, Erlang.Tests.BeamCheckedTagZeroFrameFallbackChecks.Run);
Test(Erlang.Tests.BeamTerminalListMatchFrameChecks.TestName, Erlang.Tests.BeamTerminalListMatchFrameChecks.Run);
Test(
    Erlang.Tests.BeamAdjacentNumericResultChecks.LocalIntegerTestName,
    Erlang.Tests.BeamAdjacentNumericResultChecks.RunLocalIntegerResult
);
Test(Erlang.Tests.BeamSingleLiveBranchTrimChecks.TestName, Erlang.Tests.BeamSingleLiveBranchTrimChecks.Run);
Test(Erlang.Tests.BeamSizeResultRangeChecks.TestName, Erlang.Tests.BeamSizeResultRangeChecks.Run);
Test(Erlang.Tests.BeamFiniteIntegerBoundsChecks.TestName, Erlang.Tests.BeamFiniteIntegerBoundsChecks.Run);
Test(Erlang.Tests.BeamTypeFirstUseChecks.TestName, Erlang.Tests.BeamTypeFirstUseChecks.Run);
Test(Erlang.Tests.BeamInteriorPreCallSlotChecks.TestName, Erlang.Tests.BeamInteriorPreCallSlotChecks.Run);
Test(Erlang.Tests.BeamDeadStackProjectionChecks.TestName, Erlang.Tests.BeamDeadStackProjectionChecks.Run);
Test(Erlang.Tests.BeamTerminalLocalTryTailChecks.TestName, Erlang.Tests.BeamTerminalLocalTryTailChecks.Run);
Test(Erlang.Tests.BeamTaggedTupleListHelperChecks.TestName, Erlang.Tests.BeamTaggedTupleListHelperChecks.Run);
Test(Erlang.Tests.BeamKeyFindTupleTypeChecks.TestName, Erlang.Tests.BeamKeyFindTupleTypeChecks.Run);
Test(Erlang.Tests.BeamTupleFieldListHelperChecks.TestName, Erlang.Tests.BeamTupleFieldListHelperChecks.Run);
Test(Erlang.Tests.BeamStrictListGeneratorHelperChecks.TestName, Erlang.Tests.BeamStrictListGeneratorHelperChecks.Run);
Test(Erlang.Tests.BeamReturnedSiblingConstructionChecks.TestName, Erlang.Tests.BeamReturnedSiblingConstructionChecks.Compare);
Test(Erlang.Tests.BeamPostCallProjectionSlotChecks.TestName, Erlang.Tests.BeamPostCallProjectionSlotChecks.Run);
Test(Erlang.Tests.BeamProjectedCallArgumentSwapChecks.TestName, Erlang.Tests.BeamProjectedCallArgumentSwapChecks.Run);
Test(Erlang.Tests.BeamGuardedCallPayloadCarrierChecks.TestName, Erlang.Tests.BeamGuardedCallPayloadCarrierChecks.Run);
Test(Erlang.Tests.BeamCheckedRecordUpdatePairChecks.TestName, Erlang.Tests.BeamCheckedRecordUpdatePairChecks.Run);
Test(Erlang.Tests.BeamCheckedRecordPairFrameChecks.TestName, Erlang.Tests.BeamCheckedRecordPairFrameChecks.Run);
Test(Erlang.Tests.BeamNestedRecordUpdateRelayChecks.TestName, Erlang.Tests.BeamNestedRecordUpdateRelayChecks.Run);
Test(Erlang.Tests.BeamConditionalListHelperChecks.TestName, Erlang.Tests.BeamConditionalListHelperChecks.Run);
Test(Erlang.Tests.BeamBinaryExtractRangeChecks.TestName, Erlang.Tests.BeamBinaryExtractRangeChecks.Compare);
Test(Erlang.Tests.BeamBinaryTupleBindingChecks.TestName, Erlang.Tests.BeamBinaryTupleBindingChecks.Compare);
Test(Erlang.Tests.BeamExternalLeafTailChecks.TestName, Erlang.Tests.BeamExternalLeafTailChecks.Run);
Test(Erlang.Tests.BeamGuardedBifLeafFrameChecks.TestName, Erlang.Tests.BeamGuardedBifLeafFrameChecks.Run);
Test(Erlang.Tests.BeamProjectedLeafComparisonChecks.TestName, Erlang.Tests.BeamProjectedLeafComparisonChecks.Run);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.IntegerLiteralBoundsTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareIntegerLiteralBounds
);
Test(Erlang.Tests.BeamUnsharedFrameTrimChecks.TestName, Erlang.Tests.BeamUnsharedFrameTrimChecks.Run);
Test(Erlang.Tests.BeamBooleanSelectionChecks.TestName, Erlang.Tests.BeamBooleanSelectionChecks.Run);
Test(Erlang.Tests.BeamOutgoingArgumentChecks.TestName, Erlang.Tests.BeamOutgoingArgumentChecks.Run);
Test(Erlang.Tests.BeamBranchedFrameOwnershipChecks.TestName, Erlang.Tests.BeamBranchedFrameOwnershipChecks.Run);
Test(Erlang.Tests.BeamLocalConstantArgumentChecks.TestName, Erlang.Tests.BeamLocalConstantArgumentChecks.Run);
Test(Erlang.Tests.BeamLocalConstantArgumentChecks.RelayTestName, Erlang.Tests.BeamLocalConstantArgumentChecks.RunRelay);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.IntegerConversionResultTypeTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareIntegerConversionResultType
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.PairLengthBoundsTest,
    Erlang.Tests.BeamModuleEmissionChecks.ComparePairLengthBounds
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.IndependentAtomTailTestName,
    Erlang.Tests.BeamModuleEmissionChecks.CompareAtomTailBodyOrderWithDynamicFallback
);
Test(Erlang.Tests.BeamReconstructedTupleChecks.TestName, Erlang.Tests.BeamReconstructedTupleChecks.Run);
Test(
    Erlang.Tests.BeamLocalConstructorSingletonChecks.TestName,
    Erlang.Tests.BeamLocalConstructorSingletonChecks.Compare
);
Test(
    Erlang.Tests.BeamSiblingConstructorChecks.TestName,
    Erlang.Tests.BeamSiblingConstructorChecks.Compare
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.SizeResultTypeTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareSizeResultType
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.NonnegativeCallResultTypeTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareNonnegativeCallResultType
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.ProperListTailTypeTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareProperListTailType
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.ProperListSelectorTypeTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareProperListSelectorType
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.SelectArithmeticFrameTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareSelectArithmeticFrame
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.IntegerGuardTypeTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareIntegerGuardType
);
Test(
    Erlang.Tests.BeamLeafFrameDiagnostics.SelectFallbackTailTest,
    Erlang.Tests.BeamModuleEmissionChecks.CompareSelectFallbackTailFrame
);
Test(Erlang.Tests.BeamLengthNumericEntryChecks.TestName, Erlang.Tests.BeamLengthNumericEntryChecks.Run);
Test(Erlang.Tests.BeamNestedRecordColdCasesChecks.TestName, Erlang.Tests.BeamNestedRecordColdCasesChecks.Run);
Test(Erlang.Tests.BeamListConvertedMeasuredTailChecks.TestName, Erlang.Tests.BeamListConvertedMeasuredTailChecks.Run);
Test(Erlang.Tests.BeamOwnedRecordFrameSlotsChecks.TestName, Erlang.Tests.BeamOwnedRecordFrameSlotsChecks.Run);
Test(Erlang.Tests.BeamDeadRecordCallSlotsChecks.TestName, Erlang.Tests.BeamDeadRecordCallSlotsChecks.Run);
Test(Erlang.Tests.BeamDiscardedRecordListChecks.TestName, Erlang.Tests.BeamDiscardedRecordListChecks.Run);
Test(Erlang.Tests.BeamDiscardedLexicalListChecks.TestName, Erlang.Tests.BeamDiscardedLexicalListChecks.Run);
Test(Erlang.Tests.BeamSingletonListEntryFrameChecks.TestName, Erlang.Tests.BeamSingletonListEntryFrameChecks.Run);
Test(
    Erlang.Tests.BeamSeparatedClauseListDefinitionsChecks.TestName,
    Erlang.Tests.BeamSeparatedClauseListDefinitionsChecks.Run
);
Test(Erlang.Tests.BeamComplementedInequalityBranchChecks.TestName, Erlang.Tests.BeamComplementedInequalityBranchChecks.Run);
Test(Erlang.Tests.BeamDecodedIntegerPrefixChecks.TestName, Erlang.Tests.BeamDecodedIntegerPrefixChecks.Run);
Test(Erlang.Tests.BeamSharedTupleArithmeticCallChecks.TestName, Erlang.Tests.BeamSharedTupleArithmeticCallChecks.Run);
Test(Erlang.Tests.BeamCallArithmeticFanoutChecks.TestName, Erlang.Tests.BeamCallArithmeticFanoutChecks.Run);
Test(Erlang.Tests.BeamComputedTupleListConstructionChecks.TestName, Erlang.Tests.BeamComputedTupleListConstructionChecks.Run);
Test(Erlang.Tests.BeamSingletonHeadCallResultChecks.TestName, Erlang.Tests.BeamSingletonHeadCallResultChecks.Run);
Test(Erlang.Tests.BeamRetainedCompoundCallChecks.TestName, Erlang.Tests.BeamRetainedCompoundCallChecks.Run);
Test(Erlang.Tests.BeamGuardedMaskAccumulatorEntryChecks.TestName, Erlang.Tests.BeamGuardedMaskAccumulatorEntryChecks.Run);
Test(Erlang.Tests.BeamPositionedBinaryAccumulatorChecks.TestName, Erlang.Tests.BeamPositionedBinaryAccumulatorChecks.Run);
Test(Erlang.Tests.BeamCountedMaskAccumulatorChecks.TestName, Erlang.Tests.BeamCountedMaskAccumulatorChecks.Run);
Test(Erlang.Tests.BeamReceiveSendStateTailChecks.TestName, Erlang.Tests.BeamReceiveSendStateTailChecks.Run);
Test(Erlang.Tests.BeamOwnedRecordChoiceChecks.TestName, Erlang.Tests.BeamOwnedRecordChoiceChecks.Run);
Test(Erlang.Tests.BeamCountedTermFoldChecks.TestName, Erlang.Tests.BeamCountedTermFoldChecks.Run);
Test(Erlang.Tests.BeamImmutableClosureOperandChecks.TestName, Erlang.Tests.BeamImmutableClosureOperandChecks.Run);
Test(Erlang.Tests.BeamDirectAnonymousFunChecks.TestName, Erlang.Tests.BeamDirectAnonymousFunChecks.Run);
Test(Erlang.Tests.BeamOptionalTableDecoderChecks.TestName, Erlang.Tests.BeamOptionalTableDecoderChecks.Run);
Test(Erlang.Tests.BeamOptionalTableEncoderChecks.TestName, Erlang.Tests.BeamOptionalTableEncoderChecks.Run);
Test(Erlang.Tests.BeamGuardedClosureDefinitionOrderChecks.TestName, Erlang.Tests.BeamGuardedClosureDefinitionOrderChecks.Run);
Test(Erlang.Tests.BeamMapComprehensionCoreOrdinalChecks.TestName, Erlang.Tests.BeamMapComprehensionCoreOrdinalChecks.Run);
Test(Erlang.Tests.BeamWritableBinaryListHelperChecks.TestName, Erlang.Tests.BeamWritableBinaryListHelperChecks.Run);
Test(Erlang.Tests.BeamZippedListHelperChecks.TestName, Erlang.Tests.BeamZippedListHelperChecks.Run);
Test(Erlang.Tests.BeamWritableBinaryTupleListHelperChecks.TestName, Erlang.Tests.BeamWritableBinaryTupleListHelperChecks.Run);
Test(Erlang.Tests.BeamWritableMappedBinaryListChecks.TestName, Erlang.Tests.BeamWritableMappedBinaryListChecks.Run);
Test(
    Erlang.Tests.BeamClosedClosureFailureReservationChecks.TestName,
    Erlang.Tests.BeamClosedClosureFailureReservationChecks.Run
);
Test(Erlang.Tests.BeamGuardedConstructorHelperOrderChecks.TestName, Erlang.Tests.BeamGuardedConstructorHelperOrderChecks.Run);
Test(Erlang.Tests.BeamGuardedCatchTupleChecks.TestName, Erlang.Tests.BeamGuardedCatchTupleChecks.Run);
Test(Erlang.Tests.BeamLiteralConsContinuationsChecks.TestName, Erlang.Tests.BeamLiteralConsContinuationsChecks.Run);
Test(Erlang.Tests.BeamCheckedTwoConsPatternsChecks.TestName, Erlang.Tests.BeamCheckedTwoConsPatternsChecks.Run);
Test(Erlang.Tests.BeamSharedNilCallConstructionChecks.TestName, Erlang.Tests.BeamSharedNilCallConstructionChecks.Run);
Test(Erlang.Tests.BeamSharedConsHeadDispatchChecks.TestName, Erlang.Tests.BeamSharedConsHeadDispatchChecks.Run);
Test(Erlang.Tests.BeamOwnedSupervisorTailsChecks.TestName, Erlang.Tests.BeamOwnedSupervisorTailsChecks.Run);
Test(Erlang.Tests.BeamGroupedLiteralTupleClosureChecks.TestName, Erlang.Tests.BeamGroupedLiteralTupleClosureChecks.Run);
Test(Erlang.Tests.BeamTaggedStateEntryChecks.TestName, Erlang.Tests.BeamTaggedStateEntryChecks.Run);
Test(Erlang.Tests.BeamClosedSingleTupleClosureChecks.TestName, Erlang.Tests.BeamClosedSingleTupleClosureChecks.Run);
Test(Erlang.Tests.BeamRetainedCallConstructionChecks.TestName, Erlang.Tests.BeamRetainedCallConstructionChecks.Run);
Test(Erlang.Tests.BeamSupervisorCallListChecks.TestName, Erlang.Tests.BeamSupervisorCallListChecks.Run);
Test(Erlang.Tests.BeamListOrTaggedResultChecks.TestName, Erlang.Tests.BeamListOrTaggedResultChecks.Run);
Test(Erlang.Tests.BeamNilEqualityCanonicalizationChecks.TestName, Erlang.Tests.BeamNilEqualityCanonicalizationChecks.Run);
Test(Erlang.Tests.BeamPairedRecordGeometryChecks.TestName, Erlang.Tests.BeamPairedRecordGeometryChecks.Run);
Test(Erlang.Tests.BeamNestedTerminalClosureChecks.TestName, Erlang.Tests.BeamNestedTerminalClosureChecks.Run);
Test(Erlang.Tests.BeamRematerializedLookupEffectChecks.TestName, Erlang.Tests.BeamRematerializedLookupEffectChecks.Run);
Test(Erlang.Tests.BeamNonnumericComparisonChecks.TestName, Erlang.Tests.BeamNonnumericComparisonChecks.Run);
Test(Erlang.Tests.BeamTaggedListPayloadRecursionChecks.TestName, Erlang.Tests.BeamTaggedListPayloadRecursionChecks.Run);
Test(Erlang.Tests.BeamRetainedLookupChainChecks.TestName, Erlang.Tests.BeamRetainedLookupChainChecks.Run);
Test(Erlang.Tests.BeamProjectedTaggedLiteralTailChecks.TestName, Erlang.Tests.BeamProjectedTaggedLiteralTailChecks.Run);
Test(Erlang.Tests.BeamProjectedConsLifetimeChecks.TestName, Erlang.Tests.BeamProjectedConsLifetimeChecks.Run);
Test(Erlang.Tests.BeamMixedAtomTailTargetChecks.TestName, Erlang.Tests.BeamMixedAtomTailTargetChecks.Run);
Test(Erlang.Tests.BeamIgnoredTryCallExactCatchChecks.TestName, Erlang.Tests.BeamIgnoredTryCallExactCatchChecks.Run);
Test(Erlang.Tests.BeamClosedAtomConsDispatchChecks.TestName, Erlang.Tests.BeamClosedAtomConsDispatchChecks.Run);
Test(Erlang.Tests.BeamClosedListCallbackChecks.TestName, Erlang.Tests.BeamClosedListCallbackChecks.Run);
Test(Erlang.Tests.BeamOwnedTaggedChildCallChecks.TestName, Erlang.Tests.BeamOwnedTaggedChildCallChecks.Run);
Test(Erlang.Tests.BeamChildEntryTimedMonitorChecks.TestName, Erlang.Tests.BeamChildEntryTimedMonitorChecks.Run);
Test(Erlang.Tests.BeamDefaultOnlySequenceEncoderChecks.TestName, Erlang.Tests.BeamDefaultOnlySequenceEncoderChecks.Run);
Test(Erlang.Tests.BeamClosedListMembershipChecks.TestName, Erlang.Tests.BeamClosedListMembershipChecks.Run);
Test(Erlang.Tests.BeamDefaultOnlySequenceDecoderChecks.TestName, Erlang.Tests.BeamDefaultOnlySequenceDecoderChecks.Run);
Test(Erlang.Tests.BeamNestedTupleDispatchChecks.TestName, Erlang.Tests.BeamNestedTupleDispatchChecks.Run);
Test(Erlang.Tests.BeamEntryLiteralDispatchChecks.TestName, Erlang.Tests.BeamEntryLiteralDispatchChecks.Run);
Test(Erlang.Tests.BeamClosedNonnumericLiteralChecks.TestName, Erlang.Tests.BeamClosedNonnumericLiteralChecks.Run);
Test(
    Erlang.Tests.BeamGuardedTupleContinuationChecks.TestName,
    () =>
{
    Erlang.Tests.BeamGuardedTupleContinuationChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamPaddedBitStringTailChecks.TestName, Erlang.Tests.BeamPaddedBitStringTailChecks.Run);
Test(Erlang.Tests.BeamGuardedKeyfindPairTailChecks.TestName, Erlang.Tests.BeamGuardedKeyfindPairTailChecks.Run);
Test(Erlang.Tests.BeamUnpaddedBitStringContextChecks.TestName, Erlang.Tests.BeamUnpaddedBitStringContextChecks.Run);
Test(Erlang.Tests.BeamSingleTaggedChoiceFieldChecks.TestName, Erlang.Tests.BeamSingleTaggedChoiceFieldChecks.Run);
Test(Erlang.Tests.BeamRecordPayloadReportChecks.TestName, Erlang.Tests.BeamRecordPayloadReportChecks.Run);
Test(Erlang.Tests.BeamFloatCallArithmeticChecks.TestName, Erlang.Tests.BeamFloatCallArithmeticChecks.Run);
Test(Erlang.Tests.BeamWxMappedTextOverloadChecks.TestName, Erlang.Tests.BeamWxMappedTextOverloadChecks.Run);
Test(Erlang.Tests.BeamBoundListEffectsChecks.TestName, Erlang.Tests.BeamBoundListEffectsChecks.Run);
Test(Erlang.Tests.BeamRoundedFloatCaptureChecks.TestName, Erlang.Tests.BeamRoundedFloatCaptureChecks.Run);
Test(
    Erlang.Tests.BeamRequiredOptionalSequenceEncoderChecks.TestName,
    Erlang.Tests.BeamRequiredOptionalSequenceEncoderChecks.Run
);
Test(
    Erlang.Tests.BeamRequiredOptionalSequenceDecoderChecks.TestName,
    Erlang.Tests.BeamRequiredOptionalSequenceDecoderChecks.Run
);
Test(Erlang.Tests.BeamWxCallbackOptionChecks.TestName, Erlang.Tests.BeamWxCallbackOptionChecks.Run);
Test(Erlang.Tests.BeamWxCallbackFoldChecks.TestName, Erlang.Tests.BeamWxCallbackFoldChecks.Run);
Test(
    Erlang.Tests.BeamCaseOwnedPayloadChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCaseOwnedPayloadChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamNestedCaseFailureOrderChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedCaseFailureOrderChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamWxIntegerCommandPairChecks.TestName, Erlang.Tests.BeamWxIntegerCommandPairChecks.Run);
Test(Erlang.Tests.BeamClosedMapTailContinuationChecks.TestName, Erlang.Tests.BeamClosedMapTailContinuationChecks.Run);
Test(Erlang.Tests.BeamCountedListPairAccumulatorChecks.TestName, Erlang.Tests.BeamCountedListPairAccumulatorChecks.Run);
Test(Erlang.Tests.BeamRequiredTableSequenceDecoderChecks.TestName, Erlang.Tests.BeamRequiredTableSequenceDecoderChecks.Run);
Test(Erlang.Tests.BeamRequiredSequenceEncoderChecks.TestName, Erlang.Tests.BeamRequiredSequenceEncoderChecks.Run);
Test(Erlang.Tests.BeamWxInterleavedMappingChecks.TestName, Erlang.Tests.BeamWxInterleavedMappingChecks.Run);
Test(Erlang.Tests.BeamWxSparseOptionForwardChecks.TestName, Erlang.Tests.BeamWxSparseOptionForwardChecks.Run);
Test(Erlang.Tests.BeamLineFilenameChecks.TestName, Erlang.Tests.BeamLineFilenameChecks.Run);
Test(Erlang.Tests.BeamRecursiveListValueChecks.TestName, Erlang.Tests.BeamRecursiveListValueChecks.Run);
Test(Erlang.Tests.BeamNestedListGeneratorChecks.TestName, Erlang.Tests.BeamNestedListGeneratorChecks.Run);
Test(Erlang.Tests.BeamNestedAnonymousListHelperChecks.TestName, Erlang.Tests.BeamNestedAnonymousListHelperChecks.Run);
Test(Erlang.Tests.BeamStackTupleHeapChecks.TestName, Erlang.Tests.BeamStackTupleHeapChecks.Run);
Test(Erlang.Tests.BeamNeutralTailFrameChecks.TestName, Erlang.Tests.BeamNeutralTailFrameChecks.Run);
Test(Erlang.Tests.BeamProtectedProjectionChecks.TestName, Erlang.Tests.BeamProtectedProjectionChecks.Run);
Test(Erlang.Tests.BeamProtectedEntryAliasChecks.TestName, Erlang.Tests.BeamProtectedEntryAliasChecks.Run);
Test(Erlang.Tests.BeamProtectedShortReturnChecks.TestName, Erlang.Tests.BeamProtectedShortReturnChecks.Run);
Test(Erlang.Tests.BeamBinaryConstructionStringChecks.TestName, Erlang.Tests.BeamBinaryConstructionStringChecks.Run);
Test(Erlang.Tests.BeamDominatingBinaryOperandChecks.TestName, Erlang.Tests.BeamDominatingBinaryOperandChecks.Run);
Test(Erlang.Tests.BeamSingletonGeneratorHeadChecks.TestName, Erlang.Tests.BeamSingletonGeneratorHeadChecks.Run);
Test(Erlang.Tests.BeamTerminalLiteralMappingChecks.TestName, Erlang.Tests.BeamTerminalLiteralMappingChecks.Run);
Test(Erlang.Tests.BeamWideIntegerConstructionChecks.TestName, Erlang.Tests.BeamWideIntegerConstructionChecks.Run);
Test(Erlang.Tests.BeamFramelessHeadBifChecks.TestName, Erlang.Tests.BeamFramelessHeadBifChecks.Run);
Test(Erlang.Tests.BeamNestedSingletonCaptureChecks.TestName, Erlang.Tests.BeamNestedSingletonCaptureChecks.Run);
Test(Erlang.Tests.BeamClosedEntryChainChecks.TestName, Erlang.Tests.BeamClosedEntryChainChecks.Run);
Test(Erlang.Tests.BeamRepeatedLineLabelBoundChecks.TestName, Erlang.Tests.BeamRepeatedLineLabelBoundChecks.Run);
Test(Erlang.Tests.BeamLateCallKillOrderChecks.TestName, Erlang.Tests.BeamLateCallKillOrderChecks.Run);
Test(Erlang.Tests.BeamSharedCheckedCallSpillChecks.TestName, Erlang.Tests.BeamSharedCheckedCallSpillChecks.Run);
Test(Erlang.Tests.BeamEntryTupleFunctionCallChecks.TestName, Erlang.Tests.BeamEntryTupleFunctionCallChecks.Run);
Test(Erlang.Tests.BeamSharedStackCopyTailsChecks.TestName, Erlang.Tests.BeamSharedStackCopyTailsChecks.Run);
Test(Erlang.Tests.BeamExclusiveCheckedFallbackChecks.TestName, Erlang.Tests.BeamExclusiveCheckedFallbackChecks.Run);
Test(Erlang.Tests.BeamCheckedCopiedTupleSourcesChecks.TestName, Erlang.Tests.BeamCheckedCopiedTupleSourcesChecks.Run);
Test(Erlang.Tests.BeamEntryAtomIdentityCaseChecks.TestName, Erlang.Tests.BeamEntryAtomIdentityCaseChecks.Run);
Test(Erlang.Tests.BeamClosedIntegerListCaseChecks.TestName, Erlang.Tests.BeamClosedIntegerListCaseChecks.Run);
Test(Erlang.Tests.BeamSharedEntryRecordChecks.TestName, Erlang.Tests.BeamSharedEntryRecordChecks.Run);
Test(Erlang.Tests.BeamCheckedReturningCallFrameChecks.TestName, Erlang.Tests.BeamCheckedReturningCallFrameChecks.Run);
Test(Erlang.Tests.BeamPreCallFrameAliasChecks.CollectorTestName, Erlang.Tests.BeamPreCallFrameAliasChecks.RunCollectors);
Test(Erlang.Tests.BeamPostCallResultAliasChecks.TestName, Erlang.Tests.BeamPostCallResultAliasChecks.Run);
Test(Erlang.Tests.BeamSingleReturningCallFrameChecks.TestName, Erlang.Tests.BeamSingleReturningCallFrameChecks.Run);
Test(Erlang.Tests.BeamProvenTupleListFilterChecks.TestName, Erlang.Tests.BeamProvenTupleListFilterChecks.Run);
Test(Erlang.Tests.BeamPreCallFrameAliasChecks.TestName, Erlang.Tests.BeamPreCallFrameAliasChecks.Run);
Test(
    Erlang.Tests.BeamSavedTerminalTupleReturnChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSavedTerminalTupleReturnChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamClearedCallProjectionCopyChecks.TestName, Erlang.Tests.BeamClearedCallProjectionCopyChecks.Run);
Test(Erlang.Tests.BeamOwnedCaseResultChecks.TestName, Erlang.Tests.BeamOwnedCaseResultChecks.Run);
Test(Erlang.Tests.BeamCheckedEntryRootOrderChecks.TestName, Erlang.Tests.BeamCheckedEntryRootOrderChecks.Run);
Test(
    Erlang.Tests.BeamDeferredTupleReturnChecks.TestName,
    () =>
{
    Erlang.Tests.BeamDeferredTupleReturnChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamOrderedAppendPrerequisiteChecks.TestName, Erlang.Tests.BeamOrderedAppendPrerequisiteChecks.Run);
Test(Erlang.Tests.BeamNestedListSiblingGeneratorChecks.TestName, Erlang.Tests.BeamNestedListSiblingGeneratorChecks.Run);
Test(
    Erlang.Tests.BeamConsHeadLiteralDispatchChecks.TestName,
    () =>
{
    Erlang.Tests.BeamConsHeadLiteralDispatchChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamTerminalTupleFrameSlotChecks.TestName, Erlang.Tests.BeamTerminalTupleFrameSlotChecks.Run);
Test(
    Erlang.Tests.BeamTerminalEffectfulCaseCarrierChecks.TestName,
    () =>
{
    Erlang.Tests.BeamTerminalEffectfulCaseCarrierChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamStandaloneCaseFailureChecks.TestName,
    () =>
{
    Erlang.Tests.BeamStandaloneCaseFailureChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamProjectedConstructionTailChecks.TestName, Erlang.Tests.BeamProjectedConstructionTailChecks.Run);
Test(
    Erlang.Tests.BeamTwoAtomEntrySelectionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamTwoAtomEntrySelectionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamTupleOuterListGeneratorChecks.TestName, Erlang.Tests.BeamTupleOuterListGeneratorChecks.Run);
Test(
    Erlang.Tests.BeamListHeadRecordFrameChecks.TestName,
    () =>
{
    Erlang.Tests.BeamListHeadRecordFrameChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamAtomTupleCasePairChecks.TestName, Erlang.Tests.BeamAtomTupleCasePairChecks.Run);
Test(Erlang.Tests.BeamNonterminalCaseCarrierChecks.TestName, Erlang.Tests.BeamNonterminalCaseCarrierChecks.Run);
Test(Erlang.Tests.BeamEntryTupleCarrierChecks.TestName, Erlang.Tests.BeamEntryTupleCarrierChecks.Run);
Test(Erlang.Tests.BeamOrderedConsHeadAliasChecks.TestName, Erlang.Tests.BeamOrderedConsHeadAliasChecks.Run);
Test(
    Erlang.Tests.BeamStructuredConsEqualityComprehensionChecks.TestName,
    Erlang.Tests.BeamStructuredConsEqualityComprehensionChecks.Run
);
Test(Erlang.Tests.BeamOrdinaryAppendComprehensionChecks.TestName, Erlang.Tests.BeamOrdinaryAppendComprehensionChecks.Run);
Test(Erlang.Tests.BeamLeadingVariableComprehensionChecks.TestName, Erlang.Tests.BeamLeadingVariableComprehensionChecks.Run);
Test(Erlang.Tests.BeamDuplicateTrailingSlotChecks.TestName, Erlang.Tests.BeamDuplicateTrailingSlotChecks.Run);
Test(Erlang.Tests.BeamMixedConstructorCaseChecks.TestName, Erlang.Tests.BeamMixedConstructorCaseChecks.Run);
Test(Erlang.Tests.BeamOrderedConsCallChecks.TestName, Erlang.Tests.BeamOrderedConsCallChecks.Run);
Test(Erlang.Tests.BeamLiteralConsComprehensionChecks.TestName, Erlang.Tests.BeamLiteralConsComprehensionChecks.Run);
Test(Erlang.Tests.BeamOrderedBranchConsChecks.TestName, Erlang.Tests.BeamOrderedBranchConsChecks.Run);
Test(Erlang.Tests.BeamCheckedEntryTupleSlotChecks.TestName, Erlang.Tests.BeamCheckedEntryTupleSlotChecks.Run);
Test(Erlang.Tests.BeamTupleAtomEntryChecks.TestName, Erlang.Tests.BeamTupleAtomEntryChecks.Run);
Test(Erlang.Tests.BeamCoveredCaseArmChecks.TestName, Erlang.Tests.BeamCoveredCaseArmChecks.Run);
Test(Erlang.Tests.BeamClosedStringCaseChecks.TestName, Erlang.Tests.BeamClosedStringCaseChecks.Run);
Test(Erlang.Tests.BeamCheckedPairStringCaseChecks.TestName, Erlang.Tests.BeamCheckedPairStringCaseChecks.Run);
Test(Erlang.Tests.BeamConsHeadTupleGroupChecks.TestName, Erlang.Tests.BeamConsHeadTupleGroupChecks.Run);
Test(Erlang.Tests.BeamDynamicConstructionArgumentChecks.TestName, Erlang.Tests.BeamDynamicConstructionArgumentChecks.Run);
Test(Erlang.Tests.BeamInheritedResultCaseChecks.TestName, Erlang.Tests.BeamInheritedResultCaseChecks.Run);
Test(Erlang.Tests.BeamRetiredCallRootsChecks.TestName, Erlang.Tests.BeamRetiredCallRootsChecks.Run);
Test(Erlang.Tests.BeamOrderedListPayloadChecks.TestName, Erlang.Tests.BeamOrderedListPayloadChecks.Run);
Test(Erlang.Tests.BeamFrameValueLivenessChecks.TestName, Erlang.Tests.BeamFrameValueLivenessChecks.Run);
Test(Erlang.Tests.BeamTerminalCaseFrameChecks.TestName, Erlang.Tests.BeamTerminalCaseFrameChecks.Run);
Test(Erlang.Tests.BeamFixedListTerminalCaseChecks.TestName, Erlang.Tests.BeamFixedListTerminalCaseChecks.Run);
Test(Erlang.Tests.BeamTerminalFunctionValueChecks.TestName, Erlang.Tests.BeamTerminalFunctionValueChecks.Run);
Test(Erlang.Tests.BeamTerminalTupleCaseChecks.TestName, Erlang.Tests.BeamTerminalTupleCaseChecks.Run);
Test(Erlang.Tests.BeamEarlyNestedRecordFramesChecks.TestName, Erlang.Tests.BeamEarlyNestedRecordFramesChecks.Run);
Test(Erlang.Tests.BeamTerminalUpdatedRecordChecks.TestName, Erlang.Tests.BeamTerminalUpdatedRecordChecks.Run);
Test(Erlang.Tests.BeamFinalListRecordResultChecks.TestName, Erlang.Tests.BeamFinalListRecordResultChecks.Run);
Test(Erlang.Tests.BeamRetainedRecordMapResultChecks.TestName, Erlang.Tests.BeamRetainedRecordMapResultChecks.Run);
Test(Erlang.Tests.BeamTaggedStateCallResultChecks.TestName, Erlang.Tests.BeamTaggedStateCallResultChecks.Run);
Test(Erlang.Tests.BeamOwnedRetryResultChecks.TestName, Erlang.Tests.BeamOwnedRetryResultChecks.Run);
Test(Erlang.Tests.BeamCheckedRetryOptionalUpdateChecks.TestName, Erlang.Tests.BeamCheckedRetryOptionalUpdateChecks.Run);
Test(Erlang.Tests.BeamAtomCallEqualityChecks.TestName, Erlang.Tests.BeamAtomCallEqualityChecks.Run);
Test(Erlang.Tests.BeamClosedRetryStateAliasChecks.TestName, Erlang.Tests.BeamClosedRetryStateAliasChecks.Run);
Test(Erlang.Tests.BeamAdjacentCopyReturnChecks.TestName, Erlang.Tests.BeamAdjacentCopyReturnChecks.Run);
Test(Erlang.Tests.BeamOctetEntrySelectorChecks.TestName, Erlang.Tests.BeamOctetEntrySelectorChecks.Run);
Test(Erlang.Tests.BeamTupleResultAtomFactChecks.TestName, Erlang.Tests.BeamTupleResultAtomFactChecks.Run);
Test(Erlang.Tests.BeamCheckedNilStatePairResultChecks.TestName, Erlang.Tests.BeamCheckedNilStatePairResultChecks.Run);
Test(Erlang.Tests.BeamCheckedRecordBooleanEffectChecks.TestName, Erlang.Tests.BeamCheckedRecordBooleanEffectChecks.Run);
Test(Erlang.Tests.BeamClosureResultCheckedArgumentChecks.TestName, Erlang.Tests.BeamClosureResultCheckedArgumentChecks.Run);
Test(Erlang.Tests.BeamCheckedNilStateRetryChecks.TestName, Erlang.Tests.BeamCheckedNilStateRetryChecks.Run);
Test(Erlang.Tests.BeamGuardedMessageClosureTailChecks.TestName, Erlang.Tests.BeamGuardedMessageClosureTailChecks.Run);
Test(Erlang.Tests.BeamPartiallyOwnedTaggedStateChecks.TestName, Erlang.Tests.BeamPartiallyOwnedTaggedStateChecks.Run);
Test(Erlang.Tests.BeamJoinedLiteralCallArgumentsChecks.TestName, Erlang.Tests.BeamJoinedLiteralCallArgumentsChecks.Run);
Test(Erlang.Tests.BeamGuardedTaggedStateEntryChecks.TestName, Erlang.Tests.BeamGuardedTaggedStateEntryChecks.Run);
Test(Erlang.Tests.BeamTransientArgumentFrameChecks.TestName, Erlang.Tests.BeamTransientArgumentFrameChecks.Run);
Test(Erlang.Tests.BeamRepeatedArithmeticEffectFrameChecks.TestName, Erlang.Tests.BeamRepeatedArithmeticEffectFrameChecks.Run);
Test(Erlang.Tests.BeamGuardedDictionaryRecordTailChecks.TestName, Erlang.Tests.BeamGuardedDictionaryRecordTailChecks.Run);
Test(Erlang.Tests.BeamForwardSavedCallResultChecks.TestName, Erlang.Tests.BeamForwardSavedCallResultChecks.Run);
Test(Erlang.Tests.BeamSplitDictionaryRecordTailChecks.TestName, Erlang.Tests.BeamSplitDictionaryRecordTailChecks.Run);
Test(Erlang.Tests.BeamDictionaryListArgumentOrderChecks.TestName, Erlang.Tests.BeamDictionaryListArgumentOrderChecks.Run);
Test(
    Erlang.Tests.BeamSavedEqualityRetryProjectionChecks.TestName,
    Erlang.Tests.BeamSavedEqualityRetryProjectionChecks.Run
);
Test(Erlang.Tests.BeamAlternativeTupleArmFrameChecks.TestName, Erlang.Tests.BeamAlternativeTupleArmFrameChecks.Run);
Test(Erlang.Tests.BeamTerminalEffectCallTrimChecks.TestName, Erlang.Tests.BeamTerminalEffectCallTrimChecks.Run);
Test(Erlang.Tests.BeamImmediateReturnedClosureChecks.TestName, Erlang.Tests.BeamImmediateReturnedClosureChecks.Run);
Test(Erlang.Tests.BeamConsCoreOrdinalsChecks.TestName, Erlang.Tests.BeamConsCoreOrdinalsChecks.Run);
Test(
    Erlang.Tests.BeamOwnedCallProjectionSlotChecks.TestName,
    Erlang.Tests.BeamOwnedCallProjectionSlotChecks.Run
);
Test(Erlang.Tests.BeamNestedCaughtAtomSelectionChecks.TestName, Erlang.Tests.BeamNestedCaughtAtomSelectionChecks.Run);
Test(Erlang.Tests.BeamAdvancedOwnedPrefixTrimChecks.TestName, Erlang.Tests.BeamAdvancedOwnedPrefixTrimChecks.Run);
Test(Erlang.Tests.BeamSerialCaughtCallSelectionChecks.TestName, Erlang.Tests.BeamSerialCaughtCallSelectionChecks.Run);
Test(Erlang.Tests.BeamSharedTupleFamilyTailChecks.TestName, Erlang.Tests.BeamSharedTupleFamilyTailChecks.Run);
Test(
    Erlang.Tests.BeamAdjacentNumericResultChecks.RepeatedInputTestName,
    Erlang.Tests.BeamAdjacentNumericResultChecks.RunRepeatedInput
);
Test(
    Erlang.Tests.BeamListConversionResultChecks.InferredLocalTestName,
    Erlang.Tests.BeamListConversionResultChecks.RunInferredLocalResult
);
Test(Erlang.Tests.BeamCaughtTailArgumentsChecks.TestName, Erlang.Tests.BeamCaughtTailArgumentsChecks.Run);
Test(Erlang.Tests.BeamRetryStatusJoinChecks.TestName, Erlang.Tests.BeamRetryStatusJoinChecks.Run);
Test(
    Erlang.Tests.BeamTerminalConstructionScratchChecks.TestName,
    Erlang.Tests.BeamTerminalConstructionScratchChecks.Run
);
Test(
    Erlang.Tests.BeamTerminalCheckedTupleFieldChecks.TestName,
    Erlang.Tests.BeamTerminalCheckedTupleFieldChecks.Run
);
Test(Erlang.Tests.BeamRetiredConsClearChecks.TestName, Erlang.Tests.BeamRetiredConsClearChecks.Run);
Test(
    Erlang.Tests.BeamAdjacentNumericResultChecks.MathResultTestName,
    Erlang.Tests.BeamAdjacentNumericResultChecks.RunMathResult
);
Test(Erlang.Tests.BeamOwnedNilRetryChecks.TestName, Erlang.Tests.BeamOwnedNilRetryChecks.Run);
Test(Erlang.Tests.BeamRetainedNestedStatusChecks.TestName, Erlang.Tests.BeamRetainedNestedStatusChecks.Run);
Test(Erlang.Tests.BeamDeferredTaggedConsHeadChecks.TestName, Erlang.Tests.BeamDeferredTaggedConsHeadChecks.Run);
Test(
    Erlang.Tests.BeamCoveredCallFrameInitializationChecks.TestName,
    Erlang.Tests.BeamCoveredCallFrameInitializationChecks.Run
);
Test(Erlang.Tests.BeamSavedEffectfulStatusChecks.TestName, Erlang.Tests.BeamSavedEffectfulStatusChecks.Run);
Test(Erlang.Tests.BeamOwnedDeadTrimSlotsChecks.TestName, Erlang.Tests.BeamOwnedDeadTrimSlotsChecks.Run);
Test(Erlang.Tests.BeamTransientOutgoingSlotChecks.TestName, Erlang.Tests.BeamTransientOutgoingSlotChecks.Run);
Test(Erlang.Tests.BeamRetiredOutgoingProjectionChecks.TestName, Erlang.Tests.BeamRetiredOutgoingProjectionChecks.Run);
Test(Erlang.Tests.BeamGcBifCallArgumentChecks.TestName, Erlang.Tests.BeamGcBifCallArgumentChecks.Run);
Test(Erlang.Tests.BeamSharedShortcutFallbackChecks.TestName, Erlang.Tests.BeamSharedShortcutFallbackChecks.Run);
Test(Erlang.Tests.BeamInitializedCallArgumentChecks.TestName, Erlang.Tests.BeamInitializedCallArgumentChecks.Run);
Test(Erlang.Tests.BeamJoinedConsRootChecks.TestName, Erlang.Tests.BeamJoinedConsRootChecks.Run);
Test(
    Erlang.Tests.BeamOrderedListQualifierChecks.TestName,
    Erlang.Tests.BeamOrderedListQualifierChecks.Run
);
Test(Erlang.Tests.BeamRepeatedFallthroughFrameWriteChecks.TestName, Erlang.Tests.BeamRepeatedFallthroughFrameWriteChecks.Run);
Test(Erlang.Tests.BeamNamedCallCaptureOrderChecks.TestName, Erlang.Tests.BeamNamedCallCaptureOrderChecks.Run);
Test(Erlang.Tests.BeamEntryLiteralRematerializationChecks.TestName, Erlang.Tests.BeamEntryLiteralRematerializationChecks.Run);
Test(
    Erlang.Tests.BeamDynamicRemoteListGeneratorChecks.TestName,
    Erlang.Tests.BeamDynamicRemoteListGeneratorChecks.Run
);
Test(Erlang.Tests.BeamOpaqueSsaClosureIdentityChecks.TestName, Erlang.Tests.BeamOpaqueSsaClosureIdentityChecks.Run);
Test(Erlang.Tests.BeamTerminalPairListRootsChecks.TestName, Erlang.Tests.BeamTerminalPairListRootsChecks.Run);
Test(Erlang.Tests.BeamCheckedPairListArgumentsChecks.TestName, Erlang.Tests.BeamCheckedPairListArgumentsChecks.Run);
Test("compiler/beam/trimmed-closure-call-arguments", Erlang.Tests.BeamTrimmedClosureCallArgumentChecks.Run);
Test(Erlang.Tests.BeamNilShortcutCaseChecks.TestName, Erlang.Tests.BeamNilShortcutCaseChecks.Run);
Test(Erlang.Tests.BeamLiteralJoinCopyOrderChecks.TestName, Erlang.Tests.BeamLiteralJoinCopyOrderChecks.Run);
Test("compiler/beam/declared-native-entry-frame-marker", Erlang.Tests.BeamDeclaredNativeFrameEntryChecks.Run);
Test(Erlang.Tests.BeamSavedConsRecordFieldsChecks.TestName, Erlang.Tests.BeamSavedConsRecordFieldsChecks.Run);
Test("compiler/beam/tagged-tail-projection-carrier", Erlang.Tests.BeamTaggedTailProjectionCarrierChecks.Run);
Test("compiler/beam/disjoint-nil-integer-entries", Erlang.Tests.BeamDisjointNilIntegerEntriesChecks.Run);
Test(Erlang.Tests.BeamTailProjectionCyclesChecks.TestName, Erlang.Tests.BeamTailProjectionCyclesChecks.Run);
Test(Erlang.Tests.BeamLeftMatchOriginChecks.TestName, Erlang.Tests.BeamLeftMatchOriginChecks.Run);
Test(Erlang.Tests.BeamNestedTrySlotChecks.TestName, Erlang.Tests.BeamNestedTrySlotChecks.Run);
Test(Erlang.Tests.BeamOrderedListBinaryPrefixRetryChecks.TestName, Erlang.Tests.BeamOrderedListBinaryPrefixRetryChecks.Run);
Test(Erlang.Tests.BeamProtectedSendArgumentRootsChecks.TestName, Erlang.Tests.BeamProtectedSendArgumentRootsChecks.Run);
Test(
    Erlang.Tests.BeamColdProtectedProjectionFailureChecks.TestName,
    Erlang.Tests.BeamColdProtectedProjectionFailureChecks.Run
);
Test(Erlang.Tests.BeamLexicalFunLocationChecks.TestName, Erlang.Tests.BeamLexicalFunLocationChecks.Run);
Test(
    Erlang.Tests.BeamPositionedRecursiveBitSegmentsChecks.TestName,
    Erlang.Tests.BeamPositionedRecursiveBitSegmentsChecks.Run
);
Test(Erlang.Tests.BeamSerialTrySlotChecks.TestName, Erlang.Tests.BeamSerialTrySlotChecks.Run);
Test(Erlang.Tests.BeamSharedFallthroughTailChecks.TestName, Erlang.Tests.BeamSharedFallthroughTailChecks.Run);
Test(Erlang.Tests.BeamCheckedCallMatchForwardingChecks.TestName, Erlang.Tests.BeamCheckedCallMatchForwardingChecks.Run);
Test(Erlang.Tests.BeamProtectedSendArgumentChecks.TestName, Erlang.Tests.BeamProtectedSendArgumentChecks.Run);
Test(Erlang.Tests.BeamLiteralGuardedTryFrameChecks.TestName, Erlang.Tests.BeamLiteralGuardedTryFrameChecks.Run);
Test(Erlang.Tests.BeamTerminalProjectionCarrierChecks.TestName, Erlang.Tests.BeamTerminalProjectionCarrierChecks.Run);
Test(Erlang.Tests.BeamUnaryBinaryDispatchChecks.TestName, Erlang.Tests.BeamUnaryBinaryDispatchChecks.Run);
Test(Erlang.Tests.BeamTerminalTryLandingCopiesChecks.TestName, Erlang.Tests.BeamTerminalTryLandingCopiesChecks.Run);
Test(Erlang.Tests.BeamRetainedX0CallArgumentChecks.TestName, Erlang.Tests.BeamRetainedX0CallArgumentChecks.Run);
Test(Erlang.Tests.BeamRetainedListClosureChecks.TestName, Erlang.Tests.BeamRetainedListClosureChecks.Run);
Test(Erlang.Tests.BeamClosedSignalCounterLoopChecks.TestName, Erlang.Tests.BeamClosedSignalCounterLoopChecks.Run);
Test(Erlang.Tests.BeamClosureRegistrationOrderChecks.TestName, Erlang.Tests.BeamClosureRegistrationOrderChecks.Run);
Test(Erlang.Tests.BeamAcknowledgedPairReturnChecks.TestName, Erlang.Tests.BeamAcknowledgedPairReturnChecks.Run);
Test(Erlang.Tests.BeamLiteralBitsListMapperChecks.TestName, Erlang.Tests.BeamLiteralBitsListMapperChecks.Run);
Test(Erlang.Tests.BeamOrderedPairDistanceSelectionChecks.TestName, Erlang.Tests.BeamOrderedPairDistanceSelectionChecks.Run);
Test(Erlang.Tests.BeamClosureSiblingAppendChecks.TestName, Erlang.Tests.BeamClosureSiblingAppendChecks.Run);
Test(Erlang.Tests.BeamCheckedPairCallReturnsChecks.TestName, Erlang.Tests.BeamCheckedPairCallReturnsChecks.Run);
Test(Erlang.Tests.BeamClosedEntryListPatternChecks.TestName, Erlang.Tests.BeamClosedEntryListPatternChecks.Run);
Test(Erlang.Tests.BeamCheckedCaseOriginalResultChecks.TestName, Erlang.Tests.BeamCheckedCaseOriginalResultChecks.Run);
Test(Erlang.Tests.BeamMapIteratorListProjectionChecks.TestName, Erlang.Tests.BeamMapIteratorListProjectionChecks.Run);
Test(Erlang.Tests.BeamPositionalArithmeticCallFrameChecks.TestName, Erlang.Tests.BeamPositionalArithmeticCallFrameChecks.Run);
Test(Erlang.Tests.BeamDirectPartialAtomCaseChecks.TestName, Erlang.Tests.BeamDirectPartialAtomCaseChecks.Run);
Test(Erlang.Tests.BeamRetainedTrimSiblingFramesChecks.TestName, Erlang.Tests.BeamRetainedTrimSiblingFramesChecks.Run);
Test(Erlang.Tests.BeamLiteralAppendListChecks.TestName, Erlang.Tests.BeamLiteralAppendListChecks.Run);
Test(Erlang.Tests.BeamBooleanMembershipGuardChecks.TestName, Erlang.Tests.BeamBooleanMembershipGuardChecks.Run);
Test(Erlang.Tests.BeamBoundedListPredicateChecks.TestName, Erlang.Tests.BeamBoundedListPredicateChecks.Run);
Test(Erlang.Tests.BeamNestedListAliasChecks.TestName, Erlang.Tests.BeamNestedListAliasChecks.Run);
Test(Erlang.Tests.BeamExhaustiveComparisonBranchChecks.TestName, Erlang.Tests.BeamExhaustiveComparisonBranchChecks.Run);
Test(Erlang.Tests.BeamEntryTupleMaskCaseChecks.TestName, Erlang.Tests.BeamEntryTupleMaskCaseChecks.Run);
Test(Erlang.Tests.BeamRetiredProjectionStatusChecks.TestName, Erlang.Tests.BeamRetiredProjectionStatusChecks.Run);
Test(Erlang.Tests.BeamRepeatedConstructionClearChecks.TestName, Erlang.Tests.BeamRepeatedConstructionClearChecks.Run);
Test(Erlang.Tests.BeamCoalescedTaggedGuardChecks.TestName, Erlang.Tests.BeamCoalescedTaggedGuardChecks.Run);
Test(Erlang.Tests.BeamProjectedArgumentCallRootsChecks.TestName, Erlang.Tests.BeamProjectedArgumentCallRootsChecks.Run);
Test(Erlang.Tests.BeamCheckedPayloadStackOrderChecks.TestName, Erlang.Tests.BeamCheckedPayloadStackOrderChecks.Run);
Test(Erlang.Tests.BeamCheckedNestedTupleReturnChecks.TestName, Erlang.Tests.BeamCheckedNestedTupleReturnChecks.Run);
Test(Erlang.Tests.BeamComparisonControlFlowChecks.TestName, Erlang.Tests.BeamComparisonControlFlowChecks.Run);
Test(Erlang.Tests.BeamTerminalConstructionTempChecks.TestName, Erlang.Tests.BeamTerminalConstructionTempChecks.Run);
Test(Erlang.Tests.BeamConsumedPreCallRootsChecks.TestName, Erlang.Tests.BeamConsumedPreCallRootsChecks.Run);
Test(Erlang.Tests.BeamLateInteriorFrameCompactionChecks.TestName, Erlang.Tests.BeamLateInteriorFrameCompactionChecks.Run);
Test(Erlang.Tests.BeamValueMapDefaultChecks.TestName, Erlang.Tests.BeamValueMapDefaultChecks.Run);
Test(Erlang.Tests.BeamClosedBooleanListResultChecks.TestName, Erlang.Tests.BeamClosedBooleanListResultChecks.Run);
Test(Erlang.Tests.BeamClosedCatchResultDispatchChecks.TestName, Erlang.Tests.BeamClosedCatchResultDispatchChecks.Run);
Test(Erlang.Tests.BeamSharedArityPayloadRetryChecks.TestName, Erlang.Tests.BeamSharedArityPayloadRetryChecks.Run);
Test(
    Erlang.Tests.BeamSharedArityDispatchRegisterOrderChecks.TestName,
    Erlang.Tests.BeamSharedArityDispatchRegisterOrderChecks.Run
);

Test(
    Erlang.Tests.BeamSourcePassCompilerChecks.TestName,
    Erlang.Tests.BeamSourcePassCompilerChecks.Run
);
Test(Erlang.Tests.BeamTerminalMapDefaultChecks.TestName, Erlang.Tests.BeamTerminalMapDefaultChecks.Run);
Test(Erlang.Tests.BeamSiblingListProjectionsChecks.TestName, Erlang.Tests.BeamSiblingListProjectionsChecks.Run);
Test(Erlang.Tests.BeamClearedStackArgumentSwapChecks.TestName, Erlang.Tests.BeamClearedStackArgumentSwapChecks.Run);
Test(Erlang.Tests.BeamBoundPairConsTailChecks.TestName, Erlang.Tests.BeamBoundPairConsTailChecks.Run);
Test(Erlang.Tests.BeamMapCoreCallsChecks.TestName, Erlang.Tests.BeamMapCoreCallsChecks.Run);
Test(Erlang.Tests.BeamTaggedTailStackProofChecks.TestName, Erlang.Tests.BeamTaggedTailStackProofChecks.Run);
Test(Erlang.Tests.BeamCheckedTupleLiteralScratchChecks.TestName, Erlang.Tests.BeamCheckedTupleLiteralScratchChecks.Run);
Test(
    Erlang.Tests.BeamStackFieldBeforeListConstructionChecks.TestName,
    Erlang.Tests.BeamStackFieldBeforeListConstructionChecks.Run
);
Test(
    Erlang.Tests.BeamRetainedCheckedEntryFrameOrderChecks.TestName,
    Erlang.Tests.BeamRetainedCheckedEntryFrameOrderChecks.Run
);
Test(Erlang.Tests.BeamClosedCatchEmptyStackThrowChecks.TestName, Erlang.Tests.BeamClosedCatchEmptyStackThrowChecks.Run);
Test(
    Erlang.Tests.BeamProtectedTupleGuardAlternativesChecks.TestName,
    Erlang.Tests.BeamProtectedTupleGuardAlternativesChecks.Run
);
Test(Erlang.Tests.BeamKnownKeyFindReturnChecks.TestName, Erlang.Tests.BeamKnownKeyFindReturnChecks.Run);
Test(Erlang.Tests.BeamCheckedRetryArityCarrierChecks.TestName, Erlang.Tests.BeamCheckedRetryArityCarrierChecks.Run);
Test(Erlang.Tests.BeamCheckedNestedTupleRetryChecks.TestName, Erlang.Tests.BeamCheckedNestedTupleRetryChecks.Run);
Test(Erlang.Tests.BeamTerminalNegatedBooleanCaseChecks.TestName, Erlang.Tests.BeamTerminalNegatedBooleanCaseChecks.Run);
Test(Erlang.Tests.BeamColdCheckedCaseExitChecks.TestName, Erlang.Tests.BeamColdCheckedCaseExitChecks.Run);
Test(Erlang.Tests.BeamReplacedUnaryCallRootChecks.TestName, Erlang.Tests.BeamReplacedUnaryCallRootChecks.Run);
Test(Erlang.Tests.BeamClosedConsTupleEqualityChecks.TestName, Erlang.Tests.BeamClosedConsTupleEqualityChecks.Run);
Test(Erlang.Tests.BeamRetiredPairCallArgumentChecks.TestName, Erlang.Tests.BeamRetiredPairCallArgumentChecks.Run);
Test(Erlang.Tests.BeamCheckedPayloadCallArgumentChecks.TestName, Erlang.Tests.BeamCheckedPayloadCallArgumentChecks.Run);
Test(Erlang.Tests.BeamProjectedListAfterCallChecks.TestName, Erlang.Tests.BeamProjectedListAfterCallChecks.Run);
Test(Erlang.Tests.BeamMixedPatternMaskTailChecks.TestName, Erlang.Tests.BeamMixedPatternMaskTailChecks.Run);
Test(Erlang.Tests.BeamClearedUnaryCallResultChecks.TestName, Erlang.Tests.BeamClearedUnaryCallResultChecks.Run);
Test(Erlang.Tests.BeamCheckedEqualityProjectionChecks.TestName, Erlang.Tests.BeamCheckedEqualityProjectionChecks.Run);
Test(
    Erlang.Tests.BeamTerminalConstructorArgumentTrimChecks.TestName,
    Erlang.Tests.BeamTerminalConstructorArgumentTrimChecks.Run
);
Test(Erlang.Tests.BeamNestedCheckedProducerTailChecks.TestName, Erlang.Tests.BeamNestedCheckedProducerTailChecks.Run);
Test(Erlang.Tests.BeamTaggedStateEntryChecks.PartitionTestName, Erlang.Tests.BeamTaggedStateEntryChecks.RunPartitioned);
Test(Erlang.Tests.BeamProtectedRecordGuardTailsChecks.TestName, Erlang.Tests.BeamProtectedRecordGuardTailsChecks.Run);
Test(Erlang.Tests.BeamSplitConstructorHeapChecks.TestName, Erlang.Tests.BeamSplitConstructorHeapChecks.Run);
Test(Erlang.Tests.BeamDisplacedBranchCallArgumentChecks.TestName, Erlang.Tests.BeamDisplacedBranchCallArgumentChecks.Run);
Test(Erlang.Tests.BeamAritySelectedFieldChecks.TestName, Erlang.Tests.BeamAritySelectedFieldChecks.Run);
Test(Erlang.Tests.BeamCheckedMapTupleFieldsChecks.TestName, Erlang.Tests.BeamCheckedMapTupleFieldsChecks.Run);
Test(Erlang.Tests.BeamTerminalConsRecordUpdateChecks.TestName, Erlang.Tests.BeamTerminalConsRecordUpdateChecks.Run);
Test(Erlang.Tests.BeamAliasedEntryFieldUseChecks.TestName, Erlang.Tests.BeamAliasedEntryFieldUseChecks.Run);
Test(Erlang.Tests.BeamImmediateEffectClosureChecks.TestName, Erlang.Tests.BeamImmediateEffectClosureChecks.Run);
Test(Erlang.Tests.BeamTrimBeforeCompleteReleaseChecks.TestName, Erlang.Tests.BeamTrimBeforeCompleteReleaseChecks.Run);
Test(Erlang.Tests.BeamProjectedPairCallSetupChecks.TestName, Erlang.Tests.BeamProjectedPairCallSetupChecks.Run);
Test(Erlang.Tests.BeamProtectedPairedGuardValueChecks.TestName, Erlang.Tests.BeamProtectedPairedGuardValueChecks.Run);
Test(Erlang.Tests.BeamKnownListBooleanCaseChecks.TestName, Erlang.Tests.BeamKnownListBooleanCaseChecks.Run);
Test(Erlang.Tests.BeamUnusedClosureFrameSlotChecks.TestName, Erlang.Tests.BeamUnusedClosureFrameSlotChecks.Run);
Test(Erlang.Tests.BeamOperatorShortCircuitChecks.TestName, Erlang.Tests.BeamOperatorShortCircuitChecks.Run);
Test(Erlang.Tests.BeamCheckedCallProjectionFrameChecks.TestName, Erlang.Tests.BeamCheckedCallProjectionFrameChecks.Run);
Test(Erlang.Tests.BeamSunkTupleArgumentFieldChecks.TestName, Erlang.Tests.BeamSunkTupleArgumentFieldChecks.Run);
Test(Erlang.Tests.BeamTerminalPairConstructionRootChecks.TestName, Erlang.Tests.BeamTerminalPairConstructionRootChecks.Run);
Test(Erlang.Tests.BeamNamedCallCaptureChecks.TestName, Erlang.Tests.BeamNamedCallCaptureChecks.Run);
TestSynchronous(Erlang.Tests.BeamProtectedMessageLoopChecks.TestName, Erlang.Tests.BeamProtectedMessageLoopChecks.Run);
Test(Erlang.Tests.BeamDeferredConstructionFieldChecks.TestName, Erlang.Tests.BeamDeferredConstructionFieldChecks.Run);
Test(Erlang.Tests.BeamPinnedListPredicateChecks.TestName, Erlang.Tests.BeamPinnedListPredicateChecks.Run);
Test(Erlang.Tests.BeamGuardedReturningTailFrameChecks.TestName, Erlang.Tests.BeamGuardedReturningTailFrameChecks.Run);
Test(Erlang.Tests.BeamLocalTaggedTuplePayloadChecks.TestName, Erlang.Tests.BeamLocalTaggedTuplePayloadChecks.Run);
Test(Erlang.Tests.BeamReturnedTupleInputFrameChecks.TestName, Erlang.Tests.BeamReturnedTupleInputFrameChecks.Run);
Test(Erlang.Tests.BeamRetiredRecordTailSlotChecks.TestName, Erlang.Tests.BeamRetiredRecordTailSlotChecks.Run);
Test(Erlang.Tests.BeamTerminalEmptyStackThrowChecks.TestName, Erlang.Tests.BeamTerminalEmptyStackThrowChecks.Run);
Test(Erlang.Tests.BeamOutgoingClosureRegisterChecks.TestName, Erlang.Tests.BeamOutgoingClosureRegisterChecks.Run);
Test(Erlang.Tests.BeamLiteralMapFieldTailChecks.TestName, Erlang.Tests.BeamLiteralMapFieldTailChecks.Run);
Test(Erlang.Tests.BeamEntryTupleMaskTailChecks.TestName, Erlang.Tests.BeamEntryTupleMaskTailChecks.Run);
Test(Erlang.Tests.BeamCheckedListTailCallInputChecks.TestName, Erlang.Tests.BeamCheckedListTailCallInputChecks.Run);
Test(Erlang.Tests.BeamSingletonTupleListReturnChecks.TestName, Erlang.Tests.BeamSingletonTupleListReturnChecks.Run);
Test(Erlang.Tests.BeamOrderedPairTakeChecks.TestName, Erlang.Tests.BeamOrderedPairTakeChecks.Run);
Test(Erlang.Tests.BeamOrderedPairMergeChecks.TestName, Erlang.Tests.BeamOrderedPairMergeChecks.Run);
Test(Erlang.Tests.BeamTerminalStatusCleanupChecks.TestName, Erlang.Tests.BeamTerminalStatusCleanupChecks.Run);
Test(Erlang.Tests.BeamDeferredRecordTailArgumentChecks.TestName, Erlang.Tests.BeamDeferredRecordTailArgumentChecks.Run);
Test(Erlang.Tests.BeamListCallRetryLayoutChecks.TestName, Erlang.Tests.BeamListCallRetryLayoutChecks.Run);
Test(Erlang.Tests.BeamCheckedPairListCallbackChecks.TestName, Erlang.Tests.BeamCheckedPairListCallbackChecks.Run);
Test(Erlang.Tests.BeamBoundTupleBitwiseGuardChecks.TestName, Erlang.Tests.BeamBoundTupleBitwiseGuardChecks.Run);
Test(Erlang.Tests.BeamOverwrittenFrameMoveChecks.TestName, Erlang.Tests.BeamOverwrittenFrameMoveChecks.Run);
Test(Erlang.Tests.BeamRetainedListFieldChecks.TestName, Erlang.Tests.BeamRetainedListFieldChecks.Run);
Test(Erlang.Tests.BeamCaughtPositionalListLoopChecks.TestName, Erlang.Tests.BeamCaughtPositionalListLoopChecks.Run);
Test(Erlang.Tests.BeamAliasedTupleGuardElementChecks.TestName, Erlang.Tests.BeamAliasedTupleGuardElementChecks.Run);
Test(Erlang.Tests.BeamEntryFieldArgumentChecks.TestName, Erlang.Tests.BeamEntryFieldArgumentChecks.Run);
Test(Erlang.Tests.BeamOrderedPairRemovalUpdateChecks.TestName, Erlang.Tests.BeamOrderedPairRemovalUpdateChecks.Run);
Test(Erlang.Tests.BeamSharedMapBitwiseTailChecks.TestName, Erlang.Tests.BeamSharedMapBitwiseTailChecks.Run);
Test(Erlang.Tests.BeamCheckedConsResultOrderChecks.TestName, Erlang.Tests.BeamCheckedConsResultOrderChecks.Run);
Test(Erlang.Tests.BeamPairedTupleBitwiseChecks.TestName, Erlang.Tests.BeamPairedTupleBitwiseChecks.Run);
Test(Erlang.Tests.BeamOrderedPairUpdateChecks.TestName, Erlang.Tests.BeamOrderedPairUpdateChecks.Run);
Test(Erlang.Tests.BeamProjectedEntryCallArgumentChecks.TestName, Erlang.Tests.BeamProjectedEntryCallArgumentChecks.Run);
Test(Erlang.Tests.BeamOrderedTupleConsLookupChecks.TestName, Erlang.Tests.BeamOrderedTupleConsLookupChecks.Run);
Test(Erlang.Tests.BeamCheckedTupleAfterFieldEffectChecks.TestName, Erlang.Tests.BeamCheckedTupleAfterFieldEffectChecks.Run);
Test(Erlang.Tests.BeamClosedStringArmCallRootChecks.TestName, Erlang.Tests.BeamClosedStringArmCallRootChecks.Run);
Test(Erlang.Tests.BeamProjectedFrameInitializationChecks.TestName, Erlang.Tests.BeamProjectedFrameInitializationChecks.Run);
Test(Erlang.Tests.BeamInnerCheckedReturnLayoutChecks.TestName, Erlang.Tests.BeamInnerCheckedReturnLayoutChecks.Run);
Test(Erlang.Tests.BeamReturnedStatusCaptureChecks.TestName, Erlang.Tests.BeamReturnedStatusCaptureChecks.Run);
Test(Erlang.Tests.BeamFramedTaggedGuardTailChecks.TestName, Erlang.Tests.BeamFramedTaggedGuardTailChecks.Run);
Test(Erlang.Tests.BeamColdBooleanCaseLineChecks.TestName, Erlang.Tests.BeamColdBooleanCaseLineChecks.Run);
Test(Erlang.Tests.BeamClearedTokenFrameSlotChecks.TestName, Erlang.Tests.BeamClearedTokenFrameSlotChecks.Run);
Test(Erlang.Tests.BeamSavedChoiceFrameChecks.TestName, Erlang.Tests.BeamSavedChoiceFrameChecks.Run);
Test(Erlang.Tests.BeamConsumedTupleCarrierChecks.TestName, Erlang.Tests.BeamConsumedTupleCarrierChecks.Run);
Test(Erlang.Tests.BeamProjectionInitializationChecks.TestName, Erlang.Tests.BeamProjectionInitializationChecks.Run);
Test(Erlang.Tests.BeamCapturedEntryIntegerChecks.TestName, Erlang.Tests.BeamCapturedEntryIntegerChecks.Run);
Test(Erlang.Tests.BeamComputedComprehensionTailChecks.TestName, Erlang.Tests.BeamComputedComprehensionTailChecks.Run);
Test(Erlang.Tests.BeamReturnedTupleCaptureChecks.TestName, Erlang.Tests.BeamReturnedTupleCaptureChecks.Run);
Test(Erlang.Tests.BeamConsumedTaggedCallArgumentsChecks.TestName, Erlang.Tests.BeamConsumedTaggedCallArgumentsChecks.Run);
Test(Erlang.Tests.BeamNilTailAndFramedConsChecks.TestName, Erlang.Tests.BeamNilTailAndFramedConsChecks.Run);
Test(Erlang.Tests.BeamTaggedTokenResultTailChecks.TestName, Erlang.Tests.BeamTaggedTokenResultTailChecks.Run);
Test(Erlang.Tests.BeamCopiedListInputsChecks.TestName, Erlang.Tests.BeamCopiedListInputsChecks.Run);
Test(Erlang.Tests.BeamMixedMapListComprehensionChecks.TestName, Erlang.Tests.BeamMixedMapListComprehensionChecks.Run);
Test(Erlang.Tests.BeamZippedMapPairChecks.TestName, Erlang.Tests.BeamZippedMapPairChecks.Run);
Test(Erlang.Tests.BeamMapIteratorHelperChecks.TestName, Erlang.Tests.BeamMapIteratorHelperChecks.Run);
Test(
    Erlang.Tests.BeamConstructorComprehensionOrderChecks.TestName,
    () =>
{
    Erlang.Tests.BeamConstructorComprehensionOrderChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamDisjointTupleAtomEntryChecks.TestName,
    () =>
{
    Erlang.Tests.BeamDisjointTupleAtomEntryChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCheckedCarrierContinuationChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCheckedCarrierContinuationChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamTrimmedCallResultOrderChecks.TestName, Erlang.Tests.BeamTrimmedCallResultOrderChecks.Run);
Test(
    Erlang.Tests.BeamGuardedTerminalResultChecks.TestName,
    () =>
{
    Erlang.Tests.BeamGuardedTerminalResultChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamProvenCatchPreparationChecks.TestName, Erlang.Tests.BeamProvenCatchPreparationChecks.Run);
Test(
    Erlang.Tests.BeamCheckedFramePeepholeChecks.FallthroughTestName,
    Erlang.Tests.BeamCheckedFramePeepholeChecks.Fallthrough
);
Test(Erlang.Tests.BeamCheckedFramePeepholeChecks.HeapTestName, Erlang.Tests.BeamCheckedFramePeepholeChecks.Heap);
Test(Erlang.Tests.BeamGroupedCallProjectionChecks.TestName, Erlang.Tests.BeamGroupedCallProjectionChecks.Run);
Test(Erlang.Tests.BeamConstructedCallSlotChecks.TestName, Erlang.Tests.BeamConstructedCallSlotChecks.Run);
Test(
    Erlang.Tests.BeamCheckedResultRecordContinuationChecks.TestName,
    Erlang.Tests.BeamCheckedResultRecordContinuationChecks.Run
);
Test(Erlang.Tests.BeamDeferredTupleListArgumentChecks.TestName, Erlang.Tests.BeamDeferredTupleListArgumentChecks.Run);
Test(Erlang.Tests.BeamMixedCaseSelectedTupleChecks.TestName, Erlang.Tests.BeamMixedCaseSelectedTupleChecks.Run);
Test(
    Erlang.Tests.BeamDictionaryArgumentContinuationChecks.TestName,
    Erlang.Tests.BeamDictionaryArgumentContinuationChecks.Run
);
Test(
    Erlang.Tests.BeamGuardedTaggedTryChecks.TestName,
    () =>
{
    Erlang.Tests.BeamGuardedTaggedTryChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamFlatTaggedEntryChecks.TestName, Erlang.Tests.BeamFlatTaggedEntryChecks.Run);
Test(Erlang.Tests.BeamDisjointTupleTagsChecks.TestName, Erlang.Tests.BeamDisjointTupleTagsChecks.Run);
Test(Erlang.Tests.BeamCheckedPeerTagChecks.TestName, Erlang.Tests.BeamCheckedPeerTagChecks.Run);
Test(Erlang.Tests.BeamRepeatedCheckedPeerTagChecks.TestName, Erlang.Tests.BeamRepeatedCheckedPeerTagChecks.Run);
Test(Erlang.Tests.BeamOwnedExceptionArithmeticChecks.TestName, Erlang.Tests.BeamOwnedExceptionArithmeticChecks.Run);
Test(Erlang.Tests.BeamHeapArithmeticDestinationChecks.TestName, Erlang.Tests.BeamHeapArithmeticDestinationChecks.Run);
Test(
    Erlang.Tests.BeamCaseArmProperListChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCaseArmProperListChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamCaughtBranchFrameChecks.TestName, Erlang.Tests.BeamCaughtBranchFrameChecks.Run);
Test(
    Erlang.Tests.BeamCheckedEntryEffectChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCheckedEntryEffectChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamUnusedCaseListBindingChecks.TestName, Erlang.Tests.BeamUnusedCaseListBindingChecks.Run);
Test(Erlang.Tests.BeamProtectedCallTupleChecks.TestName, Erlang.Tests.BeamProtectedCallTupleChecks.Run);
Test(Erlang.Tests.BeamDeferredLineOrderChecks.TestName, Erlang.Tests.BeamDeferredLineOrderChecks.Run);
Test(
    Erlang.Tests.BeamListGeneratorErrorLineChecks.TestName,
    () =>
{
    Erlang.Tests.BeamListGeneratorErrorLineChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamFramelessElementArgumentChecks.TestName, Erlang.Tests.BeamFramelessElementArgumentChecks.Run);
Test(
    Erlang.Tests.BeamRetainedCallTupleChecks.TestName,
    () =>
{
    Erlang.Tests.BeamRetainedCallTupleChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamTupleMapContinuationChecks.TestName, Erlang.Tests.BeamTupleMapContinuationChecks.Run);
Test(Erlang.Tests.BeamClosedRecursiveEntrySlotChecks.TestName, Erlang.Tests.BeamClosedRecursiveEntrySlotChecks.Run);
Test(Erlang.Tests.BeamClosedIntegerRecurrenceChecks.TestName, Erlang.Tests.BeamClosedIntegerRecurrenceChecks.Run);
Test(Erlang.Tests.BeamPrimitiveBinaryProjectionChecks.TestName, Erlang.Tests.BeamPrimitiveBinaryProjectionChecks.Run);
Test(Erlang.Tests.BeamClosedTryTupleDispatchChecks.TestName, Erlang.Tests.BeamClosedTryTupleDispatchChecks.Run);
Test(
    Erlang.Tests.BeamNestedBranchCopyScheduleChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedBranchCopyScheduleChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamFlatBindingConstantChecks.TestName,
    () =>
{
    Erlang.Tests.BeamFlatBindingConstantChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCommonCheckedTupleProjectionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCommonCheckedTupleProjectionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamTupleMapEntryFrameChecks.TestName, Erlang.Tests.BeamTupleMapEntryFrameChecks.Run);
Test(Erlang.Tests.BeamIndefiniteBinaryContinuationChecks.TestName, Erlang.Tests.BeamIndefiniteBinaryContinuationChecks.Run);
Test(Erlang.Tests.BeamBinarySplitBoundaryChecks.TestName, Erlang.Tests.BeamBinarySplitBoundaryChecks.Run);
Test(Erlang.Tests.BeamRegisterListBinaryTailChecks.TestName, Erlang.Tests.BeamRegisterListBinaryTailChecks.Run);
Test(Erlang.Tests.BeamCountedBinaryPrefixChecks.TestName, Erlang.Tests.BeamCountedBinaryPrefixChecks.Run);
Test(Erlang.Tests.BeamPositionedBinarySegmentListChecks.TestName, Erlang.Tests.BeamPositionedBinarySegmentListChecks.Run);
Test(Erlang.Tests.BeamPositionedDelimitersChecks.TestName, Erlang.Tests.BeamPositionedDelimitersChecks.Run);
Test(
    Erlang.Tests.BeamSharedGuardedLocalTailsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSharedGuardedLocalTailsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamProjectedBranchRootChecks.TestName,
    () =>
{
    Erlang.Tests.BeamProjectedBranchRootChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamEntryTupleLivenessChecks.TestName, Erlang.Tests.BeamEntryTupleLivenessChecks.Run);
Test(
    Erlang.Tests.BeamSelectorAliasAcrossEffectsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSelectorAliasAcrossEffectsChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamForwardedEntryAtomChecks.TestName, Erlang.Tests.BeamForwardedEntryAtomChecks.Run);
Test(
    Erlang.Tests.BeamExactBooleanReturnsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamExactBooleanReturnsChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamBinaryLengthConsumerChecks.TestName, Erlang.Tests.BeamBinaryLengthConsumerChecks.Run);
Test(
    Erlang.Tests.BeamFallthroughProjectionLifetimeChecks.TestName,
    () =>
{
    Erlang.Tests.BeamFallthroughProjectionLifetimeChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamProtectedTryFailureLocationChecks.TestName, Erlang.Tests.BeamProtectedTryFailureLocationChecks.Run);
Test(Erlang.Tests.BeamTryResultPartitionChecks.TestName, Erlang.Tests.BeamTryResultPartitionChecks.Run);
Test(Erlang.Tests.BeamClosedTryTailLineChecks.TestName, Erlang.Tests.BeamClosedTryTailLineChecks.Run);
Test(Erlang.Tests.BeamConstructedCasePairChecks.TestName, Erlang.Tests.BeamConstructedCasePairChecks.Run);
Test(Erlang.Tests.BeamCoveredTaggedCallPairChecks.TestName, Erlang.Tests.BeamCoveredTaggedCallPairChecks.Run);
Test(Erlang.Tests.BeamCounteredTupleConsAccumulatorChecks.TestName, Erlang.Tests.BeamCounteredTupleConsAccumulatorChecks.Run);
Test(Erlang.Tests.BeamGroupedRecordCarrierEntryChecks.TestName, Erlang.Tests.BeamGroupedRecordCarrierEntryChecks.Run);
Test(Erlang.Tests.BeamGroupedRecordListPrefixChecks.TestName, Erlang.Tests.BeamGroupedRecordListPrefixChecks.Run);
Test(Erlang.Tests.BeamDeferredRecordCaseSelectorChecks.TestName, Erlang.Tests.BeamDeferredRecordCaseSelectorChecks.Run);
Test(Erlang.Tests.BeamGroupedClosedCallbackChecks.TestName, Erlang.Tests.BeamGroupedClosedCallbackChecks.Run);
Test(Erlang.Tests.BeamMixedAtomRecordListEntryChecks.TestName, Erlang.Tests.BeamMixedAtomRecordListEntryChecks.Run);
Test(
    Erlang.Tests.BeamLiteralColumnPairsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamLiteralColumnPairsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamFreshRecordOperandChecks.TestName,
    () =>
{
    Erlang.Tests.BeamFreshRecordOperandChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamTerminalRecordOperandRootChecks.TestName,
    () =>
{
    Erlang.Tests.BeamTerminalRecordOperandRootChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamResumedBinaryPrefixChecks.TestName, Erlang.Tests.BeamResumedBinaryPrefixChecks.Run);
Test(Erlang.Tests.BeamCommonTupleEntryPrefixChecks.TestName, Erlang.Tests.BeamCommonTupleEntryPrefixChecks.Run);
Test(Erlang.Tests.BeamBinaryLengthPrefixChecks.TestName, Erlang.Tests.BeamBinaryLengthPrefixChecks.Run);
Test(Erlang.Tests.BeamConstructedCasePatternChecks.TestName, Erlang.Tests.BeamConstructedCasePatternChecks.Run);
Test(
    Erlang.Tests.BeamEmptyRecordUpdateChecks.TestName,
    () =>
{
    Erlang.Tests.BeamEmptyRecordUpdateChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamClosedEffectArgumentsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamClosedEffectArgumentsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamNestedRecordRegisterChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedRecordRegisterChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamOuterLiteralRecordEntryChecks.TestName,
    () =>
{
    Erlang.Tests.BeamOuterLiteralRecordEntryChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamLiteralColumnDispatchChecks.TestName,
    () =>
{
    Erlang.Tests.BeamLiteralColumnDispatchChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamCheckedIntegerOrderChecks.TestName, Erlang.Tests.BeamCheckedIntegerOrderChecks.Run);
Test(Erlang.Tests.BeamDominatedAtomComparisonChecks.TestName, Erlang.Tests.BeamDominatedAtomComparisonChecks.Run);
Test(Erlang.Tests.BeamMapTailArgumentChecks.TestName, Erlang.Tests.BeamMapTailArgumentChecks.Run);
Test(
    Erlang.Tests.BeamResolvedTransformReachabilityChecks.TestName,
    () =>
{
    Erlang.Tests.BeamResolvedTransformReachabilityChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamExecutableIncludeFilenameChecks.TestName, Erlang.Tests.BeamExecutableIncludeFilenameChecks.Run);
Test(
    Erlang.Tests.BeamEntryMatchedMapUpdateChecks.TestName,
    () =>
{
    Erlang.Tests.BeamEntryMatchedMapUpdateChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamZeroBifArgumentOrderChecks.TestName,
    () =>
{
    Erlang.Tests.BeamZeroBifArgumentOrderChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamAtomOwnedNestedRecordChecks.TestName,
    () =>
{
    Erlang.Tests.BeamAtomOwnedNestedRecordChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamOwnedEntryClosureOrderChecks.TestName,
    () =>
{
    Erlang.Tests.BeamOwnedEntryClosureOrderChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamInitialEntryProjectionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamInitialEntryProjectionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamSizedRequiredDecoderPairChecks.TestName, Erlang.Tests.BeamSizedRequiredDecoderPairChecks.Run);
Test(Erlang.Tests.BeamNaturalListPairLengthChecks.TestName, Erlang.Tests.BeamNaturalListPairLengthChecks.Run);
Test(Erlang.Tests.BeamOptionalPairLengthsChecks.TestName, Erlang.Tests.BeamOptionalPairLengthsChecks.Run);
Test(Erlang.Tests.BeamSortedOptionalDecoderChecks.TestName, Erlang.Tests.BeamSortedOptionalDecoderChecks.Run);
Test(
    Erlang.Tests.BeamClosedCompoundPatternChecks.TestName,
    () =>
{
    Erlang.Tests.BeamClosedCompoundPatternChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamClosedRecursiveIntegerEntryChecks.TestName, Erlang.Tests.BeamClosedRecursiveIntegerEntryChecks.Run);
Test(Erlang.Tests.BeamProvenListNilChecks.TestName, Erlang.Tests.BeamProvenListNilChecks.Run);
Test(Erlang.Tests.BeamIntegerPairEntryChecks.TestName, Erlang.Tests.BeamIntegerPairEntryChecks.Run);
Test(Erlang.Tests.BeamIntegerTaggedAliasResultChecks.TestName, Erlang.Tests.BeamIntegerTaggedAliasResultChecks.Run);
Test(Erlang.Tests.BeamStaticListClosureMappingChecks.TestName, Erlang.Tests.BeamStaticListClosureMappingChecks.Run);
Test(Erlang.Tests.BeamAutomaticClosureIdentityChecks.TestName, Erlang.Tests.BeamAutomaticClosureIdentityChecks.Run);
Test(Erlang.Tests.BeamSortedTupleListProjectionChecks.TestName, Erlang.Tests.BeamSortedTupleListProjectionChecks.Run);
Test(Erlang.Tests.BeamAssignedPairConsChecks.TestName, Erlang.Tests.BeamAssignedPairConsChecks.Run);
Test(
    Erlang.Tests.BeamNestedRecordSelectorColumnChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedRecordSelectorColumnChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamIntegerGuardedReferenceChecks.TestName, Erlang.Tests.BeamIntegerGuardedReferenceChecks.Run);
Test(Erlang.Tests.BeamColdExactMatchFailureChecks.TestName, Erlang.Tests.BeamColdExactMatchFailureChecks.Run);
Test(
    Erlang.Tests.BeamProjectionTemporaryDeathChecks.TestName,
    () =>
{
    Erlang.Tests.BeamProjectionTemporaryDeathChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamRecursiveComprehensionFrameChecks.TestName, Erlang.Tests.BeamRecursiveComprehensionFrameChecks.Run);
Test(
    Erlang.Tests.BeamGroupedTupleConversionsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamGroupedTupleConversionsChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamSingletonEntryFramesChecks.TestName, Erlang.Tests.BeamSingletonEntryFramesChecks.Run);
Test(Erlang.Tests.BeamEnrollmentForwardedRangeChecks.TestName, Erlang.Tests.BeamEnrollmentForwardedRangeChecks.Run);
Test(Erlang.Tests.BeamEnrollmentRequiredDefaultChecks.TestName, Erlang.Tests.BeamEnrollmentRequiredDefaultChecks.Run);
Test(
    Erlang.Tests.BeamClosureBooleanEffectChecks.TestName,
    () =>
{
    Erlang.Tests.BeamClosureBooleanEffectChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamEnrollmentRequiredEnumerationChecks.TestName, Erlang.Tests.BeamEnrollmentRequiredEnumerationChecks.Run);
Test(Erlang.Tests.BeamForwardBifCallArgumentChecks.TestName, Erlang.Tests.BeamForwardBifCallArgumentChecks.Run);
Test(Erlang.Tests.BeamClosedOrderedAtomDispatchChecks.TestName, Erlang.Tests.BeamClosedOrderedAtomDispatchChecks.Run);
Test(Erlang.Tests.BeamCheckedBifOperandChecks.TestName, Erlang.Tests.BeamCheckedBifOperandChecks.Run);
Test(
    Erlang.Tests.BeamNestedTupleReturnTrimChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedTupleReturnTrimChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCheckedPairContinuationsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCheckedPairContinuationsChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamEnrollmentFinalDecodersChecks.TestName, Erlang.Tests.BeamEnrollmentFinalDecodersChecks.Run);
Test(
    Erlang.Tests.BeamSavedResultReceiverShuffleChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSavedResultReceiverShuffleChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamSpilledResultLiteralMovesChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSpilledResultLiteralMovesChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamProjectedIdentityContinuationsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamProjectedIdentityContinuationsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCheckedReplyOrReceiveChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCheckedReplyOrReceiveChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamSurvivingCallTrimChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSurvivingCallTrimChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamProvenTupleOptionGeneratorChecks.TestName,
    () =>
{
    Erlang.Tests.BeamProvenTupleOptionGeneratorChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamGuardedBinaryTailCaseChecks.TestName, Erlang.Tests.BeamGuardedBinaryTailCaseChecks.Run);
Test(Erlang.Tests.BeamRawFixedBinaryTerminalChecks.TestName, Erlang.Tests.BeamRawFixedBinaryTerminalChecks.Run);
Test(Erlang.Tests.BeamRawPositionedPayloadChecks.TestName, Erlang.Tests.BeamRawPositionedPayloadChecks.Run);
Test(Erlang.Tests.BeamClosedTerminalSelectorChecks.TestName, Erlang.Tests.BeamClosedTerminalSelectorChecks.Run);
Test(Erlang.Tests.BeamClosedAtomClosureTuplesChecks.TestName, Erlang.Tests.BeamClosedAtomClosureTuplesChecks.Run);
Test(Erlang.Tests.BeamClosedAtomPairChecks.TestName, Erlang.Tests.BeamClosedAtomPairChecks.Run);
Test(Erlang.Tests.BeamClosedIntegerPatternMatrixChecks.TestName, Erlang.Tests.BeamClosedIntegerPatternMatrixChecks.Run);
Test(Erlang.Tests.BeamAtomGuardAlternativesChecks.TestName, Erlang.Tests.BeamAtomGuardAlternativesChecks.Run);
Test(Erlang.Tests.BeamCallLiteralComparisonOrderChecks.TestName, Erlang.Tests.BeamCallLiteralComparisonOrderChecks.Run);
Test(Erlang.Tests.BeamGuardedTupleMembershipForwardChecks.TestName, Erlang.Tests.BeamGuardedTupleMembershipForwardChecks.Run);
Test(
    Erlang.Tests.BeamNestedRecordEffectDispatchChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedRecordEffectDispatchChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamOwnedConstructorAndCatchChecks.TestName,
    () =>
{
    Erlang.Tests.BeamOwnedConstructorAndCatchChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamTerminalReconstructionChecks.TestName, Erlang.Tests.BeamTerminalReconstructionChecks.Run);
Test(
    Erlang.Tests.BeamWxInterleavedTextGuardsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamWxInterleavedTextGuardsChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamLateOutgoingRootTrimChecks.TestName, Erlang.Tests.BeamLateOutgoingRootTrimChecks.Run);
Test(
    Erlang.Tests.BeamDeferredHandlerTupleFieldsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamDeferredHandlerTupleFieldsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamSharedTaggedHeadDispatchChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSharedTaggedHeadDispatchChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamProjectedCallTailCaseChecks.TestName,
    () =>
{
    Erlang.Tests.BeamProjectedCallTailCaseChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamEnrollmentObjectDecoderChecks.TestName, Erlang.Tests.BeamEnrollmentObjectDecoderChecks.Run);
Test(
    Erlang.Tests.BeamRejectedSelectorSlotsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamRejectedSelectorSlotsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamFinalFrameReturnsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamFinalFrameReturnsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamFinalFrameReturnsChecks.RootTestName,
    () =>
{
    Erlang.Tests.BeamFinalFrameReturnsChecks.RunFrameRootAndColdExits();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamNonAllocatingEntryDefinitionsChecks.TestName, Erlang.Tests.BeamNonAllocatingEntryDefinitionsChecks.Run);
Test(Erlang.Tests.BeamEnrollmentStatusEncoderChecks.TestName, Erlang.Tests.BeamEnrollmentStatusEncoderChecks.Run);
Test(
    Erlang.Tests.BeamPrivatePayloadContinuationsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamPrivatePayloadContinuationsChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamEnrollmentRequiredRecordChecks.TestName, Erlang.Tests.BeamEnrollmentRequiredRecordChecks.Run);
Test(
    Erlang.Tests.BeamWxTupleArityForwardChecks.TestName,
    () =>
{
    Erlang.Tests.BeamWxTupleArityForwardChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamWxMappedTupleUnionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamWxMappedTupleUnionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamCmpFinalScheduleChecks.TestName, Erlang.Tests.BeamCmpFinalScheduleChecks.Run);
Test(
    Erlang.Tests.BeamNestedSingletonConsCallsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedSingletonConsCallsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCheckedSelectorProjectionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCheckedSelectorProjectionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamConsumedOutgoingRootsChecks.TestName, Erlang.Tests.BeamConsumedOutgoingRootsChecks.Run);
Test(Erlang.Tests.BeamEnrollmentObjectEncoderChecks.TestName, Erlang.Tests.BeamEnrollmentObjectEncoderChecks.Run);
Test(
    Erlang.Tests.BeamClosedIntegerGuardChoicesChecks.TestName,
    () =>
{
    Erlang.Tests.BeamClosedIntegerGuardChoicesChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamGuardedBytePrefixScannerChecks.TestName,
    () =>
{
    Erlang.Tests.BeamGuardedBytePrefixScannerChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamNestedListContinuationChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedListContinuationChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamForeignRequiredOptionalChecks.TestName, Erlang.Tests.BeamForeignRequiredOptionalChecks.Run);
Test(Erlang.Tests.BeamCaughtComputedListResultChecks.TestName, Erlang.Tests.BeamCaughtComputedListResultChecks.Run);
Test(
    Erlang.Tests.BeamNestedListCursorLayoutChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedListCursorLayoutChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamCmpRecordWitnessChecks.TestName, Erlang.Tests.BeamCmpRecordWitnessChecks.Run);
Test(
    Erlang.Tests.BeamTupleJoinOptionCallsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamTupleJoinOptionCallsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamMappedRecordComprehensionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamMappedRecordComprehensionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamPrefixedTaggedFieldLifetimeChecks.TestName, Erlang.Tests.BeamPrefixedTaggedFieldLifetimeChecks.Run);
Test(Erlang.Tests.BeamLeadingForeignOptionalEncoderChecks.TestName, Erlang.Tests.BeamLeadingForeignOptionalEncoderChecks.Run);
Test(
    Erlang.Tests.BeamStrictListAliasComprehensionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamStrictListAliasComprehensionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamRetainedForeignTripleEncoderChecks.TestName, Erlang.Tests.BeamRetainedForeignTripleEncoderChecks.Run);
Test(
    Erlang.Tests.BeamBranchTerminalCallListChecks.TestName,
    () =>
{
    Erlang.Tests.BeamBranchTerminalCallListChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamGuardedTaggedAliasChoiceChecks.TestName,
    () =>
{
    Erlang.Tests.BeamGuardedTaggedAliasChoiceChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamRetainedRecordProjectionChainChecks.TestName,
    () =>
{
    Erlang.Tests.BeamRetainedRecordProjectionChainChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamEntryAndCallResultSlotChecks.TestName, Erlang.Tests.BeamEntryAndCallResultSlotChecks.Run);
Test(Erlang.Tests.BeamConstantRemoteDispatchChecks.TestName, Erlang.Tests.BeamConstantRemoteDispatchChecks.Run);
Test(Erlang.Tests.BeamAttributeFinalFunctionsChecks.TestName, Erlang.Tests.BeamAttributeFinalFunctionsChecks.Run);
Test(Erlang.Tests.BeamClosedCatchArgumentRootsChecks.TestName, Erlang.Tests.BeamClosedCatchArgumentRootsChecks.Run);
Test(Erlang.Tests.BeamCaughtFunctionContainerChecks.TestName, Erlang.Tests.BeamCaughtFunctionContainerChecks.Run);
Test(Erlang.Tests.BeamCaseListGeneratorChecks.TestName, Erlang.Tests.BeamCaseListGeneratorChecks.Run);
Test(Erlang.Tests.BeamProtectedConstantCallChecks.TestName, Erlang.Tests.BeamProtectedConstantCallChecks.Run);
Test(
    Erlang.Tests.BeamGuardedCallResultTailsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamGuardedCallResultTailsChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamDiscardedComputedGeneratorChecks.TestName,
    () =>
{
    Erlang.Tests.BeamDiscardedComputedGeneratorChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamRemoteOptionalLifetimeChecks.TestName, Erlang.Tests.BeamRemoteOptionalLifetimeChecks.Run);
Test(
    Erlang.Tests.BeamListBindingScheduleChecks.ListTest,
    () =>
{
    Erlang.Tests.BeamListBindingScheduleChecks.RunList();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamListBindingScheduleChecks.BooleanTest,
    () =>
{
    Erlang.Tests.BeamListBindingScheduleChecks.RunBoolean();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamListBindingScheduleChecks.BindingTest,
    () =>
{
    Erlang.Tests.BeamListBindingScheduleChecks.RunBinding();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamTupleListAppendLoopChecks.TestName,
    () =>
{
    Erlang.Tests.BeamTupleListAppendLoopChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamSizedRecordIolistChecks.TestName,
    () =>
{
    Erlang.Tests.BeamSizedRecordIolistChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamProjectedTerminalBranchRootChecks.TestName,
    () =>
{
    Erlang.Tests.BeamProjectedTerminalBranchRootChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamSequentialListGeneratorChecks.TestName, Erlang.Tests.BeamSequentialListGeneratorChecks.Run);
Test(Erlang.Tests.BeamProjectedEntryListFrameChecks.TestName, Erlang.Tests.BeamProjectedEntryListFrameChecks.Run);
Test(Erlang.Tests.BeamImplicitFinalEncodingChecks.TestName, Erlang.Tests.BeamImplicitFinalEncodingChecks.Run);
Test(Erlang.Tests.BeamCaughtListTailFramesChecks.TestName, Erlang.Tests.BeamCaughtListTailFramesChecks.Run);
Test(Erlang.Tests.BeamBinaryChoiceWireUnitChecks.TestName, Erlang.Tests.BeamBinaryChoiceWireUnitChecks.Run);
Test(
    Erlang.Tests.BeamOwnedTaggedRecordActionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamOwnedTaggedRecordActionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamHeadTupleReturnFrameChecks.TestName, Erlang.Tests.BeamHeadTupleReturnFrameChecks.Run);
Test(Erlang.Tests.BeamRecordFieldListGeneratorChecks.TestName, Erlang.Tests.BeamRecordFieldListGeneratorChecks.Run);
Test(Erlang.Tests.BeamRetainedRecordEncoderChecks.TestName, Erlang.Tests.BeamRetainedRecordEncoderChecks.Run);
Test(
    Erlang.Tests.BeamMixedTailArgumentChainsChecks.TestName,
    () =>
{
    Erlang.Tests.BeamMixedTailArgumentChainsChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamLeadingRequiredRecordChecks.TestName, Erlang.Tests.BeamLeadingRequiredRecordChecks.Run);
Test(Erlang.Tests.BeamTerminalClosureFrameChecks.TestName, Erlang.Tests.BeamTerminalClosureFrameChecks.Run);
Test(Erlang.Tests.BeamOptionalLiteralTableChecks.TestName, Erlang.Tests.BeamOptionalLiteralTableChecks.Run);
Test(Erlang.Tests.BeamOverwrittenOutgoingRootsChecks.TestName, Erlang.Tests.BeamOverwrittenOutgoingRootsChecks.Run);
Test(Erlang.Tests.BeamOptionalAliasJoinChecks.TestName, Erlang.Tests.BeamOptionalAliasJoinChecks.Run);
Test(
    Erlang.Tests.BeamNestedTaggedEntryChecks.TestName,
    () =>
{
    Erlang.Tests.BeamNestedTaggedEntryChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamTerminalCallResultArgumentChecks.TrimTestName,
    () =>
{
    Erlang.Tests.BeamTerminalCallResultArgumentChecks.RunTrim();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamClosedListLengthEntryChecks.TestName,
    () =>
{
    Erlang.Tests.BeamClosedListLengthEntryChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamBoundedDefaultSequenceChecks.TestName, Erlang.Tests.BeamBoundedDefaultSequenceChecks.Run);
Test(Erlang.Tests.BeamLateConstructionReturnsChecks.TestName, Erlang.Tests.BeamLateConstructionReturnsChecks.Run);
Test(
    Erlang.Tests.BeamClosedListTerminalBodyChecks.TestName,
    () =>
{
    Erlang.Tests.BeamClosedListTerminalBodyChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamStagedListConstructionChecks.TestName, Erlang.Tests.BeamStagedListConstructionChecks.Run);
Test(
    Erlang.Tests.BeamClosedListTerminalBodyChecks.CopiesTestName,
    () =>
{
    Erlang.Tests.BeamClosedListTerminalBodyChecks.RunCopies();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCaughtListHeadEntryChecks.SharedPayloadTestName,
    () =>
{
    Erlang.Tests.BeamCaughtListHeadEntryChecks.CheckSharedPayload();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamIntegerStackEntryChecks.TestName, Erlang.Tests.BeamIntegerStackEntryChecks.Run);
Test(Erlang.Tests.BeamTerminalCallResultArgumentChecks.TestName, Erlang.Tests.BeamTerminalCallResultArgumentChecks.Run);
Test(Erlang.Tests.BeamLocalMeasurementResultChecks.TestName, Erlang.Tests.BeamLocalMeasurementResultChecks.Run);
Test(
    Erlang.Tests.BeamTerminalCallResultArgumentChecks.FrameTestName,
    () =>
{
    Erlang.Tests.BeamTerminalCallResultArgumentChecks.RunFrame();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamRecordGeneratorHelperChecks.TestName, Erlang.Tests.BeamRecordGeneratorHelperChecks.Run);
Test(Erlang.Tests.BeamPreparedMeasurementTailChecks.TestName, Erlang.Tests.BeamPreparedMeasurementTailChecks.Run);
Test(Erlang.Tests.BeamExactLiteralReloadChecks.TestName, Erlang.Tests.BeamExactLiteralReloadChecks.Run);
Test(Erlang.Tests.BeamIntegerTailSelectorChecks.TestName, Erlang.Tests.BeamIntegerTailSelectorChecks.Run);
Test(
    Erlang.Tests.BeamCheckedResultPayloadChecks.ConstructionTrimTestName,
    () =>
{
    Erlang.Tests.BeamCheckedResultPayloadChecks.CheckConstructionTrim();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCheckedResultPayloadChecks.OwnedCallTestName,
    () =>
{
    Erlang.Tests.BeamCheckedResultPayloadChecks.CheckOwnedCallsAndFailures();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamGuardedComprehensionStackChecks.TestName, Erlang.Tests.BeamGuardedComprehensionStackChecks.Run);
Test(Erlang.Tests.BeamAtomPatternMatrixChecks.TestName, Erlang.Tests.BeamAtomPatternMatrixChecks.Run);
Test(
    Erlang.Tests.BeamBoundConstructorConstantChecks.TestName,
    () =>
{
    Erlang.Tests.BeamBoundConstructorConstantChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamProvenTerminalIntegerRangeChecks.TestName, Erlang.Tests.BeamProvenTerminalIntegerRangeChecks.Run);
Test(
    Erlang.Tests.BeamCaughtListHeadEntryChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCaughtListHeadEntryChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamMultiKeyMembershipChecks.TestName, Erlang.Tests.BeamMultiKeyMembershipChecks.Run);
Test(Erlang.Tests.BeamMixedArityEntryChecks.TestName, Erlang.Tests.BeamMixedArityEntryChecks.Run);
Test(Erlang.Tests.BeamDirectListDestinationChecks.TestName, Erlang.Tests.BeamDirectListDestinationChecks.Run);
Test(
    Erlang.Tests.BeamTerminalCallProjectionChecks.ColdOwnershipTestName,
    () =>
{
    Erlang.Tests.BeamTerminalCallProjectionChecks.CheckColdOwnership();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamSequenceJoinedLengthChecks.TestName, Erlang.Tests.BeamSequenceJoinedLengthChecks.Run);
Test(
    Erlang.Tests.BeamCheckedResultPayloadChecks.TestName,
    () =>
{
    Erlang.Tests.BeamCheckedResultPayloadChecks.Run();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamCheckedResultPayloadChecks.HeaderHeapTestName,
    () =>
{
    Erlang.Tests.BeamCheckedResultPayloadChecks.CheckHeaderHeap();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamProvenValueStackChecks.TestName, Erlang.Tests.BeamProvenValueStackChecks.Run);
Test(Erlang.Tests.BeamForwardedChoiceMeasurementChecks.TestName, Erlang.Tests.BeamForwardedChoiceMeasurementChecks.Run);
Test(Erlang.Tests.BeamProvenConsHeadChecks.TestName, Erlang.Tests.BeamProvenConsHeadChecks.Run);
Test(
    Erlang.Tests.BeamTerminalCallProjectionChecks.CompactFrameTestName,
    () =>
{
    Erlang.Tests.BeamTerminalCallProjectionChecks.CheckCompactFrame();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamTerminalCallProjectionChecks.SharedReturnsTestName,
    () =>
{
    Erlang.Tests.BeamTerminalCallProjectionChecks.CheckMixedTupleReturns();

    return Task.CompletedTask;
}
);
Test(
    Erlang.Tests.BeamTerminalCallProjectionChecks.MixedTupleTableTestName,
    () =>
{
    Erlang.Tests.BeamTerminalCallProjectionChecks.CheckMixedTupleTableOrder();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamProvenListHeadInputChecks.TestName, Erlang.Tests.BeamProvenListHeadInputChecks.Run);
Test(Erlang.Tests.BeamNestedListAccumulatorChecks.TestName, Erlang.Tests.BeamNestedListAccumulatorChecks.Run);
Test(
    Erlang.Tests.BeamTerminalCallProjectionChecks.TestName,
    () =>
{
    Erlang.Tests.BeamTerminalCallProjectionChecks.Run();

    return Task.CompletedTask;
}
);
Test(Erlang.Tests.BeamReflexiveExactTestsChecks.TestName, Erlang.Tests.BeamReflexiveExactTestsChecks.Run);
Test(Erlang.Tests.BeamProvedExactCopiesChecks.TestName, Erlang.Tests.BeamProvedExactCopiesChecks.Run);
Test(Erlang.Tests.BeamDirectTupleDestinationChecks.TestName, Erlang.Tests.BeamDirectTupleDestinationChecks.Run);
Test(Erlang.Tests.BeamConstructedBlockTupleChecks.TestName, Erlang.Tests.BeamConstructedBlockTupleChecks.Run);
Test(Erlang.Tests.BeamRedundantRecordCheckTests.TestName, Erlang.Tests.BeamRedundantRecordCheckTests.Run);
Test(Erlang.Tests.BeamTerminalProjectedListHeapChecks.TestName, Erlang.Tests.BeamTerminalProjectedListHeapChecks.Run);
Test(Erlang.Tests.BeamTupleHeadListAccumulatorChecks.TestName, Erlang.Tests.BeamTupleHeadListAccumulatorChecks.Run);
Test(Erlang.Tests.BeamCountedPositionPayloadChecks.TestName, Erlang.Tests.BeamCountedPositionPayloadChecks.Run);
Test(Erlang.Tests.BeamBoundedNameTableDecodeChecks.TestName, Erlang.Tests.BeamBoundedNameTableDecodeChecks.Run);
Test(Erlang.Tests.BeamNestedTaggedAppendChecks.TestName, Erlang.Tests.BeamNestedTaggedAppendChecks.Run);
Test(Erlang.Tests.BeamCheckedFieldCallFrameChecks.TestName, Erlang.Tests.BeamCheckedFieldCallFrameChecks.Run);
Test(Erlang.Tests.BeamCallArgumentKillsChecks.TestName, Erlang.Tests.BeamCallArgumentKillsChecks.Run);
Test(Erlang.Tests.BeamMeasuredDecoderPairChecks.TestName, Erlang.Tests.BeamMeasuredDecoderPairChecks.Run);
Test(Erlang.Tests.BeamClosedDecoderTagsChecks.TestName, Erlang.Tests.BeamClosedDecoderTagsChecks.Run);
Test(Erlang.Tests.BeamTupleArityFailureChecks.TestName, Erlang.Tests.BeamTupleArityFailureChecks.Run);
Test(Erlang.Tests.BeamForkedCallListChecks.TestName, Erlang.Tests.BeamForkedCallListChecks.Run);
Test(Erlang.Tests.BeamAdjacentTupleProjectionOrderChecks.TestName, Erlang.Tests.BeamAdjacentTupleProjectionOrderChecks.Run);
Test(Erlang.Tests.BeamRootEntryConsCarrierChecks.TestName, Erlang.Tests.BeamRootEntryConsCarrierChecks.Run);
Test(Erlang.Tests.BeamBinaryAppendUnitChecks.TestName, Erlang.Tests.BeamBinaryAppendUnitChecks.Run);
Test(Erlang.Tests.BeamNamedBitListChecks.ContinuationTestName, Erlang.Tests.BeamNamedBitListChecks.RunContinuation);
Test(Erlang.Tests.BeamAliasedBitValueDispatchChecks.TestName, Erlang.Tests.BeamAliasedBitValueDispatchChecks.Run);
Test(Erlang.Tests.BeamNestedEntryConsCarrierChecks.TestName, Erlang.Tests.BeamNestedEntryConsCarrierChecks.Run);
Test(Erlang.Tests.BeamSharedTaggedConsEntryChecks.TestName, Erlang.Tests.BeamSharedTaggedConsEntryChecks.Run);
Test(Erlang.Tests.BeamGuardedTupleConsFrameChecks.TestName, Erlang.Tests.BeamGuardedTupleConsFrameChecks.Run);
Test(Erlang.Tests.BeamProtectedTaggedCallDispatchChecks.TestName, Erlang.Tests.BeamProtectedTaggedCallDispatchChecks.Run);
Test(Erlang.Tests.BeamProtectedSingletonOptionsChecks.TestName, Erlang.Tests.BeamProtectedSingletonOptionsChecks.Run);
Test(Erlang.Tests.BeamSharedPlainConsGuardsChecks.TestName, Erlang.Tests.BeamSharedPlainConsGuardsChecks.Run);
Test(
    Erlang.Tests.BeamSharedPlainConsGuardsChecks.InsertionTestName,
    Erlang.Tests.BeamSharedPlainConsGuardsChecks.RunInsertion
);
Test(Erlang.Tests.BeamConsCallContinuationChecks.TestName, Erlang.Tests.BeamConsCallContinuationChecks.Run);
Test(Erlang.Tests.BeamNamedBitListChecks.PackTestName, Erlang.Tests.BeamNamedBitListChecks.RunPack);
Test(Erlang.Tests.BeamNamedBitListChecks.LookupTestName, Erlang.Tests.BeamNamedBitListChecks.RunLookup);
Test(Erlang.Tests.BeamBinaryConstructionUnitChecks.TestName, Erlang.Tests.BeamBinaryConstructionUnitChecks.Run);
Test(Erlang.Tests.BeamCheckedListComparisonChecks.TestName, Erlang.Tests.BeamCheckedListComparisonChecks.Run);
Test(Erlang.Tests.BeamEntryAndListSchedulingChecks.TestName, Erlang.Tests.BeamEntryAndListSchedulingChecks.RunFailureRelay);
Test(Erlang.Tests.BeamEntryAndListSchedulingChecks.FrameTestName, Erlang.Tests.BeamEntryAndListSchedulingChecks.RunMapper);
Test(Erlang.Tests.BeamInterleavedNamedSequenceChecks.TestName, Erlang.Tests.BeamInterleavedNamedSequenceChecks.Run);
Test(Erlang.Tests.BeamJoinedCodecPairChecks.TestName, Erlang.Tests.BeamJoinedCodecPairChecks.Run);
Test(Erlang.Tests.BeamLongLiteralBinaryPrefixChecks.TestName, Erlang.Tests.BeamLongLiteralBinaryPrefixChecks.Run);
Test(Erlang.Tests.BeamAliasedConsEntryOrderChecks.TestName, Erlang.Tests.BeamAliasedConsEntryOrderChecks.Run);
Test(
    Erlang.Tests.BeamForwardedChoiceAndProtectedProjectionChecks.TestName,
    Erlang.Tests.BeamForwardedChoiceAndProtectedProjectionChecks.Run
);
Test(Erlang.Tests.BeamInlineTableCallbackChecks.TestName, Erlang.Tests.BeamInlineTableCallbackChecks.Run);
Test(
    Erlang.Tests.BeamCheckedForeignAndEnumeratedRecordsChecks.TestName,
    Erlang.Tests.BeamCheckedForeignAndEnumeratedRecordsChecks.Run
);
Test(Erlang.Tests.BeamGuardedClosureDefinitionRunChecks.TestName, Erlang.Tests.BeamGuardedClosureDefinitionRunChecks.Run);
Test(Erlang.Tests.BeamRecursiveListFrameChecks.TestName, Erlang.Tests.BeamRecursiveListFrameChecks.Run);
Test(Erlang.Tests.BeamRetainedConstructorListChecks.TestName, Erlang.Tests.BeamRetainedConstructorListChecks.Run);
Test(Erlang.Tests.BeamRetainedRecordEffectsChecks.TestName, Erlang.Tests.BeamRetainedRecordEffectsChecks.Run);
Test(Erlang.Tests.BeamDeferredRecordListTailChecks.TestName, Erlang.Tests.BeamDeferredRecordListTailChecks.Run);
Test(Erlang.Tests.BeamSavedCallResultSwapChecks.TestName, Erlang.Tests.BeamSavedCallResultSwapChecks.Run);
Test(Erlang.Tests.BeamRetainedScalarClosureChecks.TestName, Erlang.Tests.BeamRetainedScalarClosureChecks.Run);
Test(Erlang.Tests.BeamTerminalRemainderEffectsChecks.TestName, Erlang.Tests.BeamTerminalRemainderEffectsChecks.Run);
Test(Erlang.Tests.BeamWxClassIndexOverloadChecks.TestName, Erlang.Tests.BeamWxClassIndexOverloadChecks.Run);
Test(Erlang.Tests.BeamSameArityClosureTrieChecks.TestName, Erlang.Tests.BeamSameArityClosureTrieChecks.Run);
Test(Erlang.Tests.BeamNamedRequiredOptionalRecordChecks.TestName, Erlang.Tests.BeamNamedRequiredOptionalRecordChecks.Run);
Test(Erlang.Tests.BeamClosedComprehensionScanChecks.TestName, Erlang.Tests.BeamClosedComprehensionScanChecks.Run);
Test(Erlang.Tests.BeamLiteralTailArgumentOrderChecks.TestName, Erlang.Tests.BeamLiteralTailArgumentOrderChecks.Run);
Test(
    Erlang.Tests.BeamExhaustiveLocalBooleanChecks.TestName,
    Erlang.Tests.BeamExhaustiveLocalBooleanChecks.Run
);
Test(Erlang.Tests.BeamGroundListConstructionChecks.TestName, Erlang.Tests.BeamGroundListConstructionChecks.Run);
Test(Erlang.Tests.BeamCapturingTupleClosureDecisionChecks.TestName, Erlang.Tests.BeamCapturingTupleClosureDecisionChecks.Run);
Test(Erlang.Tests.BeamNamedDefaultOnlyRecordChecks.TestName, Erlang.Tests.BeamNamedDefaultOnlyRecordChecks.Run);
Test(
    Erlang.Tests.BeamCopiedTupleSourceChecks.TestName,
    Erlang.Tests.BeamCopiedTupleSourceChecks.Run
);
Test(
    Erlang.Tests.BeamEntryRecordBranchFrameChecks.TestName,
    Erlang.Tests.BeamEntryRecordBranchFrameChecks.Run
);
Test(
    Erlang.Tests.BeamUnreachableRecordFailureChecks.TestName,
    Erlang.Tests.BeamUnreachableRecordFailureChecks.Run
);
Test(
    Erlang.Tests.BeamAtomCompanionEntryChecks.TestName,
    () =>
    {
        Erlang.Tests.BeamAtomCompanionEntryChecks.Run();

        return Task.CompletedTask;
    }
);

Test(
    Erlang.Tests.BeamAtomCompanionEntryChecks.FrameTestName,
    () =>
    {
        Erlang.Tests.BeamAtomCompanionEntryChecks.RunFrames();

        return Task.CompletedTask;
    }
);
Test(Erlang.Tests.BeamNamedDefaultSequenceChecks.TestName, Erlang.Tests.BeamNamedDefaultSequenceChecks.Run);
Test(Erlang.Tests.BeamMiddleDefaultSequenceChecks.TestName, Erlang.Tests.BeamMiddleDefaultSequenceChecks.Run);
Test(Erlang.Tests.BeamClosedIntegerTablePredicateChecks.TestName, Erlang.Tests.BeamClosedIntegerTablePredicateChecks.Run);
Test(Erlang.Tests.BeamSingleSizeCheckedRecordChecks.TestName, Erlang.Tests.BeamSingleSizeCheckedRecordChecks.Run);
Test(Erlang.Tests.BeamTaggedInnerEventSelectionChecks.TestName, Erlang.Tests.BeamTaggedInnerEventSelectionChecks.Run);
Test(Erlang.Tests.BeamGraphicsProtectedCallSequenceChecks.TestName, Erlang.Tests.BeamGraphicsProtectedCallSequenceChecks.Run);
Test(
    Erlang.Tests.BeamComputedBinaryMatchChecks.TestName,
    () =>
    {
        Erlang.Tests.BeamComputedBinaryMatchChecks.Run();

        return Task.CompletedTask;
    }
);

Test(Erlang.Tests.BeamWxFactoredSizerOverloadChecks.TestName, Erlang.Tests.BeamWxFactoredSizerOverloadChecks.Run);
Test(Erlang.Tests.BeamWxFontConstructorOverloadChecks.TestName, Erlang.Tests.BeamWxFontConstructorOverloadChecks.Run);
Test(
    Erlang.Tests.BeamAtomTableCompactionChecks.TestName,
    () =>
 {
     Erlang.Tests.BeamAtomTableCompactionChecks.Run();

     return Task.CompletedTask;
 }
);
Test(Erlang.Tests.BeamRetainedCallArgumentChecks.TestName, Erlang.Tests.BeamRetainedCallArgumentChecks.Run);
Test(Erlang.Tests.BeamStackArgumentLifetimeChecks.TestName, Erlang.Tests.BeamStackArgumentLifetimeChecks.Run);
Test(Erlang.Tests.BeamNestedCheckedCallRootsChecks.TestName, Erlang.Tests.BeamNestedCheckedCallRootsChecks.Run);
Test(Erlang.Tests.BeamRetiredCheckedCallSlotChecks.TestName, Erlang.Tests.BeamRetiredCheckedCallSlotChecks.Run);
Test(
    Erlang.Tests.BeamOrderedLiteralAndReferenceRunsChecks.TestName,
    Erlang.Tests.BeamOrderedLiteralAndReferenceRunsChecks.Run
);
Test(Erlang.Tests.BeamRemoteChoiceContinuationChecks.TestName, Erlang.Tests.BeamRemoteChoiceContinuationChecks.Run);
Test(Erlang.Tests.BeamListPairLengthJoinChecks.TestName, Erlang.Tests.BeamListPairLengthJoinChecks.Run);
Test(
    Erlang.Tests.BeamVariableWidthMatchChecks.TestName,
    () =>
 {
     Erlang.Tests.BeamVariableWidthMatchChecks.Run();

     return Task.CompletedTask;
 }
);
Test(Erlang.Tests.BeamWxGuardedBitmapCommandChecks.TestName, Erlang.Tests.BeamWxGuardedBitmapCommandChecks.Run);
Test(Erlang.Tests.BeamBoundedSequenceAndChoicesChecks.TestName, Erlang.Tests.BeamBoundedSequenceAndChoicesChecks.Run);
Test(
    Erlang.Tests.BeamMixedDefaultAndBoundedSequencesChecks.TestName,
    Erlang.Tests.BeamMixedDefaultAndBoundedSequencesChecks.Run
);
Test(Erlang.Tests.BeamPhysicalLabelOrderChecks.TestName, Erlang.Tests.BeamPhysicalLabelOrderChecks.Run);
Test(Erlang.Tests.BeamFinalAssemblyTablesChecks.TestName, Erlang.Tests.BeamFinalAssemblyTablesChecks.Run);
Test(Erlang.Tests.BeamWxTupleConstructorDispatchChecks.TestName, Erlang.Tests.BeamWxTupleConstructorDispatchChecks.Run);
Test(Erlang.Tests.BeamClosedFieldSelectorChecks.TestName, Erlang.Tests.BeamClosedFieldSelectorChecks.Run);
Test(Erlang.Tests.BeamClosedLiteralTupleDecisionChecks.TestName, Erlang.Tests.BeamClosedLiteralTupleDecisionChecks.Run);
Test(
    Erlang.Tests.BeamRepeatedRequiredSequencePrefixChecks.TestName,
    Erlang.Tests.BeamRepeatedRequiredSequencePrefixChecks.Run
);
Test(Erlang.Tests.BeamWxSharedReceiverForwardChecks.TestName, Erlang.Tests.BeamWxSharedReceiverForwardChecks.Run);
Test(Erlang.Tests.BeamWxProtectedClassUnionChecks.TestName, Erlang.Tests.BeamWxProtectedClassUnionChecks.Run);
Test(Erlang.Tests.BeamWxStaticImageCommandChecks.TestName, Erlang.Tests.BeamWxStaticImageCommandChecks.Run);
Test(
    Erlang.Tests.BeamProducerBinaryMatchChecks.TestName,
    () =>
 {
     Erlang.Tests.BeamProducerBinaryMatchChecks.Run();

     return Task.CompletedTask;
 }
);
Test(Erlang.Tests.BeamSharedExternalTailSwitchChecks.TestName, Erlang.Tests.BeamSharedExternalTailSwitchChecks.Run);
Test(Erlang.Tests.BeamListGuardedTupleApplyEntryChecks.TestName, Erlang.Tests.BeamListGuardedTupleApplyEntryChecks.Run);
Test(Erlang.Tests.BeamTaggedModuleTailApplyChecks.TestName, Erlang.Tests.BeamTaggedModuleTailApplyChecks.Run);
Test(Erlang.Tests.BeamSelectorArgumentConstructionChecks.TestName, Erlang.Tests.BeamSelectorArgumentConstructionChecks.Run);
Test(Erlang.Tests.BeamSingletonRecordTailChecks.TestName, Erlang.Tests.BeamSingletonRecordTailChecks.Run);
Test(Erlang.Tests.BeamAdjacentCallCaseChecks.TestName, Erlang.Tests.BeamAdjacentCallCaseChecks.Run);
Test(Erlang.Tests.BeamListFilterTupleExclusionChecks.TestName, Erlang.Tests.BeamListFilterTupleExclusionChecks.Run);
Test(Erlang.Tests.BeamCheckedConsRetryGateChecks.TestName, Erlang.Tests.BeamCheckedConsRetryGateChecks.Run);
Test(Erlang.Tests.BeamPureCallArgumentCycleChecks.TestName, Erlang.Tests.BeamPureCallArgumentCycleChecks.Run);
Test(Erlang.Tests.BeamDeadTupleProjectionChecks.TestName, Erlang.Tests.BeamDeadTupleProjectionChecks.Run);
Test(Erlang.Tests.BeamTupleTagScratchChecks.TestName, Erlang.Tests.BeamTupleTagScratchChecks.Run);
Test(Erlang.Tests.BeamTerminalHeapTupleReadsChecks.TestName, Erlang.Tests.BeamTerminalHeapTupleReadsChecks.Run);
Test(Erlang.Tests.BeamRetiredEntryCallSlotChecks.TestName, Erlang.Tests.BeamRetiredEntryCallSlotChecks.Run);
Test(Erlang.Tests.BeamEntryTupleFunctionRootChecks.TestName, Erlang.Tests.BeamEntryTupleFunctionRootChecks.Run);
Test(Erlang.Tests.BeamTupleTagRetryChecks.TestName, Erlang.Tests.BeamTupleTagRetryChecks.Run);
Test(Erlang.Tests.BeamTupleFieldLiteralRetryChecks.TestName, Erlang.Tests.BeamTupleFieldLiteralRetryChecks.Run);
Test(Erlang.Tests.BeamCheckedCallResultConsChecks.TestName, Erlang.Tests.BeamCheckedCallResultConsChecks.Run);
Test(Erlang.Tests.BeamModuleEmissionChecks.CallResultBifTestName, Erlang.Tests.BeamModuleEmissionChecks.CompareCallResultBif);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.EntryResultCaseTestName,
    Erlang.Tests.BeamModuleEmissionChecks.CompareEntryResultCase
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.AtomTailDispatchTestName,
    Erlang.Tests.BeamModuleEmissionChecks.CompareAtomTailDispatch
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.ClosedAtomIdentityTestName,
    Erlang.Tests.BeamModuleEmissionChecks.CompareClosedAtomIdentity
);
Test(
    Erlang.Tests.BeamModuleEmissionChecks.SiblingLeafRegistersTestName,
    Erlang.Tests.BeamModuleEmissionChecks.CompareSiblingLeafRegisters
);
Test(Erlang.Tests.NamedFunSourceChecks.TestName, Erlang.Tests.NamedFunSourceChecks.Run);

Test(Erlang.Tests.BeamDocumentationSourceChecks.TestName, Erlang.Tests.BeamDocumentationSourceChecks.Run);

Test(Erlang.Tests.BeamDocumentationEmissionChecks.TestName, Erlang.Tests.BeamDocumentationEmissionChecks.Run);

Test(Erlang.Tests.BeamReleaseImageChecks.TestName, Erlang.Tests.BeamReleaseImageChecks.Run);
Test(Erlang.Tests.BeamReleaseLibraryIncludeChecks.TestName, Erlang.Tests.BeamReleaseLibraryIncludeChecks.Run);
Test(Erlang.Tests.BeamReleaseSearchIncludeChecks.TestName, Erlang.Tests.BeamReleaseSearchIncludeChecks.Run);
Test(Erlang.Tests.BeamGuardMaskTypeChecks.TestName, Erlang.Tests.BeamGuardMaskTypeChecks.Run);
Test(Erlang.Tests.BeamNestedGuardedTailChecks.TestName, Erlang.Tests.BeamNestedGuardedTailChecks.Run);

Test("compiler/source/dynamic-remote-call", async () => Equal(await Eval("begin M=erlang,F=length,M:F([a,b]) end"), Term.I(2)));

Test(Erlang.Tests.BeamTypeSourceChecks.TestName, Erlang.Tests.BeamTypeSourceChecks.Run);

Test(Erlang.Tests.BeamConditionalSourceChecks.TestName, Erlang.Tests.BeamConditionalSourceChecks.Run);

foreach (var fixture in Erlang.Differential.CompiledModuleCases.All.Where(fixture => !Erlang.Differential.SchedulerAffinityCases.Modules.Contains(fixture) && !Erlang.Differential.SizeErrorCases.Modules.Contains(fixture) && !Erlang.Tests.RuntimeIncrementCompiledCases.Names.Contains(fixture.Name)))

{

    Test(

        "oracle/compiled-module/" + fixture.Name,

        async () =>

    {

        using var artifact = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

        if (fixture.ExpectedStandardOutputHex is not null || fixture.ExpectedStandardErrorHex is not null)

        {

            var captured = await Erlang.Differential.CompiledModuleExecution.RunCaptured(artifact, fixture.CallerContext);

            Equal(captured.Result, fixture.Expected);

            Check(Erlang.Differential.CompiledStandardOutputContract.Matches(fixture, captured.StandardOutputHex, captured.StandardErrorHex));

        }

        else

            Equal(await Erlang.Differential.CompiledModuleExecution.Run(artifact, fixture.CallerContext), fixture.Expected);

        Check(artifact.CSharpSha256.Length == 64);

    }

    );

}

foreach (var fixture in Erlang.Differential.CompiledDiagnosticCases.All)

{

    Test(

        "oracle/compiler-diagnostic/" + fixture.Name,

        () =>

    {

        try

        {

            using var artifact = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

            Check(false);

        }

        catch (CompileException exception)

        {

            Check(exception.Code == Erlang.Differential.CompiledDiagnosticExpectations.Code(fixture));

            Check(exception.Message == Erlang.Differential.CompiledDiagnosticExpectations.Message(fixture));

        }



        return Task.CompletedTask;

    }

    );

}

Test(

    "oracle/compiler-diagnostic-ascii-protocol",

    () =>

{

    string command = Erlang.Differential.CompiledModuleProtocol.DiagnosticCommand("-module(scope_unicode). -export([run/0]). run()-><<('𐀀'):S>>.");

    Check(command.All(character => character <= 127));

    Check(command.Contains("compile:forms") && command.Contains("lists:usort"));

    Check(!command.Contains("code:load_binary"));



    return Task.CompletedTask;

}

);

Test(

    "oracle/native-investigation-ascii-context-and-compiler-modes",

    () =>

    {

        const string source = "-module(investigation_unicode). -export([run/0]). run()->'𐀀'.";

        var commands = new HashSet<string>(StringComparer.Ordinal);

        foreach (bool disableOptimizations in new[] { false, true })

        {

            foreach (bool? trapExits in new bool?[] { null, false, true })

            {

                string command = Erlang.Differential.NativeCompilationInvestigation.Command(source, disableOptimizations, trapExits);

                Check(command.All(character => character <= 127));

                Check(command.Contains("beam_disasm:file(Bin)"));

                Check(command.Contains("Result={Outcome,Disassembly}"));

                Check(command.Contains("no_copt,no_ssa_opt,no_postopt") == disableOptimizations);

                Check(command.Contains("spawn_monitor") == (trapExits is not null));

                if (trapExits is not null)

                    Check(command.Contains(trapExits.Value ? "process_flag(trap_exit,true)" : "process_flag(trap_exit,false)"));

                Check(commands.Add(command));

            }

        }



        return Task.CompletedTask;

    }

);

Test(

    "oracle/native-investigation-isolated-compiler-passes",

    () =>

    {

        const string source = "-module(pass_investigation). -export([run/0]). run()->done.";

        string[] passes = [

            Erlang.Differential.OracleInvestigationModes.DisabledCoreOptimization,

            Erlang.Differential.OracleInvestigationModes.DisabledSsaOptimization,

            Erlang.Differential.OracleInvestigationModes.DisabledPostOptimization

        ];

        foreach (string pass in passes)

        {

            string command = Erlang.Differential.NativeCompilationInvestigation.Command(source, pass, false);

            Check(command.Contains("return_warnings," + pass + "]"));

            Check(passes.Where(other => other != pass).All(other => !command.Contains(other)));

            Check(command.Contains("process_flag(trap_exit,false)"));

        }



        return Task.CompletedTask;

    }

);

Test(

    "oracle/explicit-compiled-caller-trap-context",

    async () =>

    {

        const string source = "-module(caller_context_contract). -export([run/0]). run()->process_flag(trap_exit,true).";

        using var artifact = Erlang.Differential.GeneratedModuleCompiler.Compile(source);

        Equal(

            await Erlang.Differential.CompiledModuleExecution.Run(artifact),

            Term.Tuple(Term.A(Erlang.Differential.CompiledContractOutcomeNames.Success), Term.A(ErlangBooleanAtoms.False))

        );

        Equal(

            await Erlang.Differential.CompiledModuleExecution.Run(artifact, Erlang.Differential.CompiledModuleCallerContext.TrappedFresh),

            Term.Tuple(Term.A(Erlang.Differential.CompiledContractOutcomeNames.Success), Term.A(ErlangBooleanAtoms.True))

        );

        Check(Erlang.Differential.CompiledModuleProtocol.Command(source).Contains("process_flag(trap_exit,false)"));

        Check(Erlang.Differential.CompiledModuleProtocol.Command(source, Erlang.Differential.CompiledModuleCallerContext.TrappedFresh).Contains("process_flag(trap_exit,true)"));

    }

);

Test(

    "oracle/two-preserved-spawn-ssa-policies",

    () =>

    {

        var fixtures = Erlang.Differential.CompiledModuleCases.All.Where(fixture => fixture.Name != "erlang-node-spawn-tuple-callback" && fixture.CompilerPolicy != Erlang.Differential.CompiledModuleCompilerPolicy.Default).ToArray();

        Check(fixtures.Length == 2);

        Check(fixtures.Select(fixture => fixture.Name).SequenceEqual(new[] { "erlang-spawn-group-callback-tuple", "erlang-spawn-group-callback-wrong-arity-child-error" }));

        foreach (var fixture in fixtures)

        {

            string command = Erlang.Differential.CompiledModuleProtocol.Command(fixture.Source, fixture.CallerContext, fixture.CompilerPolicy);

            Check(command.Contains("return_warnings,no_ssa_opt]"));

            Check(!command.Contains("no_copt") && !command.Contains("no_postopt"));

            Check(!Erlang.Differential.CompiledModuleProtocol.Command(fixture.Source).Contains("no_ssa_opt"));

        }



        return Task.CompletedTask;

    }

);

Test(

    "oracle/node-qualified-tuple-spawn-ssa-policy-is-narrow-and-source-preserving",

    () =>

    {

        var fixture = Erlang.Differential.NodeSpawnCases.Modules.Single(fixture => fixture.Name == "erlang-node-spawn-tuple-callback");

        Check(fixture.CompilerPolicy == Erlang.Differential.CompiledModuleCompilerPolicy.DisableSsaOptimization);

        Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(fixture.Source))) == "1FE0A6EB579160174B11A54630FA4BAD787FCEBAA5B616199CBBF5FC8424AD00");

        Check(Erlang.Differential.CompiledModuleCases.All.Count(fixture => fixture.CompilerPolicy != Erlang.Differential.CompiledModuleCompilerPolicy.Default) == 3);

        Check(Erlang.Differential.CompiledModuleProtocol.Command(fixture.Source, fixture.CallerContext, fixture.CompilerPolicy).Contains("return_warnings,no_ssa_opt]"));

        Check(!Erlang.Differential.CompiledModuleProtocol.Command(fixture.Source).Contains("no_ssa_opt"));



        return Task.CompletedTask;

    }

);

Test(

    "oracle/compiled-module-ascii-protocol",

    () =>

{

    string command = Erlang.Differential.CompiledModuleProtocol.Command("-module(unicode_fixture). -export([run/0]). run()->'𐀀'.");

    Check(command.All(character => character <= 127));

    Check(command.Contains("compile:forms"));

    Check(command.Contains("code:load_binary"));

    Check(!command.Contains("erl_eval:exprs"));



    return Task.CompletedTask;

}

);

Test(

    "oracle/compiled-module-repeat-context",

    async () =>

{

    var fixture = Erlang.Differential.CompiledModuleCases.All[0];

    using var first = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

    using var second = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

    Equal(await Erlang.Differential.CompiledModuleExecution.Run(first, fixture.CallerContext), fixture.Expected);

    Equal(await Erlang.Differential.CompiledModuleExecution.Run(second, fixture.CallerContext), fixture.Expected);

    Check(first.CSharpSha256 == second.CSharpSha256);

}

);

Test(

    "oracle/compiled-module-invalid-source",

    () =>

{

    Throws<Erlang.Compiler.CompileException>(() => Erlang.Differential.GeneratedModuleCompiler.Compile("-module(invalid). -export([run/0]). run()-><<1:all>>."));



    return Task.CompletedTask;

}

);



Test(

    "compiler/character-literal/scanner-offsets-and-invalid-escapes",

    () =>

{

    Erlang.Tests.CharacterLiteralScannerContracts.Run();



    return Task.CompletedTask;

}

);

Test("terms/atom-channel-index-concurrent-retention", Erlang.Tests.AtomChannelIndexContracts.Run);

Test(

    "oracle/report-checkpoint-retains-failure-final-and-abort-progress",

    () =>

{

    var checkpoints = new Erlang.Differential.OracleReportCheckpoint();

    Check(checkpoints.ShouldSave(

        0,

        0,

        false,

        null

    ));

    Check(!checkpoints.ShouldSave(

        1,

        0,

        false,

        null

    ));

    Check(!checkpoints.ShouldSave(

        63,

        0,

        false,

        null

    ));

    Check(checkpoints.ShouldSave(

        64,

        0,

        false,

        null

    ));

    Check(checkpoints.ShouldSave(

        65,

        1,

        false,

        null

    ));

    Check(!checkpoints.ShouldSave(

        66,

        1,

        false,

        null

    ));

    Check(checkpoints.ShouldSave(

        67,

        1,

        true,

        null

    ));

    Check(checkpoints.ShouldSave(

        68,

        1,

        false,

        "owned-infrastructure-failure"

    ));



    return Task.CompletedTask;

}

);

Test(Erlang.Tests.PriorityPermissionHostNames.Test, Erlang.Tests.PriorityPermissionHostChecks.Run);

Test(Erlang.Tests.BeamHostCheckNames.Test, Erlang.Tests.BeamHostChecks.Run);



Test(Erlang.Tests.BeamReceiveHostNames.Test, Erlang.Tests.BeamReceiveHostChecks.Run);

Test(Erlang.Tests.BeamClosureHostNames.Test, Erlang.Tests.BeamClosureHostChecks.Run);

Test(Erlang.Tests.MailboxSelectionCheckNames.Test, Erlang.Tests.MailboxSelectionChecks.Run);



Test(Erlang.Tests.ModuleRegistryLeaseCheckNames.Test, Erlang.Tests.ModuleRegistryLeaseChecks.Run);



foreach (var export in exportRegistry.Exports.Where(export => Erlang.Tests.FunctionalMfaContracts.SubprocessContract(export.Module, export.Function, export.Arity) is not null).OrderBy(export => export.Arity))

    Test(

        $"mfa/{export.Module}:{export.Function}/{export.Arity}",

        () => Erlang.Tests.FunctionalMfaContracts.RunSubprocess(Erlang.Tests.FunctionalMfaContracts.SubprocessContract(export.Module, export.Function, export.Arity)!)

    );



Test(Erlang.Tests.BeamPreparedHostNames.Test, Erlang.Tests.BeamPreparedHostChecks.Run);

Test(

    "runtime/exception828/explicit-native-counter-still-transfers",

    Erlang.Tests.PortableExceptionIdentityChecks.NativeCounter

);

Test(Erlang.Tests.VmCallbackLiteralChecks.OrdinaryTest, Erlang.Tests.VmCallbackLiteralChecks.Ordinary);

Test(Erlang.Tests.VmCallbackLiteralChecks.PilotTest, Erlang.Tests.VmCallbackLiteralChecks.Pilot);



Test("runtime/beam/prepared-validation-cache825", Erlang.Tests.PreparedBeamValidationCacheChecks.Run);



Test(Erlang.Tests.BeamOnLoadHostNames.Test, Erlang.Tests.BeamOnLoadHostChecks.Run);



Test(Erlang.Tests.ReferenceResourceHostNames.Test, Erlang.Tests.ReferenceResourceHostChecks.Run);



Test(

    Erlang.Tests.BeamLoaderMfaNames.Prepare,

    () => Erlang.Tests.BeamLoaderMfaChecks.Run(Erlang.Tests.BeamLoaderMfaCase.Prepare)

);

Test(Erlang.Tests.BeamLoaderMfaNames.Query, () => Erlang.Tests.BeamLoaderMfaChecks.Run(Erlang.Tests.BeamLoaderMfaCase.Query));

Test(Erlang.Tests.BeamLoaderMfaNames.Finish, () => Erlang.Tests.BeamLoaderMfaChecks.Run(Erlang.Tests.BeamLoaderMfaCase.Finish));

Test(

    Erlang.Tests.BeamLoaderMfaNames.Callback,

    () => Erlang.Tests.BeamLoaderMfaChecks.Run(Erlang.Tests.BeamLoaderMfaCase.Callback)

);

Test(

    Erlang.Tests.BeamLoaderMfaNames.Finalize,

    () => Erlang.Tests.BeamLoaderMfaChecks.Run(Erlang.Tests.BeamLoaderMfaCase.Finalize)

);

Test(Erlang.Tests.BeamLoaderMfaNames.Load, () => Erlang.Tests.BeamLoaderMfaChecks.Run(Erlang.Tests.BeamLoaderMfaCase.Load));



Test(Erlang.Tests.BeamLoaderMfaNames.AdmissionHost, Erlang.Tests.BeamLoaderMfaChecks.Admission);

Test(Erlang.Tests.BeamLoaderMfaNames.RaceHost, Erlang.Tests.BeamLoaderMfaChecks.Races);

Test(Erlang.Tests.BeamLoaderMfaNames.PaddedHost, Erlang.Tests.BeamLoaderMfaChecks.Padded);

Test(Erlang.Tests.BeamLoaderMfaNames.DirectHost, Erlang.Tests.BeamLoaderMfaChecks.Direct);

Test(Erlang.Tests.BeamLoaderMfaNames.LifecycleHost, Erlang.Tests.BeamLoaderLifecycleChecks.Run);



Test(Erlang.Tests.StaticApplyOnLoadNames.Test, Erlang.Tests.StaticApplyOnLoadChecks.Run);



Test(Erlang.Tests.BeamGzipNativeNames.Test, Erlang.Tests.BeamGzipNativeChecks.Run);



Test(Erlang.Tests.HostDistributionTestNames.Test, Erlang.Tests.HostDistributionChecks.Run);



Test(Erlang.Tests.DistributionPendingTestNames.Test, Erlang.Tests.DistributionPendingChecks.Run);



Test(Erlang.Tests.DistributionPacketTestNames.Test, Erlang.Tests.DistributionPacketChecks.Run);



Test(Erlang.Tests.AtomNameValidationTestNames.Test, Erlang.Tests.AtomNameValidationChecks.Run);

Test(Erlang.Tests.RuntimeNodeIdentityFoundationHostNames.Test, Erlang.Tests.RuntimeNodeIdentityFoundationHostChecks.Run);

Test(Erlang.Tests.RuntimeNodeAdmissionFoundationHostNames.Test, Erlang.Tests.RuntimeNodeAdmissionFoundationHostChecks.Run);

Test(Erlang.Tests.HashIntrinsicHostNames.Test, Erlang.Tests.HashIntrinsicHostChecks.Run);

Test(Erlang.Tests.ProcessInfoLogicalHostNames.Test, Erlang.Tests.ProcessInfoLogicalHostChecks.Run);

Test(

    Erlang.Tests.ErlangHashAllocationControlNames.Test,

    Erlang.Tests.ErlangHashHostChecks.AllocationPositiveControl

);



Test(Erlang.Tests.RuntimeSetNodeHostNames.Test, Erlang.Tests.RuntimeSetNodeHostChecks.Run);

Test(Erlang.Tests.RuntimeNodeTextActivationHostNames.Test, Erlang.Tests.RuntimeNodeTextActivationHostChecks.Run);

Test(Erlang.Tests.ProcessBumpCapHostNames.Test, Erlang.Tests.ProcessBumpCapHostChecks.Run);

Test(Erlang.Tests.RuntimeNodeCreationHostNames.Test, Erlang.Tests.RuntimeNodeCreationHostChecks.Run);

Test(Erlang.Tests.DistributionRegisteredHostNames.Test, Erlang.Tests.DistributionRegisteredHostChecks.Run);

Test(Erlang.Tests.ConnectedDistributionHostNames.Test, Erlang.Tests.ConnectedDistributionHostChecks.Run);

Test(Erlang.Tests.ConnectedIngressHostNames.Test, Erlang.Tests.ConnectedIngressHostChecks.Run);

Test(Erlang.Tests.DistributionRawInputHostNames.Test, Erlang.Tests.DistributionRawInputHostChecks.Run);

Test(Erlang.Tests.DistributionRawSignalHostNames.Test, Erlang.Tests.DistributionRawSignalHostChecks.Run);

Test(Erlang.Tests.DistributionMonitorHostNames.Test, Erlang.Tests.DistributionMonitorHostChecks.Run);

Test(Erlang.Tests.DistributionGroupLeaderHostNames.Test, Erlang.Tests.DistributionGroupLeaderHostChecks.Run);



Test(Erlang.Tests.RuntimeActorDispatchHostNames.Test, Erlang.Tests.RuntimeActorDispatchHostChecks.Run);

Test(Erlang.Tests.GarbageCollectionResultHostNames.Test, Erlang.Tests.GarbageCollectionResultHostChecks.Run);

Test(Erlang.Tests.TraceHookRollbackHostNames.Test, Erlang.Tests.TraceHookRollbackHostChecks.Run);



Test(Erlang.Tests.ProcessInfoDefaultHostNames.Test, Erlang.Tests.ProcessInfoDefaultHostChecks.Run);

Test(Erlang.Tests.ProcessInfoDefaultSubsetHostNames.Test, Erlang.Tests.ProcessInfoDefaultSubsetHostChecks.Run);



Test(Erlang.Tests.DistributionTraceHostNames.Test, Erlang.Tests.DistributionTraceHostChecks.Run);

Test(Erlang.Tests.DistributionSenderHostNames.Test, Erlang.Tests.DistributionSenderHostChecks.Run);

Test(Erlang.Tests.DistributionDeferredReasonHostNames.Test, Erlang.Tests.DistributionDeferredReasonHostChecks.Run);

Test(Erlang.Tests.DeferredOwnerDrainHostNames.Test, Erlang.Tests.DeferredOwnerDrainHostChecks.Run);

Test(Erlang.Tests.DistributionPayloadExitHostNames.Test, Erlang.Tests.DistributionPayloadExitHostChecks.Run);

Test(Erlang.Tests.DistributionTrappedTraceHostNames.Test, Erlang.Tests.DistributionTrappedTraceHostChecks.Run);

Test(Erlang.Tests.DistributionPayloadMonitorHostNames.Test, Erlang.Tests.DistributionPayloadMonitorHostChecks.Run);



Test(Erlang.Tests.DistributionCapacityHostNames.Test, Erlang.Tests.DistributionCapacityHostChecks.Run);



Test(

    Erlang.Tests.DistributionNativePayloadContractHostNames.Test,

    Erlang.Tests.DistributionNativePayloadContractHostChecks.Run

);



Test(Erlang.Tests.DistributionRegisteredInputHostNames.Test, Erlang.Tests.DistributionRegisteredInputHostChecks.Run);



Test(Erlang.Tests.DistributionStatisticsHostNames.Test, Erlang.Tests.DistributionStatisticsHostChecks.Run);



Test(Erlang.Tests.NifBeamOwnerHostNames.Test, Erlang.Tests.NifBeamOwnerHostChecks.Run);



Test(

    Erlang.Tests.AllocatorQueryMailboxHostNames.Test,

    Erlang.Tests.AllocatorQueryMailboxHostChecks.Run

);

Test(

    Erlang.Tests.NativePayloadProviderHostNames.Test,

    Erlang.Tests.NativePayloadProviderHostChecks.Run

);

Test(

    Erlang.Tests.SystemAllocatorPublicHostNames.Test,

    Erlang.Tests.SystemAllocatorPublicHostChecks.Run

);

Test(Erlang.Tests.AllocatorControlTestNames.Test, Erlang.Tests.AllocatorControlChecks.Run);

Test(Erlang.Tests.AllocatorControlTestNames.Carriers, Erlang.Tests.EtsCompressedChecks.VerifyCarriers);
Test(Erlang.Tests.NativeBlockTestNames.RealArrays, Erlang.Tests.NativeBlockChecks.RealArrays);
Test(Erlang.Tests.NativeBlockTestNames.Nif, Erlang.Tests.NativeBlockChecks.Nif);
Test(Erlang.Tests.NativeBlockTestNames.Heap, Erlang.Tests.NativeBlockChecks.Heap);
Test(Erlang.Tests.NativeBlockTestNames.ShrinkCells, Erlang.Tests.NativeBlockChecks.ShrinkCells);
Test(Erlang.Tests.NativeBlockTestNames.Repromotion, Erlang.Tests.NativeBlockChecks.Repromotion);
Test(Erlang.Tests.TupleHeapNames.Calls, Erlang.Tests.TupleHeapChecks.Placement);
Test(Erlang.Tests.TupleHeapNames.FailurePaths, Erlang.Tests.TupleHeapChecks.Recovery);
Test(Erlang.Tests.TupleHeapNames.TailCalls, Erlang.Tests.TupleHeapChecks.Tail);
Test(Erlang.Tests.TupleHeapNames.Aliases, Erlang.Tests.TupleHeapChecks.Sharing);
Test(Erlang.Tests.TupleHeapNames.Frames, Erlang.Tests.TupleHeapChecks.ApplyStack);
Test(Erlang.Tests.TupleHeapNames.Maximum, Erlang.Tests.TupleHeapChecks.Limits);
Test(Erlang.Tests.TupleHeapNames.Admission, Erlang.Tests.TupleHeapChecks.Promotion);
Test(Erlang.Tests.TupleHeapNames.MatureCases, Erlang.Tests.TupleHeapChecks.MatureLimits);
Test(Erlang.Tests.NativeBlockTestNames.Binary, Erlang.Tests.NativeBlockChecks.Binary);
Test(Erlang.Tests.NativeBlockTestNames.SearchStorage, Erlang.Tests.NativeBlockChecks.SearchStorage);
Test(Erlang.Tests.NativeBlockTestNames.Timer, Erlang.Tests.NativeBlockChecks.Timer);
Test(Erlang.Tests.NativeBlockTestNames.Persistent, Erlang.Tests.NativeBlockChecks.Persistent);
Test(Erlang.Tests.NativeBlockTestNames.Parallel, Erlang.Tests.NativeBlockChecks.Concurrent);

Test(Erlang.Tests.ClrMemoryPublicHostNames.Test, Erlang.Tests.ClrMemoryPublicHostChecks.Run);



Test(Erlang.Tests.SpawnPriorityTestNames.AllReadyOrder, Erlang.Tests.SpawnPriorityAdmissionHostChecks.AllReadyPriorityOrder);

Test(

    Erlang.Tests.SpawnPriorityTestNames.EscapedRegisteredCallback,

    Erlang.Tests.SpawnPriorityGuestReentryHostChecks.EscapedCallbackMustReadmitOwner

);

Test(

    Erlang.Tests.SpawnPriorityTestNames.SynchronousTurnBorrow,

    Erlang.Tests.SpawnPrioritySynchronousBorrowHostChecks.SameTurnCallbackStaysSynchronous

);

Test(

    Erlang.Tests.SpawnPriorityTestNames.LowLogicalEpochs,

    Erlang.Tests.SpawnPriorityEpochHostChecks.LowPaysOncePerLogicalReduction

);

Test(

    Erlang.Tests.SpawnPriorityTestNames.WaitingHighCapacity,

    Erlang.Tests.SpawnPriorityWaitingHostChecks.WaitingHighDoesNotHoldCapacity

);

Test(

    Erlang.Tests.SpawnPriorityTestNames.QueuedPriorityChange,

    Erlang.Tests.SpawnPriorityQueuedChangeHostChecks.ReprioritizesAlreadyQueuedOwner

);

Test(

    Erlang.Tests.SpawnPriorityTestNames.HaltCleanup,

    Erlang.Tests.SpawnPriorityRetirementHostChecks.HaltSettlesEscapedCallbackWithoutInvokingTarget

);

Test(

    Erlang.Tests.SpawnPriorityTestNames.KilledOwnerRetirement,

    Erlang.Tests.SpawnPriorityRetirementHostChecks.KilledOwnerStillSettlesQueuedCleanup

);



foreach (var fixture in Erlang.Differential.SchedulerAffinityCases.Modules)

{

    Test(

        Erlang.Tests.SchedulerAffinityTestNames.CompiledPrefix + fixture.Name,

        async () =>

    {

        using var artifact = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

        if (fixture.ExpectedStandardOutputHex is not null || fixture.ExpectedStandardErrorHex is not null)

        {

            var captured = await Erlang.Differential.CompiledModuleExecution.RunCaptured(artifact, fixture.CallerContext);

            Equal(captured.Result, fixture.Expected);

            Check(Erlang.Differential.CompiledStandardOutputContract.Matches(fixture, captured.StandardOutputHex, captured.StandardErrorHex));

        }

        else

            Equal(await Erlang.Differential.CompiledModuleExecution.Run(artifact, fixture.CallerContext), fixture.Expected);

        Check(artifact.CSharpSha256.Length == 64);

    }

    );

}



Test(

    Erlang.Tests.SchedulerAffinityTestNames.First,

    Erlang.Tests.SchedulerAffinityHostChecks.FirstInstructionAndMigration

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Park,

    Erlang.Tests.SchedulerAffinityHostChecks.OfflineChildParksAndResumes

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Init,

    Erlang.Tests.SchedulerInitializerHostChecks.MailboxReadmissionAndRecursiveConfigure

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Retire,

    Erlang.Tests.SchedulerInitializerHostChecks.RetirementWaitsForGuestThenInitializer

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Invalid,

    Erlang.Tests.SchedulerPublicApiHostChecks.InvalidValuesPreserveBindingAndOnlineCount

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Public,

    Erlang.Tests.SchedulerPublicApiHostChecks.QueriesAndAllLocalSpawnOptionForms

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Granted,

    Erlang.Tests.SchedulerOnlineConcurrentHostChecks.ParkedGrantedHeadDefersGuestKillUntilAdministrativeRetirement

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Active,

    Erlang.Tests.SchedulerOnlineConcurrentHostChecks.ActiveCancellationCannotAdvanceBeforeQuiescence

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Queued,

    Erlang.Tests.SchedulerOnlineConcurrentHostChecks.CanceledQueuedWaiterDoesNotStallSuccessor

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.GuestKill,

    Erlang.Tests.SchedulerOfflineGuestExitHostChecks.PendingKillIsAdmittedOnlyAfterLaneReturnsOnline

);

Test(

    Erlang.Tests.SchedulerAffinityTestNames.Offline,

    Erlang.Tests.SchedulerOfflineRetirementHostChecks.RunningParksPendingGuestKillAndRetirementSeparatelyJoinsCleanup

);



foreach (var fixture in Erlang.Differential.SizeErrorCases.Modules)

{

    Test(

        "oracle/compiled-module/" + fixture.Name,

        async () =>

    {

        using var artifact = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

        if (fixture.ExpectedStandardOutputHex is not null || fixture.ExpectedStandardErrorHex is not null)

        {

            var captured = await Erlang.Differential.CompiledModuleExecution.RunCaptured(artifact, fixture.CallerContext);

            Equal(captured.Result, fixture.Expected);

            Check(Erlang.Differential.CompiledStandardOutputContract.Matches(fixture, captured.StandardOutputHex, captured.StandardErrorHex));

        }

        else

            Equal(await Erlang.Differential.CompiledModuleExecution.Run(artifact, fixture.CallerContext), fixture.Expected);

        Check(artifact.CSharpSha256.Length == 64);

    }

    );

}



Test(Erlang.Tests.BacktraceDepthHostNames.Test, Erlang.Tests.BacktraceDepthHostChecks.IndependentRuntimes);

Test(

    Erlang.Tests.SizeErrorHostTestNames.Identity,

    Erlang.Tests.CommonErrorCaptureHostChecks.RunIdentityRollbackAndAsyncSnapshot

);

Test(

    Erlang.Tests.SizeErrorHostTestNames.Fallback,

    Erlang.Tests.CommonErrorCaptureHostChecks.RunUncapturedFallbackAndPriorHost

);

Test(Erlang.Tests.SizeErrorHostTestNames.ConfiguredLoadNif, Erlang.Tests.SourceLoadNifHostChecks.RunCommonFailureCapture);



Test(Erlang.Tests.SizeErrorHostTestNames.Reinstall, Erlang.Tests.CommonPreloadedReinstallHostChecks.Run);

Test(Erlang.Tests.SizeErrorHostTestNames.Lambda, Erlang.Tests.CommonLambdaHandlerCaptureHostChecks.Run);



Test(Erlang.Tests.CleanupStealingHostNames.Test, Erlang.Tests.CleanupStealingHostChecks.Run);



Test(

    Erlang.Tests.NifNativeDefaultRouteHostNames.Test,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeDefaultRouteHostEntry.Run

);



Test(

    Erlang.Tests.NifNativeDefaultRouteHostNames.FilenameTest,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeDefaultRouteHostEntry.Filename

);



foreach (var fixture in Erlang.Tests.RuntimeIncrementCompiledCases.Modules)

{

    Test(

        Erlang.Tests.RuntimeIncrementCompiledCases.TestPrefix + fixture.Name,

        async () =>

    {

        using var artifact = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

        if (fixture.ExpectedStandardOutputHex is not null || fixture.ExpectedStandardErrorHex is not null)

        {

            var captured = await Erlang.Differential.CompiledModuleExecution.RunCaptured(artifact, fixture.CallerContext);

            Equal(captured.Result, fixture.Expected);

            Check(Erlang.Differential.CompiledStandardOutputContract.Matches(fixture, captured.StandardOutputHex, captured.StandardErrorHex));

        }

        else

            Equal(await Erlang.Differential.CompiledModuleExecution.Run(artifact, fixture.CallerContext), fixture.Expected);

        Check(artifact.CSharpSha256.Length == 64);

    }

    );

}



Test(Erlang.Tests.RuntimeOptionRegistrationNames.FullSweep, Erlang.Tests.FullSweepHostChecks.Run);

Test(Erlang.Tests.RuntimeReductionHostNames.Test, Erlang.Tests.RuntimeReductionHostChecks.Run);

Test(Erlang.Tests.RemoteMonitorOptionNames.SpawnTest, Erlang.Tests.RemoteMonitorOptionHostChecks.RunSpawnOpt);

Test(Erlang.Tests.RemoteMonitorOptionNames.RequestTest, Erlang.Tests.RemoteMonitorOptionHostChecks.RunSpawnRequest);

Test(Erlang.Tests.RuntimeOptionRegistrationNames.Queued, Erlang.Tests.SchedulerStatisticsHostChecks.QueuedOwnerOnce);

Test(Erlang.Tests.RuntimeOptionRegistrationNames.Offline, Erlang.Tests.SchedulerStatisticsHostChecks.OfflineLaneOrder);

Test(Erlang.Tests.RuntimeOptionRegistrationNames.Initializer, Erlang.Tests.SchedulerStatisticsHostChecks.InitializerExcluded);



Test(Erlang.Tests.BusyPortMonitorHostNames.ConfigurationTest, Erlang.Tests.BusyPortMonitorHostChecks.Configuration);

Test(Erlang.Tests.BusyPortMonitorHostNames.SuspensionTest, Erlang.Tests.BusyPortMonitorHostChecks.Run);

Test(Erlang.Tests.BusyPortCancellationHostNames.Test, Erlang.Tests.BusyPortMonitorHostChecks.QueuedCommandCancellation);



Test(Erlang.Tests.PortWaitCancellationHostNames.Info, Erlang.Tests.BusyPortMonitorHostChecks.QueuedInfoCancellation);

Test(Erlang.Tests.PortWaitCancellationHostNames.InfoItem, Erlang.Tests.BusyPortMonitorHostChecks.QueuedInfoItemCancellation);

Test(Erlang.Tests.PortWaitCancellationHostNames.Close, Erlang.Tests.BusyPortMonitorHostChecks.QueuedCloseCancellation);



foreach (var fixture in Erlang.Tests.RuntimeIncrementCompiledCases.NativeHostModules)

{

    Test(

        Erlang.Tests.RuntimeIncrementCompiledCases.TestPrefix + fixture.Name,

        async () =>

    {

        using var artifact = Erlang.Differential.GeneratedModuleCompiler.Compile(fixture.Source);

        if (fixture.ExpectedStandardOutputHex is not null || fixture.ExpectedStandardErrorHex is not null)

        {

            var captured = await Erlang.Differential.CompiledModuleExecution.RunCaptured(artifact, fixture.CallerContext);

            Equal(captured.Result, fixture.Expected);

            Check(Erlang.Differential.CompiledStandardOutputContract.Matches(fixture, captured.StandardOutputHex, captured.StandardErrorHex));

        }

        else

            Equal(await Erlang.Differential.CompiledModuleExecution.Run(artifact, fixture.CallerContext), fixture.Expected);

        Check(artifact.CSharpSha256.Length == 64);

    }

    );

}



Test(Erlang.Tests.NifArrayCallbackHostNames.Empty, NifNativeBackend::Erlang.NifNativeBackend.NifNativeArrayHostEntry.Empty);

Test(Erlang.Tests.NifArrayCallbackHostNames.Order, NifNativeBackend::Erlang.NifNativeBackend.NifNativeArrayHostEntry.Order);

Test(Erlang.Tests.NifArrayCallbackHostNames.Limits, NifNativeBackend::Erlang.NifNativeBackend.NifNativeArrayHostEntry.Limits);

Test(

    Erlang.Tests.NifArrayCallbackHostNames.Containment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeArrayHostEntry.Containment

);

Test(Erlang.Tests.RemoteSpawnMetadataHostNames.ParserTest, Erlang.Tests.RemoteSpawnMetadataHostChecks.ParserMetadata);

Test(Erlang.Tests.RemoteSpawnMetadataHostNames.AsyncTest, Erlang.Tests.RemoteSpawnMetadataHostChecks.ConnectedAsync);

Test(Erlang.Tests.RemoteSpawnMetadataHostNames.PriorityTest, Erlang.Tests.RemoteSpawnMetadataHostChecks.PriorityDuplicates);

Test(

    "runtime/nif-load-reason-original-five-controls",

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLoadReasonHostEntry.Run

);



Test(

    Erlang.Tests.NifTypeCallbackHostNames.Classification,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeTypeHostEntry.Classification

);

Test(

    Erlang.Tests.NifTypeCallbackHostNames.EnvironmentIndependence,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeTypeHostEntry.EnvironmentIndependence

);

Test(

    Erlang.Tests.NifTypeCallbackHostNames.ListCells,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeTypeHostEntry.ListCells

);

Test(

    Erlang.Tests.NifTypeCallbackHostNames.Containment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeTypeHostEntry.Containment

);



Test(

    Erlang.Tests.NifNumericCallbackHostNames.IntegerGetters,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeNumericHostEntry.IntegerGetters

);



Test(

    Erlang.Tests.NifNumericCallbackHostNames.IntegerBuilders,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeNumericHostEntry.IntegerBuilders

);



Test(

    Erlang.Tests.NifNumericCallbackHostNames.Doubles,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeNumericHostEntry.Doubles

);



Test(

    Erlang.Tests.NifNumericCallbackHostNames.EnvironmentAndContainment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeNumericHostEntry.EnvironmentAndContainment

);



Test(

    Erlang.Tests.NifSequenceTextCallbackHostNames.TupleLifetime,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeSequenceTextHostEntry.TupleLifetime

);



Test(

    Erlang.Tests.NifSequenceTextCallbackHostNames.ListLengths,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeSequenceTextHostEntry.ListLengths

);



Test(

    Erlang.Tests.NifSequenceTextCallbackHostNames.Atoms,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeSequenceTextHostEntry.Atoms

);



Test(

    Erlang.Tests.NifSequenceTextCallbackHostNames.Strings,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeSequenceTextHostEntry.Strings

);



Test(

    Erlang.Tests.NifSequenceTextCallbackHostNames.InvocationOwnership,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeSequenceTextHostEntry.InvocationOwnership

);



Test(

    Erlang.Tests.NifSequenceTextCallbackHostNames.Containment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeSequenceTextHostEntry.Containment

);





Test(

    Erlang.Tests.NifLegacyStringCallbackHostNames.Latin1,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLegacyStringHostEntry.Latin1

);



Test(

    Erlang.Tests.NifLegacyStringCallbackHostNames.Utf8,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLegacyStringHostEntry.Utf8

);



Test(

    Erlang.Tests.NifLegacyStringCallbackHostNames.LongInputs,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLegacyStringHostEntry.LongInputs

);



Test(

    Erlang.Tests.NifLegacyStringCallbackHostNames.Termination,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLegacyStringHostEntry.Termination

);



Test(

    Erlang.Tests.NifLegacyStringCallbackHostNames.RejectedUtf8,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLegacyStringHostEntry.RejectedUtf8

);



Test(

    Erlang.Tests.NifLegacyStringCallbackHostNames.EnvironmentAndContainment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLegacyStringHostEntry.EnvironmentAndContainment

);





Test(

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBoundIndependent712HostNames.Case,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBoundIndependent712HostEntry.Run

);



Test(

    Erlang.Tests.NifImmediateCallbackHostNames.Getter,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeImmediateHostEntry.Getter

);

Test(

    Erlang.Tests.NifImmediateCallbackHostNames.Ownership,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeImmediateHostEntry.Ownership

);

Test(

    Erlang.Tests.NifImmediateCallbackHostNames.Containment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeImmediateHostEntry.Containment

);





Test(

    Erlang.Tests.NifLinuxImmediateHostNames.Boundaries,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLinuxImmediateHostEntry.Boundaries

);

Test(

    Erlang.Tests.NifLinuxImmediateHostNames.Ownership,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLinuxImmediateHostEntry.Ownership

);

Test(

    Erlang.Tests.NifLinuxImmediateHostNames.Containment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeLinuxImmediateHostEntry.Containment

);





Test(

    Erlang.Tests.NifBridgeFixedHostNames.Layout,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBridgeFixedHostEntry.Layout

);

Test(

    Erlang.Tests.NifBridgeFixedHostNames.LongWidth,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBridgeFixedHostEntry.LongWidth

);

Test(

    Erlang.Tests.NifBridgeFixedHostNames.CompoundTerms,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBridgeFixedHostEntry.CompoundTerms

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.Inspection,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.Inspection

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.Iolists,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.Iolists

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.AllocationAcrossCalls,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.AllocationAcrossCalls

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.ReadonlyReallocation,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.ReadonlyReallocation

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.DeferredComposites,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.DeferredComposites

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.SubviewLifetimes,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.SubviewLifetimes

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.ExceptionalCleanup,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.ExceptionalCleanup

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.ExceptionGraph,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.ExceptionGraph

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.DeepGraph,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.DeepGraph

);



Test(

    Erlang.Tests.NifBinaryCallbackHostNames.Containment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeBinaryHostEntry.Containment

);





Test(

    Erlang.Tests.NifComparisonReferenceHostNames.Ordering,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeComparisonHostEntry.Ordering

);



Test(

    Erlang.Tests.NifComparisonReferenceHostNames.ExactEquality,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeComparisonHostEntry.ExactEquality

);



Test(

    Erlang.Tests.NifComparisonReferenceHostNames.PendingReads,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeComparisonHostEntry.PendingReads

);



Test(

    Erlang.Tests.NifComparisonReferenceHostNames.ReferenceUniqueness,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeComparisonHostEntry.ReferenceUniqueness

);



Test(

    Erlang.Tests.NifComparisonReferenceHostNames.OwnershipBoundaries,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeComparisonHostEntry.OwnershipBoundaries

);



Test(

    Erlang.Tests.NifCompletionHostNames.MapSizeShapeAndOutput,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapSizeHostEntry.ShapeAndOutput

);



Test(

    Erlang.Tests.NifCompletionHostNames.MapSizePureEnvironment,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapSizeHostEntry.PureEnvironment

);



Test(

    Erlang.Tests.NifCompletionHostNames.MapSizeOwnerLifetime,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapSizeHostEntry.OwnerLifetime

);



Test(

    Erlang.Tests.NifCompletionHostNames.ReferenceEnvironmentLifetime,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeReferenceEnvironmentHostEntry.Lifetime

);



Test(

    Erlang.Tests.NifCompletionHostNames.ReferenceForeignThreads,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeReferenceEnvironmentHostEntry.ForeignThreads

);



Test(

    Erlang.Tests.NifCompletionHostNames.ReferenceCounterBoundaries,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeReferenceCounterHostEntry.Boundaries

);



Test(

    Erlang.Tests.NifCompletionHostNames.ReferenceCounterConcurrentBoundaries,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeReferenceCounterHostEntry.ConcurrentBoundaries

);



IReadOnlyList<(string Name, Func<Task> Body)> selectedTests;

Test(

    Erlang.Tests.NifCompletionHostNames.CapsuleMetadata,

    NifNativeBackend::Erlang.NifNativeBackend.NifNativeElfCapsuleHostEntry.Metadata

);



try

{

    Test(Erlang.Tests.ProplistStackHostNames.Test, Erlang.Tests.ProplistStackHostChecks.Run);

    tests = tests.OrderBy(test => Erlang.Tests.ProplistGetValueMfaContracts.OwnsTest(test.Name)).ToList();

    Test(Erlang.Tests.ProplistFamilyTestNames.DirectTest, Erlang.Tests.ProplistFamilyHostChecks.Direct);

    Test(Erlang.Tests.ProplistFamilyTestNames.CompiledTest, Erlang.Tests.ProplistFamilyHostChecks.Compiled);

    Test(Erlang.Tests.ProplistFamilyTestNames.AstTest, Erlang.Tests.ProplistContinuationHostChecks.Ast);

    Test(Erlang.Tests.ProplistFamilyTestNames.SafetyTest, Erlang.Tests.ProplistContinuationHostChecks.Runtime);

    Test(Erlang.Tests.ProplistFamilyTestNames.ProperTest, Erlang.Tests.ProplistFamilyHistoryHostChecks.Proper);

    Test(Erlang.Tests.ProplistFamilyTestNames.UnfoldTest, Erlang.Tests.ProplistFamilyHistoryHostChecks.Unfold);

    Test(Erlang.Tests.ProplistFamilyTestNames.CompactTest, Erlang.Tests.ProplistFamilyHistoryHostChecks.Compact);

    Test(Erlang.Tests.ProplistFamilyTestNames.DeleteTest, Erlang.Tests.ProplistFamilyHistoryHostChecks.Delete);

    Test(Erlang.Tests.ProplistFamilyTestNames.CancellationTest, Erlang.Tests.ProplistFamilyHistoryHostChecks.Cancellation);

    Test(Erlang.Tests.ProplistIteratorTestNames.Test, Erlang.Tests.ProplistIteratorHostChecks.Run);

    Test(Erlang.Tests.ProplistHashHostNames.HashTest, Erlang.Tests.ProplistInternalHashHostChecks.NativeVectors);

    Test(Erlang.Tests.ProplistHashHostNames.CursorTest, Erlang.Tests.ProplistRawHamtCursorHostChecks.IntegerAndBinaryStates);

    Test(Erlang.Tests.ProplistOwnCursorNames.DomainsTest, Erlang.Tests.ProplistOwnCursorDomainHostChecks.Run);

    Test(Erlang.Tests.ProplistOwnCursorNames.LifetimesTest, Erlang.Tests.ProplistOwnCursorLifetimeHostChecks.Run);

    Test(Erlang.Tests.ProplistOwnCursorNames.CollisionsTest, Erlang.Tests.ProplistOwnCursorCollisionHostChecks.Run);

    Test(Erlang.Tests.ProplistOwnCursorNames.CompilerTest, Erlang.Tests.ProplistOwnCursorCompilerHostChecks.Run);

    Test(Erlang.Tests.ProplistOwnCursorNames.AliasTest, Erlang.Tests.ProplistOwnCursorAliasHostChecks.CountSensitive);



    Test(Erlang.Tests.QueueEndsHostNames.Representation, Erlang.Tests.QueueEndsHostChecks.Representation);

    Test(Erlang.Tests.QueueEndsHostNames.Improper, Erlang.Tests.QueueEndsHostChecks.ImproperLists);

    Test(Erlang.Tests.QueueEndsHostNames.Compiled, Erlang.Tests.QueueEndsHostChecks.Compiled);

    Test(Erlang.Tests.QueueHigherHostNames.CallbackOrder, Erlang.Tests.QueueHigherHostChecks.CallbackOrderAndImproperEvaluation);

    Test(Erlang.Tests.QueueHigherCooperativeHostNames.Test, Erlang.Tests.QueueHigherCooperativeHostChecks.Run);

    Test(Erlang.Tests.QueueCallbackRegressionNames.Test, Erlang.Tests.QueueCallbackRegressionHostChecks.Run);

    Test(Erlang.Tests.StaticApplyRegressionNames.Test, Erlang.Tests.StaticApplyRegressionHostChecks.Run);

    Test(Erlang.Tests.BinarySearchHostNames.ResourceTest, Erlang.Tests.BinarySearchResourceHostChecks.Run);

    Test(Erlang.Tests.BinarySearchHostNames.OptionsTest, Erlang.Tests.BinarySearchOptionsHostChecks.Run);

    Test(Erlang.Tests.BinarySearchHostNames.CooperativeTest, Erlang.Tests.BinarySearchCooperativeHostChecks.Run);

    Test(Erlang.Tests.BinarySearchHostNames.CompiledTest, Erlang.Tests.BinarySearchCompiledHostChecks.Run);

    Test(Erlang.Tests.BinaryWrappersHostNames.CallbackEffects, Erlang.Tests.BinaryWrappersHostChecks.CallbackEffectsAndOptions);

    Test(Erlang.Tests.BinaryPrimitiveHostNames.Cooperative, Erlang.Tests.BinaryPrimitiveCooperativeHostChecks.Run);

    Test(

        Erlang.Tests.BinaryWrapperBackingHostNames.Test,

        Erlang.Tests.BinaryWrapperBackingHostChecks.JoinBackingAndCallbackContext

    );

    Test(Erlang.Tests.BinaryPrimitiveHostNames.Storage, Erlang.Tests.BinaryPrimitiveHostChecks.Storage);

    Test(Erlang.Tests.BinaryInsertHostNames.Test, Erlang.Tests.BinaryInsertHostChecks.Run);

    Test(Erlang.Tests.QueueMemberHostNames.Test, Erlang.Tests.QueueMemberHostChecks.Run);

    Test(Erlang.Tests.QueueCustodyNames.Test, Erlang.Tests.QueueCustodyChecks.Sharing);

    Test(Erlang.Tests.QueueCustodyNames.DiscoveryTest, Erlang.Tests.QueueCustodyChecks.Discovery);

    Test(Erlang.Tests.QueueCoreHostNames.Representation, Erlang.Tests.QueueCoreHostChecks.Representation);

    Test(Erlang.Tests.QueueCoreHostNames.ImproperLists, Erlang.Tests.QueueCoreHostChecks.ImproperLists);

    Test(Erlang.Tests.QueueCoreHostNames.Ordering, Erlang.Tests.QueueCoreHostChecks.Ordering);



    Test(Erlang.Tests.QueueCooperativeHostNames.Test, Erlang.Tests.QueueCooperativeHostChecks.Run);



    Test(Erlang.Tests.SizeSourceLocationHostNames.TestName, Erlang.Tests.SizeSourceLocationHostChecks.Run);



    Test(Erlang.Tests.DynamicApplyHostNames.Test, Erlang.Tests.DynamicApplyHostChecks.Run);



    Test(Erlang.Tests.SourceBifContinuationHostNames.Test, Erlang.Tests.SourceBifContinuationHostChecks.Run);



    Test(Erlang.Tests.OrdsetCoreHostNames.Test, Erlang.Tests.OrdsetCoreHostChecks.Run);



    Test(Erlang.Tests.BoundedBifHostNames.TestName, Erlang.Tests.BoundedBifHostChecks.Run);



    Test(Erlang.Tests.OrdsetFullHostNames.Test, Erlang.Tests.OrdsetFullHostChecks.Run);



    Test(Erlang.Tests.NumericSourceContractHostNames.Test, Erlang.Tests.NumericSourceContractHostChecks.Run);



    Test(Erlang.Tests.NumericSmallParseHostNames.Test, Erlang.Tests.NumericSmallParseHostChecks.Run);



    Test(Erlang.Tests.MapFunKeyOrderHostNames.TestName, Erlang.Tests.MapFunKeyOrderHostChecks.Run);



    Test(Erlang.Tests.OrdsetListsDispatchHostNames.Test, Erlang.Tests.OrdsetListsDispatchHostChecks.Run);

    Test(Erlang.Tests.OrdsetFoldFilterHostNames.LateTest, Erlang.Tests.OrdsetFoldFilterHostChecks.LateFailures);

    Test(Erlang.Tests.OrdsetFoldFilterHostNames.IdentityTest, Erlang.Tests.OrdsetFoldFilterHostChecks.IdentityAsync);

    Test(Erlang.Tests.OrdsetFoldFilterHostNames.DeepTest, Erlang.Tests.OrdsetFoldFilterHostChecks.Deep);

    Test(Erlang.Tests.OrdsetFoldFilterHostNames.CancellationTest, Erlang.Tests.OrdsetFoldFilterHostChecks.Cancellation);

    Test(Erlang.Tests.NumericMapEqualityHostNames.TestName, Erlang.Tests.NumericMapEqualityHostChecks.Run);

    Test(Erlang.Tests.HamtNumericEqualityHostNames.Test, Erlang.Tests.HamtNumericEqualityHostChecks.Run);

    Test(

        Erlang.Tests.LocalFunctionCreatorHostNames.CanonicalizationTest,

        Erlang.Tests.LocalFunctionCreatorHostChecks.Canonicalization

    );

    Test(Erlang.Tests.LocalFunctionCreatorHostNames.ValidationTest, Erlang.Tests.LocalFunctionCreatorHostChecks.Validation);



    Test(Erlang.Tests.OperatorSourceLocationHostNames.Test, Erlang.Tests.OperatorSourceLocationHostChecks.Run);



    Test(Erlang.Tests.ListUniqueSourceHostNames.TestName, Erlang.Tests.ListUniqueSourceHostChecks.Run);

    Test(Erlang.Tests.ListUniqueSortSourceHostNames.IdentityTest, Erlang.Tests.ListUniqueSortSourceHostChecks.Identity);

    Test(Erlang.Tests.ListUniqueSortSourceHostNames.MalformedTest, Erlang.Tests.ListUniqueSortSourceHostChecks.Malformed);

    Test(Erlang.Tests.ListUniqueSortSourceHostNames.DeepTest, Erlang.Tests.ListUniqueSortSourceHostChecks.Deep);

    Test(Erlang.Tests.ListUniqueSortSourceHostNames.ReverseTest, Erlang.Tests.ListUniqueSortSourceHostChecks.DynamicReverse);



    foreach (string scenario in Erlang.Tests.BeamTryHostCaseNames.Ordered)

    {

        string selected = scenario;

        Test(

            Erlang.Tests.BeamTryHostNames.Prefix + selected,

            () => Erlang.Tests.BeamTryHostChecks.Run(selected)

        );

    }



    Test(Erlang.Tests.BeamTryLifecycleHostNames.NormalTest, Erlang.Tests.BeamTryLifecycleHostChecks.Normal);



    Test(Erlang.Tests.BeamTryLifecycleHostNames.ErlangTest, Erlang.Tests.BeamTryLifecycleHostChecks.ErlangException);



    Test(Erlang.Tests.BeamTryLifecycleHostNames.ClrTest, Erlang.Tests.BeamTryLifecycleHostChecks.ClrFailure);



    Test(Erlang.Tests.BeamTryLifecycleHostNames.CancellationTest, Erlang.Tests.BeamTryLifecycleHostChecks.Cancellation);



    Test(Erlang.Tests.BeamTryExtensionHostNames.AsyncTest, Erlang.Tests.BeamTryExtensionHostChecks.AsyncErlangFailure);

    Test(Erlang.Tests.BeamTryExtensionHostNames.TailErrorsTest, Erlang.Tests.BeamTryExtensionHostChecks.TailErrors);

    Test(Erlang.Tests.BeamTryExtensionHostNames.TailReturnTest, Erlang.Tests.BeamTryExtensionHostChecks.TailReturn);



    Test(Erlang.Tests.HaltElectionHostNames.Test, Erlang.Tests.HaltElectionHostChecks.Run);



    Test(Erlang.Tests.BeamTupleSelectHostNames.Branches, Erlang.Tests.BeamTupleSelectHostChecks.Branches);

    Test(Erlang.Tests.BeamTupleSelectHostNames.Rejections, Erlang.Tests.BeamTupleSelectHostChecks.Rejections);

    Test(Erlang.Tests.BeamTupleSelectHostNames.Receive, Erlang.Tests.BeamTupleSelectHostChecks.Receive);



    Test(Erlang.Tests.BeamApplyHostNames.Calls, Erlang.Tests.BeamApplyHostChecks.Calls);

    Test(Erlang.Tests.BeamApplyHostNames.Errors, Erlang.Tests.BeamApplyHostChecks.Errors);



    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CasePositionAndClear,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.PositionAndClear

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CaseRemovalAndExpiration,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.RemovalAndExpiration

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CaseInvalidAndForeign,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.InvalidAndForeign

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CasePassExpiration,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.PassExpiration

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CaseDuplicateBindingRefused,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.DuplicateBindingRefused

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CaseControlOnlyWait,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.ControlOnlyWait

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CasePriorityRefusalBeforeUse,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.PriorityRefusalBeforeUse

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CasePriorityRefusalAfterAwait,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.PriorityRefusalAfterAwait

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CaseDeferredPhysicalOrder,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.DeferredPhysicalOrder

    );

    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CaseDeferredPriorityRefused,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.DeferredPriorityRefused

    );



    Test(

        Erlang.Tests.MailboxReceiveMarkerHostNames.CasePriorityRefusalAfterExecutionWait,

        Erlang.Tests.MailboxReceiveMarkerHostChecks.PriorityRefusalAfterExecutionWait

    );



    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseSlotLayout, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.SlotLayout);

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseStorageIdentity,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.StorageIdentity

    );

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseReadRefusals, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.ReadRefusals);

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseLiveRoots, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.LiveRoots);

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseBindTypes, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.BindTypes);

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseOperandRoles, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.OperandRoles);

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseConsumerLeaks,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.ConsumerLeaks

    );

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseJoinKinds, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.JoinKinds);

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseCallClobber, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.CallClobber);

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseTimeoutClobber,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.TimeoutClobber

    );

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseTrimFlow, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.TrimFlow);

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseHandlerOverlap,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.HandlerOverlap

    );

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseReceiveSelected,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.ReceiveSelected

    );

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseReceiveTimedOut,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.ReceiveTimedOut

    );

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseRejectedScratch,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.RejectedScratch

    );

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseReceiveTryRefused,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.ReceiveTryRefused

    );

    Test(Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseGcRoots, Erlang.Tests.BeamReceiveMarkerTypeHostChecks.GcRoots);

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseMissingReserve,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.MissingReserve

    );

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseClearBeforeRejection,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.ClearBeforeRejection

    );

    Test(

        Erlang.Tests.BeamReceiveMarkerTypeHostNames.CaseClearThenExtract,

        Erlang.Tests.BeamReceiveMarkerTypeHostChecks.ClearThenExtract

    );



    Test(Erlang.Tests.BeamOrdsetsCoreHostNames.Case, Erlang.Tests.BeamOrdsetsCoreHostChecks.Run);



    Test(Erlang.Tests.BeamLiteralExportHostNames.Pointer, Erlang.Tests.BeamLiteralExportHostChecks.Pointer);

    Test(Erlang.Tests.BeamLiteralExportHostNames.Interning, Erlang.Tests.BeamLiteralExportHostChecks.Interning);

    Test(Erlang.Tests.BeamLiteralExportHostNames.General, Erlang.Tests.BeamLiteralExportHostChecks.GeneralPolicy);

    Test(Erlang.Tests.BeamLiteralExportHostNames.Malformed, Erlang.Tests.BeamLiteralExportHostChecks.Malformed);

    Test(Erlang.Tests.BeamLiteralExportHostNames.Local, Erlang.Tests.BeamLiteralExportHostChecks.LocalStillRequiresFactory);



    Test(Erlang.Tests.BeamBinaryHostNames.CaseStorage, Erlang.Tests.BeamBinaryHostChecks.Storage);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseStartAlias, Erlang.Tests.BeamBinaryHostChecks.StartAlias);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseCursorConsumption, Erlang.Tests.BeamBinaryHostChecks.CursorConsumption);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseTailAlias, Erlang.Tests.BeamBinaryHostChecks.TailAlias);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseIntegerTruncation, Erlang.Tests.BeamBinaryHostChecks.IntegerTruncation);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseBinaryAll, Erlang.Tests.BeamBinaryHostChecks.BinaryAll);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseStringRange, Erlang.Tests.BeamBinaryHostChecks.StringRange);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseMalformedShapes, Erlang.Tests.BeamBinaryHostChecks.MalformedShapes);

    Test(Erlang.Tests.BeamBinaryHostNames.CaseContextFlow, Erlang.Tests.BeamBinaryHostChecks.ContextFlow);



    foreach (var group in Erlang.Tests.BeamOrdsetsFamilyHostNames.Groups)

        Test(group.Case, () => Erlang.Tests.BeamOrdsetsFamilyHostChecks.Run(group.Group));



    Test("serialization/flatmap382/opposing-unique-native-golden", Erlang.Tests.FlatMapEtfHostChecks.OpposingUniqueNativeGolden);

    Test("serialization/flatmap382/exact-numeric-bindings", Erlang.Tests.FlatMapEtfHostChecks.ExactNumericBindings);

    Test("serialization/flatmap382/equal-old-unique-distinct-code", Erlang.Tests.FlatMapEtfHostChecks.EqualOldUniqueDistinctCode);

    Test("serialization/flatmap382/deterministic-baseline", Erlang.Tests.FlatMapEtfHostChecks.DeterministicBaseline);

    Test("serialization/flatmap382/cardinality-boundaries", Erlang.Tests.FlatMapEtfHostChecks.CardinalityBoundaries);

    Test("serialization/flatmap382/nested-map-value", Erlang.Tests.FlatMapEtfHostChecks.NestedMapValue);

    Test("serialization/flatmap382/scalar-encoding-unchanged", Erlang.Tests.FlatMapEtfHostChecks.ScalarEncodingUnchanged);

    Test("serialization/flatmap382/construction-node-snapshot", Erlang.Tests.FlatMapEtfHostChecks.ConstructionNodeSnapshot);



    Test(

        Erlang.Tests.BeamBinaryErrorPriorityHostNames.IntegerSizeFirst,

        Erlang.Tests.BeamBinaryErrorPriorityHostChecks.IntegerSizeFirst

    );

    Test(

        Erlang.Tests.BeamBinaryErrorPriorityHostNames.BinarySizeFirst,

        Erlang.Tests.BeamBinaryErrorPriorityHostChecks.BinarySizeFirst

    );

    Test(

        Erlang.Tests.BeamBinaryErrorPriorityHostNames.ZeroWidthChecksType,

        Erlang.Tests.BeamBinaryErrorPriorityHostChecks.ZeroWidthChecksType

    );

    Test(

        Erlang.Tests.BeamBinaryErrorPriorityHostNames.LaterSizeBeforeEarlierValue,

        Erlang.Tests.BeamBinaryErrorPriorityHostChecks.LaterSizeBeforeEarlierValue

    );

    Test(

        Erlang.Tests.BeamBinaryErrorPriorityHostNames.BinaryAllTypeStaysFirstPass,

        Erlang.Tests.BeamBinaryErrorPriorityHostChecks.BinaryAllTypeStaysFirstPass

    );

    Test(

        Erlang.Tests.BeamBinaryErrorPriorityHostNames.BinaryAllUnitAfterLaterSize,

        Erlang.Tests.BeamBinaryErrorPriorityHostChecks.BinaryAllUnitAfterLaterSize

    );



    Test(

        "runtime/beam/artifact-inspector383/retained-original-callbacks",

        Erlang.Tests.ArtifactInspectorHostChecks.RetainedOriginalCallbacks

    );

    Test(

        "runtime/beam/artifact-inspector383/no-runtime-table-or-invocation-leak",

        Erlang.Tests.ArtifactInspectorHostChecks.InspectionDoesNotPopulateRuntime

    );

    Test(

        "runtime/beam/artifact-inspector383/default-and-runtime-policies-distinct",

        Erlang.Tests.ArtifactInspectorHostChecks.DefaultAndRuntimePoliciesRemainDistinct

    );

    Test(

        "runtime/beam/artifact-inspector383/malformed-export-refuses",

        Erlang.Tests.ArtifactInspectorHostChecks.MalformedExportRemainsInvalid

    );

    Test(

        "runtime/beam/artifact-inspector383/on-load-metadata-no-execution",

        Erlang.Tests.ArtifactInspectorHostChecks.OnLoadIsMetadataNotExecution

    );

    Test(

        "runtime/beam/artifact-inspector383/new-fun-literal-still-refuses",

        Erlang.Tests.ArtifactInspectorHostChecks.NewFunLiteralStillRefuses

    );



    Test(Erlang.Tests.BeamRaiseTraceHostNames.Test, Erlang.Tests.BeamRaiseTraceHostChecks.Run);



    Test(Erlang.Tests.BeamProtectedReceiveProtocolNames.AdmissionTest, Erlang.Tests.BeamProtectedReceiveProtocolChecks.Admission);

    Test(

        Erlang.Tests.BeamProtectedReceiveProtocolNames.IdentityTest,

        Erlang.Tests.BeamProtectedReceiveProtocolChecks.CloneAndTrim

    );

    Test(Erlang.Tests.BeamProtectedReceiveHostNames.Test, Erlang.Tests.BeamProtectedReceiveHostChecks.Run);

    Test(Erlang.Tests.BeamReceiveExtendedHostAssets.LazyTest, Erlang.Tests.BeamReceiveExtendedHostAssets.Lazy);

    Test(Erlang.Tests.BeamReceiveExtendedHostAssets.AsmTest, Erlang.Tests.BeamReceiveExtendedHostAssets.Asm);

    Test(Erlang.Tests.BeamAwaitEntryHostNames.RemoteTest, Erlang.Tests.BeamAwaitEntryHostChecks.Remote);

    Test(Erlang.Tests.BeamAwaitEntryHostNames.NativeTest, Erlang.Tests.BeamAwaitEntryHostChecks.Native);

    Test(Erlang.Tests.BeamDelayProtocolNames.AdmissionTest, Erlang.Tests.BeamDelayProtocolChecks.Admission);

    Test(Erlang.Tests.BeamDelayProtocolNames.OriginalTest, Erlang.Tests.BeamAwaitEntryHostChecks.Delay);

    Test(Erlang.Tests.BeamLifecycleHostNames.DeepTest, Erlang.Tests.BeamLifecycleHostChecks.Deep);

    Test(Erlang.Tests.BeamLifecycleHostNames.ImageTest, Erlang.Tests.BeamLifecycleHostChecks.Image);

    Test(Erlang.Tests.BeamLifecycleHostNames.PhysicalTest, Erlang.Tests.BeamDeepFrameHostChecks.Run);

    Test(Erlang.Tests.BeamClosureProtocolNames.AllRaise, Erlang.Tests.BeamClosureProtocolHostChecks.AllRaise);

    Test(Erlang.Tests.BeamClosureProtocolNames.OneReturns, Erlang.Tests.BeamClosureProtocolHostChecks.OneReturns);

    Test(Erlang.Tests.BeamClosureProtocolNames.DefaultReturns, Erlang.Tests.BeamClosureProtocolHostChecks.DefaultReturns);

    Test(Erlang.Tests.BeamClosureProtocolNames.EntryCycle, Erlang.Tests.BeamClosureProtocolHostChecks.EntryCycle);

    Test(Erlang.Tests.BeamClosureProtocolNames.LocalCycle, Erlang.Tests.BeamClosureProtocolHostChecks.LocalCycle);

    Test(Erlang.Tests.BeamClosureProtocolNames.CaughtReturn, Erlang.Tests.BeamClosureProtocolHostChecks.CaughtReturn);

    Test(Erlang.Tests.BeamClosureProtocolNames.SharedDag, Erlang.Tests.BeamClosureProtocolHostChecks.SharedDag);

    Test(Erlang.Tests.BeamClosureProtocolNames.YCommit, Erlang.Tests.BeamClosureProtocolHostChecks.YCommit);

    Test(Erlang.Tests.BeamClosureProtocolNames.YReject, Erlang.Tests.BeamClosureProtocolHostChecks.YReject);

    Test(Erlang.Tests.BeamClosureProtocolNames.HandlerOverwrite, Erlang.Tests.BeamClosureProtocolHostChecks.HandlerOverwrite);



    Test(Erlang.Tests.BeamLifecycleHostNames.AlternatingTest, Erlang.Tests.BeamLifecycleHostChecks.Alternating);

    Test(Erlang.Tests.LibraryManifestHostNames.Beam, Erlang.Tests.LibraryManifestHostChecks.Beam);

    Test(Erlang.Tests.LibraryManifestHostNames.Mixed, Erlang.Tests.LibraryManifestHostChecks.Mixed);

    Test(Erlang.Tests.LibraryManifestHostNames.Invalid, Erlang.Tests.LibraryManifestHostChecks.Invalid);

    Test(Erlang.Tests.LibraryManifestHostNames.NoFallback, Erlang.Tests.LibraryManifestHostChecks.NoFallback);

    Test(Erlang.Tests.LibraryManifestOriginalNames.Test, Erlang.Tests.LibraryManifestOriginalHostChecks.Run);

    Test(Erlang.Tests.LibraryManifestOriginalNames.FrameTest, Erlang.Tests.LibraryManifestOriginalHostChecks.StoredFunBounds);



    Test(Erlang.Tests.ContractReauditNames.Test, Erlang.Tests.ContractReauditChecks.Run);

    Test(Erlang.Tests.NumericContractNames.Test, Erlang.Tests.NumericContractChecks.Run);

    Test(Erlang.Tests.TupleContractNames.Test, Erlang.Tests.TupleContractChecks.Run);

    foreach (var group in Erlang.Tests.TupleMutationNames.Groups)

        Test(Erlang.Tests.TupleMutationNames.TestPrefix + group.Group, () => Erlang.Tests.TupleMutationChecks.Run(group));

    foreach (var group in Erlang.Tests.OperatorContractNames.Groups)

        Test(Erlang.Tests.OperatorContractNames.TestPrefix + group.Group, () => Erlang.Tests.OperatorContractChecks.Run(group));

    foreach (var group in Erlang.Tests.ArithmeticContractNames.Groups)

        Test(Erlang.Tests.ArithmeticContractNames.TestPrefix + group.Group, () => Erlang.Tests.ArithmeticContractChecks.Run(group));

    foreach (var group in Erlang.Tests.AtomContractNames.Groups)

        Test(Erlang.Tests.AtomContractNames.TestPrefix + group.Group, () => Erlang.Tests.AtomContractChecks.Run(group));

    foreach (var group in Erlang.Tests.IntegerContractNames.Groups)

        Test(Erlang.Tests.IntegerContractNames.TestPrefix + group.Group, () => Erlang.Tests.IntegerContractChecks.Run(group));



    Test(Erlang.Tests.AtomVmNames.Isolation, Erlang.Tests.AtomVmChecks.Isolation);

    Test(Erlang.Tests.AtomVmNames.Import, Erlang.Tests.AtomVmChecks.Import);

    Test(Erlang.Tests.AtomVmNames.BinaryIdentity, Erlang.Tests.AtomVmChecks.BinaryIdentity);

    Test(Erlang.Tests.AtomVmNames.Exhaustion, Erlang.Tests.AtomVmChecks.Exhaustion);

    Test(Erlang.Tests.AtomVmNames.BinaryExhaustion, Erlang.Tests.AtomVmChecks.BinaryExhaustion);

    Test(Erlang.Tests.AtomVmNames.EncodedExhaustion, Erlang.Tests.AtomVmChecks.EncodedExhaustion);

    Test(Erlang.Tests.AtomVmNames.SafeDecode, Erlang.Tests.AtomVmChecks.SafeDecode);



    foreach (var group in Erlang.Tests.MapContractNames.Groups)

        Test(Erlang.Tests.MapContractNames.TestPrefix + group.Group, () => Erlang.Tests.MapContractChecks.Run(group));



    foreach (var group in Erlang.Tests.RecordContractNames.Groups)

        Test(Erlang.Tests.RecordContractNames.TestPrefix + group.Group, () => Erlang.Tests.RecordContractChecks.Run(group));



    foreach (var group in Erlang.Tests.BuiltinContractNames.Groups)

        Test(Erlang.Tests.BuiltinContractNames.TestPrefix + group.Group, () => Erlang.Tests.BuiltinContractChecks.Run(group));



    Test(

        Erlang.Tests.ProcessLivenessReferenceNames.Test,

        () => Erlang.Tests.ProcessLivenessReferenceChecks.Run(("", "process_liveness499", 65, 325))

    );

    Test(Erlang.Tests.ProcessLivenessReferenceNames.OrderingTest, Erlang.Tests.ProcessLivenessOrderingChecks.Run);

    Test(Erlang.Tests.ProcessRetirementNames.Test, Erlang.Tests.ProcessRetirementChecks.Run);

    Test(Erlang.Tests.LogicalRetirementNames.Test, Erlang.Tests.LogicalRetirementChecks.Run);

    Test(Erlang.Tests.LogicalAllocatorRetirementNames.Test, Erlang.Tests.LogicalAllocatorRetirementChecks.Run);

    Test(Erlang.Tests.LogicalStorageRetirementNames.Test, Erlang.Tests.LogicalStorageRetirementChecks.Run);

    foreach (var group in Erlang.Tests.NodeNativeNames.Groups)

        Test(Erlang.Tests.NodeNativeNames.TestPrefix + group.Family, () => Erlang.Tests.NodeNativeChecks.Run(group));

    Test(

        Erlang.Tests.NewConnectionCapacityNames.DefaultTest,

        Erlang.Tests.NewConnectionCapacityChecks.DefaultRetainedCapacityAndCleanup

    );

    Test(

        Erlang.Tests.NewConnectionCapacityNames.ExplicitTest,

        Erlang.Tests.NewConnectionCapacityChecks.ExplicitQuotaAndIsolation

    );

    Test(

        Erlang.Tests.NifMapCreationTestNames.Creation,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapCreation501HostEntry.CreationAndOwnership

    );

    Test(

        Erlang.Tests.NifMapCreationTestNames.Invalid,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapCreation501HostEntry.InvalidEnvironments

    );

    Test(

        Erlang.Tests.NifMapCreationTestNames.Threads,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapCreation501HostEntry.ThreadAccess

    );

    Test(

        Erlang.Tests.NifMapValueTestNames.Shape,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapValue503HostEntry.ShapeAndOutput

    );

    Test(

        Erlang.Tests.NifMapValueTestNames.Owners,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapValue503HostEntry.OwnersAndHints

    );

    Test(

        Erlang.Tests.NifMapValueTestNames.Pending,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapValue503HostEntry.PendingKeys

    );

    Test(

        Erlang.Tests.NifMapValueTestNames.Invalid,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapValue503HostEntry.InvalidOwnersAndThreads

    );

    Test(

        Erlang.Tests.NifMapReviewTestNames.Functions,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapReview504HostEntry.SourceFunUniquePreconditions

    );

    Test(

        Erlang.Tests.NifMapReviewTestNames.Static,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapReview504HostEntry.StaticLookupAllocations

    );

    Test(

        Erlang.Tests.NifMapReviewTestNames.Misses,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapReview504HostEntry.IndexedStaticLookupMisses

    );

    Test(

        Erlang.Tests.NifMapReviewTestNames.Collision,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapReview504HostEntry.CollisionCmpUsesActualFirstRole

    );

    Test(

        Erlang.Tests.NifMapMaterializedTestNames.Flat,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapMaterialized505HostEntry.FlatPhysicalLayoutAndEquality

    );

    Test(

        Erlang.Tests.NifMapMaterializedTestNames.Saved,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapMaterialized505HostEntry.NativeBufferReleaseAndSavedIndex

    );

    Test(

        Erlang.Tests.NifMapMaterializedTestNames.Deep,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapMaterialized505HostEntry.DeepNativeMapEquality

    );

    Test(

        Erlang.Tests.NifMapMaterializedTestNames.Owners,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapMaterialized505HostEntry.CrossRuntimeAndClosedOwner

    );

    Test(

        Erlang.Tests.NifNativeFlatDuplicateTestNames.Materialized,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeFlatDuplicate505HostEntry.MaterializedSameReferenceRows

    );

    Test(

        Erlang.Tests.NifNativeFlatDuplicateTestNames.Factory,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeFlatDuplicate505HostEntry.FactoryRowsAndPeerEquality

    );

    Test(Erlang.Tests.OwnedTrampolineNames.CarriersTest, Erlang.Tests.OwnedTrampolineChecks.AllCarriers);

    Test(Erlang.Tests.OwnedTrampolineNames.PlateauTest, Erlang.Tests.OwnedTrampolineChecks.TailPlateau);

    Test(Erlang.Tests.OwnedTrampolineNames.CancelTest, Erlang.Tests.OwnedTrampolineChecks.CancelHandoff);

    Test(Erlang.Tests.OwnedTrampolineNames.CancelFunctionTest, Erlang.Tests.OwnedTrampolineChecks.CancelFunctionTransfer);

    Test(Erlang.Tests.OwnedGuestNames.Test, Erlang.Tests.OwnedGuestChecks.Payload);

    Test(Erlang.Tests.OwnedGuestNames.MessageTest, Erlang.Tests.OwnedGuestChecks.SourceMessageRetirement);

    Test(Erlang.Tests.OwnedGuestOriginalNames.Test, Erlang.Tests.OwnedGuestOriginalChecks.Run);

    Test(Erlang.Tests.OwnedShutdownNames.Test, Erlang.Tests.OwnedShutdownChecks.NestedForeignInvocation);

    Test(Erlang.Tests.TrustedGuestNames.SharingTest, Erlang.Tests.TrustedGuestChecks.Sharing);

    Test(Erlang.Tests.TrustedGuestNames.AllocationTest, Erlang.Tests.TrustedGuestChecks.AllocationAndSlots);

    Test(Erlang.Tests.TrustedGuestNames.OverrideTest, Erlang.Tests.TrustedGuestChecks.OpaqueOverride);

    Test(Erlang.Tests.HybridBoundaryNames.Test, Erlang.Tests.HybridBoundaryChecks.MutablePatterns);

    Test(Erlang.Tests.HybridKeyScopeNames.Test, Erlang.Tests.HybridKeyScopeChecks.Parity);

    Test(Erlang.Tests.WindowsVariadicNames.Test, Erlang.Tests.WindowsVariadicChecks.RequiredSlots);

    Test(Erlang.Tests.BeamOrdinaryBinaryReceiveNames.Test, Erlang.Tests.BeamOrdinaryBinaryReceiveChecks.OriginalWholeImage);

    Test(Erlang.Tests.DirtyIoConcurrencyNames.HeldTest, Erlang.Tests.DirtyIoConcurrencyChecks.HeldIoLeavesRealControlLane);

    Test(Erlang.Tests.DirtyIoConcurrencyNames.CloseTest, Erlang.Tests.DirtyIoConcurrencyChecks.CloseJoinsEveryIoWorker);

    Test(Erlang.Tests.NifPhysicalCustodyNames.ReleaseTest, Erlang.Tests.NifPhysicalCustodyChecks.DeferredPhysicalRelease);

    Test(

        Erlang.Tests.NifPhysicalCustodyNames.CleanupTest,

        Erlang.Tests.NifPhysicalCustodyChecks.CleanupFailureStillReleasesImage

    );

    Test(

        Erlang.Tests.NifPhysicalCustodyNames.RetentionTest,

        Erlang.Tests.NifPhysicalCustodyChecks.FinalBookkeepingFailureRetainsImage

    );

    Test(

        Erlang.Tests.DynamicApplyBoundaryNames.SourceHashTest,

        Erlang.Tests.DynamicApplySourceAdmissionChecks.DeclaredLineEndings

    );

    Test(Erlang.Tests.NativeMetadataWitnessNames.Test, Erlang.Tests.NativeMetadataWitnessChecks.Run);

    Test(Erlang.Tests.NativeMetadataImageNames.Test, Erlang.Tests.NativeMetadataImageChecks.Original);

    Test(Erlang.Tests.NativeMetadataImageNames.LinelessTest, Erlang.Tests.NativeMetadataImageChecks.Lineless);

    Test(

        Erlang.Tests.BoxedIntegerTestNames.TransferCase,

        Erlang.Tests.BoxedIntegerChecks.ImmediateChildrenImportAndAdoption

    );

    Test(Erlang.Tests.AllocationTestNames.ScalarCase, Erlang.Tests.AllocationChecks.ScalarGenerationsAndReclaim);

    Test(Erlang.Tests.AllocationTestNames.MapCase, Erlang.Tests.AllocationChecks.SharedMapCustody);

    Test(Erlang.Tests.AllocationTestNames.RollbackCase, Erlang.Tests.AllocationChecks.FailedPublicationRollback);

    Test(Erlang.Tests.AllocationTestNames.RetirementCase, Erlang.Tests.AllocationChecks.IsolationAndRetirement);

    Test(Erlang.Tests.OrdinaryReferenceTestNames.PhysicalCase, Erlang.Tests.OrdinaryReferenceChecks.PhysicalAndRetirement);

    Test(

        Erlang.Tests.OrdinaryReferenceTestNames.ImportCase,

        Erlang.Tests.OrdinaryReferenceChecks.AdoptionImportAndRollback

    );

    Test(

        Erlang.Tests.OrdinaryReferenceTestNames.ProvenanceCase,

        Erlang.Tests.OrdinaryReferenceChecks.ProvenanceIdentityAndForeign

    );

    Test(

        Erlang.Tests.BeamLoaderMapKeysNames.CustodyCase,

        Erlang.Tests.BeamLoaderMapKeysChecks.HiddenKeyCustodyRefusals

    );

    Test(

        Erlang.Tests.BeamLoaderMapKeysNames.PredicateCase,

        Erlang.Tests.BeamLoaderMapKeysChecks.SyntacticPredicateAndImages

    );

    Test(Erlang.Tests.BeamLoaderMapKeysNames.PhysicalCase, Erlang.Tests.BeamLoaderMapKeysChecks.PhysicalCustodyAndExport);

    Test(Erlang.Tests.BoxedIntegerTestNames.PhysicalCase, Erlang.Tests.BoxedIntegerChecks.PayloadAndCollection);

    Test(Erlang.Tests.BoxedIntegerTestNames.AdoptionCase, Erlang.Tests.BoxedIntegerChecks.ImmediateAliasLiteralAndLimits);

    Test(Erlang.Tests.BoxedIntegerTestNames.LifetimeCase, Erlang.Tests.BoxedIntegerChecks.ForeignAndHeldRetirement);

    Test(Erlang.Tests.BoxedFloatNames.PhysicalCase, Erlang.Tests.BoxedFloatChecks.PhysicalGetterAndGc);

    Test(Erlang.Tests.BoxedFloatNames.AdoptionCase, Erlang.Tests.BoxedFloatChecks.AdoptionAndRootOnly);

    Test(Erlang.Tests.BoxedFloatNames.LifetimeCase, Erlang.Tests.BoxedFloatChecks.ForeignAndHeldRetirement);

    Test(Erlang.Tests.BeamListCurrentRootNames.MatrixTest, Erlang.Tests.BeamListCurrentRootChecks.Matrix);

    Test(Erlang.Tests.BeamReceiveCustodyNames.LifetimeTest, Erlang.Tests.BeamReceiveCustodyChecks.CloseOrder);

    Test(Erlang.Tests.BeamReceiveCustodyNames.GenerationsTest, Erlang.Tests.BeamReceiveCustodyChecks.GenerationsAndAba);

    Test(Erlang.Tests.BeamReceiveCustodyNames.CandidateTest, Erlang.Tests.BeamReceiveCustodyChecks.CandidateAndRollback);

    Test(Erlang.Tests.BeamReceiveCustodyNames.RetentionTest, Erlang.Tests.BeamReceiveCustodyChecks.RetentionAndBaseline);

    Test(Erlang.Tests.BeamListCurrentRootNames.CustodyTest, Erlang.Tests.BeamListCurrentRootChecks.Custody);

    Test(Erlang.Tests.BeamListCurrentRootNames.FailureTest, Erlang.Tests.BeamListCurrentRootChecks.ClosedYStore);

    Test(

        Erlang.Tests.BeamConstructedCommitTestNames.MatrixTest,

        Erlang.Tests.BeamConstructedCommitChecks.PublicationMatrix

    );

    Test(

        Erlang.Tests.BeamConstructedCommitTestNames.RollbackTest,

        Erlang.Tests.BeamConstructedCommitChecks.ClosedPhysicalStoreRollsBack

    );

    Test(

        Erlang.Tests.BeamConstructedCommitTestNames.GuardTest,

        Erlang.Tests.BeamConstructedCommitChecks.StaleCandidateRejected

    );

    Test(Erlang.Tests.MapPayloadNames.FlatTest, Erlang.Tests.MapPayloadChecks.FlatOccurrenceCustody);

    Test(Erlang.Tests.MapPayloadNames.HamtTest, Erlang.Tests.MapPayloadChecks.HamtNodeCustody);

    Test(Erlang.Tests.MapPayloadNames.RawTest, Erlang.Tests.MapPayloadChecks.RawInteriorRetainsOnlySubtree);

    Test(Erlang.Tests.MapPayloadNames.RollbackTest, Erlang.Tests.MapPayloadChecks.PostAllocationHeaderFaultRollsBack);

    Test(Erlang.Tests.MapPayloadNames.BoundaryTest, Erlang.Tests.MapPayloadChecks.FlatHamtBoundaryRoutes);

    Test(Erlang.Tests.MapRoutingTestNames.SourceTest, Erlang.Tests.MapRoutingChecks.SourceProducer);

    Test(Erlang.Tests.OwnedWordsNames.Test, Erlang.Tests.OwnedWordsChecks.PhysicalHeadersAndRetirement);

    Test(Erlang.Tests.MapSharingSizeNames.Test, Erlang.Tests.MapSharingSizeChecks.Run);

    Test(Erlang.Tests.NativeResourceLogicalNames.UnlinkTest, Erlang.Tests.NativeResourceLogicalChecks.UnlinkLivePayload);

    Test(Erlang.Tests.NativeResourceLogicalNames.CallbackTest, Erlang.Tests.NativeResourceLogicalChecks.HeldCallbackPin);

    Test(Erlang.Tests.NativeHostScopeNames.Test, Erlang.Tests.NativeHostScopeChecks.ParallelExports);

    Test(Erlang.Tests.NativeGuestNames.ReadersTest, Erlang.Tests.NativeGuestChecks.ReadersAndPublicRefusal);

    Test(Erlang.Tests.NativeGuestNames.ReregisterTest, Erlang.Tests.NativeGuestChecks.PublicReregisterStaysOpaque);

    Test(Erlang.Tests.NativeGuestNames.FakeTest, Erlang.Tests.NativeGuestChecks.ManagedNifProviderStaysOpaque);

    Test(

        Erlang.Tests.NativeResourceTestNames.NormalTest,

        Erlang.Tests.NativeResourceThreadChecks.GuestGcUsesActualNormalAuxiliaryOnce

    );

    Test(

        Erlang.Tests.NativeResourceTestNames.HeldTest,

        Erlang.Tests.NativeResourceThreadChecks.HeldNormalDestructorKeepsImageAndClosePhysical

    );

    Test(

        Erlang.Tests.NativeResourceTestNames.ForeignTest,

        Erlang.Tests.NativeResourceThreadChecks.NonGcRouteIsNotSilentlyReclassified

    );

    Test(

        Erlang.Tests.NativeConsCaseNames.Shape,

        NifNativeBackend::Erlang.NifNativeBackend.NifConsCell539HostEntry.ShapeAndAbi

    );

    Test(

        Erlang.Tests.NativeConsCaseNames.Pending,

        NifNativeBackend::Erlang.NifNativeBackend.NifConsCell539HostEntry.PendingHeadAndImproperTail

    );

    Test(

        Erlang.Tests.NativeConsCaseNames.Owners,

        NifNativeBackend::Erlang.NifNativeBackend.NifConsCell539HostEntry.InvalidOwnersAndThreads

    );

    Test(

        Erlang.Tests.NativeConsCaseNames.Resource,

        Erlang.Tests.NativeConsResourceChecks.CopiedCellKeepsResourceUntilLastEnvironmentClear

    );

    Test(

        Erlang.Tests.NativeResourceScopeNames.ViewAndGuestCollection,

        Erlang.Tests.NativeResourceLifetimeChecks.ViewAndGuestCollection

    );

    Test(

        Erlang.Tests.NativeResourceScopeNames.PhysicalDestructorPinsImage,

        Erlang.Tests.NativeResourceLifetimeChecks.PhysicalDestructorPinsImage

    );

    Test(

        Erlang.Tests.NativeResourceScopeNames.PhysicalMagicHeaderAndIdentity,

        Erlang.Tests.NativeResourceMagicChecks.PhysicalMagicHeaderAndIdentity

    );

    Test(

        Erlang.Tests.NativeResourceScopeNames.CreateDuplicateOrderAndRollback,

        Erlang.Tests.NativeResourceMagicChecks.CreateDuplicateOrderAndRollback

    );

    Test(

        Erlang.Tests.NativeResourceScopeNames.TakeoverUsesNewPhysicalDestructor,

        Erlang.Tests.NativeResourceMagicChecks.TakeoverUsesNewPhysicalDestructor

    );

    Test(

        Erlang.Tests.NativeResourceUpgradeNames.AcrossCloseTest,

        Erlang.Tests.NativeResourceUpgradeChecks.PreadmittedAcrossDomainClose

    );

    Test(

        Erlang.Tests.NativeResourceUpgradeNames.RejectCloseTest,

        Erlang.Tests.NativeResourceUpgradeChecks.CloseBeforeAdmissionRejected

    );

    Test(

        Erlang.Tests.NativeResourceScopeNames.ArenaSurvivesImageCloseAndSupportsForeignFree,

        Erlang.Tests.NativeResourceArenaChecks.ArenaSurvivesImageCloseAndSupportsForeignFree

    );

    Test(

        Erlang.Tests.NativeResourceScopeNames.NewDestructorFreesOldImageChildAllocation,

        Erlang.Tests.NativeResourceArenaChecks.NewDestructorFreesOldImageChildAllocation

    );

    Test(

        Erlang.Tests.NativeResourceAllocationNames.Test,

        Erlang.Tests.NativeResourceAllocationChecks.SeparateNativeBytesAndGuestCells

    );

    Test(Erlang.Tests.AllocatorFirstFitNames.MixedTest, Erlang.Tests.AllocatorFirstFitChecks.MixedFirstFit);

    Test(Erlang.Tests.AllocatorFirstFitNames.FragmentedTest, Erlang.Tests.AllocatorFirstFitChecks.FragmentedLinearScan);

    Test(Erlang.Tests.AllocatorFirstFitNames.HeapTest, Erlang.Tests.AllocatorFirstFitChecks.HeapLinearScan);

    Test(

        Erlang.Tests.AllocatorFirstFitNames.ReuseTest,

        Erlang.Tests.AllocatorFirstFitChecks.CollectionAndRollbackReuse

    );

    Test(Erlang.Tests.PrivateSelfGcNames.BifTest, Erlang.Tests.PrivateSelfGcChecks.RealBifReclaims);

    Test(Erlang.Tests.PrivateSelfGcNames.LiveTest, Erlang.Tests.PrivateSelfGcChecks.LiveHiddenAndBinary);

    Test(Erlang.Tests.PrivateSelfGcNames.OrdinaryTest, Erlang.Tests.PrivateSelfGcChecks.OrdinaryNoHeap);

    Test(Erlang.Tests.PrivateSelfGcNames.Test, Erlang.Tests.PrivateSelfGcChecks.ExplicitCollection);

    Test(Erlang.Tests.NifAppendOnlyNames.ScalingTest, Erlang.Tests.NifAppendOnlyChecks.StaticTailScaling);

    Test(Erlang.Tests.NifAppendOnlyNames.HiddenTest, Erlang.Tests.NifAppendOnlyChecks.HiddenAndNewComposite);

    Test(Erlang.Tests.NifAppendOnlyNames.UnknownTest, Erlang.Tests.NifAppendOnlyChecks.UnknownRemainsConservative);

    Test(Erlang.Tests.NifEnvironmentRootsNames.BoundTest, Erlang.Tests.NifEnvironmentRootsChecks.BoundPendingAndCopy);

    Test(Erlang.Tests.NifEnvironmentRootsNames.RetirementTest, Erlang.Tests.NifEnvironmentRootsChecks.HeldRetirement);

    Test(Erlang.Tests.NifEnvironmentRootsNames.OrdinaryTest, Erlang.Tests.NifEnvironmentRootsChecks.OrdinaryProfile);

    Test(Erlang.Tests.LinearConstructionNames.ScalingTest, Erlang.Tests.LinearConstructionChecks.Scaling);

    Test(Erlang.Tests.LinearConstructionNames.InlineTest, Erlang.Tests.LinearConstructionChecks.InlinePayloads);

    Test(Erlang.Tests.LinearConstructionNames.EmptyTest, Erlang.Tests.LinearConstructionChecks.NestedEmptyTuples);

    Test(Erlang.Tests.LinearConstructionNames.HiddenTest, Erlang.Tests.LinearConstructionChecks.HiddenPhysicalMap);

    Test(Erlang.Tests.LinearConstructionNames.RollbackTest, Erlang.Tests.LinearConstructionChecks.RejectAndRollback);

    Test(Erlang.Tests.ResourcePolicyTestNames.TableTest, Erlang.Tests.ResourcePolicyChecks.Table);

    Test(Erlang.Tests.ResourcePolicyTestNames.DefaultsTest, Erlang.Tests.ResourcePolicyChecks.DefaultsAndConversion);

    Test(Erlang.Tests.ResourcePolicyTestNames.GenerationsTest, Erlang.Tests.ResourcePolicyChecks.Generations);

    Test(Erlang.Tests.MinimumHeapFlagNames.LogicalCase, Erlang.Tests.MinimumHeapFlagChecks.Logical);

    Test(Erlang.Tests.MinimumHeapFlagNames.PhysicalCase, Erlang.Tests.MinimumHeapFlagChecks.Physical);

    Test(Erlang.Tests.MinimumHeapFlagNames.LimitCase, Erlang.Tests.MinimumHeapFlagChecks.Limit);

    Test(Erlang.Tests.MinimumHeapFlagNames.ConcurrentCase, Erlang.Tests.MinimumHeapFlagChecks.Concurrent);

    Test(Erlang.Tests.NativeMapOwnedNames.FlatDuplicateTest, Erlang.Tests.NativeMapOwnedChecks.FlatDuplicateOccurrences);

    Test(Erlang.Tests.NativeMapOwnedNames.HiddenHamtTest, Erlang.Tests.NativeMapOwnedChecks.HiddenHamtRootsAndTopology);

    Test(Erlang.Tests.NativeMapOwnedNames.ForeignDomainTest, Erlang.Tests.NativeMapOwnedChecks.ForeignDomainFailsClosed);

    Test(Erlang.Tests.SourceLivenessNames.Test, Erlang.Tests.SourceLivenessChecks.Run);

    Test(Erlang.Tests.BinaryOwnedNames.SharingTest, Erlang.Tests.BinaryOwnedChecks.SharingAndEscapes);

    Test(Erlang.Tests.BinaryOwnedNames.SourceTest, Erlang.Tests.BinaryOwnedChecks.SourceAndRollback);

    Test(Erlang.Tests.BinaryOwnedNames.NativeTest, Erlang.Tests.BinaryOwnedChecks.NativeLifetime);

    Test(Erlang.Tests.NativeMapCompositionNames.Test, Erlang.Tests.NativeMapCompositionChecks.HiddenMajorBinaryAndClose);

    Test(Erlang.Tests.SourceBinaryCompositionNames.Test, Erlang.Tests.SourceBinaryCompositionChecks.RetirementAndHiddenMap);

    Test(

        Erlang.Tests.TrustedCapabilitiesNames.Test,

        Erlang.Tests.TrustedCapabilitiesChecks.FactoryInheritedAndPublicOverride

    );

    Test(

        Erlang.Tests.TrustedCapabilitiesNames.EmptyTest,

        Erlang.Tests.TrustedCapabilitiesChecks.RepeatedGuestOnlyPreparation

    );

    Test(Erlang.Tests.BeamGuestReturnNames.Test, Erlang.Tests.BeamGuestReturnChecks.AliasAndHost);

    Test(Erlang.Tests.BeamOwnedRootsNames.ReplayTest, Erlang.Tests.BeamOwnedRootsChecks.OriginalTryReplay);

    Test(Erlang.Tests.BeamOwnedRootsNames.AliasTest, Erlang.Tests.BeamOwnedRootsChecks.AliasAndTrim);

    Test(Erlang.Tests.BeamOwnedRootsNames.CancelTest, Erlang.Tests.BeamOwnedRootsChecks.CancelAtTuple);

    Test(Erlang.Tests.BeamLazyRootSlotsNames.Case, Erlang.Tests.BeamLazyRootSlotsChecks.Run);

    Test(Erlang.Tests.BeamOwnedReceiveNames.ProtectedTest, Erlang.Tests.BeamOwnedReceiveChecks.OriginalProtectedReceive);

    Test(Erlang.Tests.BeamOwnedReceiveNames.BeforeCallbackTest, Erlang.Tests.BeamOwnedReceiveChecks.CancelBeforeCallback);

    Test(Erlang.Tests.BeamOwnedReceiveNames.AfterSelectionTest, Erlang.Tests.BeamOwnedReceiveChecks.CancelAfterSelection);

    Test(

        Erlang.Tests.BeamOwnedReceiveNames.SourceRetirementTest,

        Erlang.Tests.BeamOwnedReceiveChecks.MixedSourceSenderRetirement

    );

    Test(Erlang.Tests.BeamOwnedReceiveNames.MetadataTest, Erlang.Tests.BeamOwnedReceiveChecks.MetadataRootOnly);

    Test(Erlang.Tests.BeamOwnedReceiveNames.RollbackTest, Erlang.Tests.BeamOwnedReceiveChecks.RemovedCandidateRollback);

    Test(Erlang.Tests.BeamOwnedReceiveNames.PendingTest, Erlang.Tests.BeamOwnedReceiveChecks.PendingAdmissionCancellation);

    Test(Erlang.Tests.BeamOwnedReceiveNames.TraceFailureTest, Erlang.Tests.BeamOwnedReceiveChecks.TraceFailureBothRoutes);

    Test(Erlang.Tests.OwnedGuestNames.HeldTest, Erlang.Tests.OwnedGuestChecks.AwaitAndClosure);

    Test(Erlang.Tests.OwnedGuestNames.CapturedTaskTest, Erlang.Tests.OwnedGuestChecks.CapturedTask);

    Test(Erlang.Tests.OwnedGuestNames.DictionaryTest, Erlang.Tests.OwnedGuestChecks.ConcurrentDictionary);

    Test(Erlang.Tests.OwnedGuestNames.DescriptorTest, Erlang.Tests.OwnedGuestChecks.DescriptorLockOrder);

    Test(Erlang.Tests.OwnedGuestNames.ErrorsTest, Erlang.Tests.OwnedGuestChecks.Errors);

    Test(Erlang.Tests.OwnedGuestNames.PhysicalTest, Erlang.Tests.OwnedGuestChecks.PhysicalRetirement);

    Test(Erlang.Tests.OwnedGuestNames.LifecycleInfoTest, Erlang.Tests.OwnedGuestChecks.LifecycleInfo);

    Test(Erlang.Tests.ProcessOwnedWordTestNames.RootsTest, Erlang.Tests.ProcessOwnedWordChecks.Roots);

    Test(Erlang.Tests.ProcessOwnedTermTestNames.GraphTest, Erlang.Tests.ProcessOwnedTermChecks.Graph);

    Test(Erlang.Tests.ProcessOwnedTermTestNames.RetirementTest, Erlang.Tests.ProcessOwnedTermChecks.Retirement);

    Test(

        Erlang.Tests.RuntimeQueueStatisticsTestNames.Held,

        NifNativeBackend::Erlang.NifNativeBackend.RuntimeQueueStatistics504HostEntry.HeldDirtyQueues

    );

    Test(Erlang.Tests.ProcessOwnedWordTestNames.FramesTest, Erlang.Tests.ProcessOwnedWordChecks.Frames);

    Test(Erlang.Tests.ProcessOwnedWordTestNames.OperationTest, Erlang.Tests.ProcessOwnedWordChecks.ActiveOperation);

    Test(Erlang.Tests.BeamOwnedWordNames.ReplayTest, Erlang.Tests.BeamOwnedWordChecks.Replay);

    Test(Erlang.Tests.BeamOwnedWordNames.HeldTest, Erlang.Tests.BeamOwnedWordChecks.Held);

    Test(

        Erlang.Tests.NifMapFamilyTestNames.Mutation,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapFamily504HostEntry.MutationAndOutput

    );

    Test(

        Erlang.Tests.NifMapFamilyTestNames.Arrays,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapFamily504HostEntry.ArraysAndAliases

    );

    Test(

        Erlang.Tests.NifMapFamilyTestNames.Pending,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapFamily504HostEntry.PendingValuesAndReplacement

    );

    Test(

        Erlang.Tests.NifMapFamilyTestNames.Copy,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapFamily504HostEntry.CopyBoundariesAndOwnerLifetime

    );

    Test(

        Erlang.Tests.NifMapFamilyTestNames.Invalid,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapFamily504HostEntry.InvalidOwnersAndThreads

    );

    Test(Erlang.Tests.ProcessOwnedWordTestNames.RetirementTest, Erlang.Tests.ProcessOwnedWordChecks.Retirement);

    Test(

        Erlang.Tests.NifMapIteratorTestNames.Shapes,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapIterator504HostEntry.ShapesAndBoundaries

    );

    Test(

        Erlang.Tests.NifMapIteratorTestNames.Lifetime,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapIterator504HostEntry.HintsAndLifetime

    );

    Test(

        Erlang.Tests.NifMapIteratorTestNames.Pending,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapIterator504HostEntry.PendingPairs

    );

    Test(

        Erlang.Tests.NifMapIteratorTestNames.Containment,

        NifNativeBackend::Erlang.NifNativeBackend.NifNativeMapIterator504HostEntry.ContainmentAndThreads

    );

    Test(Erlang.Tests.ReviewFollowupNames.ParserTest, Erlang.Tests.ReviewFollowupChecks.ParserHostArguments);

    Test(Erlang.Tests.ReviewFollowupNames.MapTest, Erlang.Tests.ReviewFollowupChecks.ImportedFlatMaps);



    Test(

        Erlang.Tests.CountersCustodyNames.GuestTest,

        Erlang.Tests.CountersCustodyChecks.GuestRetirementIgnoresStaleClrEntry

    );

    Test(Erlang.Tests.CountersCustodyNames.PinTest, Erlang.Tests.CountersCustodyChecks.ActivePinOutlivesLastGuestRoot);

    Test(Erlang.Tests.CountersCustodyNames.HostTest, Erlang.Tests.CountersCustodyChecks.HostCustodyIndependentOfGuest);

    Test(Erlang.Tests.CountersMagicNames.PhysicalTest, Erlang.Tests.CountersMagicChecks.PhysicalHeaders);

    Test(Erlang.Tests.CountersMagicNames.GenerationsTest, Erlang.Tests.CountersMagicChecks.Generations);

    Test(Erlang.Tests.CountersMagicNames.ForeignTest, Erlang.Tests.CountersMagicChecks.ForeignBeforeStale);

    Test(Erlang.Tests.CountersStoreNames.SendCase, Erlang.Tests.CountersStoreChecks.QueueHandoff);

    Test(Erlang.Tests.CountersStoreNames.EtsCase, Erlang.Tests.CountersStoreChecks.EtsHandoff);

    Test(Erlang.Tests.CountersStoreNames.PersistentCase, Erlang.Tests.CountersStoreChecks.PersistentHandoff);

    Test(

        Erlang.Tests.CountersDictionaryNames.GetterCase,

        Erlang.Tests.CountersDictionaryChecks.GetterSurvivesEraseAndCollection

    );

    Test(

        Erlang.Tests.CountersDictionaryNames.SnapshotCase,

        Erlang.Tests.CountersDictionaryChecks.SnapshotSurvivesEraseAndCollection

    );

    Test(Erlang.Tests.CountersNativeNames.Case, Erlang.Tests.CountersNativeChecks.RealNativeFamily);

    Test(Erlang.Tests.CountersCapabilityNames.Case, Erlang.Tests.CountersCapabilityChecks.ExactPublicationAuthority);

    Test(

        Erlang.Tests.CountersExportRollbackNames.RollbackCase,

        Erlang.Tests.CountersExportRollbackChecks.LateFailureReleasesActualBacking

    );

    Test(

        Erlang.Tests.CountersExportRollbackNames.CommitCase,

        Erlang.Tests.CountersExportRollbackChecks.SuccessfulCopyTransfersToWrappers

    );

    Test(Erlang.Tests.CountersPrefixNames.PrefixCase, Erlang.Tests.CountersPrefixChecks.ActualPrefix);

    Test(Erlang.Tests.CountersPrefixNames.GeometryCase, Erlang.Tests.CountersPrefixChecks.ActualLaneGeometry);

    Test(Erlang.Tests.InitializerCloseNames.ClosedCase, Erlang.Tests.InitializerCloseChecks.ClosedBeforeCancellation);

    Test(Erlang.Tests.InitializerCloseNames.LiveCase, Erlang.Tests.InitializerCloseChecks.LiveCancellationRemainsVisible);

    Test(Erlang.Tests.CountersPublicNames.InfoKeyedCase, Erlang.Tests.CountersPublicChecks.InfoKeyedHost);

    Test(Erlang.Tests.CountersPublicNames.ComponentCase, Erlang.Tests.CountersPublicChecks.ComponentHost);

    Test(Erlang.Tests.CountersPublicNames.CallbackCase, Erlang.Tests.CountersPublicChecks.CallbackHost);

    Test(Erlang.Tests.CountersPublicNames.ReturnedCase, Erlang.Tests.CountersPublicChecks.ReturnedHost);

    Test(Erlang.Tests.CountersPublicNames.SnapshotCase, Erlang.Tests.CountersPublicChecks.SnapshotHost);

    Test(Erlang.Tests.CountersPublicNames.InfoSingleCase, Erlang.Tests.CountersPublicChecks.InfoSingleHost);

    Test(Erlang.Tests.CountersPublicNames.InfoFullCase, Erlang.Tests.CountersPublicChecks.InfoFullHost);

    Test(Erlang.Tests.CountersPublicNames.InfoListCase, Erlang.Tests.CountersPublicChecks.InfoListHost);

    Test(Erlang.Tests.BinarySearchAuthorityNames.Test, Erlang.Tests.BinarySearchAuthorityChecks.Run);

    Test(Erlang.Tests.TimerCallbackNames.Cancel, Erlang.Tests.TimerCallbackChecks.FireClaimBeforeCancel);

    Test(Erlang.Tests.TimerCallbackNames.Close, Erlang.Tests.TimerCallbackChecks.VmCloseDuringPublication);

    Test(Erlang.Tests.DictionaryKeysPayloadNames.NativeCase, Erlang.Tests.DictionaryKeysPayloadChecks.Native);

    Test(Erlang.Tests.DictionaryKeysPayloadNames.AtomicsCase, Erlang.Tests.DictionaryKeysPayloadChecks.Atomics);

    Test(Erlang.Tests.DictionaryKeysPayloadNames.CountersCase, Erlang.Tests.DictionaryKeysPayloadChecks.Counters);

    Test(Erlang.Tests.DictionaryKeysPayloadNames.RegexCase, Erlang.Tests.DictionaryKeysPayloadChecks.Regex);

    Test(Erlang.Tests.DictionaryKeysPayloadNames.BinaryCase, Erlang.Tests.DictionaryKeysPayloadChecks.Binary);

    Test(Erlang.Tests.DictionaryProjectionNames.Test, Erlang.Tests.DictionaryProjectionChecks.Scaling);

    // Opt-in component registrations; not active until owner compiles/reviews.

    foreach (string family in new[] { Erlang.Tests.ReasonInputNames.NativeFamily, Erlang.Tests.ReasonInputNames.AtomicsFamily, Erlang.Tests.ReasonInputNames.CountersFamily, Erlang.Tests.ReasonInputNames.RegexFamily, Erlang.Tests.ReasonInputNames.BinaryFamily })

    {

        string selectedFamily = family;

        Test(

            Erlang.Tests.ReasonInputNames.ClosureCase + "/" + selectedFamily,

            () => Erlang.Tests.ReasonInputChecks.Run(Erlang.Tests.ReasonInputMode.Closure, selectedFamily)

        );

        Test(

            Erlang.Tests.ReasonInputNames.MfaCase + "/" + selectedFamily,

            () => Erlang.Tests.ReasonInputChecks.Run(Erlang.Tests.ReasonInputMode.Mfa, selectedFamily)

        );

    }



    Test(Erlang.Tests.NonblockingNames.Case, Erlang.Tests.NonblockingChecks.Settlement);

    Test(Erlang.Tests.OrdinaryCounterMfaNames.Case, Erlang.Tests.OrdinaryCounterMfaChecks.Run);

    Test(Erlang.Tests.OrdinaryCounterMfaNames.CaseHibernate, Erlang.Tests.OrdinaryCounterMfaChecks.DictionaryHibernate);

    Test(Erlang.Tests.OrdinaryOpaqueNames.RegisteredCase, Erlang.Tests.OrdinaryOpaqueChecks.RegisteredHost);

    Test(Erlang.Tests.OrdinaryOpaqueNames.FunctionCase, Erlang.Tests.OrdinaryOpaqueChecks.PublicOpaqueFunction);

    Test(Erlang.Tests.OrdinaryOpaqueNames.CaptureCase, Erlang.Tests.OrdinaryOpaqueChecks.SourceFunctionCapture);

    Test(Erlang.Tests.OrdinaryVmNames.PureCase, Erlang.Tests.OrdinaryVmChecks.PureFastPath);

    Test(Erlang.Tests.OrdinaryVmNames.ActiveCase, Erlang.Tests.OrdinaryVmChecks.ActiveShutdown);

    Test(Erlang.Tests.OrdinaryVmNames.QueuedCase, Erlang.Tests.OrdinaryVmChecks.QueuedShutdown);

    Test(Erlang.Tests.OrdinaryVmNames.HibernateCase, Erlang.Tests.OrdinaryVmChecks.HibernateArgument);

    Test(Erlang.Tests.OrdinaryVmNames.ErrorCase, Erlang.Tests.OrdinaryVmChecks.ErrorReason);

    Test(Erlang.Tests.OrdinaryVmNames.ThrowCase, Erlang.Tests.OrdinaryVmChecks.ThrowReason);

    Test(Erlang.Tests.OrdinaryVmNames.ExitCase, Erlang.Tests.OrdinaryVmChecks.ExitReason);

    Test(Erlang.Tests.MixedNifNames.Case, Erlang.Tests.MixedNifChecks.Run);

    Test(Erlang.Tests.CancellationFailureNames.Case, Erlang.Tests.CancellationFailureChecks.Run);

    Test(Erlang.Tests.MonitorShutdownNames.Case, Erlang.Tests.MonitorShutdownChecks.EarlierTarget);

    Test(Erlang.Tests.ProcessPayloadCoreNames.FailureCase, Erlang.Tests.ProcessPayloadCoreChecks.CompletedFailureIsolation);

    Test(Erlang.Tests.ProcessPayloadCoreNames.StopCase, Erlang.Tests.ProcessPayloadCoreChecks.UnusedStopDrain);

    Test(Erlang.Tests.ProcessPayloadCoreNames.SealCase, Erlang.Tests.ProcessPayloadCoreChecks.ContextSeal);

    Test(

        Erlang.Tests.ProcessPayloadCoreNames.EmptyPublicationCase,

        Erlang.Tests.ProcessPayloadCoreChecks.RootlessPublicationAfterClose

    );

    Test(

        Erlang.Tests.MonitorOriginal.MonitorOriginalNames.Case,

        Erlang.Tests.MonitorOriginal.MonitorOriginalChecks.Run

    );

    Test(

        Erlang.Tests.BeamPassiveNames.CompleteCase,

        () => Erlang.Tests.BeamPassiveChecks.Run(Erlang.Tests.BeamPassiveNames.Complete)

    );

    Test(

        Erlang.Tests.BeamPassiveNames.AbortCase,

        () => Erlang.Tests.BeamPassiveChecks.Run(Erlang.Tests.BeamPassiveNames.Abort)

    );

    Test(

        Erlang.Tests.BeamPassiveNames.ReloadCase,

        () => Erlang.Tests.BeamPassiveChecks.Run(Erlang.Tests.BeamPassiveNames.Reload)

    );



    Test(

        Erlang.Tests.BeamPassiveNames.OwnedCompleteCase,

        () => Erlang.Tests.BeamPassiveChecks.Run(Erlang.Tests.BeamPassiveNames.Complete, true)

    );

    Test(

        Erlang.Tests.BeamPassiveNames.OwnedAbortCase,

        () => Erlang.Tests.BeamPassiveChecks.Run(Erlang.Tests.BeamPassiveNames.Abort, true)

    );

    Test(

        Erlang.Tests.BeamPassiveNames.OwnedReloadCase,

        () => Erlang.Tests.BeamPassiveChecks.Run(Erlang.Tests.BeamPassiveNames.Reload, true)

    );



    Test(Erlang.Tests.MatchSavedTestNames.ProtocolCase, Erlang.Tests.MatchSavedChecks.Protocol);

    Test(Erlang.Tests.MatchSavedTestNames.MutationCase, Erlang.Tests.MatchSavedChecks.MutationAndCopy);

    Test(Erlang.Tests.MatchSavedTestNames.SourceCase, Erlang.Tests.MatchSavedChecks.SourceReleased);

    Test(Erlang.Tests.MatchSavedTestNames.RollbackCase, Erlang.Tests.MatchSavedChecks.RollbackAndCancellation);

    Test(Erlang.Tests.MatchSavedTestNames.DisposeCase, Erlang.Tests.MatchSavedChecks.DisposeWaitsReader);

    Test(Erlang.Tests.MatchSavedTestNames.HaltCase, Erlang.Tests.MatchSavedChecks.HaltWaitsReader);

    Test(Erlang.Tests.MatchSavedTestNames.HeaderCase, Erlang.Tests.MatchSavedChecks.HeaderRejection);

    Test(Erlang.Tests.EtsDispatchNames.RunCase, Erlang.Tests.EtsDispatchChecks.RunTrap);

    Test(Erlang.Tests.EtsDispatchNames.HashCase, Erlang.Tests.EtsDispatchChecks.HashTrap);

    Test(Erlang.Tests.EtsDispatchNames.TreeCase, Erlang.Tests.EtsDispatchChecks.TreeTrap);

    Test(Erlang.Tests.EtsDispatchNames.RunCancelCase, Erlang.Tests.EtsDispatchChecks.RunCancellation);

    Test(Erlang.Tests.EtsDispatchNames.TreeCancelCase, Erlang.Tests.EtsDispatchChecks.TreeCancellation);

    Test(Erlang.Tests.EtsDispatchNames.LegacyCase, Erlang.Tests.EtsDispatchChecks.LegacyDomainControls);

    Test(Erlang.Tests.EtsDispatchNames.ForeignCase, Erlang.Tests.EtsDispatchChecks.ForeignPublication);

    Test(Erlang.Tests.DictionaryOriginalNames.Test, Erlang.Tests.DictionaryOriginalChecks.Run);

    Test(Erlang.Tests.DictionaryKeysOwnerNames.NativeCase, Erlang.Tests.DictionaryKeysOwnerChecks.NativeKeys);

    Test(Erlang.Tests.DictionaryKeysOwnerNames.ExitCase, Erlang.Tests.DictionaryKeysOwnerChecks.NativeOwnerExit);

    Test(Erlang.Tests.DictionaryKeysOwnerNames.OpaqueCase, Erlang.Tests.DictionaryKeysOwnerChecks.OpaqueReplacement);

    Test(Erlang.Tests.DictionaryKeysOwnerNames.AtomicsCase, Erlang.Tests.DictionaryKeysOwnerChecks.AtomicsKeys);

    Test(Erlang.Tests.DictionaryKeysCountersNames.CountersCase, Erlang.Tests.DictionaryKeysCountersChecks.Counters);

    Test(Erlang.Tests.DictionaryKeysCountersNames.RegexCase, Erlang.Tests.DictionaryKeysCountersChecks.Regex);

    Test(Erlang.Tests.DictionaryKeysCountersNames.BinaryCase, Erlang.Tests.DictionaryKeysCountersChecks.Binary);

    foreach (string family in new[]

    {

        Erlang.Tests.TimerPayloadNames.NativeFamily,

        Erlang.Tests.TimerPayloadNames.AtomicsFamily,

        Erlang.Tests.TimerPayloadNames.CountersFamily,

        Erlang.Tests.TimerPayloadNames.RegexFamily,

        Erlang.Tests.TimerPayloadNames.BinaryFamily

    })

    {

        Test(

            Erlang.Tests.TimerPayloadNames.FireCase + "/" + family,

            () => Erlang.Tests.TimerPayloadChecks.Run(Erlang.Tests.TimerPayloadMode.Fire, family)

        );

        Test(

            Erlang.Tests.TimerPayloadNames.CancelCase + "/" + family,

            () => Erlang.Tests.TimerPayloadChecks.Run(Erlang.Tests.TimerPayloadMode.Cancel, family)

        );

        Test(

            Erlang.Tests.TimerPayloadNames.ExitCase + "/" + family,

            () => Erlang.Tests.TimerPayloadChecks.Run(Erlang.Tests.TimerPayloadMode.OwnerExit, family)

        );

        Test(

            Erlang.Tests.TimerPayloadNames.VmCase + "/" + family,

            () => Erlang.Tests.TimerPayloadChecks.Run(Erlang.Tests.TimerPayloadMode.VmClose, family)

        );

    }

    Test(Erlang.Tests.TimerPayloadNames.OpaqueCase, Erlang.Tests.TimerPayloadChecks.OpaqueAlias);

    foreach (string family in new[]

    {

        Erlang.Tests.MonitorPayloadTestNames.NativeFamily,

        Erlang.Tests.MonitorPayloadTestNames.AtomicsFamily,

        Erlang.Tests.MonitorPayloadTestNames.CountersFamily,

        Erlang.Tests.MonitorPayloadTestNames.RegexFamily,

        Erlang.Tests.MonitorPayloadTestNames.BinaryFamily

    })

    {

        Test(

            Erlang.Tests.MonitorPayloadTestNames.DownCase + "/" + family,

            () => Erlang.Tests.MonitorPayloadChecks.Run(Erlang.Tests.MonitorPayloadMode.Down, family)

        );

        Test(

            Erlang.Tests.MonitorPayloadTestNames.CancelCase + "/" + family,

            () => Erlang.Tests.MonitorPayloadChecks.Run(Erlang.Tests.MonitorPayloadMode.Cancel, family)

        );

        Test(

            Erlang.Tests.MonitorPayloadTestNames.ExitCase + "/" + family,

            () => Erlang.Tests.MonitorPayloadChecks.Run(Erlang.Tests.MonitorPayloadMode.OwnerExit, family)

        );

        Test(

            Erlang.Tests.MonitorPayloadTestNames.VmCase + "/" + family,

            () => Erlang.Tests.MonitorPayloadChecks.Run(Erlang.Tests.MonitorPayloadMode.VmClose, family)

        );

    }



    Test(Erlang.Tests.BinaryHaltNames.Test, Erlang.Tests.BinaryHaltChecks.Run);

    Test(Erlang.Tests.BinaryArenaTestNames.PhysicalCase, Erlang.Tests.BinaryArenaChecks.Physical);

    Test(Erlang.Tests.BinaryArenaTestNames.ActiveCase, Erlang.Tests.BinaryArenaChecks.Active);

    Test(Erlang.Tests.BinaryArenaTestNames.HostCase, Erlang.Tests.BinaryArenaChecks.HostReservation);

    Test(Erlang.Tests.BinaryStoreNames.BinaryEtsCase, Erlang.Tests.BinaryStoreChecks.BinaryEts);

    Test(Erlang.Tests.BinaryStoreNames.BinaryPersistentCase, Erlang.Tests.BinaryStoreChecks.BinaryPersistent);

    Test(Erlang.Tests.BinaryArenaTestNames.AcRootCase, Erlang.Tests.BinaryArenaChecks.AcRootMetadata);

    Test(Erlang.Tests.ProcessLivenessTokenNames.TerminalCase, Erlang.Tests.ProcessLivenessTokenChecks.ClosedBeforeToken);

    Test(Erlang.Tests.ProcessLivenessTokenNames.LiveCase, Erlang.Tests.ProcessLivenessTokenChecks.LiveCancellation);

    Test(Erlang.Tests.ProcessLivenessTokenNames.InterruptedSendCase, Erlang.Tests.InterruptedSendChecks.Run);

    Test(Erlang.Tests.RegexCustodyNames.PhysicalCase, Erlang.Tests.RegexCustodyChecks.Physical);

    Test(Erlang.Tests.RegexCustodyNames.GenerationsCase, Erlang.Tests.RegexCustodyChecks.Generations);

    Test(Erlang.Tests.RegexCustodyNames.CompileImportCase, Erlang.Tests.RegexCustodyChecks.CompileImport);

    Test(Erlang.Tests.RegexLifecycleNames.RollbackCase, Erlang.Tests.RegexLifecycleChecks.FailedInstallRollback);

    Test(Erlang.Tests.RegexLifecycleNames.ReaderCase, Erlang.Tests.RegexLifecycleChecks.HostReaderHandoff);

    Test(Erlang.Tests.RegexLifecycleNames.AdmissionCase, Erlang.Tests.RegexLifecycleChecks.AdmissionOrders);

    Test(Erlang.Tests.RegexLifecycleNames.PublishedCase, Erlang.Tests.RegexLifecycleChecks.PublishedRollbackRefused);

    Test(Erlang.Tests.RegexForeignEngineNames.Case, Erlang.Tests.RegexForeignEngineChecks.DirectForeignActorDispose);

    Test(Erlang.Tests.RegexStoreNames.RegexEtsCase, Erlang.Tests.RegexStoreChecks.RegexEts);

    Test(Erlang.Tests.RegexStoreNames.RegexPersistentCase, Erlang.Tests.RegexStoreChecks.RegexPersistent);

    Test(Erlang.Tests.CountersExitNames.InitializerTest, Erlang.Tests.CountersExitChecks.InitializerDoneBeforeGlobalDrain);

    Test(Erlang.Tests.CountersExitNames.OrdinaryTest, Erlang.Tests.CountersExitChecks.OrdinaryExitPreservesIndependentHeap);



    Test(Erlang.Tests.BitStringComparisonNames.BoundaryCase, Erlang.Tests.BitStringComparisonChecks.Boundaries);

    Test(Erlang.Tests.BitStringComparisonNames.OwnedCase, Erlang.Tests.BitStringComparisonChecks.OwnedAndModule);

    Test(Erlang.Tests.BitStringComparisonNames.ResourceCase, Erlang.Tests.ResourceBinaryChecks.Comparison139);



    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MailboxBackingCaseNames.OnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.MailboxBackingChecks.OnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MailboxBackingCaseNames.OffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.MailboxBackingChecks.OffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxBackingCaseNames.OnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxBackingChecks.OnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxBackingCaseNames.OffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxBackingChecks.OffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxBackingCaseNames.ReleaseChangesMode,
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxBackingChecks.ReleaseChangesMode
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.RawMailboxBackingCaseNames.OnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.RawMailboxBackingChecks.OnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.RawMailboxBackingCaseNames.OffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.RawMailboxBackingChecks.OffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.RawMailboxBackingCaseNames.Priority,
        NifNativeBackend::Erlang.NifNativeBackend.RawMailboxBackingChecks.Priority
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingCaseNames.ExitOnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingChecks.ExitOnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingCaseNames.ExitOffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingChecks.ExitOffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingCaseNames.DownOnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingChecks.DownOnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingCaseNames.DownOffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.LocalSignalMailboxBackingChecks.DownOffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingCaseNames.ExitOnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingChecks.ExitOnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingCaseNames.ExitOffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingChecks.ExitOffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingCaseNames.DownOnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingChecks.DownOnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingCaseNames.DownOffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.PendingSignalMailboxBackingChecks.DownOffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyConversionCaseNames.OnToOff,
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyConversionChecks.OnToOff
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyConversionCaseNames.OffToOn,
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyConversionChecks.OffToOn
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyConversionCaseNames.Reversal,
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyReversalChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyBarrierCaseNames.Order,
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPolicyBarrierChecks.Run
    );

    Test(Erlang.Tests.OrdinaryCollectorNames.Case, Erlang.Tests.OrdinaryCollectorChecks.SourceBacking);

    Test(Erlang.Tests.CollectionRequestNames.OrdinaryCase, Erlang.Tests.CollectionRequestChecks.Ordinary);

    Test(Erlang.Tests.CollectionRequestNames.OwnedCase, Erlang.Tests.CollectionRequestChecks.Owned);

    Test(Erlang.Tests.CollectionRequestNames.OrdinaryBeamCase, Erlang.Tests.CollectionRequestChecks.OrdinaryBeam);

    Test(Erlang.Tests.CollectionRequestNames.OwnedBeamCase, Erlang.Tests.CollectionRequestChecks.OwnedBeam);

    Test(Erlang.Tests.OrdinaryCollectorNames.BeamCase, Erlang.Tests.BeamOwnedRootsChecks.OrdinaryTryReplay);

    Test(Erlang.Tests.VmStorageBirthNames.Birth, Erlang.Tests.VmStorageBirthChecks.Birth);

    Test(Erlang.Tests.VmStorageBirthNames.Dictionary, Erlang.Tests.VmStorageBirthChecks.DictionaryCollection);

    Test(Erlang.Tests.VmStorageBirthNames.Isolation, Erlang.Tests.VmStorageBirthChecks.Isolation);

    Test(Erlang.Tests.VmStorageBirthNames.Drain, Erlang.Tests.VmStorageBirthChecks.Drain);

    Test(Erlang.Tests.VmStorageBirthNames.Rollback, Erlang.Tests.VmStorageBirthChecks.Rollback);

    Test(
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxFailureNames.Prepare,
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxFailureChecks.Prepare
    );

    Test(
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxFailureNames.Release,
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxFailureChecks.Release
    );

    Test(
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxFailureNames.Complete,
        NifNativeBackend::Erlang.NifNativeBackend.DeferredMailboxFailureChecks.Complete
    );

    Test(Erlang.Tests.StatisticsTrapTestNames.Authentic, Erlang.Tests.StatisticsTrapChecks.Authentic);
    Test(Erlang.Tests.StatisticsTrapTestNames.Replies, Erlang.Tests.StatisticsTrapChecks.Replies);
    Test(Erlang.Tests.StatisticsTrapTestNames.Fault, Erlang.Tests.StatisticsTrapChecks.Fault);
    Test(Erlang.Tests.StatisticsTrapTestNames.Cancel, Erlang.Tests.StatisticsTrapChecks.Cancel);
    Test(Erlang.Tests.StatisticsTrapTestNames.Close, Erlang.Tests.StatisticsTrapChecks.Close);
    Test(Erlang.Tests.StatisticsTrapTestNames.Halt, Erlang.Tests.StatisticsTrapChecks.Halt);
    Test(Erlang.Tests.StatisticsTrapNativeCaptureNames.Case, Erlang.Tests.StatisticsTrapNativeCaptureChecks.Run);




    Test(Erlang.Tests.BinaryWrapperCapabilityNames.Case, Erlang.Tests.BinaryWrapperCapabilityChecks.Run);
    Test(Erlang.Tests.BinaryNestedPartOverrideNames.Case, Erlang.Tests.BinaryNestedPartOverrideChecks.Run);
    Test(Erlang.Tests.StacktraceContinuationNames.Case, Erlang.Tests.StacktraceContinuationChecks.Run);
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryCaseNames.ShortReference,
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryChecks.PreserveSmallReferenceShape
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryWritableCaseNames.Preservation,
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryWritableChecks.PreserveWriterCapacityAndAliases
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeWritableCaseNames.Bits,
        NifNativeBackend::Erlang.NifNativeBackend.NativeWritableChecks.PartialByte
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeWritableCaseNames.Close,
        NifNativeBackend::Erlang.NifNativeBackend.NativeWritableChecks.CloseWaitingSource
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SameHeapMailboxCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.SameHeapMailboxChecks.PhysicalSelfSend
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SameHeapMailboxCaseNames.Capability,
        NifNativeBackend::Erlang.NifNativeBackend.SameHeapMailboxChecks.ExactCanonicalCapability
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.TimerMailboxBackingCaseNames.OnHeap,
        NifNativeBackend::Erlang.NifNativeBackend.TimerMailboxBackingChecks.OnHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.TimerMailboxBackingCaseNames.OffHeap,
        NifNativeBackend::Erlang.NifNativeBackend.TimerMailboxBackingChecks.OffHeap
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.TimerMailboxBackingCaseNames.Wrapped,
        NifNativeBackend::Erlang.NifNativeBackend.TimerMailboxBackingChecks.Wrapped
    );
    Test(Erlang.Tests.WorkerLifecycleArgumentNames.Test, Erlang.Tests.WorkerLifecycleArgumentChecks.Run);
    Test(Erlang.Tests.WorkerLifecycleNames.PartialNormal, Erlang.Tests.WorkerLifecycleChecks.PartialNormal);
    Test(Erlang.Tests.WorkerLifecycleNames.PartialDirty, Erlang.Tests.WorkerLifecycleChecks.PartialDirty);
    Test(Erlang.Tests.WorkerLifecycleNames.Constructor, Erlang.Tests.WorkerLifecycleChecks.Constructor);
    Test(Erlang.Tests.WorkerLifecycleNames.ConcurrentClose, Erlang.Tests.WorkerLifecycleChecks.ConcurrentClose);
    Test(Erlang.Tests.WorkerLifecycleNames.IndependentErrors, Erlang.Tests.WorkerLifecycleChecks.IndependentErrors);
    Test(
        Erlang.Tests.RuntimeBuildMetadataTestNames.Case,
        Erlang.Tests.RuntimeBuildMetadataChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerObservationControlCaseNames.Native,
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerObservationControlChecks.Native
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerObservationControlCaseNames.Gather,
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerObservationControlChecks.Gather
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerObservationControlCaseNames.Managed,
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerObservationControlChecks.Managed
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.QueuedWallTimeCaseNames.Repeat,
        NifNativeBackend::Erlang.NifNativeBackend.QueuedWallTimeRepeatChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.QueuedWallTimeCaseNames.Snapshot,
        NifNativeBackend::Erlang.NifNativeBackend.QueuedWallTimeSnapshotChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailCaseNames.SuccessfulPhasesCase,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailChecks.SuccessfulPhases
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailCaseNames.WithheldCloseCase,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailChecks.WithheldClose
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailCaseNames.RunningCloseCase,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailChecks.RunningClose
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailCaseNames.FirstFailureCase,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailChecks.FirstFailure
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailCaseNames.FinishFailureCase,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateSourceTailChecks.FinishFailure
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateCaseNames.Cache,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateCacheChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateCaseNames.Feature,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateFeatureChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateCaseNames.Producers,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateProducerChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateCaseNames.Nested,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateNestedChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateControlCaseNames.SameActor,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateControlChecks.SameActorEnableWorkIdle
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateWorkerIdentityNames.Normal,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateWorkerIdentityChecks.NormalOutOfOrder
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateWorkerIdentityNames.Dirty,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateWorkerIdentityChecks.DirtyOutOfOrder
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateWorkerIdentityNames.Duplicate,
        NifNativeBackend::Erlang.NifNativeBackend.MicrostateWorkerIdentityChecks.DuplicatePhysicalThreadIdentity
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.HeapFunctionCaseNames.SourceBirth,
        NifNativeBackend::Erlang.NifNativeBackend.HeapFunctionChecks.CanonicalSourceBirth
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.HeapFunctionImportCaseNames.SourceImport,
        NifNativeBackend::Erlang.NifNativeBackend.HeapFunctionImportChecks.SourceImportedEnvironment
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.ExternalFunctionHeaderCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.ExternalFunctionHeaderChecks.OpaqueExternalMetadataKind
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.ExternalIdentifierCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.ExternalIdentifierChecks.PhysicalBirthAndReclaim
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.ExternalIdentifierCaseNames.Transfer,
        NifNativeBackend::Erlang.NifNativeBackend.ExternalIdentifierChecks.CrossHeapLeaseAndHostEscape
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.ExternalIdentifierCaseNames.Close,
        NifNativeBackend::Erlang.NifNativeBackend.ExternalIdentifierChecks.VmCloseWaitsForRealNode
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.OwnedListAppendCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.OwnedListAppendChecks.PhysicalPrefixAndOpaqueReplay
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.PreparedBeamValidationCaseNames.Isolation,
        NifNativeBackend::Erlang.NifNativeBackend.PreparedBeamValidationChecks.Isolation
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.UnchangedRegister550CaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.UnchangedRegister550Checks.Physical
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.ImmediateConsClosureCaseNames.NestedPhysical,
        NifNativeBackend::Erlang.NifNativeBackend.ImmediateConsClosureChecks.NestedPhysical
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.ImmediateConsClosureCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.ImmediateConsClosureChecks.Physical
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPortableInputCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.MailboxPortableInputChecks.PhysicalOccurrences
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordBeamCaseNames.Whole,
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordBeamChecks.OriginalWhole
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordBeamCaseNames.Roles,
        () =>
        {
            NifNativeBackend::Erlang.NifNativeBackend.NativeRecordBeamChecks.OperandGuards();

            return Task.CompletedTask;
        }
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapChecks.PhysicalDefinitionAndReclaim
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapCaseNames.Transfer,
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapChecks.TransferAndEscape
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapCaseNames.Source,
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapChecks.SourceBirthAndUpdate
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapCaseNames.Close,
        NifNativeBackend::Erlang.NifNativeBackend.NativeRecordHeapChecks.CloseWaitingSource
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.GroupLeaderRootCaseNames.Storage,
        NifNativeBackend::Erlang.NifNativeBackend.GroupLeaderRootChecks.StorageAndSnapshot
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.GroupLeaderRootCaseNames.Inheritance,
        NifNativeBackend::Erlang.NifNativeBackend.GroupLeaderRootChecks.InheritanceAndClose
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryChecks.PhysicalBirthAndReclaim
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryCaseNames.Graph,
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryChecks.GraphTransferAndHostEscape
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryCaseNames.Shutdown,
        NifNativeBackend::Erlang.NifNativeBackend.OrdinaryBinaryChecks.VmCloseWaitsRealInterest
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.HeapBitStringCaseNames.ReferenceShape,
        NifNativeBackend::Erlang.NifNativeBackend.HeapBitStringChecks.PreserveReferenceShape
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.HeapBitStringCaseNames.Physical,
        NifNativeBackend::Erlang.NifNativeBackend.HeapBitStringChecks.PhysicalBirthAndReclaim
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.HeapBitStringCaseNames.Transfer,
        NifNativeBackend::Erlang.NifNativeBackend.HeapBitStringChecks.TransferAndEscape
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerWallTimeCaseNames.References,
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerWallTimeReferenceChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerWallTimeCaseNames.Concurrent,
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerWallTimeConcurrentChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerWallTimeCaseNames.Dirty,
        NifNativeBackend::Erlang.NifNativeBackend.SchedulerWallTimeDirtyChecks.Run
    );
    Test(Erlang.Tests.OpaqueHostFunctionNames.MetadataCase, Erlang.Tests.OpaqueHostFunctionChecks.Metadata);
    Test(Erlang.Tests.OpaqueHostFunctionNames.ProviderCase, Erlang.Tests.OpaqueHostFunctionChecks.Provider);
    Test(Erlang.Tests.DirectInterpreterEntryNames.EvaluateCase, Erlang.Tests.DirectInterpreterEntryChecks.Evaluate);
    Test(Erlang.Tests.DirectInterpreterEntryNames.InvokeCase, Erlang.Tests.DirectInterpreterEntryChecks.Invoke);
    Test(Erlang.Tests.DirectInterpreterEntryNames.BeamCase, Erlang.Tests.DirectInterpreterEntryChecks.Beam);
    Test(Erlang.Tests.DirectInterpreterEntryNames.ErrorCase, Erlang.Tests.DirectInterpreterEntryChecks.Error);
    Test(Erlang.Tests.DirectInterpreterEntryNames.CancelCase, Erlang.Tests.DirectInterpreterEntryChecks.Cancel);
    Test(Erlang.Tests.DirectInterpreterEntryNames.OffActorCase, Erlang.Tests.DirectInterpreterEntryChecks.OffActor);
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsCaseNames.Isolation,
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsIsolationChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsCaseNames.InFlight,
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsInFlightChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsCaseNames.Nested,
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsNestedChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsCaseNames.Auxiliary,
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsAuxiliaryChecks.Run
    );
    Test(
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsCaseNames.Dirty,
        NifNativeBackend::Erlang.NifNativeBackend.CpuStatisticsDirtyChecks.Run
    );
    Test(Erlang.Tests.StatisticsContextSelectionNames.Interleaved, Erlang.Tests.StatisticsContextSelectionChecks.Interleaved);
    Test(Erlang.Tests.StatisticsContextSelectionNames.Adjacent, Erlang.Tests.StatisticsContextSelectionChecks.Adjacent);
    Test(Erlang.Tests.StatisticsContextSelectionNames.Inline, Erlang.Tests.StatisticsContextSelectionChecks.InitializerAndInline);
    Test(Erlang.Tests.StatisticsContextSelectionNames.Dirty, Erlang.Tests.StatisticsContextSelectionChecks.DirtyDispatch);
    Test(
        Erlang.Tests.StatisticsContextSelectionNames.DirtyWitness,
        Erlang.Tests.StatisticsContextSelectionChecks.DirtyWorkerWitness
    );

    var catalog = Erlang.Tests.TestRunCatalog.Create(tests.Select(test => test.Name));

    selectedTests = selection.Select(tests, catalog);

    if (selection.ListOnly)

    {

        await selection.WriteListingAsync(catalog, selectedTests.Select(test => test.Name));



        return 0;

    }

}

catch (ArgumentException failure)

{

    Console.Error.WriteLine(failure.Message);



    return Erlang.Tests.TestRunNames.InvalidArgumentsExitCode;

}



if (selection.IsPartial)

    Console.WriteLine(JsonSerializer.Serialize(new

    {

        Partial = true,

        SelectedCount = selectedTests.Count,

        TotalCount = tests.Count

    }));



int failed = 0;

foreach (var test in selectedTests)

{

    var watch = Stopwatch.StartNew();

    try

    {

        await test.Body().WaitAsync(Erlang.Tests.TestExecutionBudgets.For(test.Name));

        Console.WriteLine("PASS " + test.Name);

        results.Add(new

        {

            test.Name,

            Status = "Passed",

            Milliseconds = watch.ElapsedMilliseconds

        });

    }

    catch (Exception ex)

    {

        failed++;

        Console.WriteLine("FAIL " + test.Name + ": " + ex);

        results.Add(new

        {

            test.Name,

            Status = "Failed",

            Error = ex.ToString(),

            Milliseconds = watch.ElapsedMilliseconds

        });

    }

}

Console.WriteLine($"{selectedTests.Count - failed}/{selectedTests.Count} passed");

string? report = selection.ReportPath;

if (report is not null)

{

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);

    await File.WriteAllTextAsync(

        report,

        JsonSerializer.Serialize(

            selection.Report(

                selectedTests.Count - failed,

                failed,

                results,

                selectedTests.Count,

                tests.Count

            ),

            new JsonSerializerOptions { WriteIndented = true }

        )

    );

}

if (failed == 0 && !selection.IsPartial && selection.RegistryPath is not null)

    await File.WriteAllTextAsync(

        selection.RegistryPath,

        JsonSerializer.Serialize(

            exportRegistry.Exports.Select(e => new

            {

                e.Module,

                e.Function,

                e.Arity,

                Status = Erlang.Tests.MfaRegistryMetadataNames.Implemented,

                CompatibilityLedger = Erlang.Tests.MfaRegistryMetadataNames.CompatibilityLedger,

                Evidence = $"mfa/{e.Module}:{e.Function}/{e.Arity}",

                Limits = "Single direct contract case plus feature regressions; complete error/options and OTP differential verification pending"

            }),

            new JsonSerializerOptions { WriteIndented = true }

        )

    );

return failed == 0 ? 0 : 1;
