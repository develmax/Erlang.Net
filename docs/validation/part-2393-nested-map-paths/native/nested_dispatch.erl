-module(nested_dispatch).
-export([filter/2,show/1]).
filter(#{outer:=#{inner:=#{kind:=item,mode:=Mode}}}=Obj,_Conf) when Mode =/= skip ->
    case lists:member(allow,[allow]) of
        false -> ignored;
        true -> forward(Obj)
    end;
filter(Obj,_Conf) ->
    _=forward(Obj),
    ignored.
forward(Obj) -> put(last,Obj),sent.
show(Obj) when is_map(Obj) -> route(Obj).
route(#{value:={entry,V},data:=#{id:=I,extra:=#{code:=C}}}) ->
    mark(I),
    deliver(C,V);
route(#{value:=V,data:=#{id:=I}}) ->
    mark(I),
    raw(V).
mark(I) -> put(id,I).
deliver(C,V) -> {C,V}.
raw(V) -> {raw,V}.
