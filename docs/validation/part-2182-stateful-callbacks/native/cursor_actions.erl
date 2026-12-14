-module(cursor_actions).
-export([run/2, apply_one/3, open_loop/2]).
run(State,Items) -> repeat(fun apply_one/3,State,Items).
apply_one(S,H,Flag) -> put(history,[{S,H,Flag}|get(history)]), H.
repeat(F,S,[Head|Rest]) ->
    Kind = case Rest of [] -> last; _ -> more end,
    case F(S,Head,Kind) of
        {next,Remainder,Output} -> [Output|repeat(F,S,[Remainder|Rest])];
        {next,<<>>} -> repeat(F,S,Rest);
        {next,Output} -> [Output|repeat(F,S,Rest)];
        {extra,Output} -> [Output|repeat(F,S,[{stop,no_more}])];
        {stop,Output} -> [Output]
    end.
open_loop(F,X) -> F(X).
