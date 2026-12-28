-module(nif_error_probe).
-export([direct/2, apply_constant/2, apply_dynamic/4, indirect/2, invoke/3, non_tail/4, variadic/1, fun_literal/2, fun_apply/2]).

direct(Path, Info) ->
    erlang:load_nif(Path, Info).

apply_constant(Path, Info) ->
    erlang:apply(erlang, load_nif, [Path, Info]).

apply_dynamic(M, F, Path, Info) ->
    erlang:apply(M, F, [Path, Info]).

indirect(Path, Info) ->
    nif_error_probe:invoke(fun erlang:load_nif/2, Path, Info).

invoke(Fun, Path, Info) ->
    Fun(Path, Info).

non_tail(M, F, Path, Info) ->
    {wrapped, erlang:apply(M, F, [Path, Info])}.

variadic(Args) ->
    erlang:apply(erlang, load_nif, Args).

fun_literal(Path, Info) ->
    (fun erlang:load_nif/2)(Path, Info).

fun_apply(Path, Info) ->
    erlang:apply(fun erlang:load_nif/2, [Path, Info]).
