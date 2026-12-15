-module(selected_views).
-export([part/1,format/1]).
-record(row,{a,b,tail}).
part({_,Name,Id}) when is_atom(Name) -> {Name,Id};
part({Key,_,Id}) -> {Key,Id};
part(P) when is_pid(P); is_port(P) -> {P,node(P)};
part(P) -> P.
format(X) ->
    R=prepare(X),
    {{A,B},{C,D}}=both(R#row.a,R#row.b),
    {ready,R#row{a=io_lib:format("~w:~w",[A,B]),b=io_lib:format("~w:~w",[C,D])}}.
prepare(#row{}=R) -> R#row{tail=true}.
both(A,B) ->
    case {part(A),part(B)} of
        {{_,_},{_,_}}=Pair -> Pair;
        {{X,Y},V} -> {{X,Y},{V,Y}};
        {V,{X,Y}} -> {{V,Y},{X,Y}};
        {X,Y} -> {{X,missing},{Y,missing}}
    end.
