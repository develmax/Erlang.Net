{module, keyed_reduce}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{pick,2},{route,3}]}.

{attributes, []}.

{labels, 23}.


{function, pick, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     3}]}.
    {func_info,{atom,keyed_reduce},{atom,pick},2}.
  {label,2}.
    {test,is_nonempty_list,{f,3},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,3}}.
    {test,is_nil,{f,4},[{x,3}]}.
    {move,{x,2},{x,0}}.
    return.
  {label,3}.
    {test,is_nil,{f,4},[{x,1}]}.
    {move,{atom,false},{x,0}}.
    return.
  {label,4}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{integer,4096},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     6}]}.
    {call_ext,2,{extfunc,erlang,phash2,2}}.
    {test_heap,{alloc,[{words,2},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,22},0,0,{x,0},{list,[{y,1},{x,0}]}}.
    {move,{y,0},{x,2}}.
    {move,{atom,false},{x,1}}.
    {trim,2,0}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     7}]}.
    {call_ext,3,{extfunc,lists,foldl,3}}.
    {bif,tl,{f,0},[{x,0}],{x,0}}.
    {deallocate,0}.
    return.


{function, step, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     10}]}.
    {func_info,{atom,keyed_reduce},{atom,step},3}.
  {label,6}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,4294967295}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,any}}]}}.
    {get_hd,{x,1},{x,3}}.
    {test,is_nonempty_list,{f,9},[{x,2}]}.
    {get_hd,{x,2},{x,4}}.
    {test,is_ge,{f,7},[{tr,{x,0},{t_integer,{0,4294967295}}},{x,3}]}.
    {test,is_lt,{f,8},[{tr,{x,0},{t_integer,{0,4294967295}}},{x,4}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,7}.
    {test,is_ge,{f,9},[{tr,{x,0},{t_integer,{0,4294967295}}},{x,4}]}.
  {label,8}.
    {test,is_lt,{f,9},[{tr,{x,0},{t_integer,{0,4294967295}}},{x,3}]}.
    {move,{x,2},{x,0}}.
    return.
  {label,9}.
    {bif,max,{f,0},[{tr,{x,1},{t_cons,any,any}},{x,2}],{x,0}}.
    return.


{function, route, 3, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     13}]}.
    {func_info,{atom,keyed_reduce},{atom,route},3}.
  {label,11}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {test,is_ne_exact,{f,12},[{x,0},{atom,false}]}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     14}]}.
    {call,1,{f,15}}. % fetch/1
  {label,12}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,2},1}. % pick/2
  {label,13}.
    {bif,node,{f,0},[],{x,0}}.
    {deallocate,1}.
    return.


{function, fetch, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     18}]}.
    {func_info,{atom,keyed_reduce},{atom,fetch},1}.
  {label,15}.
    {test,is_eq_exact,{f,16},[{x,0},{atom,crash}]}.
    {move,{atom,unwanted},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,16}.
    return.


{function, module_info, 0, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,keyed_reduce},{atom,module_info},0}.
  {label,18}.
    {move,{atom,keyed_reduce},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,keyed_reduce},{atom,module_info},1}.
  {label,20}.
    {move,{x,0},{x,1}}.
    {move,{atom,keyed_reduce},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-pick/2-fun-0-', 4, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     7}]}.
    {func_info,{atom,keyed_reduce},{atom,'-pick/2-fun-0-'},4}.
  {label,22}.
    {'%',{var_info,{x,3},[{type,{t_integer,{0,4294967295}}}]}}.
    {allocate_heap,3,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{y,2}}.
    {put_tuple2,{x,0},{list,[{x,2},{x,0}]}}.
    {move,{integer,4096},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2273/trace/rename/keyed_reduce.erl",
                     8}]}.
    {call_ext,2,{extfunc,erlang,phash2,2}}.
    {test_heap,2,1}.
    {put_list,{x,0},{y,1},{x,1}}.
    {move,{y,2},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,6},3}. % step/3
