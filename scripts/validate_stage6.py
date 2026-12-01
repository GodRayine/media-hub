"""Qualify stage6 from exact source, native/UI/codec/install evidence and optional remote CI."""
from pathlib import Path
import argparse,hashlib,json,sqlite3,subprocess,xml.etree.ElementTree as ET,zipfile
ROOT=Path(__file__).resolve().parents[1]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads((ROOT/path).read_text(encoding='utf-8-sig'))
def validate(require_complete=False):
    version=ET.parse(ROOT/'src/Directory.Build.props').findtext('.//Version');assert version=='2026.4.9.23'
    counts={}
    for name,count in [('foundation-tests',31),('runtime-tests',82),('stage2-tests',57)]:
        value=read('validation/'+name+'.json');assert value['passed'] and value['count']==count and all(value['checks'].values());counts[name]=count
        if name!='foundation-tests':assert value['version']==version
    ui=read('validation/stage2-tests.json');assert len(ui['layoutCases'])==352
    for name in ['player_fullscreen_escape_restores_same_controller_and_hotkeys_ignore_text_input','player_controls_fit_both_themes_compact_and_large_text']:assert ui['checks'][name]
    runtime=read('validation/runtime-tests.json')
    for name in ['next_episode_orders_seasons_skips_missing_duplicates_and_other_series_groups','watched_progress_is_visible_in_catalog_and_invalidated_by_content_change','external_subtitles_are_validated_copied_to_profile_and_do_not_mutate_source']:assert runtime['checks'][name]
    publish=read('validation/stage3-publish.json');assert publish['passed'] and publish['version']==version
    payload=(ROOT/publish['directory']).resolve();assert payload.parent==(ROOT/'artifacts').resolve()
    assert sha(ROOT/publish['archive'])==publish['sha256'] and sha(payload/'MediaHub.Desktop.dll')==publish['hostSha256'] and sha(payload/'publish-manifest.json')==publish['manifestSha256']
    manifest=read(str(payload/'publish-manifest.json'))
    with zipfile.ZipFile(ROOT/publish['archive']) as archive:
        for name,h in manifest['files'].items():
            path=(payload/name).resolve();assert path.is_relative_to(payload) and sha(path)==h and hashlib.sha256(archive.read(name)).hexdigest()==h,name
        assert not any('webview' in n.lower() or 'headless' in n.lower() or '.tests.' in n.lower() or n.replace('\\','/').startswith('Media/') for n in archive.namelist())
    installer=read('validation/stage6-installer-'+version+'.json');assert installer['passed'] and installer['payloadManifestSha256']==publish['manifestSha256'] and sha(ROOT/installer['setup'])==installer['sha256']
    native=read('validation/stage6-complete/native-review.json');assert native['passed'] and native['hostSha256']==publish['hostSha256'] and all(native['observed'].values())
    assert read(native['report'])['exitCode']==0
    for name,h in native['screenshots'].items():assert sha(ROOT/name)==h
    codec=read('validation/stage6-complete/codecs-final.json');assert codec['passed'] and codec['payloadHostSha256']==publish['hostSha256'] and len(codec['files'])==3
    for case in codec['files']:
        assert case['passed'] and all(case['nativeControlReadback'].values()) and sha(Path(case['file']))==case['sha256']
    install=read('validation/stage6-complete/installer-local.json');assert install['passed'] and install['hostSha256']==publish['hostSha256'] and install['manifestSha256']==publish['manifestSha256']
    assert all(install[k] for k in ['runningAppBlocked','preservedMedia','preservedProfile','preservedBookmarks','uninstallPreservedData'])
    for path,h in install['preservedFiles'].items():assert sha(Path(path))==h
    sandbox=read('validation/stage6-complete/sandbox-qualified.json');assert sandbox['passed'] and sandbox['hostSha256']==publish['hostSha256'] and sandbox['manifestSha256']==publish['manifestSha256'] and sandbox['dotnetInstalled'] is False
    source=read('validation/stage6-source.json');assert source['version']==version
    for name,h in source['files'].items():assert sha(ROOT/name)==h,'Changed source: '+name
    remote=read('validation/stage6-remote-ci.json') if (ROOT/'validation/stage6-remote-ci.json').exists() else {}
    complete=remote.get('passed') is True and remote.get('version')==version
    if complete:
        run=read(remote['runEvidence']);assert run['status']=='completed' and run['conclusion']=='success' and run['headSha']==remote['sourceCommit']
        for name,h in source['files'].items():assert hashlib.sha256(subprocess.check_output(['git','show',remote['sourceCommit']+':'+name],cwd=ROOT)).hexdigest()==h,name+' remote source'
        for name,h in remote['downloadedFiles'].items():assert sha(ROOT/name)==h,name+' remote artifact'
        for name,count in counts.items():value=read(remote['reports'][name]);assert value['passed'] and value['count']==count and all(value['checks'].values())
        assert remote['installerVerified'] and len(read(remote['reports']['stage2-tests'])['layoutCases'])==352
    result={'passed':True,'implementationComplete':True,'stage6Complete':complete,'version':version,'uiApi':'1.11','serviceApi':'1.8','schema':3,'checks':sum(counts.values()),'tests':counts,'layouts':352,'publish':publish,'installer':installer,'native':native,'codecProbe':'validation/stage6-complete/codecs-final.json','perUserInstaller':'validation/stage6-complete/installer-local.json','cleanSandbox':sandbox,'sourceFiles':len(source['files']),'remoteCI':{k:v for k,v in remote.items() if k!='downloadedFiles'} if complete else None,'remaining':[] if complete else ['Successful CI for exact source, downloaded reports/setup/ZIP digest qualification'],'limits':'Windows x64 alpha, unsigned installer. Clean Sandbox SYSTEM service-session smoke and separate interactive host QA; clean interactive Sandbox login unavailable (0x80070520). No minimum-spec/audio-quality/all-codec certification or Linux/Android claim.'}
    (ROOT/'validation/stage6-completion.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    if require_complete:assert complete,result['remaining']
    return {k:v for k,v in result.items() if k not in ['native','remoteCI','cleanSandbox']}
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--require-complete',action='store_true');a=p.parse_args();print(json.dumps(validate(a.require_complete),ensure_ascii=False,indent=2))
