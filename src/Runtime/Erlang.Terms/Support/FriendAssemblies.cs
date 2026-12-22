using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo(Erlang.TermsAssemblyNames.Runtime)]
[assembly: InternalsVisibleTo(Erlang.TermsAssemblyNames.Serialization)]

[assembly: InternalsVisibleTo(Erlang.TermsAssemblyNames.Compiler)]
[assembly: InternalsVisibleTo(Erlang.TermsLibraryAssemblyNames.Stdlib)]
[assembly: InternalsVisibleTo(Erlang.TermsLibraryAssemblyNames.Kernel)]
[assembly: InternalsVisibleTo("Erlang.Runtime.Clr")]
[assembly: InternalsVisibleTo("Erlang.Runtime.Beam")]
[assembly: InternalsVisibleTo("Erlang.Beam.Format")]
