-module(callback_options).
-export([start/2,start/4,open/2,finish/2]).
start(Path,Options) ->
    Acc=fun(X,A,S) -> {[X|A],S} end,
    case ?MODULE:open(Path,[flag]) of
        {opened,Fd} ->
            Empty=list_to_binary([]),
            Items=[{Empty,Path,Fd}],
            Opts=extend(Options,[{next,fun resume/3,Items},{collect,Acc},
                                 {lookup,fun find/2},{table,fun read_item/3,fun write_item/4,[]},
                                 {finish,fun close/1}]),
            ?MODULE:finish([],Opts);
        Error -> Error
    end.
start(Path,C,State,Options) ->
    Pair={callbacks(C),State},
    Acc=fun(X,A,S) -> {[X|A],S} end,
    Hook=fun(X,S) -> {S,X} end,
    case ?MODULE:open(Path,[flag]) of
        {opened,Fd} ->
            Empty=list_to_binary([]),
            Items=[{Empty,Path,Fd}],
            Opts=extend(Options,[{collect,Acc},{finish,fun close/1},
                                 {next,fun resume/3,Items},{lookup,fun find/2},
                                 {hook,Hook},{table,fun read_item/3,fun write_item/4,[]},{pair,Pair}]),
            ?MODULE:finish([],Opts);
        Error -> Error
    end.
callbacks(C) -> C.
open(failed,_) -> failed;
open(P,[flag]) -> {opened,{file,P}}.
extend(A,B) -> A++B.
finish([],Opts) -> Opts.
resume(X,Y,Z) -> {X,Y,Z}.
close(X) -> X.
find(X,Y) -> {X,Y}.
read_item(A,B,C) -> {A,B,C}.
write_item(A,B,C,D) -> {A,B,C,D}.
