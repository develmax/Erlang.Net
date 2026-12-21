internal static class NifPlatformValidationDiagnostics
{
    internal const string MissingAdapter = "The selected runtime asset has no native set_option adapter";
    internal const string MissingSlot = "The runtime did not bind the native variadic set_option slot";
    internal const string RegistrationFailed = "Native registration failed";
    internal const string UnexpectedOption = "Unsupported option was accepted";
    internal const string TupleFailed = "Variadic empty/bounded tuple contract failed";
    internal const string CallbackReplaced = "Native callback replacement was admitted";
    internal const string ForeignBridge = "Foreign VM borrowed the process bridge";
    internal const string EnvironmentFailed = "Independent native environment allocation failed";
    internal const string IntegerRoundtripFailed = "Native integer callback roundtrip failed";
    internal const string AliasFailed = "Initializer alias failed";
    internal const string TupleCallbackFailed = "Native tuple17 varargs callback failed";
    internal const string TupleOrderMismatch = "Native tuple17 element order differs";
    internal const string RejectedTarget = "64-bit target rejected";
    internal const string UnsupportedAbi = "Unsupported ABI admitted";
    internal const string LayoutMismatch = "Host managed ABI differs from declared native layout";
    internal const string InvalidElfProfile = "ELF capsule architecture/page alignment differs from the host profile";
    internal const string UnsupportedArchitecture = "Unsupported ELF architecture was accepted";
    internal const string MissingLibrary = "Missing library was admitted";
    internal const string PublicationFailed = "NIF fixture BEAM publication failed";
    internal const string LoadFailed = "Native image load returned ";
    internal const string ResultMismatch = "Native fixture values differ from OTP";
    internal const string VarargsOrderMismatch = "Native varargs tuple element order differs";
    internal const string Expected32 = "The 32-bit runtime gate probe requires an actual pointer-size-4 process.";
    internal const string UnexpectedRuntime = "The 32-bit runtime source profile changed; require new full runtime/NIF acceptance.";
    internal const string VariadicProbe = "The native variadic probe did not preserve managed argument values or widths.";
}
