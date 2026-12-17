-module(nested_lookup).
-export([run/3,open/3]).
-record(info,{id,key}).
-record(cfg,{entries=[],base}).
run(R=#info{},K,C) -> route(R,K,C).
route(R,K,C) ->
    case proplists:get_value(K,C#cfg.entries) of
        undefined -> {skip,default,C#cfg.base};
        Rows ->
            case proplists:get_value(R#info.key,Rows) of
                {skip,_} -> {skip,default,K};
                {Kind,Value} -> {Kind,chosen,join(R,Value)};
                undefined -> {skip,default,K}
            end
    end.
open(R,K,C) ->
    case proplists:get_value(K,C#cfg.entries) of
        undefined -> {skip,default,C#cfg.base};
        Rows ->
            case proplists:get_value(R#info.key,Rows) of
                {skip,_} -> {skip,default,K};
                {Kind,Value} -> {Kind,chosen,join(R,Value)};
                undefined -> {skip,default,K}
            end
    end.
join(R,V) -> {R,V}.
