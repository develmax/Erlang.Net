import ctypes as c, uuid, json
from pathlib import Path
k=c.WinDLL('kernel32',use_last_error=True)
k.CreateNamedPipeW.restype=c.c_void_p
name=r'\\.\pipe\erlang-net-'+str(uuid.uuid4())
h=k.CreateNamedPipeW(name,1,0,1,0,0,2000,None)
error=c.get_last_error() if h==c.c_void_p(-1).value else 0
assert not error
k.CreateFileW.restype=c.c_void_p
w=k.CreateFileW(name,0x40000000,0,None,3,0x40000080,None)
error=c.get_last_error() if w==c.c_void_p(-1).value else 0
if not error:k.CloseHandle(c.c_void_p(w))
k.CloseHandle(c.c_void_p(h))
d=dict(api='CreateFileW',createNamedPipeSucceeded=True,prefix='erlang-net-',win32Error=error,message=c.FormatError(error))
print(d)
Path('artifacts/p12/pipe.json').write_bytes((json.dumps(d,indent=2)+'\n').encode())
