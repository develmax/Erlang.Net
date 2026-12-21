internal static class UpdateMessages
{
    internal const string Usage = "analyze|stage VERSION OTP_GIT NEW_DIRECTORY [ZIP SHA256] (run from repository root)";
    internal const string Existing = "Output must be a new directory outside the source trees.";
    internal const string WrongPin = "Invalid official OTP baseline, release identity or ancestry.";
    internal const string WrongArchive = "Windows release SHA-256 mismatch.";
    internal const string Asset = "Missing, ambiguous or invalid release input: ";
    internal const string Failed = "Command failed: ";
    internal const string Commands = "prepare STAGE OTP_GIT ZIP RELEASE_JSON WORK | refresh WORK | contracts WORK OTP_GIT | " +
        "queues WORK OUTPUT | boot WORK INSTALLATION RUN | profiles WORK TARGET CONTROL OUTPUT [SCHEMAS] | " +
        "compare WORK BEAM MANAGED RESULT | package WORK | apply|rollback WORK CHECKOUT";
    internal const string Review = "Candidate only. Review manual gates before promoting.";
}
