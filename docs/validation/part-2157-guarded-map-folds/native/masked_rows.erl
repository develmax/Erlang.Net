-module(masked_rows).
-export([check/3,unequal/3]).
check(_,[],_) -> yes;
check([X|Xs],[X|Ys],[use|Ms]) -> check(Xs,Ys,Ms);
check([X|Xs],[X|Ys],[]) -> check(Xs,Ys,[]);
check([_|Xs],[_|Ys],[skip|Ms]) -> check(Xs,Ys,Ms);
check(_,_,_) -> no.
unequal(_,[],_) -> yes;
unequal([X|Xs],[X|Ys],[use|Ms]) -> unequal(Xs,Ys,Ms);
unequal([X|Xs],[X|Ys],[]) -> unequal(Xs,Ys,[]);
unequal([A|Xs],[A|Ys],[skip|Ms]) -> unequal(Xs,Ys,Ms);
unequal(_,_,_) -> no.
