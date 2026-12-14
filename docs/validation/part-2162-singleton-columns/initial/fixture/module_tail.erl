-module(module_tail).
-export([run/2, open/3]).
run(K,Opts) -> closed(K,Opts,maps).
closed(K,Opts,Mod) -> Mod:get(K,Opts#{alias:=Mod}).
open(K,Opts,Mod) -> Mod:get(K,Opts#{alias:=Mod}).
