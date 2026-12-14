-module(list_option).
-export([option/2,render/1,write_pair/1,selected/2]).
option(A,O) -> take(mode,O,if A == empty -> value; true -> format(token,[A]) end).
format(token,[A]) -> {new,A}.
take(mode,O,V) -> {O,V}.
directory(root) -> get(dir).
join(A,B) -> {A,B}.
finish(A,B) -> {A,B}.
reject(Code,[]) -> put(reject,Code).
read(key,Opts) -> maps:get(key,Opts,undefined);
read(value,Opts) -> maps:get(value,Opts,undefined).
write_pair(D) ->
    case directory(root) of
        List when is_list(List) ->
            V=join(List,data),
            finish(V,join(D,name));
        _ -> reject(missing,[]), exit(no_source)
    end.
selected(D,O) ->
    case read(key,O) of
        undefined ->
            V=case read(value,O) of
                File when is_list(File) -> File;
                _ -> case directory(root) of
                    List when is_list(List) -> join(List,data);
                    _ -> reject(no_file,[]), exit(no_source)
                end
            end,
            finish(V,join(D,name));
        _ -> skip
    end.
render(O) ->
    case read(key,O) of
        [] -> [];
        S ->
            V=case S of
                undefined -> [fallback];
                [] -> [];
                S when is_list(S) -> S;
                _ -> reject(bad,[]),exit(invalid)
            end,
            [{outer,[{k,t},{element,V},{tail,1}],[]},stop]
    end.
