-module(state_inbox).
-export([run/1]).
-record(st,{key,value,attribute,choices=[]}).
run(Sender) -> handle(Sender,#st{key=tag}).
handle(Owner,#st{key=K}=S) ->
    _=touch(S),
    receive
        {Client,write,Raw} ->
            Opt=identity(),
            case catch convert(Raw,Opt,Opt) of
                V when is_binary(V), byte_size(V) < 6 ->
                    _=store(K,V), _=finish(K), Client ! written,
                    handle(Owner,S#st{value=V});
                _ ->
                    Client ! {invalid,{value,Raw}},
                    handle(Owner,S)
            end;
        {Client,choose,Pair} ->
            case Pair of
                {A,B} when is_atom(A),is_atom(B) ->
                    Client ! chosen, handle(Owner,S#st{attribute=Pair});
                _ ->
                    Client ! {invalid,{pair,Pair}}, handle(Owner,S)
            end;
        {Client,names,Values} ->
            case collect(Values) of
                List when is_list(List) -> Client ! accepted, handle(Owner,S#st{choices=List});
                _ -> Client ! {invalid,Values}, handle(Owner,S)
            end;
        {Client,read} -> Client ! {value,load(K)}, handle(Owner,S);
        {Client,query} ->
            R=case S#st.attribute of undefined -> empty; X -> {pair,X} end,
            Client ! {current,R},handle(Owner,S);
        {Client,discard} ->
            Client ! discarded,handle(Owner,S#st{attribute=undefined});
        {Client,stop} -> complete(Client,Owner,S);
        _ -> handle(Owner,S)
    after 100 -> handle(Owner,S)
    end.
touch(V) -> put(latest,V).
store(K,V) -> put(K,V).
finish(K) -> put(finished,K).
load(K) -> get(K).
collect(bad) -> no;
collect(V) -> V.
identity() -> get(name).
convert(broken,_,_) -> error(invalid);
convert(Value,_,_) -> Value.
complete(Client,Owner,S) -> Client ! {done,Owner,S}.
