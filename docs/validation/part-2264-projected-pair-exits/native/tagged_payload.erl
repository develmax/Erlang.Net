-module(tagged_payload).
-export([convert/3,keep/3]).
convert(Dest,Input,Opts) ->
    case decode(Input, [key]) of
        {k,P} -> submit(Dest,{submit,{key,P},Opts});
        {error,_}=Error -> Error
    end.
keep(Dest,Input,Opts) ->
    case decode(Input, [key]) of
        {k,P}=Pair -> submit(Dest,{submit,{key,P},Opts,Pair});
        {error,_}=Error -> Error
    end.
decode(Input,_) -> erlang:hd(Input).
submit(Dest,Payload) -> {Dest,Payload}.
