{module, saved_arguments}.  %% version = 0

{exports, [{accept,3},
           {event,2},
           {init,1},
           {module_info,0},
           {module_info,1},
           {other,1},
           {run,3}]}.

{attributes, []}.

{labels, 19}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     3}]}.
    {func_info,{atom,saved_arguments},{atom,run},3}.
  {label,2}.
    {allocate_heap,1,2,3}.
    {move,{x,2},{y,0}}.
    {put_list,{x,0},nil,{x,2}}.
    {move,{literal,"new ~p"},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     4}]}.
    {call,3,{f,8}}. % accept/3
    {test_heap,4,0}.
    {put_tuple2,{x,0},{list,[{atom,reply},{atom,ok},{y,0}]}}.
    {deallocate,1}.
    return.


{function, event, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     6}]}.
    {func_info,{atom,saved_arguments},{atom,event},2}.
  {label,4}.
    {test,is_tagged_tuple,{f,6},[{x,0},3,{atom,signal}]}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {select_val,{x,2},
                {f,6},
                {list,[{atom,deleted},
                       {f,5},
                       {atom,normal},
                       {f,5},
                       {atom,stop},
                       {f,5}]}}.
  {label,5}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,next},{x,1}]}}.
    return.
  {label,6}.
    {allocate_heap,1,2,2}.
    {move,{x,1},{y,0}}.
    {put_list,{x,0},nil,{x,2}}.
    {move,{x,1},{x,0}}.
    {move,{literal,"msg ~p"},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     10}]}.
    {call,3,{f,8}}. % accept/3
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,next},{y,0}]}}.
    {deallocate,1}.
    return.


{function, accept, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     12}]}.
    {func_info,{atom,saved_arguments},{atom,accept},3}.
  {label,8}.
    {test_heap,4,3}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1},{x,2}]}}.
    {move,{atom,last},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, init, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     13}]}.
    {func_info,{atom,saved_arguments},{atom,init},1}.
  {label,10}.
    {allocate,1,1}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     14}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{x,0},{y,0}}.
    {move,{literal,"value"},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     15}]}.
    {call,2,{f,14}}. % store/2
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, other, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     17}]}.
    {func_info,{atom,saved_arguments},{atom,other},1}.
  {label,12}.
    {allocate,1,1}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     18}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{literal,"key"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     19}]}.
    {call,2,{f,14}}. % store/2
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, store, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2476/next-probe/saved_arguments.erl",
                     21}]}.
    {func_info,{atom,saved_arguments},{atom,store},2}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {'%',{var_info,{x,1},[{type,{t_list,any,nil}}]}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,saved_arguments},{atom,module_info},0}.
  {label,16}.
    {move,{atom,saved_arguments},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,saved_arguments},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,saved_arguments},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
