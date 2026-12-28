-module(reduction_protocol).
-export([run/0]).

run() ->
    {R0,_}=erlang:statistics(reductions),
    {E0,_}=erlang:statistics(exact_reductions),
    {reductions,P0}=erlang:process_info(self(),reductions),
    true=erlang:bump_reductions(37),
    {reductions,P1}=erlang:process_info(self(),reductions),
    A={R1,DR1}=erlang:statistics(reductions),
    B={E1,DE1}=erlang:statistics(exact_reductions),
    true=erlang:yield(),
    {reductions,P2}=erlang:process_info(self(),reductions),
    C={R2,DR2}=erlang:statistics(reductions),
    D={E2,DE2}=erlang:statistics(exact_reductions),
    true=(P1-P0>=37),true=(P2>=P1),
    true=(R1-R0=:=DR1),true=(E1-E0=:=DE1),
    true=(R2-R1=:=DR2),true=(E2-E1=:=DE2),
    true=(DR2>=37),true=(DE2>=37),
    {{R0,E0},{P0,P1,P2},A,B,C,D}.
