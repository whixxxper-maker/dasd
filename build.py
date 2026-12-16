from pathlib import Path
import hashlib, importlib.util, json, os, struct, subprocess, sys

WORK = Path(__file__).resolve().parent
ROOT = WORK.parent.parent
EXPECTED = '93878268147bff6c7b558fc462a07efec096e0528fc47e62762711fc80e4d8b3'
CODE = 0x1ed000
TEXT = 0x1ef800
STATE = 0x1dd100
spec = importlib.util.spec_from_file_location('pe_helper', WORK.parent / 'fast-switch-fix/build.py')
helper = importlib.util.module_from_spec(spec)
spec.loader.exec_module(helper)
baseline = (WORK.parent / 'silent-limbs/DASD.dll').read_bytes()
assert hashlib.sha256(baseline).hexdigest() == EXPECTED
image = helper.PE(baseline)
zig = Path(r'C:\Users\Admin\Documents\Codex\2026-09-28\cua\work\tools\zig-windows-x86_64-0.13.0\zig.exe')
env = os.environ.copy()
env['ZIG_GLOBAL_CACHE_DIR'] = str(WORK / 'zig-cache')
for source in ['wrappers.S', 'feature.c']:
    command = [str(zig), 'cc', '-target', 'x86-windows-gnu', '-g0', '-c', str(WORK / source), '-o', str(WORK / (source + '.o'))]
    if source.endswith('.c'):
        command += ['-Os', '-ffreestanding', '-fno-builtin', '-fno-stack-protector', '-fno-asynchronous-unwind-tables', '-fno-unwind-tables', '-fno-jump-tables', '-fno-vectorize', '-fno-slp-vectorize']
    subprocess.run(command, env=env, check=True)

sections = []
objects = []
symbols = {}
cursor = CODE
for source in ['wrappers.S', 'feature.c']:
    data = (WORK / (source + '.o')).read_bytes()
    machine, count, timestamp, symbol_offset, symbol_count, optional, flags = struct.unpack_from('<HHIIIHH', data)
    assert machine == 0x14c
    strings = symbol_offset + symbol_count * 18
    object_sections = []
    for index in range(count):
        offset = 20 + optional + index * 40
        name = data[offset:offset + 8].split(b'\0')[0].decode()
        if name.startswith('/'):
            name_offset = strings + int(name[1:])
            name = data[name_offset:data.index(0, name_offset)].decode()
        size, raw, relocations = struct.unpack_from('<III', data, offset + 16)
        relocation_count = struct.unpack_from('<H', data, offset + 32)[0]
        characteristics = struct.unpack_from('<I', data, offset + 36)[0]
        mapped = None
        if size and name not in ['.llvm_addrsig'] and not characteristics & (0x800 | 0x2000000):
            assert name.startswith(('.text', '.rdata')), (name, size)
            cursor = (cursor + 15) & ~15
            mapped = cursor
            cursor += size
            sections.append((mapped, bytearray(data[raw:raw + size])))
        object_sections.append((name, size, raw, relocations, relocation_count, mapped))
    strings = symbol_offset + symbol_count * 18
    object_symbols = {}
    index = 0
    while index < symbol_count:
        offset = symbol_offset + index * 18
        if data[offset:offset + 4] == bytes(4):
            name_offset = strings + struct.unpack_from('<I', data, offset + 4)[0]
            name = data[name_offset:data.index(0, name_offset)].decode()
        else:
            name = data[offset:offset + 8].split(b'\0')[0].decode()
        value, section = struct.unpack_from('<Ih', data, offset + 8)
        object_symbols[index] = (name, value, section)
        if section > 0 and object_sections[section - 1][5] is not None:
            symbols[name] = object_sections[section - 1][5] + value
        index += 1 + data[offset + 17]
    objects.append((data, object_sections, object_symbols))
assert cursor < TEXT, (hex(cursor), hex(TEXT))
relocation_sites = []
for data, object_sections, object_symbols in objects:
    for name, size, raw, relocation_offset, count, mapped in object_sections:
        if mapped is None:
            continue
        payload = next(payload for rva, payload in sections if rva == mapped)
        for index in range(count):
            offset, symbol_index, kind = struct.unpack_from('<IIH', data, relocation_offset + index * 10)
            symbol_name, value, section = object_symbols[symbol_index]
            if section > 0:
                target = object_sections[section - 1][5]
                assert target is not None, symbol_name
                target += value
            else:
                assert symbol_name in symbols, ('unresolved', symbol_name)
                target = symbols[symbol_name]
            addend = struct.unpack_from('<i', payload, offset)[0]
            site = mapped + offset
            if kind == 0x14:
                result = target + addend - site - 4
            elif kind == 6:
                result = image.base + target + addend
                relocation_sites.append(site)
            else:
                raise AssertionError((symbol_name, kind))
            struct.pack_into('<I', payload, offset, result & 0xffffffff)

edits = []
def patch(rva, previous, updated):
    assert len(previous) == len(updated) and image.read(rva, len(previous)) == previous, hex(rva)
    offset = image.off(rva)
    image.b[offset:offset + len(updated)] = updated
    edits.append({'rva': rva, 'size': len(updated), 'old': previous.hex(), 'new': updated.hex()})

for rva, payload in sections:
    patch(rva, bytes(len(payload)), bytes(payload))
labels = ['', 'FIND', '##FindPlayerId', 'Player ID', 'STOP', 'ID invalida (0 - 1003).', 'Ese ID no esta conectado.', 'SA-MP no disponible.', 'Seguimiento detenido.', 'Elige otro jugador.', 'El jugador se desconecto.', 'En streaming', 'Posicion recibida de SA-MP', 'Ultima posicion conocida', 'Esperando posicion disponible', '', 'samp.dll', '%s']
captions = b''.join(label.encode() + bytes(64 - len(label.encode())) for label in labels)
patch(TEXT, bytes(len(captions)), captions)
assert image.read(STATE, 0x100) == bytes(0x100)
patch(0x6c046, bytes.fromhex('5589e55381ec54010000'), b'\xe9' + struct.pack('<i', symbols['menu_entry'] - 0x6c046 - 5) + b'\x90' * 5)
patch(0x1b7836, bytes.fromhex('e8') + struct.pack('<i', 0x1ea000 - 0x1b7836 - 5), b'\xe8' + struct.pack('<i', symbols['tick_entry'] - 0x1b7836 - 5))
patch(0x1f21de, struct.pack('<f', 475), struct.pack('<f', 535))

directory = image.o + 136
relocation_rva, relocation_size = struct.unpack_from('<II', image.b, directory)
existing = bytes(image.b[image.off(relocation_rva):image.off(relocation_rva) + relocation_size])
position = 0
while position < len(existing):
    page, size = struct.unpack_from('<II', existing, position)
    assert size >= 8
    for offset in range(position + 8, position + size, 2):
        entry = struct.unpack_from('<H', existing, offset)[0]
        if entry >> 12 == 3:
            site = page + (entry & 4095)
            assert not any(site < edit['rva'] + edit['size'] and site + 4 > edit['rva'] for edit in edits)
            assert not STATE <= site < STATE + 0x100
    position += size
extra = bytearray()
for page in sorted({site & ~4095 for site in relocation_sites}):
    entries = [0x3000 | (site & 4095) for site in relocation_sites if site & ~4095 == page]
    if len(entries) & 1:
        entries.append(0)
    extra += struct.pack('<II', page, 8 + len(entries) * 2)
    extra += struct.pack('<' + 'H' * len(entries), *entries)
patch(relocation_rva + relocation_size, bytes(len(extra)), bytes(extra))
assert relocation_size + len(extra) <= 0x5400
struct.pack_into('<I', image.b, directory + 4, relocation_size + len(extra))
struct.pack_into('<I', image.b, image.o + 64, 0)
checksum = 0
for offset in range(0, len(image.b), 2):
    checksum += int.from_bytes(image.b[offset:offset + 2], 'little')
    checksum = (checksum & 65535) + (checksum >> 16)
checksum = (checksum & 65535) + (checksum >> 16)
struct.pack_into('<I', image.b, image.o + 64, checksum + len(image.b))
allowed = {image.off(edit['rva']) + index for edit in edits for index in range(edit['size'])}
allowed.update(range(directory + 4, directory + 8))
allowed.update(range(image.o + 64, image.o + 68))
assert len(image.b) == len(baseline)
assert all(index in allowed for index, (before, after) in enumerate(zip(baseline, image.b)) if before != after)
output = WORK / 'DASD.dll'
output.write_bytes(image.b)
sys.path.insert(0, str(WORK.parent))
from check_windows_image import test
validation = test(output)
assert validation['valid_image']
report = {'source_sha256': EXPECTED, 'sha256': hashlib.sha256(image.b).hexdigest(), 'output': str(output), 'symbols': symbols, 'code_start': CODE, 'code_end': cursor, 'state_rva': STATE, 'relocations_added': len(relocation_sites), 'edits': edits, 'windows_image': validation, 'gameplay_tested': False}
(WORK / 'report.json').write_text(json.dumps(report, indent=2))
print(json.dumps({key: value for key, value in report.items() if key not in ['edits', 'symbols', 'windows_image']}))
