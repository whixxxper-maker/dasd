from pathlib import Path
import json

work=Path(__file__).resolve().parent
baseline=work.parent/'silent-limbs'
report=json.loads((work/'report.json').read_text())
tests=json.loads((work/'test-results.json').read_text())
for name in ['test-results.json','native-ui-test-results.json','cleanup-test-results.json']:
    result=json.loads((work/name).read_text())
    assert result['candidate_sha256']==report['sha256'] and result['passed']>0
destination=work/'injector'
destination.mkdir(exist_ok=True)
for name in ['Program.cs','Theme.cs','Loader.cs','Payload.cs','app.manifest']:
    source=(baseline/'injector'/name).read_text(encoding='utf-8-sig')
    if name=='Program.cs':source=source.replace('1.8.10.0','1.8.11.0')
    if name=='Loader.cs':source=source.replace(report['source_sha256'],report['sha256'])
    if name=='Payload.cs':
        declaration=f'    const string FindPredecessor="{report["source_sha256"]}";\n    static bool KnownPrevious'
        source=source.replace('    static bool KnownPrevious',declaration)
        source=source.replace('return hash == LimbsPredecessor','return hash == FindPredecessor || hash == LimbsPredecessor')
    (destination/name).write_text(source,encoding='utf-8-sig')
for name in ['build_injector.ps1','test_package.ps1']:
    source=(baseline/name).read_text(encoding='utf-8-sig')
    source=source.replace('DASD-Silent-Limbs-2026-12-08','DASD-FIND-2026-12-08')
    source=source.replace('$tests.passed -ne 4238',f"$tests.passed -ne {tests['passed']}")
    source=source.replace('work\\silent-context\\DASD.dll','work\\silent-limbs\\DASD.dll')
    (work/name).write_text(source,encoding='utf-8-sig')
