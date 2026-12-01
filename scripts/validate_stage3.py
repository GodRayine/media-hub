"""Separate implementation evidence from external CI completion."""
from pathlib import Path
import argparse,hashlib,json,xml.etree.ElementTree as ET
from validate_foundation import validate as foundation_validate

ROOT=Path(__file__).resolve().parents[1]
DIGEST=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()

def validate(require_complete=False):
    version=ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version')
    foundation=foundation_validate()
    runtime=json.loads((ROOT/'validation/runtime-tests.json').read_text(encoding='utf-8'))
    ui=json.loads((ROOT/'validation/stage2-tests.json').read_text(encoding='utf-8'))
    assert runtime['passed'] and runtime['version']==version and runtime['count']>=20 and all(runtime['checks'].values())
    assert ui['passed'] and ui['version']==version and ui['count']>=29 and len(ui['layoutCases'])==304
    assert ui['checks']['documents_library_opens_integrated_reader_and_one_toggle']
    assert ui['checks']['runtime_shell_restores_sqlite_settings_and_scoped_state_after_exit']
    publish=json.loads((ROOT/'validation/stage3-publish.json').read_text(encoding='utf-8'))
    assert publish['passed'] and publish['version']==version
    target=(ROOT/publish['directory']).resolve();assert target.parent==(ROOT/'artifacts').resolve()
    assert DIGEST(ROOT/publish['archive'])==publish['sha256']
    assert DIGEST(target/'MediaHub.Desktop.dll')==publish['hostSha256']
    assert DIGEST(target/'publish-manifest.json')==publish['manifestSha256']
    manifest=json.loads((target/'publish-manifest.json').read_text(encoding='utf-8'))
    for name,expected in manifest['files'].items():
        file=(target/name).resolve();assert file.is_relative_to(target) and DIGEST(file)==expected
    clean=json.loads((ROOT/'validation/stage3-clean-windows.json').read_text(encoding='utf-8'))
    assert clean['passed'] and clean['version']==version and clean['sandboxStopped'] and clean['dotnetInstalled'] is False
    assert clean['hostSha256']==publish['hostSha256'] and clean['manifestSha256']==publish['manifestSha256']
    for name,expected in clean['screenshots'].items():assert DIGEST(ROOT/name)==expected
    native=json.loads((ROOT/'validation/stage3-native-review.json').read_text(encoding='utf-8'))
    assert native['passed'] and native['version']==version and all(native['observed'].values())
    assert native['host_assembly_sha256']==DIGEST(ROOT/'src/MediaHub.Desktop/bin/Release/net10.0/MediaHub.Desktop.dll')
    for name,item in native['screenshots'].items():assert DIGEST(ROOT/name)==item['sha256']
    workflow=ROOT/'.github/workflows/foundation.yml';assert workflow.exists() and (ROOT/'scripts/ci.py').exists()
    remote_file=ROOT/'validation/stage3-remote-ci.json'
    remote=json.loads(remote_file.read_text(encoding='utf-8')) if remote_file.exists() else {}
    remote_pass=remote.get('passed') is True and remote.get('version')==version and bool(remote.get('run_url'))
    if remote_pass:
        source=json.loads((ROOT/remote['source_manifest']).read_text(encoding='utf-8'))
        run=json.loads((ROOT/remote['run_evidence']).read_text(encoding='utf-8-sig'))
        assert source['uploaded'] and source['commit']==run['headSha']==remote['head_sha']
        assert run['status']=='completed' and run['conclusion']=='success' and run['url']==remote['run_url']
        # Documentation may advance after this run; every compiled input and CI
        # step must still match the exact snapshot tested by GitHub.
        for name,expected in source['files'].items():
            if name.startswith(('src/','tests/','design-system/','docs/design/direction-d/')) or name in ['global.json','NuGet.Config','MediaHub.slnx','.github/workflows/foundation.yml','scripts/ci.py','scripts/build_foundation.py','scripts/test_foundation.py','scripts/test_runtime.py','scripts/test_stage2.py','scripts/test_architecture_model.py','scripts/validate_design_d.py','scripts/publish_windows.py','scripts/new_extension.py','docs/architecture/schema.sql']:
                assert DIGEST(ROOT/name)==expected,'CI source changed: '+name
        for name,expected in remote['downloaded_files'].items():
            assert DIGEST(ROOT/name)==expected,'CI artifact changed: '+name
        assert remote['tests']=={'foundation':foundation['tests'],'runtime':runtime['count'],'ui':ui['count'],'layout_cases':len(ui['layoutCases'])}
    remaining=[] if remote_pass else ['Complete a successful GitHub Actions run for the current source snapshot and retain its reports/artifact hashes']
    report={'passed':True,'implementation_complete':True,'stage3_complete':remote_pass,'version':version,
        'tests':{'foundation':foundation['tests'],'runtime':runtime['count'],'ui':ui['count'],'layout_cases':len(ui['layoutCases'])},
        'clean_windows':True,'native_review':True,'local_ci_equivalent':True,'remote_ci':remote_pass,'remaining':remaining,
        'scope':'Windows host foundation, SQLite profile/lifecycle/tray and consolidation; real media/network/document backends remain future stages'}
    (ROOT/'validation/stage3-check.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    if require_complete:assert remote_pass,remaining
    return report

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--require-complete',action='store_true');args=parser.parse_args()
    print(json.dumps(validate(args.require_complete),ensure_ascii=False,indent=2))
