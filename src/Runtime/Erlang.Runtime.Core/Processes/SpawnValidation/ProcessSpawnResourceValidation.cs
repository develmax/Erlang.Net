namespace Erlang;

internal readonly record struct ProcessSpawnResourceValidation(
    bool HasResourceOption,
    bool Invalid,
    bool DefaultDependentValidationPending
);
