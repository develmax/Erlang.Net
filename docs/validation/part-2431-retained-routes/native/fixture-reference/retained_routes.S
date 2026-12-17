{module, retained_routes}.  %% version = 0

{exports, [{log,1},
           {module_info,0},
           {module_info,1},
           {prepare,2},
           {request,3},
           {run,2},
           {step,1}]}.

{attributes, []}.

{labels, 28}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     4}]}.
    {func_info,{atom,retained_routes},{atom,run},2}.
  {label,2}.
    {test_heap,5,2}.
    {put_tuple2,{x,1},{list,[{atom,ctx},{atom,undefined},{x,1},nil]}}.
    {call_only,2,{f,4}}. % relay/2


{function, relay, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     5}]}.
    {func_info,{atom,retained_routes},{atom,relay},2}.
  {label,4}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[ctx]},
                                     2 => {t_atom,[undefined]},
                                     4 => nil}}}]}}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {test,is_eq_exact,{f,6},[{x,1},{atom,fallback}]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{atom,missing_receiver},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     7}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {test,is_eq_exact,{f,5},[{x,0},{atom,undefined}]}.
    {move,{y,0},{x,1}}.
    {move,{atom,fallback},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     8}]}.
    send.
    {deallocate,1}.
    return.
  {label,5}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     9}]}.
    send.
    {deallocate,1}.
    return.
  {label,6}.
    {allocate,0,2}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     11}]}.
    send.
    {deallocate,0}.
    return.


{function, request, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     13}]}.
    {func_info,{atom,retained_routes},{atom,request},3}.
  {label,8}.
    {test_heap,5,3}.
    {put_tuple2,{x,0},{list,[{atom,ctx},{x,0},{atom,undefined},nil]}}.
    {call_only,3,{f,10}}. % save/3


{function, save, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     14}]}.
    {func_info,{atom,retained_routes},{atom,save},3}.
  {label,10}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[ctx]},
                                     3 => {t_atom,[undefined]},
                                     4 => nil}}}]}}.
    {allocate,5,3}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,0},{y,4}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {get_tuple_element,{y,4},1,{y,1}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     16}]}.
    {call_ext,1,{extfunc,erlang,is_process_alive,1}}.
    {select_val,{x,0},{f,13},{list,[{atom,false},{f,12},{atom,true},{f,11}]}}.
  {label,11}.
    {test_heap,4,0}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,1},{list,[{x,0},{atom,ask},{y,0}]}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,4}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     18}]}.
    send.
    {test_heap,11,0}.
    {put_tuple2,{x,0},{list,[{y,0},{y,2},{y,1}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {update_record,{atom,inplace},
                   4,
                   {tr,{y,3},
                       {t_tuple,4,true,
                                #{1 => {t_atom,[ctx]},
                                  3 => {t_atom,[undefined]},
                                  4 => nil}}},
                   {x,0},
                   {list,[4,
                          {tr,{x,0},
                              {t_cons,{t_tuple,3,true,#{1 => reference}},
                                      nil}}]}}.
    {deallocate,4}.
    return.
  {label,12}.
    {test_heap,3,0}.
    {put_tuple2,{x,1},{list,[{y,3},{atom,failed}]}}.
    {move,{y,2},{x,0}}.
    {trim,4,1}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     21}]}.
    send.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     16}]}.
    {case_end,{x,0}}.


{function, prepare, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     24}]}.
    {func_info,{atom,retained_routes},{atom,prepare},2}.
  {label,15}.
    {allocate,3,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {'catch',{y,2},{f,16}}.
    {move,{atom,step},{x,2}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     25}]}.
    {apply,1}.
  {label,16}.
    {catch_end,{y,2}}.
    {test,is_tagged_tuple,{f,18},[{x,0},2,{atom,'EXIT'}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tagged_tuple,{f,17},[{x,0},2,{atom,undef}]}.
    {move,{y,0},{x,0}}.
    {deallocate,3}.
    return.
  {label,17}.
    {test_heap,17,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,step},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,reason},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,1},{list,[{y,1},{x,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{literal,{demo,fail}},{x,0},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,2,1}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     28}]}.
    {call_ext,1,{extfunc,retained_routes,log,1}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,18}.
    {deallocate,3}.
    return.


{function, step, 1, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     32}]}.
    {func_info,{atom,retained_routes},{atom,step},1}.
  {label,20}.
    {test,is_eq_exact,{f,21},[{x,0},{atom,fail}]}.
    {move,{atom,broken},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,21}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.


{function, log, 1, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2431/next-probe/retained_routes.erl",
                     34}]}.
    {func_info,{atom,retained_routes},{atom,log},1}.
  {label,23}.
    {allocate,0,1}.
    {move,{x,0},{x,1}}.
    {bif,self,{f,0},[],{x,0}}.
    send.
    {deallocate,0}.
    return.


{function, module_info, 0, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,retained_routes},{atom,module_info},0}.
  {label,25}.
    {move,{atom,retained_routes},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,retained_routes},{atom,module_info},1}.
  {label,27}.
    {move,{x,0},{x,1}}.
    {move,{atom,retained_routes},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
