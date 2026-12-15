"""Read only a complete dump/index generation for the selected binary."""
import hashlib
import re
from pathlib import Path

# LFS object id of the library shipped alongside the canonical reference pair.
CANONICAL = '125dfdb218470b76d5c41ee2eb00b55ce379963df8869ba5c6bece0fd040a50e'


def native_pair(ref, binary=None):
    folder = Path(ref) / 'decompiled' / 'native'
    if binary is None:
        binary = (Path(ref) / 'binaries' / 'libgof2hdaa.so').read_bytes()
    pointer = re.search(rb'^oid sha256:([0-9a-f]{64})$', binary, re.M) if binary.startswith(b'version https://git-lfs.') else None
    digest = pointer[1].decode() if pointer else hashlib.sha256(binary).hexdigest()
    marker = folder / (digest + '.current')
    if marker.is_file():
        name = marker.read_text(encoding='ascii').strip()
        if not re.fullmatch(digest + r'-[0-9]+', name):
            raise ValueError('invalid native generation')
        pair = folder / name / '_all.c', folder / name / '_functions.tsv'
    elif digest == CANONICAL:
        pair = folder / '_ALL_FUNCTIONS.c', folder / '_FUNCTIONS.tsv'
    else:
        raise FileNotFoundError('no completed native dump for ' + digest)
    if not all(p.is_file() for p in pair):
        raise FileNotFoundError('incomplete native dump/index pair')
    return pair
