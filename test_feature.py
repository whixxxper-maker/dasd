from pathlib import Path
import importlib.util,json,struct,sys
WORK=Path(__file__).resolve().parent
sys.path.insert(0,str(WORK.parent/'friends-fix'))
from test_friends import VM
from unicorn.x86_const import *

report=json.loads((WORK/'report.json').read_text())
checks=[]
def check(condition,message):
    assert condition,message
    checks.append(message)
def bits(value):return struct.unpack('<I',struct.pack('<f',value))[0]

class Find(VM):
    def __init__(self,base=0x6a4c0000):
        super().__init__(base,WORK/'DASD.dll')
        self.m.mem_map(0x400000,0x900000)
        self.s=base+report['state_rva'];self.symbols=report['symbols']
        self.remote=0x40020000;self.samp_ped=0x40021000;self.ped=0x40023000
        self.player(45,'Nombre Apellido');self.info=self.get(self.pool+0x26+45*4)
        self.put(self.info+8,self.remote);self.put(self.remote,45,2);self.put(self.remote+4,self.samp_ped)
        self.put(self.samp_ped+0x2a4,self.ped);self.position((100,200,30))
        self.blips={};self.next_handle=0x10000;self.events=[];self.cursor=(0,0);self.buttons=[];self.click=None;self.enter=False
        self.put(base+0x1aa8b8,bits(600));self.put(base+0x170738,bits(16))
        for index in range(32):self.put(0xc7f158+index*0x38,0x101,2)
        self.hooks.update({base+0x1c3080:self.readable,0x582870:self.blip_index,0x583820:self.create_blip,
            0x583d70:self.sprite,0x583ab0:self.colour,0x587ce0:self.clear_blip,0x722c40:self.create_checkpoint,
            0x722900:self.move_checkpoint,0x722fc0:self.delete_checkpoint,base+0x1e84d:self.set_cursor,
            base+0x66532:self.button,base+0x53596:self.input,base+0x677ca:lambda:self.ret(int(self.click=='BACK')),
            base+0x1ca05:lambda:self.ret(),base+0x1ca6d:lambda:self.ret(),base+0x46d22:lambda:self.ret(),
            base+self.symbols['original_misc']:self.original_misc,base+0x1ea000:self.previous_tick})
    def call(self,name,args=None):
        saved={UC_X86_REG_EBX:0x12345678,UC_X86_REG_ESI:0x23456789,UC_X86_REG_EDI:0x34567890,UC_X86_REG_EBP:0x45678901}
        for register,value in saved.items():self.m.reg_write(register,value)
        result=self.run(self.symbols[name],args if args is not None else [self.base])
        check(self.m.reg_read(UC_X86_REG_ESP)==0x10030004,'feature returns with balanced caller stack')
        check(all(self.m.reg_read(register)==value for register,value in saved.items()),'feature preserves callee-saved registers')
        return result
    def position(self,point):self.m.mem_write(self.ped+4,struct.pack('<3f',*point))
    def point(self,address):return struct.unpack('<3f',self.m.mem_read(address,12))
    def text(self,address):return bytes(self.m.mem_read(address,64)).split(b'\0')[0].decode('ascii')
    def queue(self,id=45,command=1):self.put(self.s+16,id);self.put(self.s+12,command)
    def tick(self):self.call('_find_tick')
    def original_misc(self):self.events.append('misc');self.ret()
    def previous_tick(self):self.events.append('previous_tick');self.ret()
    def blip_index(self):self.ret(self.blips.get(self.args(1)[0],-1)&0xffffffff)
    def create_blip(self):
        args=self.args(7);check(args[0]==4 and args[5]==3,'coordinate blip is map/radar visible')
        check(tuple(args[1:4])==tuple(bits(v) for v in self.point(self.s+72)),'blip coordinates match current target')
        handle=self.next_handle;self.next_handle+=0x10000;self.blips[handle]=0
        self.events.append(('blip_create',handle));self.ret(handle)
    def sprite(self):check(self.args(2)[1]==53,'flag icon matches Lua');self.ret()
    def colour(self):check(self.args(2)[1]==0,'blip colour matches Lua');self.ret()
    def clear_blip(self):
        handle=self.args(1)[0];check(handle in self.blips,'only live owned blip removed')
        self.events.append(('blip_remove',handle));del self.blips[handle];self.ret()
    def create_checkpoint(self):
        args=self.args(12);check(args[0]==(self.base^0x46494e44) and args[1]==0 and args[4]==bits(3),'checkpoint owns unique ID/type/radius')
        check(args[5:]==[255,0,0,128,1024,bits(.25),0],'native checkpoint colour and pulse ABI')
        self.put(0xc7f158,0,2);self.put(0xc7f15a,1,1);self.put(0xc7f15c,args[0])
        self.m.mem_write(0xc7f168,bytes(self.m.mem_read(args[2],12)));self.events.append('checkpoint_create');self.ret(0xc7f158)
    def move_checkpoint(self):
        identifier,point=self.args(2);check(identifier==self.base^0x46494e44,'update only own checkpoint')
        self.m.mem_write(0xc7f168,bytes(self.m.mem_read(point,12)));self.ret()
    def delete_checkpoint(self):
        check(self.args(2)==[self.base^0x46494e44,0],'delete only own checkpoint')
        self.put(0xc7f158,0x101,2);self.put(0xc7f15a,0,1);self.put(0xc7f15c,0);self.events.append('checkpoint_remove');self.ret()
    def set_cursor(self):self.cursor=struct.unpack('<2f',self.m.mem_read(self.args(1)[0],8));self.ret()
    def button(self):
        label,description,mode=self.args(3);caption=self.text(label)
        self.buttons.append((caption,self.cursor,struct.unpack('<f',self.m.mem_read(self.base+0x1aa8b8,4))[0]))
        self.ret(int(caption==self.click))
    def input(self):
        label,hint,buffer,size,dimensions,flags,callback,data=self.args(8)
        check(self.text(label)=='##FindPlayerId' and size==8 and flags==0x21,'native input uses independent ID, decimal and Enter submission')
        self.ret(int(self.enter))
    def ui(self):self.call('menu_entry',[bits(8)])

for base in [0x6a4c0000,0x50000000]:
    v=Find(base);v.queue();v.tick()
    check(v.get(v.s+24)==1 and v.get(v.s+28)==45,'FIND starts actual selected ID')
    check(v.point(0xba86f8)==(100,200,30) and v.point(0xc7f168)==(100,200,30),'map/radar and checkpoint use stream position')
    v.position((-500,700,45));v.tick()
    check(v.point(0xba86f8)==(-500,700,45),'blip follows moving player')
    check(v.events.count('checkpoint_create')==1,'moving target reuses checkpoint')
    v.put(v.remote+4,0);v.put(v.remote+0x1e9,1)
    for offset,value in [(0x1ed,1000),(0x1f1,2000),(0x1f5,40)]:v.put(v.remote+offset,value)
    v.tick();check(v.point(0xba86f8)==(1000,2000,40) and v.get(v.s+88)==2,'streamed-out server marker coordinates supported')
    v.put(v.remote+0x1e9,0);v.tick()
    check(v.point(0xba86f8)==(1000,2000,40) and v.get(v.s+88)==0,'missing update retains last known position')
    v.queue(command=2);v.tick()
    check(not v.get(v.s+24) and not v.blips and not v.get(0xc7f15a,1),'STOP removes both resources')
    v.queue(command=2);v.tick();check(v.events.count('checkpoint_remove')==1,'STOP is idempotent')
    for invalid,error in [(1004,1),(50,5),(1003,2)]:
        v=Find(base);v.queue(invalid);v.tick();check(v.get(v.s+20)==error and not v.blips,'invalid, self and disconnected ID rejected')
    v=Find(base);v.put(v.remote+4,0);v.queue();v.tick()
    check(v.get(v.s+24)==1 and not v.blips,'connected unstreamed target waits for position')
    v.put(v.remote+4,v.samp_ped);v.tick();check(bool(v.blips),'tracking acquires position when target streams in')
    for mode in ['disconnect','session','identity','name','unload']:
        v=Find(base);v.queue();v.tick()
        if mode=='disconnect':v.put(v.pool+0xfd6+45*4,0)
        elif mode=='session':v.put(0x400013cd,0)
        elif mode=='identity':v.put(v.pool+0x26+45*4,v.info+64)
        elif mode=='name':v.m.mem_write(v.info+0x14,b'Other player\0');v.put(v.info+0x24,12)
        else:v.put(base+0x213a00,1,1)
        v.tick();check(not v.get(v.s+24) and not v.blips and not v.get(0xc7f15a,1),'cleanup on '+mode)
    v=Find(base);v.queue();v.tick();v.blips.clear();v.tick()
    check(len([event for event in v.events if isinstance(event,tuple) and event[0]=='blip_create'])==2,'expired blip recreated without touching replacement')
    v=Find(base)
    for index in range(32):v.put(0xc7f158+index*0x38,1,2);v.put(0xc7f15a+index*0x38,1,1)
    v.queue();v.tick();check('checkpoint_create' not in v.events and bool(v.blips),'full checkpoint pool does not evict foreign resources')
    v=Find(base);v.position((float('nan'),1,2));v.queue();v.tick();check(not v.blips,'nonfinite coordinates rejected')
    for failure in ['blip','checkpoint']:
        v=Find(base);v.hooks[0x583820 if failure=='blip' else 0x722c40]=lambda v=v,failure=failure:v.ret(0xffffffff if failure=='blip' else 0)
        v.queue();v.tick();v.queue(command=2);v.tick()
        check(not v.blips and not v.get(0xc7f15a,1),'partial allocation cleans up the remaining owned resource '+failure)
    v=Find(base);v.click='FIND';v.ui();check(v.events==['misc'] and v.get(v.s)==1,'FIND navigation is appended only to native MISC')
    v.click=None;v.buttons=[];v.ui()
    check([button[0] for button in v.buttons]==['FIND','STOP'],'subpage contains both action buttons')
    check(v.buttons[0][1][1]==v.buttons[1][1][1] and v.buttons[1][1][0]>v.buttons[0][1][0],'FIND and STOP are adjacent in one row')
    check(v.get(base+0x1aa8b8)==bits(600),'button sizing restores native menu width')
    v.m.mem_write(v.s+4,b'45\0');v.enter=True;v.ui();v.tick();check(v.get(v.s+24)==1,'Enter submits ID through actual command queue')
    v.enter=False;v.click='BACK';v.ui();check(v.get(v.s)==0 and v.get(v.s+24)==1,'Back returns to MISC while tracking continues')
    v.put(base+0x213a00,1,1);v.call('tick_entry',[])
    check(v.events[-1]=='previous_tick' and not v.blips,'shutdown cleans markers before previous simulation/cleanup tick')

result={'candidate_sha256':report['sha256'],'passed':len(checks),'gameplay_tested':False}
(WORK/'test-results.json').write_text(json.dumps(result,indent=2))
print(json.dumps(result))
