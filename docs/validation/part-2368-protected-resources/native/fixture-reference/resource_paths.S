{module, resource_paths}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{send,2},{start,2},{unsafe,2}]}.

{attributes, []}.

{labels, 66}.


{function, start, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",4}]}.
    {func_info,{atom,resource_paths},{atom,start},2}.
  {label,2}.
    {test,is_list,{f,1},[{x,1}]}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",5}]}.
    {call,1,{f,5}}. % decode/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 =>
                           {t_union,
                               {t_atom,[fail]},
                               none,
                               {t_integer,{0,7}},
                               none,none,none},
                       2 =>
                           {t_union,
                               {t_atom,[input]},
                               {t_list,{t_atom,[x]},nil},
                               none,none,none,none}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_integer,
          {f,3},
          [{tr,{x,1},
               {t_union,{t_atom,[fail]},
                        none,
                        {t_integer,{0,7}},
                        none,none,none}}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",7}]}.
    {call,3,{f,15}}. % acquire/3
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[fail]}},
                       {t_tuple,2,true,#{1 => {t_atom,[fail]}}}},
                      {{2,{t_atom,[ready]}},
                       {t_tuple,2,true,#{1 => {t_atom,[ready]}}}}],
                     none,none}}]}}.
    {test,is_tagged_tuple,
          {f,3},
          [{tr,{x,0},
               {t_union,none,none,none,
                        [{{2,{t_atom,[fail]}},
                          {t_tuple,2,true,#{1 => {t_atom,[fail]}}}},
                         {{2,{t_atom,[ready]}},
                          {t_tuple,2,true,#{1 => {t_atom,[ready]}}}}],
                        none,none}},
           2,
           {atom,ready}]}.
    {test_heap,7,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,handle},{atom,test},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,3}.
    {deallocate,1}.
    return.


{function, decode, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",13}]}.
    {func_info,{atom,resource_paths},{atom,decode},1}.
  {label,5}.
    {'%',{var_info,{x,0},[{type,{t_list,any,any}}]}}.
    {allocate,0,1}.
    {move,{literal,{0,[]}},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",14}]}.
    {call,2,{f,8}}. % flags/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 =>
                           {t_union,
                               {t_atom,[fail]},
                               none,
                               {t_integer,{0,7}},
                               none,none,none},
                       2 =>
                           {t_union,
                               {t_atom,[input]},
                               {t_list,{t_atom,[x]},nil},
                               none,none,none,none}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {gc_bif,'band',
            {f,6},
            2,
            [{tr,{x,1},
                 {t_union,{t_atom,[fail]},
                          none,
                          {t_integer,{0,7}},
                          none,none,none}},
             {integer,5}],
            {x,2}}.
    {test,is_eq_exact,{f,6},[{tr,{x,2},{t_integer,{0,5}}},{integer,0}]}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",15}]}.
    {gc_bif,'bor',{f,0},2,[{tr,{x,1},{t_integer,{0,7}}},{integer,1}],{x,1}}.
    {test_heap,3,2}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,6}.
    {deallocate,0}.
    return.


{function, flags, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",18}]}.
    {func_info,{atom,resource_paths},{atom,flags},2}.
  {label,8}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,{0,7}},
                                     2 => {t_list,{t_atom,[x]},nil}}}}]}}.
    {test,is_nonempty_list,{f,12},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {select_val,{x,2},
                {f,13},
                {list,[{atom,a},{f,11},{atom,b},{f,10},{atom,x},{f,9}]}}.
  {label,9}.
    {test_heap,5,2}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_list,{atom,x},{x,1},{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,8}}. % flags/2
  {label,10}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",19}]}.
    {gc_bif,'bor',{f,0},3,[{tr,{x,2},{t_integer,{0,7}}},{integer,4}],{x,2}}.
    {test_heap,3,3}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,8}}. % flags/2
  {label,11}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",18}]}.
    {gc_bif,'bor',{f,0},3,[{tr,{x,2},{t_integer,{0,7}}},{integer,1}],{x,2}}.
    {test_heap,3,3}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,8}}. % flags/2
  {label,12}.
    {test,is_nil,{f,13},[{x,0}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,13}.
    {move,{literal,{fail,input}},{x,0}}.
    return.


{function, acquire, 3, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",23}]}.
    {func_info,{atom,resource_paths},{atom,acquire},3}.
  {label,15}.
    {'%',{var_info,{x,1},[{type,{t_integer,{0,7}}}]}}.
    {'%',{var_info,{x,2},
                   [{type,{t_union,{t_atom,[input]},
                                   {t_list,{t_atom,[x]},nil},
                                   none,none,none,none}}]}}.
    {allocate,4,3}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {'try',{y,3},{f,17}}.
    {move,{x,2},{x,1}}.
    {move,{atom,token},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",24}]}.
    {call,2,{f,21}}. % create/2
    {move,{x,0},{y,0}}.
    {try_end,{y,3}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",26}]}.
    {bs_create_bin,{f,0},
                   2,0,8,
                   {x,0},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"\b">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{y,1},{t_integer,{0,7}}},
                          {integer,16}]}}.
    {put_list,{x,0},{y,2},{x,1}}.
    {init_yregs,{list,[{y,1},{y,2}]}}.
    {move,{y,0},{x,0}}.
    {call,2,{f,24}}. % request/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[gone]},
                     none,none,
                     [{{2,{t_atom,[fail]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[fail]},2 => {t_atom,[bad]}}}},
                      {{2,{t_atom,[ready]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[ready]},2 => {t_atom,[data]}}}}],
                     none,none}}]}}.
    {move,{x,0},{y,3}}.
    {test,is_tuple,
          {f,19},
          [{tr,{x,0},
               {t_union,{t_atom,[gone]},
                        none,none,
                        [{{2,{t_atom,[fail]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[fail]},
                                     2 => {t_atom,[bad]}}}},
                         {{2,{t_atom,[ready]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[ready]},
                                     2 => {t_atom,[data]}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {test,is_eq_exact,{f,16},[{x,0},{atom,ready}]}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,ready},{y,0}]}}.
    {deallocate,4}.
    return.
  {label,16}.
    {move,{y,0},{x,0}}.
    {trim,3,1}.
    {line,[{scope,[1]},
           {location,"artifacts/beam-local/part-2368/resource_paths.erl",27}]}.
    {call,1,{f,29}}. % release/1
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    {try_case,{y,3}}.
    {test,is_eq_exact,
          {f,18},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,fail},{x,1}]}}.
    {deallocate,4}.
    return.
  {label,18}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,19}.
    {line,[{scope,[1]},
           {location,"artifacts/beam-local/part-2368/resource_paths.erl",26}]}.
    {case_end,{atom,gone}}.


{function, create, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",31}]}.
    {func_info,{atom,resource_paths},{atom,create},2}.
  {label,21}.
    {'%',{var_info,{x,0},[{type,{t_atom,[token]}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_union,{t_atom,[input]},
                                   {t_list,{t_atom,[x]},nil},
                                   none,none,none,none}}]}}.
    {test,is_nil,
          {f,22},
          [{tr,{x,1},
               {t_union,{t_atom,[input]},
                        {t_list,{t_atom,[x]},nil},
                        none,none,none,none}}]}.
    {bif,get,{f,0},[{atom,target}],{x,0}}.
    return.
  {label,22}.
    {move,{atom,unavailable},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",32}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, request, 2, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",33}]}.
    {func_info,{atom,resource_paths},{atom,request},2}.
  {label,24}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,any}}]}}.
    {get_tl,{x,1},{x,0}}.
    {select_val,{x,0},{f,27},{list,[{atom,other},{f,26},{atom,pass},{f,25}]}}.
  {label,25}.
    {move,{literal,{ready,data}},{x,0}}.
    return.
  {label,26}.
    {move,{atom,gone},{x,0}}.
    return.
  {label,27}.
    {move,{literal,{fail,bad}},{x,0}}.
    return.


{function, release, 1, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",36}]}.
    {func_info,{atom,resource_paths},{atom,release},1}.
  {label,29}.
    {move,{x,0},{x,1}}.
    {move,{atom,released},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, send, 2, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",37}]}.
    {func_info,{atom,resource_paths},{atom,send},2}.
  {label,31}.
    {test,is_eq_exact,{f,34},[{x,0},{atom,retry}]}.
    {test,is_integer,{f,33},[{x,1}]}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",39}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,0},
                   {list,[{atom,integer},
                          1,1,nil,
                          {tr,{x,1},{t_integer,any}},
                          {integer,8}]}}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,a},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",40}]}.
    {call,2,{f,38}}. % deliver/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[fail]}},
                       {t_tuple,2,true,#{1 => {t_atom,[fail]}}}},
                      {{2,{t_atom,[got]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[got]},2 => {t_atom,any}}}}],
                     none,none}}]}}.
    {test,is_tagged_tuple,
          {f,32},
          [{tr,{x,0},
               {t_union,none,none,none,
                        [{{2,{t_atom,[fail]}},
                          {t_tuple,2,true,#{1 => {t_atom,[fail]}}}},
                         {{2,{t_atom,[got]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[got]},2 => {t_atom,any}}}}],
                        none,none}},
           2,
           {atom,got}]}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",41}]}.
    {call_ext,0,{extfunc,erlang,garbage_collect,0}}.
    {move,{y,0},{x,1}}.
    {move,{atom,a},{x,0}}.
    {call_last,2,{f,38},1}. % deliver/2
  {label,32}.
    {deallocate,1}.
    return.
  {label,33}.
    {move,{atom,ignored},{x,0}}.
    return.
  {label,34}.
    {test_heap,2,2}.
    {put_list,{x,1},nil,{x,1}}.
    {call_only,2,{f,38}}. % deliver/2


{function, unsafe, 2, 36}.
  {label,35}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",47}]}.
    {func_info,{atom,resource_paths},{atom,unsafe},2}.
  {label,36}.
    {call_only,2,{f,46}}. % raw/2


{function, deliver, 2, 38}.
  {label,37}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",48}]}.
    {func_info,{atom,resource_paths},{atom,deliver},2}.
  {label,38}.
    {'%',{var_info,{x,1},
                   [{type,{t_union,none,
                                   {t_cons,any,nil},
                                   none,none,none,
                                   {t_bitstring,8,false}}}]}}.
    {test,is_atom,{f,40},[{x,0}]}.
    {test,is_binary,
          {f,40},
          [{tr,{x,1},
               {t_union,none,
                        {t_cons,any,nil},
                        none,none,none,
                        {t_bitstring,8,false}}}]}.
    {allocate,2,2}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,39}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",49}]}.
    {call,2,{f,54}}. % post/2
    {'%',{var_info,{x,0},[{type,{t_atom,[done,no]}}]}}.
    {try_end,{y,1}}.
    {test,is_eq_exact,{f,44},[{tr,{x,0},{t_atom,[done,no]}},{atom,done}]}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,61},2}. % answer/1
  {label,39}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,43},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test,is_eq_exact,{f,42},[{x,1},{atom,badarg}]}.
    {move,{literal,{fail,invalid}},{x,0}}.
    {deallocate,2}.
    return.
  {label,40}.
    {allocate,2,2}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,41}}.
    {move,{x,1},{x,0}}.
    {line,[{scope,[7]},
           {location,"artifacts/beam-local/part-2368/resource_paths.erl",55}]}.
    {call_ext,1,{extfunc,erlang,iolist_to_binary,1}}.
    {try_end,{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,38},2}. % deliver/2
  {label,41}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,43},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
  {label,42}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,fail},{x,1}]}}.
    {deallocate,2}.
    return.
  {label,43}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,44}.
    {line,[{scope,[5]},
           {location,"artifacts/beam-local/part-2368/resource_paths.erl",49}]}.
    {try_case_end,{atom,no}}.


{function, raw, 2, 46}.
  {label,45}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",58}]}.
    {func_info,{atom,resource_paths},{atom,raw},2}.
  {label,46}.
    {test,is_atom,{f,48},[{x,0}]}.
    {test,is_binary,{f,48},[{x,1}]}.
    {allocate,2,2}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,47}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",59}]}.
    {call,2,{f,54}}. % post/2
    {'%',{var_info,{x,0},[{type,{t_atom,[done,no]}}]}}.
    {try_end,{y,1}}.
    {test,is_eq_exact,{f,52},[{tr,{x,0},{t_atom,[done,no]}},{atom,done}]}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,61},2}. % answer/1
  {label,47}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,51},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test,is_eq_exact,{f,50},[{x,1},{atom,badarg}]}.
    {move,{literal,{fail,invalid}},{x,0}}.
    {deallocate,2}.
    return.
  {label,48}.
    {allocate,2,2}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,49}}.
    {move,{x,1},{x,0}}.
    {line,[{scope,[7]},
           {location,"artifacts/beam-local/part-2368/resource_paths.erl",65}]}.
    {call_ext,1,{extfunc,erlang,iolist_to_binary,1}}.
    {try_end,{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,46},2}. % raw/2
  {label,49}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,51},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
  {label,50}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,fail},{x,1}]}}.
    {deallocate,2}.
    return.
  {label,51}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,52}.
    {line,[{scope,[5]},
           {location,"artifacts/beam-local/part-2368/resource_paths.erl",59}]}.
    {try_case_end,{atom,no}}.


{function, post, 2, 54}.
  {label,53}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",68}]}.
    {func_info,{atom,resource_paths},{atom,post},2}.
  {label,54}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,false}}]}}.
    {select_val,{tr,{x,0},{t_atom,any}},
                {f,59},
                {list,[{atom,a},
                       {f,58},
                       {atom,b},
                       {f,57},
                       {atom,c},
                       {f,56},
                       {atom,d},
                       {f,55}]}}.
  {label,55}.
    {move,{atom,external},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",71}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.
  {label,56}.
    {move,{atom,broken},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",70}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,57}.
    {move,{atom,badarg},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",69}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,58}.
    {move,{atom,done},{x,0}}.
    return.
  {label,59}.
    {move,{atom,no},{x,0}}.
    return.


{function, answer, 1, 61}.
  {label,60}.
    {line,[{location,"artifacts/beam-local/part-2368/resource_paths.erl",73}]}.
    {func_info,{atom,resource_paths},{atom,answer},1}.
  {label,61}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,got},{x,0}]}}.
    return.


{function, module_info, 0, 63}.
  {label,62}.
    {line,[]}.
    {func_info,{atom,resource_paths},{atom,module_info},0}.
  {label,63}.
    {move,{atom,resource_paths},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 65}.
  {label,64}.
    {line,[]}.
    {func_info,{atom,resource_paths},{atom,module_info},1}.
  {label,65}.
    {move,{x,0},{x,1}}.
    {move,{atom,resource_paths},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
