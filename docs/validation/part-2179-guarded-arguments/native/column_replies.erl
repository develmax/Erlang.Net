-module(column_replies).
-export([deliver/3, action/3, action/1, list_effect/2, record_effect/2]).
deliver({normal,A,B},_From,S) ->
    R = (catch ?MODULE:action(item,A,B)),
    {accepted,R,S};
deliver({raised,A,B},_From,S) ->
    R = (catch ?MODULE:action(raise,A,B)),
    {accepted,R,S};
deliver({single,A},_From,S) ->
    R = (catch ?MODULE:action(A)),
    {accepted,R,S};
deliver(Q,From,S) ->
    ?MODULE:record_effect(unknown,[Q,From]),
    {accepted,{error,{original,Q}},S}.
action(raise,A,B) -> throw({thrown,B,A});
action(Tag,A,B) -> {Tag,A,B}.
action(A) -> {seen,A}.

list_effect(simple,{A,B}) ->
    ?MODULE:record_effect(single,[A,B]), sent;
list_effect(parts,{Id,Data}) ->
    {A,B} = Data,
    ?MODULE:record_effect(split,[Id,B,A]), sent;
list_effect(group,{Id,Data}) ->
    Z = case Data of
            {A,B,C} -> ?MODULE:record_effect(long,[B,A,C]);
            {A,B} -> ?MODULE:record_effect(short,[A,B])
        end,
    ?MODULE:record_effect(joined,[Id,lists:reverse(Z)]), sent;
list_effect(Tag,Payload) ->
    ?MODULE:record_effect(other,[Tag,Payload]), skipped.
record_effect(Tag,L) -> put(effect_row,{Tag,L}), L.
