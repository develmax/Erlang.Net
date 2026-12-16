{module, callback_replies}.  %% version = 0

{exports, [{go,2},{module_info,0},{module_info,1},{run,4}]}.

{attributes, []}.

{labels, 22}.


{function, run, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     4}]}.
    {func_info,{atom,callback_replies},{atom,run},4}.
  {label,2}.
    {test_heap,3,4}.
    {put_tuple2,{x,3},{list,[{atom,cfg},{x,3}]}}.
    {call_only,4,{f,4}}. % enter/4


{function, enter, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     5}]}.
    {func_info,{atom,callback_replies},{atom,enter},4}.
  {label,4}.
    {'%',{var_info,{x,3},[{type,{t_tuple,2,true,#{1 => {t_atom,[cfg]}}}}]}}.
    {get_tuple_element,{x,3},1,{x,3}}.
    {test,is_tuple,{f,12},[{x,3}]}.
    {test,test_arity,{f,12},[{x,3},2]}.
    {allocate,7,4}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,2},{y,3}}.
    {move,{x,1},{y,4}}.
    {move,{x,0},{y,5}}.
    {get_tuple_element,{x,3},0,{y,2}}.
    {get_tuple_element,{x,3},1,{y,1}}.
    {'catch',{y,6},{f,5}}.
    {move,{y,1},{x,1}}.
    {move,{atom,go},{x,3}}.
    {move,{x,2},{x,0}}.
    {move,{y,2},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     7}]}.
    {apply,2}.
  {label,5}.
    {catch_end,{y,6}}.
    {move,{x,0},{y,6}}.
    {test,is_tuple,{f,11},[{y,6}]}.
    {select_tuple_arity,{tr,{y,6},{t_tuple,0,false,#{}}},
                        {f,11},
                        {list,[2,{f,7},3,{f,6}]}}.
  {label,6}.
    {get_tuple_element,{y,6},0,{x,0}}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,ready}]}.
    {get_tuple_element,{y,6},1,{y,3}}.
    {trim,2,5}.
    {move,{y,1},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     13}]}.
    {call_ext,1,{extfunc,erlang,link,1}}.
    {test_heap,6,0}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{y,3},{x,0}]}}.
    {move,{y,0},{y,3}}.
    {trim,1,4}.
    {move,{y,1},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     14}]}.
    send.
    {get_tuple_element,{y,3},2,{x,3}}.
    {move,{y,2},{x,2}}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,4,{f,14},4}. % carry/4
  {label,7}.
    {get_tuple_element,{y,6},0,{x,0}}.
    {get_tuple_element,{y,6},1,{y,0}}.
    {select_val,{x,0},
                {f,11},
                {list,[{atom,'EXIT'},
                       {f,10},
                       {atom,failed},
                       {f,9},
                       {atom,ready},
                       {f,8}]}}.
  {label,8}.
    {move,{y,0},{y,6}}.
    {move,{y,2},{y,3}}.
    {trim,3,4}.
    {move,{y,3},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     9}]}.
    {call_ext,1,{extfunc,erlang,link,1}}.
    {test_heap,6,0}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{y,2},{x,0}]}}.
    {move,{y,0},{y,2}}.
    {trim,1,3}.
    {move,{y,0},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     10}]}.
    send.
    {move,{y,2},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,nil,{x,3}}.
    {move,{y,0},{x,0}}.
    {call_last,4,{f,14},3}. % carry/4
  {label,9}.
    {test_heap,17,0}.
    {put_list,{y,1},nil,{x,0}}.
    {put_list,{y,3},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{y,2},{atom,go},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{y,5},{x,0}]}}.
    {move,{y,4},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     17}]}.
    send.
    {deallocate,7}.
    return.
  {label,10}.
    {test,is_eq_exact,{f,11},[{y,0},{atom,closed}]}.
    {test_heap,17,0}.
    {put_list,{y,1},nil,{x,0}}.
    {put_list,{y,3},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{y,2},{atom,go},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{literal,{'EXIT',closed}},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{y,5},{x,0}]}}.
    {move,{y,4},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     16}]}.
    send.
    {deallocate,7}.
    return.
  {label,11}.
    {test_heap,20,0}.
    {put_list,{y,1},nil,{x,0}}.
    {put_list,{y,3},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{y,2},{atom,go},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{x,0},{y,6}]}}.
    {put_tuple2,{x,0},{list,[{atom,unexpected},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{y,5},{x,0}]}}.
    {move,{y,4},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     18}]}.
    send.
    {deallocate,7}.
    return.
  {label,12}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     6}]}.
    {badmatch,{x,3}}.


{function, carry, 4, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     20}]}.
    {func_info,{atom,callback_replies},{atom,carry},4}.
  {label,14}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, go, 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2436/next-probe/callback_replies.erl",
                     21}]}.
    {func_info,{atom,callback_replies},{atom,go},2}.
  {label,16}.
    {test,is_eq_exact,{f,17},[{x,1},{atom,closed}]}.
    {move,{atom,closed},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,17}.
    {move,{x,1},{x,0}}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,callback_replies},{atom,module_info},0}.
  {label,19}.
    {move,{atom,callback_replies},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,callback_replies},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,callback_replies},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
