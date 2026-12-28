namespace Erlang;

internal sealed record NifImageAdmissionGeneration(
    ProcessContext Context,
    SourceCodeEntry Caller,
    NifImageAdmissionOrigin Origin,
    ModuleCodeImage TargetImage,
    ModuleCodeDescriptor TargetDescriptor,
    ModuleCodeImage? CurrentImage,
    ModuleCodeImage? OldImage,
    ModuleCodeImage? PreviousNativeImage544,
    ModuleCodeDescriptor? CurrentDescriptor,
    BeamOnLoadTicket? PendingTicket,
    IReadOnlyDictionary<(string Module, string Function, int Arity), ErlangFunction> Bodies,
    IReadOnlyDictionary<(string Module, string Function, int Arity), object> SourceOwners
);
