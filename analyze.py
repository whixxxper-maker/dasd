from pathlib import Path
import sys,struct,importlib.util,re
W=Path(__file__).resolve().parent
sys.path.insert(0,str(W.parent/'libs'))
from capstone import Cs,CS_ARCH_X86,CS_MODE_32
spec=importlib.util.spec_from_file_location('pe',W.parent/'fast-switch-fix/build.py')
helper=importlib.util.module_from_spec(spec);spec.loader.exec_module(helper)
pe=helper.PE((W.parent/'silent-limbs/DASD.dll').read_bytes())
mode=sys.argv[1]
if mode=='game':
 pe=helper.PE(Path(r'C:\Users\Admin\Desktop\GTA San Andreas\gta_sa.exe').read_bytes())
 mode='dis'
if mode=='samp':
 pe=helper.PE(Path(r'C:\Users\Admin\Desktop\GTA San Andreas\samp.dll').read_bytes())
 mode='dis'
if mode=='dis':
 a=int(sys.argv[2],0);n=int(sys.argv[3],0)
 md=Cs(CS_ARCH_X86,CS_MODE_32)
 for i in md.disasm(pe.read(a,n),a):print(f'{i.address:08x} {i.mnemonic:8} {i.op_str}')
elif mode=='strings':
 for m in re.finditer(rb'[ -~]{2,80}\x00',pe.b):
  text=m.group()[:-1].decode()
  if any(x.lower() in text.lower() for x in sys.argv[2:]):
   raw=m.start();rva=next(a+raw-f for vs,a,n,f in pe.secs if f<=raw<f+n)
   needle=struct.pack('<I',pe.base+rva);hits=[];p=0
   while (p:=pe.b.find(needle,p))>=0:
    hits.append(hex(next(a+p-f for vs,a,n,f in pe.secs if f<=p<f+n)));p+=1
   print(hex(rva),repr(text),hits)
elif mode=='refs':
 target=int(sys.argv[2],0)
 for vs,a,n,f in pe.secs:
  for p in range(f,f+n-4):
   if pe.b[p] in [0xe8,0xe9] and a+p-f+5+struct.unpack_from('<i',pe.b,p+1)[0]==target:
    print(hex(a+p-f),hex(pe.b[p]))
elif mode=='functions':
 a=int(sys.argv[2],0);n=int(sys.argv[3],0);data=pe.read(a,n)
 print([hex(a+m.start()) for m in re.finditer(bytes.fromhex('5589e5'),data)])
elif mode=='space':
 for a,n in [(0x1ed000,0x3000),(0x213960,0xa0),(0x1dd0b8,0x300)]:print(hex(a),pe.read(a,n)==bytes(n))
 for i in range(struct.unpack_from('<H',pe.b,pe.p+6)[0]):
  offset=pe.o+struct.unpack_from('<H',pe.b,pe.p+20)[0]+i*40
  print(pe.b[offset:offset+8],struct.unpack_from('<IIII',pe.b,offset+8),hex(struct.unpack_from('<I',pe.b,offset+36)[0]))
