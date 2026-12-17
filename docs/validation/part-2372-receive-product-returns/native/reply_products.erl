-module(reply_products).
-export([hold/2,split/2,mixed/2]).
hold(K,S) ->
    case persistent_term:get(K, false) of
        false -> {{skip,none}, S};
        true ->
            {A,B} = work(queue:new(),K,hard,S),
            true = persistent_term:get(K, check),
            {{ok,A},B}
    end.
split(K,S) ->
    case persistent_term:get(K, false) of
        false -> {skip,S};
        true ->
            {A,B} = work(queue:new(),K,soft,S),
            {persistent_term:get(K,A),B}
    end.
mixed(K,S) ->
    case persistent_term:get(K, false) of
        false -> {skip,S};
        true ->
            {A,B} = open(queue:new(),K,soft,S),
            {persistent_term:get(K,A),B}
    end.
work(Q,K,T,S) ->
    receive
        again -> work(Q,K,T,S);
        {deliver,A} -> {A,S}
    after 0 -> {T,S}
    end.
open(_Q,_K,_T,S) ->
    receive {deliver,A} -> {A,S} after 0 -> timeout end.
