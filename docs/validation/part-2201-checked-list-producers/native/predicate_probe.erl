-module(predicate_probe).
-export([qd_collect/5,qd_step/9,qd_check/3,qd_get/2]).
qd_collect(Inputs,Dest,Probe,Env,Opts) ->
    Suffix = qd_default(suffix,Opts,".bin"),
    Private = qd_flag(p,Opts),
    Hidden = qd_flag(h,Opts),
    {Acc,Fault} = lists:foldl(fun(Item,{Set,Failed}) ->
        qd_step(Item,Dest,Suffix,Env,Set,Private,Hidden,Failed,Opts)
    end,{qd_new(),false},Inputs),
    {qd_observe(Probe,Acc),Fault}.
qd_default(_,_,D) -> D.
qd_flag(K,Opts) -> lists:member(K,Opts).
qd_new() -> [].
qd_observe(K,List) -> {K,List}.
qd_step({Expected,Data,Control},Dest,Suffix,Env,Set,Private,Hidden,Failed,Opts) ->
    Input = qd_bind(Control,Data),
    case catch {done,qd_access(Input,Env,Opts)} of
        {done,{Id,Item}} ->
            qd_check(Id,Expected,Input),
            case ((not qd_a(Item)) orelse Private)
                 andalso ((not qd_b(Item)) orelse Hidden) of
                true ->
                    Text = qd_value(Item,Opts),
                    Name = atom_to_list(Expected) ++ Suffix,
                    Details = [{kind,qd_type(Item)}],
                    qd_write(Text,Dest,Name,Details),
                    {qd_push(Id,Set),Failed};
                false -> {Set,Failed}
            end;
        Problem ->
            qd_report(failed,[Input,Problem,4]),
            {Set,true}
    end.
qd_bind(broken,_) -> throw(before_catch);
qd_bind(K,V) -> {K,V}.
qd_access({ignored,_},_,_) -> wrong;
qd_access({raise,_},_,_) -> throw(problem);
qd_access({recover,Item},_,_) -> throw({done,{recover,Item}});
qd_access({K,V},_,_) -> {K,V}.
qd_a(first) -> true;
qd_a(_) -> false.
qd_b(second) -> true;
qd_b(_) -> false.
qd_value(stop,_) -> throw(early);
qd_value(T,_) -> T.
qd_type(Item) -> Item.
qd_write(Text,fail,Name,[{kind,Text}]) -> throw({write,Name});
qd_write(Text,_,_,[{kind,Text}]) -> Text.
qd_push(X,Set) -> [X|Set].
qd_report(failed,[{ignored,bad},{done,wrong},4]) -> throw(branch);
qd_report(_,_) -> ok.
qd_check(M,M0,Arg) ->
    N = M,
    N0 = M0,
    case N of
        [$# | _] -> done;
        _ -> if N =/= N0 -> qd_difference(mismatch,[Arg,M]);
                true -> done
             end
    end,
    done.
qd_difference(mismatch,[Arg,M]) -> throw({different,Arg,M}).
qd_get(K,{bag,Items,_}) ->
    case qd_filter(K,Items) of
        [{row,_,Value}] -> Value;
        [] -> []
    end.
qd_filter(K,[{row,K,_}=R|Rest]) -> [R|qd_filter(K,Rest)];
qd_filter(K,[_|Rest]) -> qd_filter(K,Rest);
qd_filter(_,[]) -> [].
