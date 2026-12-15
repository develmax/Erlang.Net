{module, guarded_forward}.  %% version = 0

{exports, [{choose,2},
           {dispatch,3},
           {join,2},
           {module_info,0},
           {module_info,1},
           {send,2}]}.

{attributes, []}.

{labels, 35}.


{function, send, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",4}]}.
    {func_info,{atom,guarded_forward},{atom,send},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,5},[{x,0},3,{atom,meta}]}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {select_val,{x,2},{f,4},{list,[{atom,start},{f,3},{atom,stop},{f,3}]}}.
  {label,3}.
    {call_only,2,{f,7}}. % relay/2
  {label,4}.
    {test_heap,4,2}.
    {update_record,{atom,reuse},
                   3,
                   {tr,{x,0},{t_tuple,3,true,#{1 => {t_atom,[meta]}}}},
                   {x,0},
                   {list,[3,{atom,stop}]}}.
    {call_only,2,{f,7}}. % relay/2
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",5}]}.
    {badrecord,{x,0}}.


{function, relay, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",6}]}.
    {func_info,{atom,guarded_forward},{atom,relay},2}.
  {label,7}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[meta]},
                                     3 => {t_atom,[start,stop]}}}}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_only,2,{f,9}}. % route/2


{function, route, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",7}]}.
    {func_info,{atom,guarded_forward},{atom,route},2}.
  {label,9}.
    {'%',{var_info,{x,1},[{type,{t_atom,[start,stop]}}]}}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,raw}]}.
    {test,is_eq_exact,{f,10},[{tr,{x,1},{t_atom,[start,stop]}},{atom,start}]}.
    {allocate,0,0}.
    {move,{integer,1},{x,0}}.
    {call,1,{f,24}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[status]},
                                     2 => {t_integer,{1,6}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.
  {label,10}.
    {allocate,0,0}.
    {move,{integer,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",8}]}.
    {call,1,{f,24}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[status]},
                                     2 => {t_integer,{1,6}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.
  {label,11}.
    {allocate,0,0}.
    {move,{integer,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",9}]}.
    {call,1,{f,24}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[status]},
                                     2 => {t_integer,{1,6}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.


{function, choose, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     10}]}.
    {func_info,{atom,guarded_forward},{atom,choose},2}.
  {label,13}.
    {test,is_tagged_tuple,{f,16},[{x,0},3,{atom,meta}]}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {test,is_ne_exact,{f,14},[{x,2},{atom,start}]}.
    {test,is_eq,{f,15},[{x,2},{integer,42}]}.
  {label,14}.
    {call_only,2,{f,18}}. % mixed/2
  {label,15}.
    {test_heap,4,2}.
    {update_record,{atom,reuse},
                   3,
                   {tr,{x,0},{t_tuple,3,true,#{1 => {t_atom,[meta]}}}},
                   {x,0},
                   {list,[3,{atom,stop}]}}.
    {call_only,2,{f,18}}. % mixed/2
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     11}]}.
    {badrecord,{x,0}}.


{function, mixed, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     12}]}.
    {func_info,{atom,guarded_forward},{atom,mixed},2}.
  {label,18}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[meta]}}}}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_only,2,{f,20}}. % loose/2


{function, loose, 2, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     13}]}.
    {func_info,{atom,guarded_forward},{atom,loose},2}.
  {label,20}.
    {test,is_eq_exact,{f,22},[{x,0},{atom,raw}]}.
    {test,is_eq_exact,{f,21},[{x,1},{atom,start}]}.
    {allocate,0,0}.
    {move,{integer,4},{x,0}}.
    {call,1,{f,24}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[status]},
                                     2 => {t_integer,{1,6}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.
  {label,21}.
    {allocate,0,0}.
    {move,{integer,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     14}]}.
    {call,1,{f,24}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[status]},
                                     2 => {t_integer,{1,6}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.
  {label,22}.
    {allocate,0,0}.
    {move,{integer,6},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     15}]}.
    {call,1,{f,24}}. % wrap/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[status]},
                                     2 => {t_integer,{1,6}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {call_ext_last,2,{extfunc,io_lib,format,2},0}.


{function, wrap, 1, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     16}]}.
    {func_info,{atom,guarded_forward},{atom,wrap},1}.
  {label,24}.
    {'%',{var_info,{x,0},[{type,{t_integer,{1,6}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,status},{x,0}]}}.
    return.


{function, dispatch, 3, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     17}]}.
    {func_info,{atom,guarded_forward},{atom,dispatch},3}.
  {label,26}.
    {test,is_ne_exact,{f,27},[{x,2},nil]}.
    {test,is_eq_exact,
          {f,28},
          [{tr,{x,2},
               {t_union,{t_atom,any},
                        {t_cons,any,any},
                        {t_number,any},
                        {t_tuple,0,false,#{}},
                        {t_record,nil,#{}},
                        other}},
           {literal,<<>>}]}.
  {label,27}.
    {move,nil,{x,0}}.
    return.
  {label,28}.
    {allocate,0,3}.
    {move,{atom,join},{x,3}}.
    {swap,{x,2},{x,1}}.
    {swap,{x,0},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     18}]}.
    {apply_last,2,0}.


{function, join, 2, 30}.
  {label,29}.
    {line,[{location,"artifacts/beam-local/part-2356/guarded_forward.erl",
                     19}]}.
    {func_info,{atom,guarded_forward},{atom,join},2}.
  {label,30}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 32}.
  {label,31}.
    {line,[]}.
    {func_info,{atom,guarded_forward},{atom,module_info},0}.
  {label,32}.
    {move,{atom,guarded_forward},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 34}.
  {label,33}.
    {line,[]}.
    {func_info,{atom,guarded_forward},{atom,module_info},1}.
  {label,34}.
    {move,{x,0},{x,1}}.
    {move,{atom,guarded_forward},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
