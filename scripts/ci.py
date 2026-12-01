"""The same bounded build/test/package sequence locally and in GitHub Actions."""
from pathlib import Path
import json,shutil,subprocess,sys
ROOT=Path(__file__).resolve().parents[1]
if __name__=='__main__':
    for script in ['build_foundation.py','test_foundation.py','test_runtime.py','test_stage2.py','test_architecture_model.py','validate_design_d.py','publish_windows.py']:
        subprocess.run([sys.executable,str(ROOT/'scripts'/script)],cwd=ROOT,check=True)
    reports=ROOT/'validation/ci';reports.mkdir(parents=True,exist_ok=True)
    for name in ['foundation-tests','runtime-tests','stage2-tests','stage3-publish','stage2-model','design-d-check']:
        source=ROOT/'validation'/(name+'.json')
        if source.exists():shutil.copy2(source,reports/source.name)
    print(json.dumps({'passed':True,'scope':'CI-equivalent local build/tests/package; native Windows review and clean OS VM are separate gates'}))
