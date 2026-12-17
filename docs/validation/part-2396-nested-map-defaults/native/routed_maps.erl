-module(routed_maps).
-export([handle/1]).
handle(#{body:=_,info:=#{stamp:=_}=Data}=Input) ->
    case whereis(routed_maps_target) of
        undefined ->
            case maps:get(skip,Data,false) of
                false ->
                    deliver(local,#{kind=>absent,body=>{missing,receiver},info=>#{stamp=>os:type()}});
                true ->
                    pass
            end,
            deliver(local,Input);
        _ ->
            routed_maps_target ! {event,Input}
    end;
handle(_) -> ignored.
deliver(Tag,X) -> self() ! {Tag,X}.
