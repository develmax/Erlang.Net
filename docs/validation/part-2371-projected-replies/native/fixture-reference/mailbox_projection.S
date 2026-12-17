{module, mailbox_projection}.  %% version = 0

{exports, [{ask,1},
           {combine,2},
           {module_info,0},
           {module_info,1},
           {retain,1},
           {unguarded,1}]}.

{attributes, []}.

{labels, 25}.


{function, ask, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     3}]}.
    {func_info,{atom,mailbox_projection},{atom,ask},1}.
  {label,2}.
    {test,is_atom,{f,1},[{x,0}]}.
    {allocate,2,1}.
    {move,{x,0},{y,1}}.
    {recv_marker_reserve,{y,0}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {test_heap,5,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,ask},{y,1},{x,1},{x,0}]}}.
    {recv_marker_bind,{y,0},{x,0}}.
    {move,{x,0},{y,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{atom,fixture_worker},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     5}]}.
    send.
    {recv_marker_use,{y,1}}.
  {label,3}.
    {loop_rec,{f,5},{x,0}}.
    {test,is_tagged_tuple,{f,4},[{x,0},4,{atom,done}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},3,{x,2}}.
    {test,is_eq_exact,{f,4},[{x,1},{atom,ask}]}.
    {test,is_eq_exact,{f,4},[{x,2},{tr,{y,1},reference}]}.
    {recv_marker_clear,{y,1}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    remove_message.
    {deallocate,2}.
    return.
  {label,4}.
    {loop_rec_end,{f,3}}.
  {label,5}.
    {wait,{f,3}}.


{function, combine, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     7}]}.
    {func_info,{atom,mailbox_projection},{atom,combine},2}.
  {label,7}.
    {allocate,3,2}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {recv_marker_reserve,{y,0}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {test_heap,8,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,2},{list,[{y,2},{y,1}]}}.
    {put_tuple2,{x,1},{list,[{atom,join},{x,2},{x,1},{x,0}]}}.
    {recv_marker_bind,{y,0},{x,0}}.
    {move,{x,0},{y,2}}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{atom,fixture_worker},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     9}]}.
    send.
    {recv_marker_use,{y,2}}.
  {label,8}.
    {loop_rec,{f,10},{x,0}}.
    {test,is_tagged_tuple,{f,9},[{x,0},4,{atom,done}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},3,{x,2}}.
    {test,is_eq_exact,{f,9},[{x,1},{atom,join}]}.
    {test,is_eq_exact,{f,9},[{x,2},{tr,{y,2},reference}]}.
    {recv_marker_clear,{y,2}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    remove_message.
    {deallocate,3}.
    return.
  {label,9}.
    {loop_rec_end,{f,8}}.
  {label,10}.
    {wait,{f,8}}.


{function, retain, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     11}]}.
    {func_info,{atom,mailbox_projection},{atom,retain},1}.
  {label,12}.
    {allocate,2,1}.
    {move,{x,0},{y,1}}.
    {recv_marker_reserve,{y,0}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {test_heap,5,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,keep},{y,1},{x,1},{x,0}]}}.
    {recv_marker_bind,{y,0},{x,0}}.
    {move,{x,0},{y,0}}.
    {move,{atom,fixture_worker},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     13}]}.
    send.
    {recv_marker_use,{y,0}}.
  {label,13}.
    {loop_rec,{f,15},{x,0}}.
    {test,is_tagged_tuple,{f,14},[{x,0},4,{atom,done}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,14},[{x,1},{atom,keep}]}.
    {test,is_eq_exact,{f,14},[{x,2},{y,1}]}.
    {test,is_eq_exact,{f,14},[{x,0},{tr,{y,0},reference}]}.
    {recv_marker_clear,{y,0}}.
    remove_message.
    {move,{y,1},{x,0}}.
    {deallocate,2}.
    return.
  {label,14}.
    {loop_rec_end,{f,13}}.
  {label,15}.
    {wait,{f,13}}.


{function, unguarded, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     15}]}.
    {func_info,{atom,mailbox_projection},{atom,unguarded},1}.
  {label,17}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {test_heap,5,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,loose},{y,0},{x,1},{x,0}]}}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{atom,fixture_worker},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2371/mailbox_projection.erl",
                     17}]}.
    send.
  {label,18}.
    {loop_rec,{f,20},{x,0}}.
    {test,is_tagged_tuple,{f,19},[{x,0},4,{atom,done}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_eq_exact,{f,19},[{x,1},{atom,loose}]}.
    {get_tuple_element,{x,0},2,{x,0}}.
    remove_message.
    {deallocate,1}.
    return.
  {label,19}.
    {loop_rec_end,{f,18}}.
  {label,20}.
    {wait,{f,18}}.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,mailbox_projection},{atom,module_info},0}.
  {label,22}.
    {move,{atom,mailbox_projection},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,mailbox_projection},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,mailbox_projection},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
