-module(membership_probe).
-export([qm_keys/1, qm_mode/1]).
qm_keys(Opts) ->
    case lists:keymember(one,1,Opts) orelse lists:keymember(two,1,Opts) of
        true -> Opts;
        false -> qm_mode(Opts)
    end.
qm_mode(Opts) ->
    case lists:member(alpha,Opts) of
        true -> qm_choose(alpha,Opts);
        false ->
            case lists:member(beta,Opts) of
                true -> qm_choose(beta,Opts);
                false -> qm_choose(alpha,Opts)
            end
    end.
qm_choose(Mode,[_,Rows|_]) -> qm_scan(Mode,Rows,[done]).
qm_scan(_Kind,[] = _End,Acc) -> Acc;
qm_scan(alpha,[#{entry := #{kind := alpha,item := {F,S,_}}}|Rest],Acc)
    when (F =:= 4) orelse ((F =:= 5) andalso (S =:= 3)) ->
    qm_scan(alpha,Rest,Acc);
qm_scan(alpha,[#{entry := #{kind := alpha,item := Item},opts := Opts}|Rest],Acc) ->
    case lists:member(good,Opts) of
        true -> [{found,Item}|Acc];
        false -> qm_scan(alpha,Rest,Acc)
    end;
qm_scan(beta,[#{entry := #{kind := beta,item := {F,_}}}|Rest],Acc)
    when (F =:= 8) orelse (F =:= 10) ->
    qm_scan(beta,Rest,Acc);
qm_scan(beta,[#{entry := #{kind := beta,item := Item},opts := Opts}|Rest],Acc) ->
    case lists:member(good,Opts) andalso not lists:member(bad,Opts) of
        true -> [{got,Item}|Acc];
        false -> qm_scan(beta,Rest,Acc)
    end.
