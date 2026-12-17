-module(checked_carrier).
-export([go/2]).
go(R,Opts) ->
    {_,Bin} = Info = proplists:get_value(info,R),
    S = pair(read(Bin),search(Opts)),
    V = choose(find(S,Opts),S,Opts,Info),
    send(V,R,mode(Opts)).
read(B) -> B.
search(O) -> maps:get(flag,O,no).
pair(B,F) -> {B,F}.
find(_,O) -> maps:get(hit,O,false).
mode(O) -> maps:get(mode,O,none).
send(V,R,M) -> {V,R,M}.
choose(false,_,#{policy:=reject},_) -> false;
choose(false,_,#{policy:=here},_) -> node();
choose(false,S,#{policy:={M,F,A}},Info) ->
    {Name,Bin}=Info,
    apply(M,F,[S,Name,Bin|A]);
choose(false,S,_,Info) ->
    {Name,Bin}=Info,
    finish(S,Name,Bin);
choose(Node,_,_,_) -> Node.
finish(A,B,C) -> {A,B,C}.
