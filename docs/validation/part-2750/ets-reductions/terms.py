"""Decode the bounded integer, atom, map, tuple and proper list observations."""
from pathlib import Path

def decode(path):
    data = path.read_bytes()
    at = 0
    def take(n):
        nonlocal at
        if at + n > len(data):
            raise ValueError("Short ETF input")
        start, at = at, at + n
        return data[start:at]
    def nat(n):
        return int.from_bytes(take(n), "big")
    def read():
        tag = nat(1)
        if tag in (110,111):
            size=nat(1 if tag==110 else 4)
            sign=nat(1)
            if sign not in (0,1):raise ValueError("Bad sign")
            return (-1 if sign else 1)*int.from_bytes(take(size),"little")
        if tag == 97:
            return nat(1)
        if tag == 98:
            return int.from_bytes(take(4), "big", signed=True)
        if tag in (100, 115, 118, 119):
            n = nat(2 if tag in (100, 118) else 1)
            return take(n).decode("utf-8" if tag in (118,119) else "latin1")
        if tag in (104,105):
            n = nat(1 if tag == 104 else 4)
            return tuple(read() for _ in range(n))
        if tag == 116:
            n = nat(4)
            pairs = [(read(),read()) for _ in range(n)]
            result = dict(pairs)
            if len(result)!=n:raise ValueError("Duplicate keys")
            return result
        if tag == 106:
            return []
        if tag == 107:
            return list(take(nat(2)))
        if tag == 108:
            values = [read() for _ in range(nat(4))]
            if read() != []:
                raise ValueError("Unexpected list tail")
            return values
        raise ValueError((tag,at))
    if nat(1) != 131:
        raise ValueError("Missing ETF tag")
    term = read()
    if at != len(data):
        raise ValueError("Trailing ETF")
    return term
