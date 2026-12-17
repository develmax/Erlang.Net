-module(inline_generators).
-compile({inline,[shift/1,keep/1]}).
-export([bytes/1,items/1,shifted/1]).
bytes(Bin) -> << <<(shift(X)):8>> || <<X>> <= Bin >>.
items(List) -> [shift(X) || X <- List, keep(X)].
shifted(X) -> shift(X).
shift(X) -> X+2.
keep(X) -> X > 1.
