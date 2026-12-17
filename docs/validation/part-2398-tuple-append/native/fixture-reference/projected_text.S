{module, projected_text}.  %% version = 0

{exports, [{format,1},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 14}.


{function, format, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     3}]}.
    {func_info,{atom,projected_text},{atom,format},1}.
  {label,2}.
    {test,is_integer,{f,1},[{x,0}]}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     4}]}.
    {gc_bif,'rem',{f,0},1,[{tr,{x,0},{t_integer,any}},{integer,10}],{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     5}]}.
    {gc_bif,'div',{f,0},2,[{tr,{x,0},{t_integer,any}},{integer,10}],{x,0}}.
    {allocate,6,2}.
    {init_yregs,{list,[{y,0},{y,1},{y,2},{y,3},{y,4}]}}.
    {move,{x,1},{y,5}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     6}]}.
    {call,1,{f,5}}. % source/1
    {call,1,{f,7}}. % parse/1
    {test,is_tuple,{f,3},[{x,0}]}.
    {test,test_arity,{f,3},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{y,4}}.
    {test,is_tuple,{f,3},[{y,4}]}.
    {test,test_arity,{f,3},[{y,4},3]}.
    {get_tuple_element,{x,0},1,{y,3}}.
    {test,is_tuple,{f,3},[{y,3}]}.
    {test,test_arity,{f,3},[{y,3},3]}.
    {get_tuple_element,{y,4},0,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     8}]}.
    {call_ext,1,{extfunc,erlang,integer_to_list,1}}.
    {get_tuple_element,{y,4},1,{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{x,0}}.
    {move,{integer,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     9}]}.
    {call,2,{f,9}}. % next/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {get_tuple_element,{y,4},2,{x,1}}.
    {move,{x,0},{y,4}}.
    {move,{x,1},{x,0}}.
    {move,{integer,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     10}]}.
    {call,2,{f,9}}. % next/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {get_tuple_element,{y,3},0,{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {move,{integer,3},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     11}]}.
    {call,2,{f,9}}. % next/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {get_tuple_element,{y,3},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {move,{integer,4},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     12}]}.
    {call,2,{f,9}}. % next/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {get_tuple_element,{y,3},2,{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{x,1},{x,0}}.
    {move,{integer,5},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     13}]}.
    {call,2,{f,9}}. % next/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {swap,{y,5},{x,0}}.
    {move,{integer,6},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     14}]}.
    {call,2,{f,9}}. % next/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {move,{literal,"!"},{x,1}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,2,1}.
    {put_list,{integer,46},{x,0},{x,1}}.
    {move,{y,5},{x,0}}.
    {init_yregs,{list,[{y,5}]}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     13}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,2,1}.
    {put_list,{integer,58},{x,0},{x,1}}.
    {move,{y,3},{x,0}}.
    {init_yregs,{list,[{y,3}]}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     12}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,2,1}.
    {put_list,{integer,58},{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,5}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     11}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,2,1}.
    {put_list,{integer,32},{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,4}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     10}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,2,1}.
    {put_list,{integer,45},{x,0},{x,1}}.
    {move,{y,2},{x,0}}.
    {init_yregs,{list,[{y,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     9}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,2,1}.
    {put_list,{integer,45},{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,4,0}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     8}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,result},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     7}]}.
    {call_ext_last,2,{extfunc,erlang,put,2},0}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     6}]}.
    {badmatch,{x,0}}.


{function, source, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     15}]}.
    {func_info,{atom,projected_text},{atom,source},1}.
  {label,5}.
    {'%',{var_info,{x,0},[{type,{t_integer,any}}]}}.
    {allocate,0,1}.
    {move,{x,0},{x,1}}.
    {move,{atom,divided},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {bif,get,{f,0},[{atom,input}],{x,0}}.
    {deallocate,0}.
    return.


{function, parse, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     16}]}.
    {func_info,{atom,projected_text},{atom,parse},1}.
  {label,7}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,seen},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, next, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2397/next-probe/projected_text.erl",
                     17}]}.
    {func_info,{atom,projected_text},{atom,next},2}.
  {label,9}.
    {'%',{var_info,{x,1},[{type,{t_integer,{1,6}}}]}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{atom,step},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,1,{extfunc,erlang,integer_to_list,1},1}.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,projected_text},{atom,module_info},0}.
  {label,11}.
    {move,{atom,projected_text},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,projected_text},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_text},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
