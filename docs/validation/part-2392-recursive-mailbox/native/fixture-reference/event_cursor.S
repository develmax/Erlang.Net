{module, event_cursor}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 34}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     5}]}.
    {func_info,{atom,event_cursor},{atom,run},1}.
  {label,2}.
    {test,is_boolean,{f,1},[{x,0}]}.
    {call_only,1,{f,4}}. % start/1


{function, start, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     7}]}.
    {func_info,{atom,event_cursor},{atom,start},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {test_heap,4,1}.
    {put_tuple2,{y,1},{list,[{atom,config},{y,1},{x,0}]}}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,ticket},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     11}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,7,0}.
    {bif,self,{f,0},[],{x,0}}.
    {bif,get,{f,0},[{atom,answer}],{x,1}}.
    {put_tuple2,{x,2},{list,[{y,0},{atom,request}]}}.
    {put_tuple2,{x,1},{list,[{atom,reply},{x,2},{x,1}]}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     12}]}.
    send.
    {move,{integer,1},{x,2}}.
    {move,{literal,{tasks,[],[],false}},{x,1}}.
    {move,{atom,end_of_data},{x,3}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     13}]}.
    {call,4,{f,21}}. % step/4
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,any},
                                     2 => {t_atom,[end_of_data]}}}}]}}.
    {move,{literal,{tasks,[],[],false}},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,nil,{x,3}}.
    {move,{y,0},{x,0}}.
    {call_last,4,{f,6},1}. % loop/4


{function, loop, 4, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     14}]}.
    {func_info,{atom,event_cursor},{atom,loop},4}.
  {label,6}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[config]},
                                     2 => {t_atom,[false,true]},
                                     3 => reference}}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,any},
                                     2 => {t_atom,[end_of_data]}}}}]}}.
    {'%',{var_info,{x,2},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[tasks]},
                                     2 => nil,3 => nil,
                                     4 => {t_atom,[false,true]}}}}]}}.
    {'%',{var_info,{x,3},[{type,{t_list,{t_tuple,1,false,#{}},nil}}]}}.
    {get_tuple_element,{x,0},1,{x,4}}.
    {test,is_eq_exact,{f,7},[{x,4},{atom,true}]}.
    {test,is_eq_exact,
          {f,8},
          [{tr,{x,1},
               {t_tuple,2,true,
                        #{1 => {t_integer,any},2 => {t_atom,[end_of_data]}}}},
           {literal,{0,end_of_data}}]}.
    {get_tuple_element,{x,2},3,{x,2}}.
    {move,{x,3},{x,1}}.
    {call_only,3,{f,23}}. % result/3
  {label,7}.
    {test,is_eq_exact,
          {f,8},
          [{tr,{x,1},
               {t_tuple,2,true,
                        #{1 => {t_integer,any},2 => {t_atom,[end_of_data]}}}},
           {literal,{0,end_of_data}}]}.
    {move,{atom,finished},{x,2}}.
    {move,{x,3},{x,1}}.
    {call_only,3,{f,23}}. % result/3
  {label,8}.
    {allocate,6,4}.
    {move,{x,3},{y,2}}.
    {move,{x,2},{y,3}}.
    {move,{x,1},{y,4}}.
    {move,{x,0},{y,5}}.
    {get_tuple_element,{x,0},2,{y,1}}.
    {get_tuple_element,{x,1},0,{y,0}}.
  {label,9}.
    {loop_rec,{f,19},{x,0}}.
    {test,is_tuple,{f,15},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,15},
                        {list,[3,{f,11},5,{f,10}]}}.
  {label,10}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {test,is_eq_exact,{f,15},[{x,1},{atom,event}]}.
    {test,is_eq_exact,{f,15},[{x,2},{atom,update}]}.
    remove_message.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{y,3},{x,1}}.
    {init_yregs,{list,[{y,1},{y,3},{y,4}]}}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     30}]}.
    {call,2,{f,27}}. % drop/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[tasks]},
                                     2 => nil,3 => nil,
                                     4 => {t_atom,[false,true]}}}}]}}.
    {move,{y,5},{x,1}}.
    {move,{x,0},{y,4}}.
    {move,{y,0},{x,2}}.
    {move,{atom,end_of_data},{x,3}}.
    {swap,{x,0},{x,1}}.
    {move,{y,2},{y,3}}.
    {trim,3,3}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     31}]}.
    {call,4,{f,21}}. % step/4
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,any},
                                     2 => {t_atom,[end_of_data]}}}}]}}.
    {move,{y,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,0}}.
    {call_last,4,{f,6},3}. % loop/4
  {label,11}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {test,is_eq_exact,{f,15},[{x,1},{atom,reply}]}.
    {test,is_tuple,{f,15},[{x,2}]}.
    {test,test_arity,{f,15},[{x,2},2]}.
    {get_tuple_element,{x,2},0,{x,1}}.
    {select_val,{x,3},{f,15},{list,[{atom,false},{f,14},{atom,true},{f,12}]}}.
  {label,12}.
    {test,is_eq_exact,{f,15},[{x,1},{tr,{y,1},reference}]}.
    {move,{x,2},{x,0}}.
    remove_message.
    {get_tuple_element,{y,5},1,{x,1}}.
    {test,is_eq_exact,{f,13},[{x,1},{atom,true}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{y,3},{x,1}}.
    {move,{y,0},{y,4}}.
    {move,{y,2},{y,3}}.
    {trim,3,3}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     26}]}.
    {call,2,{f,25}}. % mark/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[tasks]},
                                     2 => nil,3 => nil,
                                     4 => {t_atom,[true]}}}}]}}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     27}]}.
    {gc_bif,'-',{f,0},0,[{tr,{y,1},{t_integer,any}},{integer,1}],{x,2}}.
    {move,{literal,{tasks,[],[],true}},{x,1}}.
    {move,{atom,end_of_data},{x,3}}.
    {move,{y,0},{y,1}}.
    {trim,1,2}.
    {move,{y,1},{x,0}}.
    {call,4,{f,21}}. % step/4
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,any},
                                     2 => {t_atom,[end_of_data]}}}}]}}.
    {move,{literal,{tasks,[],[],true}},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,0}}.
    {call_last,4,{f,6},2}. % loop/4
  {label,13}.
    {move,{y,2},{x,1}}.
    {move,{atom,rejected},{x,2}}.
    {move,{y,5},{x,0}}.
    {call_last,3,{f,23},6}. % result/3
  {label,14}.
    {test,is_eq_exact,{f,15},[{x,1},{tr,{y,1},reference}]}.
    remove_message.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     21}]}.
    {gc_bif,'-',{f,0},0,[{tr,{y,0},{t_integer,any}},{integer,1}],{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{atom,end_of_data},{x,3}}.
    {move,{y,2},{y,4}}.
    {trim,3,3}.
    {move,{y,2},{x,0}}.
    {call,4,{f,21}}. % step/4
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,any},
                                     2 => {t_atom,[end_of_data]}}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,0}}.
    {call_last,4,{f,6},3}. % loop/4
  {label,15}.
    {bif,element,{f,17},[{integer,1},{x,0}],{x,1}}.
    {select_val,{x,1},
                {f,17},
                {list,[{atom,push},
                       {f,16},
                       {atom,retain},
                       {f,16},
                       {atom,save},
                       {f,16}]}}.
  {label,16}.
    {test_heap,2,1}.
    remove_message.
    {put_list,{x,0},{y,2},{x,3}}.
    {move,{y,3},{x,2}}.
    {move,{y,4},{x,1}}.
    {move,{y,5},{x,0}}.
    {call_last,4,{f,6},6}. % loop/4
  {label,17}.
    {test,is_tagged_tuple,{f,18},[{x,0},4,{atom,set}]}.
    remove_message.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {swap,{x,2},{x,1}}.
    {swap,{x,0},{x,2}}.
    {trim,2,4}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     35}]}.
    {call,3,{f,29}}. % change/3
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,4,{f,6},4}. % loop/4
  {label,18}.
    remove_message.
    {move,{y,2},{x,3}}.
    {move,{y,3},{x,2}}.
    {move,{y,4},{x,1}}.
    {move,{y,5},{x,0}}.
    {call_last,4,{f,6},6}. % loop/4
  {label,19}.
    {wait,{f,9}}.


{function, step, 4, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     40}]}.
    {func_info,{atom,event_cursor},{atom,step},4}.
  {label,21}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[config]},
                                     2 => {t_atom,[false,true]},
                                     3 => reference}}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[tasks]},
                                     2 => nil,3 => nil,
                                     4 => {t_atom,[false,true]}}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,any}}]}}.
    {'%',{var_info,{x,3},[{type,{t_atom,[end_of_data]}}]}}.
    {allocate_heap,1,3,3}.
    {move,{x,2},{y,0}}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1}]}}.
    {move,{atom,step},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,0},{atom,end_of_data}]}}.
    {deallocate,1}.
    return.


{function, result, 3, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     41}]}.
    {func_info,{atom,event_cursor},{atom,result},3}.
  {label,23}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[config]},
                                     2 => {t_atom,[false,true]},
                                     3 => reference}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_list,{t_tuple,1,false,#{}},nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_atom,[false,finished,rejected,true]}}]}}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, mark, 2, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     42}]}.
    {func_info,{atom,event_cursor},{atom,mark},2}.
  {label,25}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[tasks]},
                                     2 => nil,3 => nil,
                                     4 => {t_atom,[false,true]}}}}]}}.
    {allocate,0,1}.
    {move,{x,0},{x,1}}.
    {move,{atom,mark},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{literal,{tasks,[],[],true}},{x,0}}.
    {deallocate,0}.
    return.


{function, drop, 2, 27}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     43}]}.
    {func_info,{atom,event_cursor},{atom,drop},2}.
  {label,27}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[tasks]},
                                     2 => nil,3 => nil,
                                     4 => {t_atom,[false,true]}}}}]}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,drop},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, change, 3, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2391/next-probe/event_cursor.erl",
                     44}]}.
    {func_info,{atom,event_cursor},{atom,change},3}.
  {label,29}.
    {test_heap,3,3}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2}]}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 31}.
  {label,30}.
    {line,[]}.
    {func_info,{atom,event_cursor},{atom,module_info},0}.
  {label,31}.
    {move,{atom,event_cursor},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 33}.
  {label,32}.
    {line,[]}.
    {func_info,{atom,event_cursor},{atom,module_info},1}.
  {label,33}.
    {move,{x,0},{x,1}}.
    {move,{atom,event_cursor},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
