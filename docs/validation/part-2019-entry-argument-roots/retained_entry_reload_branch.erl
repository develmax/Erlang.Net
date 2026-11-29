-module(retained_entry_reload_branch).
-export([extend/3]).
extend(Entries, _, none) -> Entries;
extend([{SameArgs, SameType} | _] = Entries, SameArgs, SameType) -> Entries;
extend([Entry | Entries], Args, Type) -> [Entry | extend(Entries, Args, Type)];
extend([], Args, Type) -> [{Args, Type}].
