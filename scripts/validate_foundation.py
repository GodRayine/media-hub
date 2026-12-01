"""Check the native foundation package and recorded evidence without inventing UI observations."""
from pathlib import Path
import hashlib,json,re
from PIL import Image

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'src/MediaHub.Desktop/bin/Release/net10.0'

def validate():
    checks={}
    log=(ROOT/'validation/foundation-build.log').read_text(encoding='utf-8-sig')
    assert 'Предупреждений: 0' in log and 'Ошибок: 0' in log
    checks['release_build_zero_warnings_errors']=True
    tests=json.loads((ROOT/'validation/foundation-tests.json').read_text(encoding='utf-8-sig'))
    assert tests['passed'] and len(tests['checks'])>=31 and all(tests['checks'].values())
    assert tests['checks']['documents_and_reader_are_one_package_and_toggle']
    assert tests['checks']['video_loads_alone_without_retired_packages'] and tests['checks']['all_video_features_have_one_owner_and_namespace']
    checks['registry_and_real_dll_tests_pass']=True
    digest=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
    catalog=json.loads((OUT/'extensions/catalog.json').read_text(encoding='utf-8'))
    assert {e['directory'] for e in catalog}=={'media.video','media.documents','media.devices'}
    assert not any(p.is_dir() and p.name.startswith('media.video.') for p in (OUT/'extensions').iterdir())
    for entry in catalog:
        package=OUT/'extensions'/entry['directory'];manifest=json.loads((package/'manifest.json').read_text(encoding='utf-8'))
        assert digest(package/'manifest.json')==entry['manifestSha256']
        assert digest(package/manifest['assembly'])==entry['assemblySha256']
    checks['explicit_catalog_and_assembly_hashes_match']=True
    runtime=json.loads((ROOT/'validation/stage2/native/runtime.json').read_text(encoding='utf-8'))
    assert len(runtime['extensions'])==3 and all(e['Active'] for e in runtime['extensions']) and not runtime['failures']
    assert [s['Title'] for s in runtime['sections']]==['Видео','Документы','Устройства']
    assert any(n['Title']=='Сайты' and n['SectionId']=='media.video:section' for n in runtime['navigation'])
    assert not any(name.startswith('MediaHub.Extensions.') for name in runtime['hostReferences'])
    checks['runtime_sections_and_host_dependency_boundary']=True
    review=json.loads((ROOT/'validation/foundation-native-review.json').read_text(encoding='utf-8'))
    assert review['passed'] and all(review['observed'].values())
    # .6 native evidence is historical. It must NOT be bound to the new .7 DLL.
    for name,item in review['screenshots'].items():
        path=ROOT/name;assert digest(path)==item['sha256']
        with Image.open(path) as im:assert im.convert('RGBA').getchannel('A').getextrema()==(255,255)
    checks['historical_native_smoke_and_opaque_exports_preserved']=True
    current=json.loads((ROOT/'validation/stage2-native-review.json').read_text(encoding='utf-8'))
    assert digest(OUT/'MediaHub.Desktop.dll')==current['host_assembly_sha256']
    assert digest(OUT/'extensions/catalog.json')==current['catalog_sha256']
    assert {e['directory']:e['assemblySha256'] for e in catalog}==current['module_assemblies_sha256']
    checks['current_review_identity_bound_without_claiming_completion']=True
    missing=[]
    for path in (ROOT/'docs/extensions').glob('*.md'):
        for link in re.findall(r'\]\(([^)]+)\)',path.read_text(encoding='utf-8')):
            if '://' in link or link.startswith('#'):continue
            if not (path.parent/link.split('#')[0]).exists():missing.append(str(path)+': '+link)
    assert not missing,missing
    checks['extension_guide_local_links_exist']=True
    return {'version':current['version'],'passed':True,'checks':checks,'tests':tests['count'],'modules':len(catalog),
            'current_native_review_complete':current['complete'],
            'scope':'Current package/registry artifacts and preserved historical .6 smoke. Current native review completion is reported separately; stage2 closure requires validate_stage2.py --require-complete'}

if __name__=='__main__':
    result=validate();(ROOT/'validation/foundation-check.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');print(json.dumps(result,ensure_ascii=False))
