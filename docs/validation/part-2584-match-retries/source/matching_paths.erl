-module(matching_paths).
-export([typed/1, guarded/2, sizes/1, avoid/1, stale/2, range/1]).
typed({evt,X}) when is_integer(X), X > 3 -> put(number,X);
typed({evt,Y}) -> put(other,Y);
typed(_) -> put(miss,false).
guarded({row,X},Y) when is_atom(Y), is_integer(X), X >= -2 -> put(Y,X);
guarded({row,A},B) -> put(B,{retry,A});
guarded(_,_) -> put(miss,false).
sizes({row,X}) when is_atom(X) -> put(first,X);
sizes({row,_,Y}) -> put(second,Y);
sizes(_) -> put(miss,false).
avoid(X) when is_tuple(X), tuple_size(X) =:= 3 -> put(large,X);
avoid(X) when is_tuple(X) -> put(small,X);
avoid(_) -> put(miss,false).
stale({row,X},X) when is_atom(X) -> put(same,X);
stale({row,V},W) -> put(rest,{V,W});
stale(_,_) -> put(miss,false).
range({value,_,X}) when is_integer(X), X >= -3, X < 30 -> put(selected,X+1);
range({value,_,X}) -> put(fallback,X);
range(_) -> put(miss,false).
