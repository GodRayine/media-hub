"""Artifact gate; refuses to call an interrupted native review stage2 completion."""
from pathlib import Path
import argparse,hashlib,json,re
from PIL import Image
from test_architecture_model import validate as model_validate
from validate_design_d import validate as design_validate
from validate_foundation import validate as foundation_validate

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'src/MediaHub.Desktop/bin/Release/net10.0'
DIGEST=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()

def validate(require_complete=False):
    checks={}
    report={'passed':False,'stage2_complete':False}
    try:
        model=model_validate();checks['reference_sql_invariants']=model['passed']
        design=design_validate();checks['accepted_d_reference_and_contrast']=design['passed']
        foundation=foundation_validate();checks['current_foundation_artifacts']=foundation['passed']
        ui=json.loads((ROOT/'validation/stage2-tests.json').read_text(encoding='utf-8'))
        assert ui['passed'] and ui['count']>=29 and all(ui['checks'].values()) and len(ui['layoutCases'])==304
        assert ui['checks']['one_video_toggle_persists_and_controls_every_video_feature']
        report['version']=ui['version']
        assert {v['width'] for v in ui['layoutCases']}=={320,375,768,812,1024,1440}
        assert {v['textScale'] for v in ui['layoutCases']}=={1,2} and {v['dark'] for v in ui['layoutCases']}=={True,False}
        checks['compiled_policies_layout_and_input']=True
        screenshots={}
        for p in (ROOT/'validation/stage2').glob('*.png'):
            with Image.open(p) as im:assert im.convert('RGBA').getchannel('A').getextrema()==(255,255)
            screenshots[str(p.relative_to(ROOT))]=DIGEST(p)
        assert len(screenshots)==57
        checks['opaque_design_exports']=True
        docs=['SYSTEM','DATA-MODEL','CONTRACTS','PORTS','PORTABLE-UI','SECURITY','SYNC','DECISIONS','DELIVERY','COVERAGE','STAGE2-COMPLETION']
        for name in docs:assert (ROOT/f'docs/architecture/{name}.md').stat().st_size>500
        missing=[]
        paths=list((ROOT/'docs/architecture').glob('*.md'))+list((ROOT/'docs/extensions').glob('*.md'))+[ROOT/'docs/design/UX.md',ROOT/'docs/design/STAGE2-REVIEW.md',ROOT/'design-system/media-hub/MASTER.md']
        for p in paths:
            for target in re.findall(r'\]\(([^)]+)\)',p.read_text(encoding='utf-8')):
                if '://' in target or target.startswith('#'):continue
                if not (p.parent/target.split('#')[0]).exists():missing.append(f'{p.relative_to(ROOT)}: {target}')
        # The report being generated is itself a documented target.
        missing=[m for m in missing if 'stage2-completion.json' not in m]
        assert not missing,missing
        checks['architecture_design_and_sdk_links']=True
        native=json.loads((ROOT/'validation/stage2-native-review.json').read_text(encoding='utf-8'))
        assert native['version']==ui['version']
        assert DIGEST(OUT/'MediaHub.Desktop.dll')==native['host_assembly_sha256']
        complete=native.get('complete') is True and native.get('passed') is True and not native.get('interrupted',False)
        if complete:
            assert all(native['observed'].values()) and native.get('screenshots')
            for name,item in native['screenshots'].items():assert DIGEST(ROOT/name)==item['sha256']
        report.update(passed=all(checks.values()),stage2_complete=complete,checks=checks,
            native_review_complete=complete,remaining=[] if complete else ['Final current Windows interaction smoke interrupted by physical Escape; resume in a new user turn'],
            tests={'foundation':foundation['tests'],'model':model['count'],'contracts_and_ui':ui['count'],'layout_cases':len(ui['layoutCases'])},
            host_assembly_sha256=DIGEST(OUT/'MediaHub.Desktop.dll'),screenshots=screenshots,
            scope='Architecture/design artifacts and compiled prototype verification; not product backend, Android runtime, release or security certification')
    except Exception as e:report.update(error=str(e),checks=checks)
    (ROOT/'validation/stage2-completion.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    assert report['passed'],report.get('error',report)
    if require_complete:assert report['stage2_complete'],report['remaining']
    return report

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--require-complete',action='store_true');args=parser.parse_args()
    result=validate(args.require_complete);print(json.dumps({k:v for k,v in result.items() if k!='screenshots'},ensure_ascii=False,indent=2))
