using System.Reflection;

namespace Erlang.Tests;

internal static class RegisterCapacityNames
{
    internal const string Mode = "capacity273";
    internal const string FixtureEnvironment = "ERLANG_REGISTER_CAPACITY273_FIXTURES";
    internal const string Expected = "original.etf";
    internal const string Observer = "register_capacity273_observer";
    internal const string Wide = "register_capacity273_wide";
    internal const string Boundary = "register_capacity273_boundary";
    internal const string Live = "register_capacity273_live";
    internal const string RunFunction = "run";
    internal const string StateType = "Erlang.BeamRegisterState";
    internal const string CapacityType = "Erlang.BeamRegisterCapacity";
    internal const string Failure = "Whole-image register capacity or actual root/clone semantics differ.";
    internal const string RoleOperandType = "Erlang.BeamOperand";
    internal const string RoleInstructions = "Instructions", RoleDefinition = "Definition", RoleClone = "MemberwiseClone";
    internal const string RoleFunctions = "Functions", RoleLambdas = "Lambdas", RoleArity = "Arity", RoleStructure = "Structure", RoleAtoms = "Atoms", RoleConservative = "Conservative";
    internal const string RoleUnsigned = "unsigned", RoleX = "x", RoleY = "y", RoleLabel = "label", RoleCount = "argument-count", RoleInteger = "integer", RoleAtom = "atom", RoleNil = "nil";
    internal const string RoleUnknown = "unknown_opcode475", RoleUnknownUnsigned = "unknown-unsigned-large", RoleUnknownCount = "unknown-count-large", RoleUnknownSmallUnsigned = "unknown-unsigned-small", RoleUnknownSmallCount = "unknown-count-small";
    internal const string RoleLabelOpcode = "label", RoleLine = "line", RoleDeallocate = "deallocate", RoleAllocate = "allocate", RoleAllocateHeap = "allocate_heap", RoleTestHeap = "test_heap", RoleTrim = "trim", RoleMove = "move";
    internal const string RoleAllocateLive = "allocate-live", RoleAllocateHeapLive = "allocate-heap-live", RoleTestHeapLive = "test-heap-live", RoleHighX = "explicit-high-x";
    internal const string RoleCallLast = "call_last", RoleCallExtLast = "call_ext_last", RoleApply = "apply", RoleReturn = "return";
    internal const string RoleBsMatch = "bs_match", RoleEnsureAtLeast = "ensure_at_least", RoleEnsureExactly = "ensure_exactly", RoleSkip = "skip", RoleEqual = "=:=", RoleBinary = "binary", RoleTail = "get_tail";
    internal const string RoleBsLive = "bs-match-live", RoleBsDestination = "bs-match-high-destination", RoleBsSource = "bs-match-high-source", RoleBsUnknown = "bs-match-unknown-command", RoleBsMalformed = "bs-match-malformed-command", RoleBsInvalidLive = "bs-match-invalid-live", RoleBsBadCount = "bs-match-malformed-count";
    internal const string RoleSelect = "select_val", RoleSelectHigh = "select-high-source", RoleSelectBad = "select-malformed-count";
    internal const string RoleBadLayout = "known-opcode-unknown-layout", RoleNegativeRole = "negative-metadata-role", RoleSelectDuplicate = "select-duplicate-choice", RoleSelectTarget = "select-invalid-target-kind";
    internal const int RoleLarge = 65536, RoleMinimum = 4, RoleExtra = 2, RolePrefix = 3, RoleUnit = 8, RolePatternBits = 16, RolePattern = 65279, RoleBinarySize = 15420, RoleTableCount = 6074;
    internal const int Full = 1024;
    internal const int Small = 64;
    internal const int Iterations = 32;
    internal const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
}
