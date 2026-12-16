from pathlib import Path
import json
import cleanup_fixture as cleanup

WORK=Path(__file__).resolve().parent
namespace=dict(cleanup.space['ns'])
namespace.update(ActorVM=cleanup.Fixture,Path=Path,candidate=str(WORK/'DASD.dll'))
source=(WORK.parent/'test_native_actor_ui.py').read_text()
source=source[source.index('class NativeUI('):source.index("if __name__=='__main__':")]
source=source.replace("(W.parent/'outputs/Arcane-v3-HitBoxes-r15/dasd.asi').read_bytes()","Path(candidate).read_bytes()").replace('  self.m.mem_write(b+0x1b7000,code)','')
exec(compile(source,'native-find-ui','exec'),namespace)
NativeUI=namespace['NativeUI'];bits=namespace['bits']
report=json.loads((WORK/'report.json').read_text());checks=[]
for base in [0x6a4c0000,0x41000000]:
    vm=NativeUI(base)
    vm.hooks[base+report['symbols']['original_misc']]=lambda:vm.ret()
    vm.hooks[base+0x53596]=lambda:vm.ret()
    vm.hooks[base+0x677ca]=lambda:vm.ret()
    vm.hooks[base+0x1ca05]=lambda:vm.ret()
    vm.hooks[base+0x1ca6d]=lambda:vm.ret()
    vm.hooks[base+0x46d22]=lambda:vm.ret()
    namespace['symbols']['find_menu_entry']=report['symbols']['menu_entry']-0x1b7000
    vm.press_label='FIND';vm.mouse=(100,475)
    vm.run('find_menu_entry',[bits(0)])
    assert vm.get(base+report['state_rva'])==1
    assert vm.get(vm.context+0x1a4c)==0
    checks.append('native FIND navigation opens the subpage and releases capture')
    for caption,command in [('FIND',1),('STOP',2)]:
        vm.m.mem_write(base+report['state_rva']+4,b'45\0')
        vm.press_label=caption;vm.mouse=(100 if command==1 else 400,155)
        vm.run('find_menu_entry',[bits(0)])
        assert vm.get(base+report['state_rva']+12)==command
        assert vm.get(vm.context+0x1a4c)==0
        assert vm.get(base+0x1aa8b8)==bits(600)
        checks.append('native '+caption+' button queues only its action, preserves width and releases capture')
result={'candidate_sha256':report['sha256'],'passed':len(checks),'checks':checks,'gameplay_tested':False}
(WORK/'native-ui-test-results.json').write_text(json.dumps(result,indent=2))
print(json.dumps(result))
