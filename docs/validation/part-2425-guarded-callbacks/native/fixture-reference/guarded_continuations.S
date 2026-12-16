{module, guarded_continuations}.  %% version = 0

{exports, [{guarded,1},{module_info,0},{module_info,1},{paths,1},{run,2}]}.

{attributes, []}.

{labels, 26}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     3}]}.
    {func_info,{atom,guarded_continuations},{atom,run},2}.
  {label,2}.
    {select_val,{x,0},
                {f,5},
                {list,[{atom,b},
                       {f,4},
                       {atom,c},
                       {f,3},
                       {atom,d},
                       {f,4},
                       {atom,z},
                       {f,4}]}}.
  {label,3}.
    {test,is_list,{f,5},[{x,1}]}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,10},0,0,{x,0},{list,[]}}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     4}]}.
    {call_ext_only,2,{extfunc,lists,map,2}}.
  {label,4}.
    {move,{x,1},{x,0}}.
    return.
  {label,5}.
    {select_val,{x,0},{f,7},{list,[{atom,a},{f,6},{atom,y},{f,6}]}}.
  {label,6}.
    {test_heap,2,2}.
    {put_list,{x,1},nil,{x,0}}.
    return.
  {label,7}.
    {test,is_list,{f,8},[{x,1}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,8}.
    {test_heap,11,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{x,0}]}}.
    {put_tuple2,{x,0},{list,[{literal,{oops}},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     7}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.


{function, guarded, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     8}]}.
    {func_info,{atom,guarded_continuations},{atom,guarded},1}.
  {label,10}.
    {allocate,1,1}.
    {'try',{y,0},{f,11}}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     9}]}.
    {call,1,{f,18}}. % read/1
    {try_end,{y,0}}.
    {deallocate,1}.
    return.
  {label,11}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,12},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test,is_tagged_tuple,{f,12},[{x,1},2,{atom,badkey}]}.
    {test_heap,5,2}.
    {put_tuple2,{x,0},{list,[{x,1}]}}.
    {put_tuple2,{x,0},{list,[{literal,{bad}},{x,0}]}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     10}]}.
    {call_ext_last,1,{extfunc,erlang,throw,1},1}.
  {label,12}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, paths, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     12}]}.
    {func_info,{atom,guarded_continuations},{atom,paths},1}.
  {label,14}.
    {test,is_list,{f,15},[{x,0}]}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {move,{x,0},{x,1}}.
    {make_fun3,{f,24},0,0,{x,0},{list,[]}}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     13}]}.
    {call_ext_only,2,{extfunc,lists,flatmap,2}}.
  {label,15}.
    {test,is_tuple,{f,13},[{x,0}]}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     15}]}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {test,is_nonempty_list,{f,16},[{x,0}]}.
    {get_tl,{x,0},{x,1}}.
    {test,is_nonempty_list,{f,16},[{x,1}]}.
    {get_tl,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     16}]}.
    {call_ext_last,1,{extfunc,lists,append,1},0}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     15}]}.
    {badmatch,{x,0}}.


{function, read, 1, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     17}]}.
    {func_info,{atom,guarded_continuations},{atom,read},1}.
  {label,18}.
    {bif,map_get,{f,0},[{atom,key},{x,0}],{x,0}}.
    return.


{function, module_info, 0, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,guarded_continuations},{atom,module_info},0}.
  {label,20}.
    {move,{atom,guarded_continuations},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,guarded_continuations},{atom,module_info},1}.
  {label,22}.
    {move,{x,0},{x,1}}.
    {move,{atom,guarded_continuations},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-paths/1-fun-0-', 1, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2425/guard-probe/guarded_continuations.erl",
                     13}]}.
    {func_info,{atom,guarded_continuations},{atom,'-paths/1-fun-0-'},1}.
  {label,24}.
    {test,is_tuple,{f,23},[{x,0}]}.
    {test,test_arity,{f,23},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,25},[{x,1},{atom,x}]}.
    {move,nil,{x,0}}.
    return.
  {label,25}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.
