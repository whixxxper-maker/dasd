from pathlib import Path
import json
import cleanup_fixture as cleanup
WORK=Path(__file__).resolve().parent
report=json.loads((WORK/'report.json').read_text())
checks=[]
for base in [0x6a4c0000,0x41000000]:
    vm=cleanup.Fixture(base);vm.enable();vm.process()
    state=base+report['state_rva'];vm.put(state+24,1);vm.put(state+92,1);vm.put(state+96,0x10000);vm.put(state+100,1)
    vm.put(0xc7f158,0,2);vm.put(0xc7f15a,1,1);vm.put(0xc7f15c,base^0x46494e44)
    events=[]
    vm.hooks[0x582870]=lambda:vm.ret(0)
    def remove_blip():events.append('blip');vm.ret()
    def remove_checkpoint():events.append('checkpoint');vm.put(0xc7f15a,0,1);vm.ret()
    vm.hooks[0x587ce0]=remove_blip;vm.hooks[0x722fc0]=remove_checkpoint
    vm.unload();assert events==[]
    checks.append('UNLOAD window-message path defers game marker cleanup to simulation')
    assert vm.process()==73 and vm.normal()
    assert events==['blip','checkpoint'] and vm.get(state+24)==0
    assert vm.get(base+0x213a00,1)==2 and vm.inactive()
    checks.append('final real simulation chain removes FIND markers, restores Actor and disables stopped hook')
result={'candidate_sha256':report['sha256'],'passed':len(checks),'checks':checks,'gameplay_tested':False}
(WORK/'cleanup-test-results.json').write_text(json.dumps(result,indent=2))
print(json.dumps(result))
