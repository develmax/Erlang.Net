%% SPDX-License-Identifier: Apache-2.0
-module(rand_guest).
-export([run/0]).

run() ->
    Algs = [exs64,exsplus,exsp,exsss,exs1024,exs1024s,exrop,exro928ss,dummy,default],
    {[{Alg,exercise(Alg)} || Alg <- Algs], plugin()}.

exercise(Alg) ->
    erase(rand_seed),
    undefined = rand:export_seed(),
    Initial = rand:seed(Alg,{13,17,19}),
    Initial = get(rand_seed),
    Last = steps(12,Initial),
    Last = erase(rand_seed),
    undefined = rand:export_seed(),
    rand:export_seed_s(Last).

steps(0,State) -> State;
steps(N,State) ->
    {X,New} = rand:uniform_s(95,State),
    X = rand:uniform(95),
    true = erlang:garbage_collect(),
    New = get(rand_seed),
    Export = rand:export_seed_s(New),
    Export = rand:export_seed(),
    steps(N-1,New).

plugin() ->
    {Handler,_} = rand:seed_s(exsss,{13,17,19}),
    New = Handler#{uniform_n := fun(N,{H,Value}=Old) ->
        Old = erase(rand_seed),
        true = erlang:garbage_collect(),
        {N-1,{H,Value+1}}
    end},
    State = {New,5},
    State = rand:seed(State),
    17 = rand:uniform(18),
    21 = rand:uniform(22),
    true = erlang:garbage_collect(),
    {New,7} = get(rand_seed),
    rand:export_seed().
