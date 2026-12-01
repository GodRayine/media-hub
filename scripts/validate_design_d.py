"""Validate D's shipped files and recorded browser evidence, without simulating a UI audit."""
from pathlib import Path
from datetime import datetime, timezone
from PIL import Image
import hashlib, json, re, subprocess

ROOT=Path(__file__).resolve().parents[1]
PUBLIC=ROOT/'docs/design/direction-d'

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def luminance(color):
    values=[int(color[i:i+2],16)/255 for i in (1,3,5)]
    return sum((v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4)*w for v,w in zip(values,(.2126,.7152,.0722)))
def contrast(a,b):
    lo,hi=sorted((luminance(a),luminance(b)));return (hi+.05)/(lo+.05)

def validate():
    checks={};css=(PUBLIC/'styles.css').read_text(encoding='utf-8')
    blocks=re.findall(r':root(?:\[data-theme=light\])?\{([^}]+)\}',css)[:2]
    ratios={};tokens={}
    for name,block in zip(('dark','light'),blocks):
        t=dict(re.findall(r'--([\w-]+):(#[\da-fA-F]{6})(?:;|$)',block));tokens[name]=t
        r={
            'normal_text_min':min(contrast(t[role],t[surface]) for role in ('ink','muted','accent','danger','warning') for surface in ('bg','sidebar','surface','raised','hover','selected')),
            'footnote_on_canvas':contrast(t['faint'],t['bg']),
            'control_boundary_min':min(contrast(t['control'],t[s]) for s in ('bg','sidebar','surface','raised')),
            'primary_button':contrast(t['primary-ink'],t['primary']),
            'primary_hover':contrast(t['accent-ink'],t['accent'])
        }
        assert r['normal_text_min']>=4.5 and r['footnote_on_canvas']>=4.5 and r['control_boundary_min']>=3 and r['primary_button']>=4.5 and r['primary_hover']>=4.5,(name,r)
        ratios[name]={k:round(v,2) for k,v in r.items()}
    checks['semantic_contrast_light_and_dark']=True
    for path in PUBLIC.glob('*.js'):
        result=subprocess.run(['node','--check',str(path)],capture_output=True,text=True)
        assert result.returncode==0,result.stderr
    checks['four_javascript_files_parse']=True
    for path in PUBLIC.glob('*.html'):
        html=path.read_text(encoding='utf-8')
        for ref in re.findall(r'(?:src|href)="([^"]+)"',html):
            if ref.startswith(('#','https://','http://')):continue
            assert (path.parent/ref).is_file(),(path,ref)
    checks['html_local_resources_and_credits_exist']=True
    assets=json.loads((ROOT/'validation/design-d-assets.json').read_text(encoding='utf-8'))
    for asset in assets:
        path=ROOT/asset['asset']
        if path.is_file():assert sha(path)==asset['sha256'],path
        else:
            assert path.is_dir()
            for name in asset['icons']:assert (path/(name+'.svg')).is_file(),name
    checks['attributed_local_assets_match_recorded_hashes']=True
    source_hashes={str(p.relative_to(ROOT)).replace('\\','/'):sha(p) for p in PUBLIC.iterdir() if p.suffix in ('.html','.css','.js')}
    review=json.loads((ROOT/'validation/design-d-review.json').read_text(encoding='utf-8'))
    assert review['passed'] and all(review['observed'].values())
    assert review['source_hashes']==source_hashes,'Browser review applies to different sources'
    screenshots={}
    for name,expected in review['screenshots'].items():
        path=ROOT/name;assert sha(path)==expected,name
        with Image.open(path) as im:
            assert im.format=='JPEG'
            screenshots[name]={'width':im.width,'height':im.height,'sha256':expected}
    checks['recorded_browser_smoke_and_screenshot_hashes']=True
    assert 'connect-src \'none\'' in (PUBLIC/'index.html').read_text(encoding='utf-8')
    assert not re.search(r'\b(?:fetch|XMLHttpRequest|WebSocket)\s*\(',''.join(p.read_text(encoding='utf-8') for p in PUBLIC.glob('*.js')))
    checks['prototype_uses_local_fixtures_no_backend']=True
    return {'recorded_at':datetime.now(timezone.utc).isoformat(),'passed':True,'version':'2026.4.9.5','checks':checks,'contrast':ratios,'screenshots':screenshots,'tokens':tokens,'scope':'HTML design D assets, contrast and recorded Edge smoke. No native Avalonia/Android/full accessibility claim.','user_acceptance_pending':not json.loads((ROOT/'validation/design-d-acceptance.json').read_text(encoding='utf-8'))['visual_direction_accepted'],'stage2_complete':False}

if __name__=='__main__':
    report=validate()
    (ROOT/'validation/design-d-check.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({'passed':report['passed'],'checks':len(report['checks']),'contrast':report['contrast'],'screenshots':len(report['screenshots'])}))
