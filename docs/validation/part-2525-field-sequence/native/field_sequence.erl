-module(field_sequence).
-export([run/1,other/1,overlap/1,checked/1]).
run(V) -> [header,
 begin A=element(2,V),first(A) end |
 begin B=element(3,V),last(B) end].
other(V) -> [begin A=element(4,V), first(A) end |
 begin B=element(2,V), last(B) end].
overlap(V) -> [begin A=element(2,V), first(A) end |
 begin B=element(2,V), last(B) end].
checked(V) -> [begin A=element(2,V),first(A) end |
 begin B=element(3,V),{V,last(B)} end].
first(abort) -> error(stop);
first(X) -> put(first,X),{first,X}.
last(X) -> put(last,X),[X].
