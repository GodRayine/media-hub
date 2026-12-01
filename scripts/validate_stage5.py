"""Validate local stage 5 evidence and, optionally, the exact remote source run."""
from pathlib import Path
import argparse, hashlib, json, subprocess, xml.etree.ElementTree as ET, zipfile

ROOT = Path(__file__).resolve().parents[1]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(name):
    return json.loads((ROOT / name).read_text(encoding='utf-8-sig'))


def validate(require_complete=False):
    version = ET.parse(ROOT / 'src/Directory.Build.props').findtext('.//Version')
    counts = {}
    for name, minimum in [('foundation-tests', 31), ('runtime-tests', 76), ('stage2-tests', 53)]:
        report = read('validation/' + name + '.json')
        assert report['passed'] and report['count'] >= minimum and all(report['checks'].values()), name
        if name != 'foundation-tests':
            assert report['version'] == version
        counts[name] = report['count']
    runtime = read('validation/runtime-tests.json')
    for key in ['schema2_upgrade_preserves_settings_queue_and_creates_library_backup',
                'catalog_uuid_manual_metadata_and_cover_survive_reopen_and_external_rename',
                'catalog_detects_duplicates_missing_and_hash_checked_relink_without_data_loss',
                'organization_preview_conflicts_move_companions_and_restore_never_overwrite',
                'real_process_crash_recovery_import-copy', 'real_process_crash_recovery_import-published',
                'real_process_crash_recovery_move-published']:
        assert runtime['checks'][key], key
    ui = read('validation/stage2-tests.json')
    assert len(ui['layoutCases']) >= 336
    for key in ['series_catalog_lists_seasons_episodes_and_decodes_real_local_cover',
                'metadata_edit_is_validated_versioned_and_persisted_without_changing_filename',
                'organization_ui_moves_companions_after_preview_and_offers_recovery',
                'manual_cover_picker_rejects_bad_image_and_accepts_real_png_inside_overlay',
                'missing_file_ui_retains_metadata_and_relinks_only_matching_content']:
        assert ui['checks'][key], key
    publish = read('validation/stage3-publish.json')
    assert publish['passed'] and publish['version'] == version
    target = (ROOT / publish['directory']).resolve()
    assert target.parent == (ROOT / 'artifacts').resolve()
    assert digest(ROOT / publish['archive']) == publish['sha256']
    assert digest(target / 'MediaHub.Desktop.dll') == publish['hostSha256']
    assert digest(target / 'publish-manifest.json') == publish['manifestSha256']
    manifest = read(str(target / 'publish-manifest.json'))
    for name, expected in manifest['files'].items():
        file = (target / name).resolve()
        assert file.is_relative_to(target) and digest(file) == expected, name
    with zipfile.ZipFile(ROOT / publish['archive']) as archive:
        names = archive.namelist()
        assert not any('webview' in n.lower() or 'headless' in n.lower() or '.tests.' in n.lower()
                       or n.replace('\\', '/').startswith('Media/') for n in names)
    native = read('validation/stage5/native-review.json')
    assert native['passed'] and native['version'] == version
    assert native['hostSha256'] == publish['hostSha256'] and all(native['observed'].values())
    assert read(native['report'])['exitCode'] == 0
    for name, expected in native['screenshots'].items():
        assert digest(ROOT / name) == expected
    source = read('validation/stage5-source.json')
    assert source['version'] == version
    for name, expected in source['files'].items():
        assert digest(ROOT / name) == expected, 'Changed since qualification: ' + name
    remote_path = ROOT / 'validation/stage5-remote-ci.json'
    remote = read(str(remote_path)) if remote_path.exists() else {}
    complete = remote.get('passed') is True and remote.get('version') == version
    if complete:
        run = read(remote['runEvidence'])
        assert run['status'] == 'completed' and run['conclusion'] == 'success'
        assert run['headSha'] == remote['sourceCommit'] and run['url'] == remote['url']
        for name, expected in source['files'].items():
            content = subprocess.check_output(['git', 'show', remote['sourceCommit'] + ':' + name], cwd=ROOT)
            assert hashlib.sha256(content).hexdigest() == expected, 'Remote source mismatch: ' + name
        for name, expected in remote['downloadedFiles'].items():
            assert digest(ROOT / name) == expected, 'Remote artifact mismatch: ' + name
        for name in counts:
            report = read(remote['reports'][name])
            assert report['passed'] and report['count'] == counts[name] and all(report['checks'].values())
        assert len(read(remote['reports']['stage2-tests'])['layoutCases']) == len(ui['layoutCases'])
    result = {'passed': True, 'implementationComplete': True, 'stage5Complete': complete,
              'version': version, 'uiApi': '1.10', 'serviceApi': '1.7', 'schema': 3,
              'tests': counts, 'checks': sum(counts.values()), 'layouts': len(ui['layoutCases']),
              'crashProcesses': 3, 'nativeWindowsReview': native, 'publish': publish,
              'remoteCI': remote if complete else None,
              'remaining': [] if complete else ['Successful GitHub Actions run for this exact source'],
              'limits': 'Local filename metadata/covers; originals retained as backups using extra disk space. '
                        'No playback/installer, clean-OS qualification of alpha21, Linux or Android claim.'}
    (ROOT / 'validation/stage5-completion.json').write_text(
        json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    if require_complete:
        assert complete, result['remaining']
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--require-complete', action='store_true')
    print(json.dumps(validate(parser.parse_args().require_complete), ensure_ascii=False, indent=2))
