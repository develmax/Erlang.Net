import hashlib, struct, sys
def chunks(path):
    data = open(path, 'rb').read()
    assert data[:4] == b'FOR1' and data[8:12] == b'BEAM'
    items = {}
    i = 12
    while i < len(data):
        size = struct.unpack_from('>I', data, i + 4)[0]
        items[data[i:i+4].decode()] = data[i+8:i+8+size]
        i += 8 + ((size + 3) & ~3)
    return items
r, g = map(chunks, sys.argv[1:])
for name in r.keys() | g.keys():
    a, b = r.get(name), g.get(name)
    print(f'{name} {len(a) if a is not None else "absent"} {len(b) if b is not None else "absent"} {"Equal" if a == b else "Different"}')
