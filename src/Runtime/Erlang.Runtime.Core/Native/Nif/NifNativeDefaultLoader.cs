namespace Erlang;

internal static class NifNativeDefaultLoader
{
    internal static async ValueTask<Term> LoadAsync(
        ProcessContext context,
        SourceLoadNifCall captured,
        Term[] arguments,
        Func<string, NifNativeReviewedBasicAbi?>? approve
    )
    {
        if (captured.Image.Module == RuntimeBootstrapFileNames.Module && context.Runtime.Modules.HasBootstrapFileSystem)
            return await PrimFileBuiltinLoader.LoadAsync(context, captured, arguments).ConfigureAwait(false);
        if (captured.Image.Module == PrimBufferBuiltinNames.Module && context.Runtime.Modules.HasBootstrapFileSystem)
            return await PrimBufferBuiltinLoader.LoadAsync(context, captured, arguments).ConfigureAwait(false);
        if (captured.Image.Module == PrimTtyNames.Module && context.Runtime.Modules.IsBootstrapTtyImage(captured.Image))
            return await PrimTtyBuiltinLoader.LoadAsync(context, captured, arguments).ConfigureAwait(false);
        NifNativeLibraryPath nativePath = NifNativeFilename.ResolveWithStem(arguments[0], out byte[] stem, reviewed: approve is not null);
        string path = nativePath.DisplayPath;
        SourceCodeEntry caller = captured.Consume(context);
        NifNativeCapabilityProfile profile;
        if (approve is null)
            profile = NifNativeCapabilityProfile.ForHostLibrary(nativePath);
        else
        {
            NifNativeReviewedBasicAbi capability = approve(path)
                ?? throw new UnauthorizedAccessException(NifNativeDefaultLoaderNames.Permission);
            if (!capability.NativeLibraryPath.SameFileName(nativePath))
                throw new UnauthorizedAccessException(NifNativeDefaultLoaderNames.Permission);
            profile = NifNativeCapabilityProfile.ForReviewedBasicAbi(capability);
        }

        try
        {
            await using var reservation = await context.Runtime.Modules.ReserveNativeNifImage544Async(context);
            if (!ReferenceEquals(reservation.Generation.Caller.Image, caller.Image)
                || !ReferenceEquals(reservation.Generation.Caller.Owner, caller.Owner))
                throw new NifImageAdmissionException(NifImageAdmissionFailure.GenerationChanged);

            if (OperatingSystem.IsWindows() && stem.Length >= NifNativeWindowsLoaderNames.MaximumPathBytes
                - NifNativeDefaultLoaderNames.WindowsSuffix.Length)
            {
                return Error(
                    NifNativeDefaultLoaderNames.LoadFailed,
                    NifNativeLoadStageException.OpenFailure(stem, NifNativeLoadReasonText.NameTooLong)
                );
            }

            await reservation.InitializeAndCommitAsync(cancellation => NifNativeImageInitializer.InitializeAsync(
                reservation,
                profile,
                arguments[1],
                cancellation
            ));

            return Term.A(CommonAtomNames.Ok);
        }
        catch (NifNativeLoadStageException failure)
        {
            return Error(failure.Category, failure.Format(stem));
        }
        catch (NifNativeEntryAdmissionException failure)
        {
            return Error(failure.PublicReason.Category, failure.PublicReason.Format(context.Runtime));
        }
        catch (NifNativeLoadVetoException failure)
        {
            return Error(failure.PublicReason.Category, failure.PublicReason.Format(context.Runtime));
        }
        catch (NifNativeUpgradeVetoException failure)
        {
            return Error(failure.Category544, failure.Reason544);
        }
        catch (NifImageAdmissionException failure) when (failure.Failure is
            NifImageAdmissionFailure.OldCode or NifImageAdmissionFailure.Reload or NifImageAdmissionFailure.UpgradeUnsupported)
        {
            string category = failure.Failure switch
            {
                NifImageAdmissionFailure.OldCode => NifNativeDefaultLoaderNames.OldCode,
                NifImageAdmissionFailure.Reload => NifNativeDefaultLoaderNames.Reload,
                _ => NifNativeDefaultLoaderNames.Upgrade
            };

            return Error(category, NifNativeAdmissionReason.Format(failure.Failure, context.Runtime, caller.Image.Module));
        }
        catch (NotSupportedException failure) when (failure.Message is
            NifNativeDiagnostics.UnsupportedNativeEntry or NifNativeDiagnostics.NoDeclaredNif or
            NifNativeDiagnostics.UntrustedFunction or NifNativeDiagnostics.ModuleIdentity)
        {
            return Error(NifNativeDefaultLoaderNames.BadLibrary, failure.Message);
        }
        catch (InvalidOperationException failure) when (failure.Message == NifNativeDiagnostics.NullNativeEntry)
        {
            return Error(NifNativeDefaultLoaderNames.BadLibrary, NifNativeLoadReasonText.InitFailed);
        }
        catch (InvalidOperationException failure) when (failure.Message == NifNativeDiagnostics.LoadVeto)
        {
            return Error(NifNativeDefaultLoaderNames.Load, failure.Message);
        }
    }

    private static Term Error(string category, string reason) => Term.Tuple(
        Term.A(CommonAtomNames.Error),
        Term.Tuple(Term.A(category), Term.String(reason))
    );
}
