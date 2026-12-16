-module(nested_cells).
-export([check/1]).
check(Input) -> scan([Input]).
scan([<<B,R/binary>>|Xs]) -> scan([B,R|Xs]);
scan([[X|Y]|Xs]) -> scan([X,Y|Xs]);
scan([B|_]) when 7 == B; 12 == B -> blocked;
scan([_|Xs]) -> scan(Xs);
scan([]) -> clear.
