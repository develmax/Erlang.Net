{module, counted_queue}.  %% version = 0

{exports, [{init,4},{limit,1},{module_info,0},{module_info,1},{notify,2}]}.

{attributes, []}.

{labels, 24}.


{function, init, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     5}]}.
    {func_info,{atom,counted_queue},{atom,init},4}.
  {label,2}.
    {allocate,5,4}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,0},{y,4}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {move,{x,0},{y,0}}.
    {move,{atom,setting},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     7}]}.
    {call_ext,1,{extfunc,counted_queue,limit,1}}.
    {test_heap,7,1}.
    {put_tuple2,{y,3},{list,[{atom,conf},{y,2},{y,3},{y,0},{y,1},{x,0}]}}.
    {test,is_lt,{f,3},[{integer,4},{x,0}]}.
    {move,{integer,4},{x,0}}.
  {label,3}.
    {test_heap,7,1}.
    {put_tuple2,{y,2},
                {list,[{atom,q},nil,{integer,0},{x,0},nil,{atom,false}]}}.
    {move,{integer,0},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,4},{x,3}}.
    {move,{y,2},{y,4}}.
    {trim,3,2}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     11}]}.
    {call,4,{f,7}}. % start/4
    {move,{y,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,nil,{x,3}}.
    {move,{y,0},{x,0}}.
    {call_last,4,{f,9},2}. % process_items/4


{function, limit, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     12}]}.
    {func_info,{atom,counted_queue},{atom,limit},1}.
  {label,5}.
    {test,is_eq_exact,{f,4},[{x,0},{atom,setting}]}.
    {bif,get,{f,0},[{atom,limit}],{x,0}}.
    return.


{function, start, 4, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     13}]}.
    {func_info,{atom,counted_queue},{atom,start},4}.
  {label,7}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[conf]},4 => reference}}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[q]},
                                     2 => nil,
                                     3 => {t_integer,{0,0}},
                                     4 => {t_number,{'-inf',4}},
                                     5 => nil,
                                     6 => {t_atom,[false]}}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{0,0}}}]}}.
    {move,{x,3},{x,0}}.
    return.


{function, process_items, 4, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     14}]}.
    {func_info,{atom,counted_queue},{atom,process_items},4}.
  {label,9}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[conf]},4 => reference}}}]}}.
    {'%',{var_info,{x,2},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[q]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,{0,'+inf'}},
                                     4 => {t_number,{'-inf',4}},
                                     5 => {t_list,any,nil},
                                     6 => {t_atom,[false,true]}}}}]}}.
    {'%',{var_info,{x,3},[{type,nil}]}}.
    {test,is_nonempty_list,{f,10},[{x,1}]}.
    {allocate,2,3}.
    {move,{x,0},{y,1}}.
    {get_list,{x,1},{x,0},{y,0}}.
    {move,{x,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     16}]}.
    {call,2,{f,13}}. % add/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[q]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,{0,'+inf'}},
                                     4 => {t_number,{'-inf',4}},
                                     5 => {t_list,any,nil},
                                     6 => {t_atom,[false,true]}}}}]}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,1}}.
    {move,nil,{x,3}}.
    {move,{y,1},{x,0}}.
    {call_last,4,{f,9},2}. % process_items/4
  {label,10}.
    {test,is_tuple,{f,11},[{x,1}]}.
    {test,is_tagged_tuple,
          {f,8},
          [{tr,{x,1},{t_tuple,0,false,#{}}},2,{atom,advance}]}.
    {allocate_heap,2,7,3}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {update_record,{atom,copy},
                   6,
                   {tr,{x,2},
                       {t_tuple,6,true,
                                #{1 => {t_atom,[q]},
                                  2 => {t_list,reference,nil},
                                  3 => {t_integer,{0,'+inf'}},
                                  4 => {t_number,{'-inf',4}},
                                  5 => {t_list,any,nil},
                                  6 => {t_atom,[false,true]}}}},
                   {x,0},
                   {list,[6,{atom,false}]}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     20}]}.
    {call,1,{f,16}}. % advance/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[q]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,{0,'+inf'}},
                                     4 => {t_number,{'-inf',4}},
                                     5 => {t_list,any,nil},
                                     6 => {t_atom,[false,true]}}}}]}}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {move,{x,0},{x,2}}.
    {move,nil,{x,3}}.
    {move,{y,1},{x,0}}.
    {call_last,4,{f,9},2}. % process_items/4
  {label,11}.
    {test,is_nil,{f,8},[{x,1}]}.
    {move,{x,2},{x,0}}.
    return.


{function, add, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     22}]}.
    {func_info,{atom,counted_queue},{atom,add},2}.
  {label,13}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[q]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,{0,'+inf'}},
                                     4 => {t_number,{'-inf',4}},
                                     5 => {t_list,any,nil},
                                     6 => {t_atom,[false,true]}}}}]}}.
    {get_tuple_element,{x,1},2,{x,2}}.
    {get_tuple_element,{x,1},3,{x,3}}.
    {test,is_ge,
          {f,14},
          [{tr,{x,2},{t_integer,{0,'+inf'}}},
           {tr,{x,3},{t_number,{'-inf',4}}}]}.
    {test_heap,9,2}.
    {get_tuple_element,{x,1},4,{x,2}}.
    {put_list,{x,0},{x,2},{x,0}}.
    {update_record,{atom,copy},
                   6,
                   {tr,{x,1},
                       {t_tuple,6,true,
                                #{1 => {t_atom,[q]},
                                  2 => {t_list,reference,nil},
                                  3 => {t_integer,{0,'+inf'}},
                                  4 => {t_number,{'-inf',4}},
                                  5 => {t_list,any,nil},
                                  6 => {t_atom,[false,true]}}}},
                   {x,0},
                   {list,[5,{tr,{x,0},{t_cons,any,nil}}]}}.
    return.
  {label,14}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,process},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     25}]}.
    {call_ext,2,{extfunc,erlang,monitor,2}}.
    {swap,{y,2},{x,0}}.
    {move,{atom,started},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     26}]}.
    {call_ext,2,{extfunc,counted_queue,notify,2}}.
    {test_heap,2,0}.
    {get_tuple_element,{y,1},1,{x,0}}.
    {put_list,{y,2},{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     27}]}.
    {gc_bif,'+',{f,0},1,[{tr,{y,0},{t_integer,{0,4}}},{integer,1}],{x,1}}.
    {test_heap,7,2}.
    {update_record,{atom,copy},
                   6,
                   {tr,{y,1},
                       {t_tuple,6,true,
                                #{1 => {t_atom,[q]},
                                  2 => {t_list,reference,nil},
                                  3 => {t_integer,{0,'+inf'}},
                                  4 => {t_number,{'-inf',4}},
                                  5 => {t_list,any,nil},
                                  6 => {t_atom,[false,true]}}}},
                   {x,0},
                   {list,[2,
                          {tr,{x,0},{t_cons,reference,nil}},
                          3,
                          {tr,{x,1},{t_integer,{1,5}}},
                          6,
                          {atom,true}]}}.
    {deallocate,3}.
    return.


{function, advance, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     28}]}.
    {func_info,{atom,counted_queue},{atom,advance},1}.
  {label,16}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,6,true,
                                   #{1 => {t_atom,[q]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,{0,'+inf'}},
                                     4 => {t_number,{'-inf',4}},
                                     5 => {t_list,any,nil},
                                     6 => {t_atom,[false]}}}}]}}.
    {get_tuple_element,{x,0},4,{x,1}}.
    {test,is_nonempty_list,{f,17},[{x,1}]}.
    {allocate,3,2}.
    {move,{x,0},{y,2}}.
    {get_list,{x,1},{y,1},{y,0}}.
    {move,{y,1},{x,1}}.
    {move,{atom,process},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     30}]}.
    {call_ext,2,{extfunc,erlang,monitor,2}}.
    {swap,{y,1},{x,0}}.
    {move,{atom,started},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     31}]}.
    {call_ext,2,{extfunc,counted_queue,notify,2}}.
    {test_heap,2,0}.
    {get_tuple_element,{y,2},1,{x,0}}.
    {get_tuple_element,{y,2},2,{x,1}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     32}]}.
    {gc_bif,'+',{f,0},2,[{tr,{x,1},{t_integer,{0,'+inf'}}},{integer,1}],{x,1}}.
    {test_heap,7,2}.
    {update_record,{atom,inplace},
                   6,
                   {tr,{y,2},
                       {t_tuple,6,true,
                                #{1 => {t_atom,[q]},
                                  2 => {t_list,reference,nil},
                                  3 => {t_integer,{0,'+inf'}},
                                  4 => {t_number,{'-inf',4}},
                                  5 => {t_list,any,nil},
                                  6 => {t_atom,[false]}}}},
                   {x,0},
                   {list,[2,
                          {tr,{x,0},{t_cons,reference,nil}},
                          3,
                          {tr,{x,1},{t_integer,{1,'+inf'}}},
                          5,
                          {tr,{y,0},{t_list,any,nil}},
                          6,
                          {atom,true}]}}.
    {deallocate,3}.
    return.
  {label,17}.
    return.


{function, notify, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2387/next-probe/counted_queue.erl",
                     33}]}.
    {func_info,{atom,counted_queue},{atom,notify},2}.
  {label,19}.
    {swap,{x,0},{x,1}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,counted_queue},{atom,module_info},0}.
  {label,21}.
    {move,{atom,counted_queue},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,counted_queue},{atom,module_info},1}.
  {label,23}.
    {move,{x,0},{x,1}}.
    {move,{atom,counted_queue},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
