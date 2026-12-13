-module(product_site).
-export([closed/1,open/2]).
closed(X) ->
    Options=maps:merge(#{rows=>[a,b],zcols=>[c,d],lo=>2,hi=>4},X),
    Token=make_ref(),
    run(Options,3,Token,fun erlang:tuple_size/1).
run(#{rows:=R,zcols:=C,lo:=Lo,hi:=Hi},P,T,F)
      when is_list(R),is_list(C), Lo>=1,Lo=<(1 bsl 8),Hi>=1,Hi=<20 ->
    Count=lists:sum([F({A,B,Hi,Lo,P,T}) || B <- C, A <- R]),
    {Lo,Count};
run(_,_,_,_) -> error(badarg).
open(X,F) ->
    Options=maps:merge(#{rows=>[a,b],zcols=>[c,d],lo=>2,hi=>4},X),
    Token=make_ref(),
    unknown(Options,3,Token,F).
unknown(#{rows:=R,zcols:=C,lo:=Lo,hi:=Hi},P,T,F)
      when is_list(R),is_list(C), Lo>=1,Lo=<(1 bsl 8),Hi>=1,Hi=<20 ->
    Count=lists:sum([F({A,B,Hi,Lo,P,T}) || B <- C, A <- R]),
    {Lo,Count};
unknown(_,_,_,_) -> error(badarg).

