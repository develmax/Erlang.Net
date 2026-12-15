{module, received_chunks}.  %% version = 0

{exports, [{mixed,2},{module_info,0},{module_info,1},{other,2},{read,2}]}.

{attributes, []}.

{labels, 29}.


{function, read, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",3}]}.
    {func_info,{atom,received_chunks},{atom,read},2}.
  {label,2}.
    {allocate_heap,1,8,2}.
    {init_yregs,{list,[{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,k},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1}]}}.
    {put_list,{x,1},{literal,[one,two,three]},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",5}]}.
    {call,2,{f,4}}. % tag/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",6}]}.
    {call,1,{f,6}}. % announce/1
    {move,{integer,256},{x,0}}.
    bs_init_writable.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,8},1}. % collect/2


{function, tag, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",8}]}.
    {func_info,{atom,received_chunks},{atom,tag},2}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[k]}}}}]}}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_cons,
                     {t_union,
                         {t_atom,[one,three,two]},
                         none,none,
                         [{{2,{t_atom,[item]}},
                           {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                         none,none},
                     nil}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, announce, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",9}]}.
    {func_info,{atom,received_chunks},{atom,announce},1}.
  {label,6}.
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {allocate_heap,0,3,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,seen},{x,0}]}}.
    {swap,{x,0},{x,1}}.
    send.
    {deallocate,0}.
    return.


{function, collect, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",
                     10}]}.
    {func_info,{atom,received_chunks},{atom,collect},2}.
  {label,8}.
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,true}}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
  {label,9}.
    {loop_rec,{f,14},{x,0}}.
    {test,is_tuple,{f,13},[{x,0}]}.
    {test,test_arity,{f,13},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tuple,{f,13},[{x,0}]}.
    {test,test_arity,{f,13},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,2},{f,13},{list,[{atom,done},{f,11},{atom,part},{f,10}]}}.
  {label,10}.
    {test,is_eq_exact,
        {f,13},
        [{x,1},
         {tr,{y,1},
             {t_tuple,2,true,
                 #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
                   2 =>
                       {t_cons,
                           {t_union,
                               {t_atom,[one,three,two]},
                               none,none,
                               [{{2,{t_atom,[item]}},
                                 {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                               none,none},
                           nil}}}}]}.
    remove_message.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",
                     12}]}.
    {bs_create_bin,{f,0},
                   0,1,8,
                   {x,1},
                   {list,[{atom,private_append},
                          1,8,nil,
                          {tr,{y,0},{t_bitstring,8,true}},
                          {atom,all},
                          {atom,binary},
                          2,8,nil,
                          {x,0},
                          {atom,all}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,true}}]}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,8},2}. % collect/2
  {label,11}.
    {test,is_eq_exact,{f,12},[{x,0},{integer,0}]}.
    {test,is_eq_exact,
        {f,13},
        [{x,1},
         {tr,{y,1},
             {t_tuple,2,true,
                 #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
                   2 =>
                       {t_cons,
                           {t_union,
                               {t_atom,[one,three,two]},
                               none,none,
                               [{{2,{t_atom,[item]}},
                                 {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                               none,none},
                           nil}}}}]}.
    {test_heap,3,0}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,12}.
    {test,is_eq_exact,
        {f,13},
        [{x,1},
         {tr,{y,1},
             {t_tuple,2,true,
                 #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
                   2 =>
                       {t_cons,
                           {t_union,
                               {t_atom,[one,three,two]},
                               none,none,
                               [{{2,{t_atom,[item]}},
                                 {t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
                               none,none},
                           nil}}}}]}.
    {test_heap,7,1}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,code},{x,0},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,13}.
    {loop_rec_end,{f,9}}.
  {label,14}.
    {wait,{f,9}}.


{function, mixed, 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",
                     16}]}.
    {func_info,{atom,received_chunks},{atom,mixed},2}.
  {label,16}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
  {label,17}.
    {loop_rec,{f,22},{x,0}}.
    {test,is_tuple,{f,21},[{x,0}]}.
    {test,test_arity,{f,21},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tuple,{f,21},[{x,0}]}.
    {test,test_arity,{f,21},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,2},{f,21},{list,[{atom,done},{f,19},{atom,part},{f,18}]}}.
  {label,18}.
    {test,is_eq_exact,{f,21},[{x,1},{y,1}]}.
    remove_message.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",
                     18}]}.
    {bs_create_bin,{f,0},
                   0,1,8,
                   {x,1},
                   {list,[{atom,append},
                          1,8,nil,
                          {y,0},
                          {atom,all},
                          {atom,binary},
                          2,8,nil,
                          {x,0},
                          {atom,all}]}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,16},2}. % mixed/2
  {label,19}.
    {test,is_eq_exact,{f,20},[{x,0},{integer,0}]}.
    {test,is_eq_exact,{f,21},[{x,1},{y,1}]}.
    {test_heap,3,0}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,20}.
    {test,is_eq_exact,{f,21},[{x,1},{y,1}]}.
    {test_heap,7,1}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,code},{x,0},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,21}.
    {loop_rec_end,{f,17}}.
  {label,22}.
    {wait,{f,17}}.


{function, other, 2, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",
                     22}]}.
    {func_info,{atom,received_chunks},{atom,other},2}.
  {label,24}.
    {allocate_heap,1,8,2}.
    {init_yregs,{list,[{y,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,k},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{atom,item},{x,1}]}}.
    {put_list,{x,1},{literal,[one,two,three]},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",
                     24}]}.
    {call,2,{f,4}}. % tag/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_tuple,2,true,
         #{1 => {t_tuple,2,true,#{1 => {t_atom,[k]}}},
           2 =>
            {t_cons,
             {t_union,
              {t_atom,[one,three,two]},
              none,none,
              [{{2,{t_atom,[item]}},{t_tuple,2,true,#{1 => {t_atom,[item]}}}}],
              none,none},
             nil}}}}]}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2358/received_chunks.erl",
                     25}]}.
    {call,1,{f,6}}. % announce/1
    {move,{literal,<<>>},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,16},1}. % mixed/2


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,received_chunks},{atom,module_info},0}.
  {label,26}.
    {move,{atom,received_chunks},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,received_chunks},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,received_chunks},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
