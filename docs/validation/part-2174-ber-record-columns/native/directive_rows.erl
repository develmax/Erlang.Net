-module(directive_rows).
-export([column_a/1, column_b/1, column_c/1, column_map/2, column_codes/1, column_capture/2]).
column_a(Data) -> column_unpack(a,Data,read).
column_b(Data) -> column_unpack(b,Data,read).
column_c(Data) -> column_unpack(c,Data,read).
column_unpack(Kind,Data,Option) ->
    {Item,_Tail} = column_read(Option,Data),
    try {ok,column_apply(Kind,Item)}
    catch
        Class:Exception:Stack when Class =:= error; Class =:= exit ->
            case Exception of
                {bad,{input,Reason}} -> {bad,{input,{Reason,Stack}}};
                Reason -> {bad,{input,{Reason,Stack}}}
            end
    end.
column_read(read,[H|T]) -> {H,T};
column_read(read,[]) -> missing.
column_apply(a,V) -> column_tag(V);
column_apply(b,V) -> column_exit(V);
column_apply(c,V) -> column_throw(V).
column_tag(V) -> {found,V}.
column_exit(V) -> exit({bad,{input,V}}).
column_throw(V) -> throw(V).
column_map(wrap,Data) ->
    case Data of
        L when is_list(L) -> column_rows(lists:map(fun(X) -> {item,X} end,L),[]);
        _ -> [One] = column_rows([Data],[]), One
    end;
column_map(zip,Data) ->
    case Data of
        L when is_list(L) -> column_rows(lists:map(fun(X) -> {zip,X} end,L),[]);
        _ -> [One] = column_rows([Data],[]), One
    end;
column_map(box,Data) ->
    case Data of
        L when is_list(L) -> column_rows(lists:map(fun(X) -> {box,X} end,L),[]);
        _ -> [One] = column_rows([Data],[]), One
    end;
column_map(raw,D) -> column_rows(D,[]);
column_map(repeat,D) -> column_rows(D,twice).
column_rows([double],[]) -> [first,second];
column_rows(L,[]) -> L;
column_rows(L,twice) -> [L,L].
column_capture(wrap,Data) ->
    case Data of
        L when is_list(L) -> column_rows(lists:map(fun(X) -> {Data,X} end,L),[]);
        _ -> [One] = column_rows([Data],[]), One
    end;
column_capture(raw,D) -> column_rows(D,[]);
column_capture(repeat,D) -> column_rows(D,twice).
column_codes(Data) ->
    [case column_code(V,[]) of 1 -> first; 3 -> third; 9 -> last; N -> {other,N} end || V <- Data].
column_code(<<N:8>>,[]) -> N.