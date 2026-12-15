{module, send_continuations}.  %% version = 0

{exports, [{match,1},
           {module_info,0},
           {module_info,1},
           {nested,3},
           {notify,2},
           {query,0}]}.

{attributes, []}.

{labels, 23}.


{function, query, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     3}]}.
    {func_info,{atom,send_continuations},{atom,query},0}.
  {label,2}.
    {allocate,0,0}.
    {call_ext,0,{extfunc,erlang,group_leader,0}}.
    {test_heap,3,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,lookup},{x,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     4}]}.
    send.
  {label,3}.
    {loop_rec,{f,5},{x,0}}.
    {test,is_tagged_tuple,{f,4},[{x,0},2,{atom,result}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    remove_message.
    {deallocate,0}.
    return.
  {label,4}.
    {loop_rec_end,{f,3}}.
  {label,5}.
    {wait_timeout,{f,3},{integer,200}}.
    timeout.
    {move,{atom,expired},{x,0}}.
    {deallocate,0}.
    return.


{function, notify, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     6}]}.
    {func_info,{atom,send_continuations},{atom,notify},2}.
  {label,7}.
    {allocate_heap,2,3,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,1},{list,[{x,0},{atom,tick}]}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     7}]}.
    send.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,11},2}. % step/2


{function, nested, 3, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     9}]}.
    {func_info,{atom,send_continuations},{atom,nested},3}.
  {label,9}.
    {allocate_heap,3,4,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,0},{x,1}]}}.
    {move,{y,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     10}]}.
    send.
    {move,{y,1},{x,1}}.
    {move,{y,2},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,13},3}. % follow/3


{function, step, 2, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     12}]}.
    {func_info,{atom,send_continuations},{atom,step},2}.
  {label,11}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, follow, 3, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     13}]}.
    {func_info,{atom,send_continuations},{atom,follow},3}.
  {label,13}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1},{x,0}]}}.
    return.


{function, match, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     14}]}.
    {func_info,{atom,send_continuations},{atom,match},1}.
  {label,15}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {call_ext,0,{extfunc,erlang,group_leader,0}}.
    {test_heap,3,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,lookup},{x,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2373/next-probe/send_continuations.erl",
                     15}]}.
    send.
  {label,16}.
    {loop_rec,{f,18},{x,0}}.
    {test,is_tagged_tuple,{f,17},[{x,0},2,{atom,result}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,17},[{x,0},{y,0}]}.
    remove_message.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    {loop_rec_end,{f,16}}.
  {label,18}.
    timeout.
    {move,{atom,expired},{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,send_continuations},{atom,module_info},0}.
  {label,20}.
    {move,{atom,send_continuations},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,send_continuations},{atom,module_info},1}.
  {label,22}.
    {move,{x,0},{x,1}}.
    {move,{atom,send_continuations},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
