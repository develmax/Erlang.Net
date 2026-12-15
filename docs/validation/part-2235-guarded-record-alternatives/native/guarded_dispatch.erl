-module(guarded_dispatch).
-export([run/2,observe/4]).
-record(conf,{version,limit,mode}).
-record(entry,{data}).
run(#conf{mode=S,limit=L,version=V}=C,B)
    when S == all; is_integer(S), S > 1, is_integer(V), V >= 4, is_integer(L), L >= 12 ->
    catch process_entry(C,B);
run(C,B) when is_record(B,entry) ->
    guarded_dispatch:observe(4,tag,first,[marker,C|[B]]),
    X={saved,convert(C,B)},
    finish(C,X);
run(C,B) when is_tuple(B),element(1,B) == plain ->
    guarded_dispatch:observe(4,tag,second,[marker,C|[B]]),
    X={saved,B},
    finish(C,X).
process_entry(_,B) -> throw({caught,B}).
observe(_,_,T,_) -> put(event,T).
convert(_,B) -> {converted,B}.
finish(_,X) -> X.
