{module, dispatch_products}.  %% version = 0

{exports, [{guarded,5},{module_info,0},{module_info,1},{route,5}]}.

{attributes, []}.

{labels, 23}.


{function, route, 5, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     3}]}.
    {func_info,{atom,dispatch_products},{atom,route},5}.
  {label,2}.
    {select_val,{x,2},{f,5},{list,[{atom,read},{f,4},{atom,write},{f,3}]}}.
  {label,3}.
    {allocate,2,5}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,3},{x,2}}.
    {move,{x,4},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     8}]}.
    {call,4,{f,15}}. % write_one/4
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{2 => {t_tuple,2,true,#{1 => {t_atom,[new]}}}}}}]}}.
    {test_heap,4,1}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1},{y,0}]}}.
    {swap,{y,1},{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     9}]}.
    send.
    {get_tuple_element,{y,0},1,{x,0}}.
    {deallocate,1}.
    return.
  {label,4}.
    {allocate,2,5}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,3},{x,2}}.
    {move,{x,4},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     4}]}.
    {call,4,{f,13}}. % read_one/4
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_tuple,2,true,#{1 => {t_atom,[found]}}}}}}]}}.
    {test_heap,4,1}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1},{y,0}]}}.
    {swap,{y,1},{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     5}]}.
    send.
    {get_tuple_element,{y,0},1,{x,0}}.
    {deallocate,1}.
    return.
  {label,5}.
    {move,{x,4},{x,0}}.
    return.


{function, guarded, 5, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     12}]}.
    {func_info,{atom,dispatch_products},{atom,guarded},5}.
  {label,7}.
    {select_val,{x,2},{f,10},{list,[{atom,read},{f,9},{atom,write},{f,8}]}}.
  {label,8}.
    {allocate,2,5}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,3},{x,2}}.
    {move,{x,4},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     17}]}.
    {call,4,{f,15}}. % write_one/4
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{2 => {t_tuple,2,true,#{1 => {t_atom,[new]}}}}}}]}}.
    {test_heap,4,1}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1},{y,0}]}}.
    {swap,{y,1},{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     18}]}.
    send.
    {get_tuple_element,{y,0},1,{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {allocate,3,5}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,3},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,3},{x,2}}.
    {move,{x,4},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     13}]}.
    {call,4,{f,17}}. % maybe_one/4
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[stopped]},
                     none,none,
                     {t_tuple,2,true,
                         #{1 => {t_tuple,2,true,#{1 => {t_atom,[found]}}}}},
                     none,none}}]}}.
    {move,{x,0},{y,0}}.
    {test,is_tuple,
        {f,11},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[stopped]},
                 none,none,
                 {t_tuple,2,true,
                     #{1 => {t_tuple,2,true,#{1 => {t_atom,[found]}}}}},
                 none,none}}]}.
    {test_heap,4,0}.
    {get_tuple_element,{y,0},0,{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,0},{y,1}]}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     14}]}.
    send.
    {get_tuple_element,{y,0},1,{x,0}}.
    {deallocate,1}.
    return.
  {label,10}.
    {move,{x,4},{x,0}}.
    return.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     13}]}.
    {badmatch,{atom,stopped}}.


{function, read_one, 4, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     21}]}.
    {func_info,{atom,dispatch_products},{atom,read_one},4}.
  {label,13}.
    {allocate_heap,2,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,0},{y,1}}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2}]}}.
    {move,{atom,observed},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,6,0}.
    {put_tuple2,{x,0},{list,[{atom,found},{y,1}]}}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,2}.
    return.


{function, write_one, 4, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     22}]}.
    {func_info,{atom,dispatch_products},{atom,write_one},4}.
  {label,15}.
    {allocate_heap,2,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,0},{y,1}}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2}]}}.
    {move,{atom,observed},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,6,0}.
    {put_tuple2,{x,0},{list,[{atom,new},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{y,1},{x,0}]}}.
    {deallocate,2}.
    return.


{function, maybe_one, 4, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2372/next-probe/dispatch_products.erl",
                     23}]}.
    {func_info,{atom,dispatch_products},{atom,maybe_one},4}.
  {label,17}.
    {test,is_eq_exact,{f,18},[{x,0},{atom,stop}]}.
    {move,{atom,stopped},{x,0}}.
    return.
  {label,18}.
    {call_only,4,{f,13}}. % read_one/4


{function, module_info, 0, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,dispatch_products},{atom,module_info},0}.
  {label,20}.
    {move,{atom,dispatch_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,dispatch_products},{atom,module_info},1}.
  {label,22}.
    {move,{x,0},{x,1}}.
    {move,{atom,dispatch_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
