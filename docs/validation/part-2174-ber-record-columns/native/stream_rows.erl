-module(stream_rows).
-export([row/2, enums/2, choice/2, sizes/2, strict/2, shared/2, suffix/2]).
row(Input,Opts) ->
    Items = read(Input,Opts),
    [H|T] = Items,
    First = begin
        N = size_of(H,[]),
        if 1 =< N, N =< 4 -> N; true -> exit({too,large}) end
    end,
    {Value,More} = case T of
        [{9,V}|Tail] -> {read(V,[]),Tail};
        _ -> {missing,T}
    end,
    [Last|Rest] = More,
    End = read(Last,[]),
    case Rest of [] -> true; _ -> exit({extra,Rest}) end,
    Result = {line,First,Value,End},
    Result.
enums(Input,Opts) ->
    Items = read(Input,Opts),
    {Field,After} = case Items of
        [{7,V}|Tail] ->
            {case size_of(V,[]) of 0 -> empty; 1 -> one; Other -> {size,Other} end,Tail};
        _ -> {absent,Items}
    end,
    [H|T] = After,
    Last = read(H,[]),
    case T of [] -> true; _ -> true end,
    Out = {fields,Field,Last},
    Out.
choice(Input,Opts) ->
    Items = read(Input,Opts),
    case (case Items of [X] -> X; _ -> Items end) of
        {1,V} -> {count,case size_of(V,[]) of 0 -> empty; 1 -> one; K -> {size,K} end};
        {3,V} -> {raw,read(V,[])};
        Key -> {unknown,keep(Key)}
    end.
sizes(Input,Opts) ->
    Items = read(Input,Opts),
    [H|T] = Items,
    First = read(H,[]),
    [V|Rest] = T,
    Last = begin
        N = size_of(V,[]),
        if 0 =< N, N =< 2 -> N; true -> exit({bad,size}) end
    end,
    case Rest of [] -> true; _ -> true end,
    Out = {sizes,First,Last},
    Out.
strict(Input,Opts) ->
    Items = read(Input,Opts),
    [H|T] = Items,
    Value = case size_of(H,[]) of 0 -> empty; 1 -> single; X -> exit({size,X}) end,
    case T of [] -> true; _ -> exit({extra,T}) end,
    Out = {value,Value},
    Out.
shared(Input,Opts) ->
    Items = read(Input,Opts),
    [H|T] = Items,
    Value = case size_of(H,[]) of 0 -> empty; 1 -> single; Opts -> {size,Opts} end,
    case T of [] -> true; _ -> true end,
    Out = {value,Value},
    Out.
read(V,_) -> V.
size_of(V,_) -> byte_size(V).
keep(V) -> V.

suffix(Input,Opts) ->
    Items = read(Input,Opts),
    [H|T] = Items,
    Code = case size_of(H,[]) of 0 -> empty; 1 -> one; K -> exit({bad,K}) end,
    {Value,Rest} = case T of
        [{7,V}|Tail] ->
            {begin N = size_of(V,[]), if 1 =< N, N =< 3 -> N; true -> exit({bad,width}) end end,Tail};
        _ -> {missing,T}
    end,
    case Rest of [] -> true; _ -> true end,
    Out = {value,Code,Value},
    Out.
