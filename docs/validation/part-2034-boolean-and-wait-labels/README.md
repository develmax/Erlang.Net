# Part 2034 — Apply closed Boolean argument facts and coalesce wait entries

The closed private argument analysis accepts the existing proven Boolean operators and call results, alongside literal initialization and direct recursive forwarding. A grouped cons branch can reject true when its argument is proven Boolean and the pattern requires false. The public argument control retains an exact comparison with false. The physical label pass applies the pinned beam_jump rule to consecutive labels immediately before a wait, keeping the first label for both the branch and restart edge.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 99 | 56 | 43 | 0 | 0 |
| Candidate | 99 | 56 | 43 | 0 | 0 |

The explicit uncached comparison takes 228.938 seconds with one worker. The baseline rows are selected from the previous immutable 231-file run. Seven output hashes change. Two functions gain normalized instruction equality and none lose it. Whole-file equality is unchanged. [Reference identity](identity.json) · [scope](modules.txt) · [baseline](baseline.json) · [candidate](candidate.json) · [timing](candidate.json.timings.json) · [hashes](delta.json) · [normalized functions](normalized.terms).

Seven focused tests pass, including the preceding compiler's two failures. Pinned ERTS prepares all seven changed images. Six ordinary modules load and their metadata exports agree. The preloaded erlang image is prepared separately. The generated user supervisor returns the same result as the release after a delayed registration following its timed wait. Four separate synthetic Boolean observations agree. [Focused cases](focused.json) · [prior failures](focused-baseline.log) · [loader](release-load.json) · [actual wait probe](user-wait.eval) · [actual wait output](user-wait-candidate.terms) · [synthetic observations](native-candidate.terms).

The user supervisor still differs. Its grouped flag branches now have the reference decisions and outgoing literal. Their remaining difference is the order of two Y homes. The wait branch still combines two disjoint lifetimes into one stack slot where the release allocates two and trims the accepted path. The terminal relay constructor still keeps a redundant Y copy across a heap check. [Flag instructions](check_flags.candidate.terms) · [wait instructions](wait_for_user_p.candidate.terms). The full 1,366-file acceptance remains open.
