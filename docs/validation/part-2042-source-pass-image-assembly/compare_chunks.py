import argparse
import hashlib
from pathlib import Path
from struct import unpack_from

def chunks(image):
    data = Path(image).read_bytes()
    if data[:4] != b"FOR1" or data[8:12] != b"BEAM":
        raise ValueError(f"Not a BEAM file: {image}")
    result = {}
    offset = 12
    while offset < len(data):
        tag, size = unpack_from(">4sI", data, offset)
        name = tag.decode("ascii")
        result[name] = data[offset + 8:offset + 8 + size]
        offset += 8 + (size + 3) // 4 * 4
    return data, result

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("reference")
    parser.add_argument("candidate")
    args = parser.parse_args()
    reference_file, reference = chunks(args.reference)
    candidate_file, candidate = chunks(args.candidate)
    print(f"whole\t{reference_file == candidate_file}\t{len(reference_file)}\t{len(candidate_file)}")
    print(f"reference SHA256\t{hashlib.sha256(reference_file).hexdigest()}")
    print(f"candidate SHA256\t{hashlib.sha256(candidate_file).hexdigest()}")
    for name in dict.fromkeys([*reference, *candidate]):
        lhs, rhs = reference.get(name), candidate.get(name)
        first = next((i for i, (x, y) in enumerate(zip(lhs, rhs)) if x != y), None) if lhs is not None and rhs is not None else None
        print(f"{name}\t{lhs == rhs}\t{len(lhs) if lhs is not None else '-'}\t{len(rhs) if rhs is not None else '-'}\t{first}")
    print("reference order", list(reference))
    print("candidate order", list(candidate))

if __name__ == "__main__":
    main()
