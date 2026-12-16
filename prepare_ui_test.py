from pathlib import Path
work=Path(__file__).resolve().parent
source=(work.parent/'firespeed-driveby/cleanup_fixture.py').read_text()
source=source.replace('work/firespeed-driveby/DASD.dll','work/find-menu/DASD.dll')
source=source.replace("W/\\'build.py\\'","W.parent/\\'fast-switch-fix/build.py\\'")
(work/'cleanup_fixture.py').write_text(source)
