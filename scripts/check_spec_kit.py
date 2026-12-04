"""Qualify local Spec Kit wiring without running an AI agent or application."""

from __future__ import annotations

from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
LAUNCHER = ROOT / 'scripts/specify.py'
CHECKS: list[dict] = []


def require(condition: bool, message: str) -> None:
    if not condition:
        raise RuntimeError(message)


def command(args: list[str], *, expected: int = 0, env: dict | None = None) -> str:
    result = subprocess.run(
        args, cwd=ROOT, env=env, capture_output=True, text=True,
        encoding='utf-8', errors='strict', timeout=90,
    )
    require(result.returncode == expected,
            f'{args}: exit {result.returncode}, expected {expected}\n{result.stderr}')
    return result.stdout


def cli(*args: str, expected: int = 0, env: dict | None = None) -> str:
    return command([sys.executable, str(LAUNCHER), *args], expected=expected, env=env)


def check(name: str, action) -> None:
    try:
        details = action()
        CHECKS.append({'name': name, 'passed': True, 'details': details})
        print(f'PASS: {name}')
    except Exception as exc:
        CHECKS.append({'name': name, 'passed': False, 'error': str(exc)})
        print(f'FAIL: {name}: {exc}', file=sys.stderr)


def environment() -> dict:
    info = json.loads(cli('version', '--json'))
    require(info['cli_version'] == '1.4.6', 'Unexpected CLI version')
    python = ROOT / 'dev-tools/spec-kit/venv' / ('Scripts/python.exe' if os.name == 'nt' else 'bin/python')
    command([str(python), '-m', 'pip', 'check'])
    installed = json.loads(command([str(python), '-c',
        'import importlib.metadata as m,json; print(json.dumps({d.metadata["Name"].lower().replace("_","-"):d.version for d in m.distributions()}))']))
    lock = (ROOT / 'tools/spec-kit/requirements-win-py312.lock').read_text(encoding='utf-8')
    packages = re.findall(r'^([^#\s=]+)==([^\s]+) --hash=sha256:([a-f0-9]{64})$', lock, re.M)
    require(len(packages) == 44, 'Missing locked developer dependencies')
    for name, version, _ in packages:
        require(installed.get(name.lower().replace('_', '-')) == version, f'Lock mismatch: {name}')
    return {'version': info['cli_version'], 'python': info['runtime']['python'], 'locked_packages': len(packages)}


def configuration() -> dict:
    config = json.loads((ROOT / '.specify/integration.json').read_text(encoding='utf-8'))
    require(config['default_integration'] == 'codex', 'Codex is not the default integration')
    require(config['integration_settings']['codex']['parsed_options']['events'] == 'false', 'Events policy changed')
    registry = json.loads((ROOT / '.specify/presets/.registry').read_text(encoding='utf-8'))
    preset = registry['presets']['media-hub']
    require(preset['version'] == '2026.4' and preset['enabled'] and preset['priority'] == 5, 'Preset configuration changed')
    source = ROOT / 'tools/spec-kit/media-hub'
    for path in source.rglob('*'):
        if path.is_file():
            installed = ROOT / '.specify/presets/media-hub' / path.relative_to(source)
            require(installed.is_file() and installed.read_bytes() == path.read_bytes(), f'Stale preset copy: {path.name}')
    return {'integration': 'codex', 'events': False, 'preset': 'media-hub', 'version': preset['version']}


def skills() -> dict:
    names = ['analyze', 'checklist', 'clarify', 'constitution', 'converge', 'implement', 'plan', 'specify', 'tasks']
    for name in names:
        text = (ROOT / f'.agents/skills/speckit-{name}/SKILL.md').read_text(encoding='utf-8')
        require('## Media Hub: обязательный контекст перед командой' in text, f'Missing project context: {name}')
        require('python -m scripts.specify' in text and 'CHECKLIST.md' in text, f'Missing local launcher/checklist: {name}')
        require('не применяй нижележащий алгоритм MAJOR/MINOR/PATCH' in text, f'Missing calendar version rule: {name}')
        require('.specify/scripts/specify.py' not in text and '.specify/scripts/ci.py' not in text, f'Rewritten project launcher: {name}')
        require(not re.search(r'__SPECKIT_COMMAND_[A-Z_]+__|\{SCRIPT\}', text), f'Unresolved core placeholders: {name}')
        require(text.startswith('---\n') and 'source: preset:media-hub' in text, f'Missing skill metadata: {name}')
    return {'skills': names, 'unresolved_command_placeholders': 0}


def templates() -> dict:
    names = ['spec', 'plan', 'tasks', 'constitution']
    for name in names:
        key = name + '-template'
        inventory = json.loads(cli('artifact', 'info', 'template:' + key, '--json'))
        require(any(layer.get('presetId') == 'media-hub' and layer['strategy'] == 'prepend'
                    for layer in inventory['stack']), f'Missing composition layer: {key}')
        result = json.loads(cli('--script', 'resolve_template.py', key, '--json'))
        content = result['TEMPLATE_CONTENT']
        context = (ROOT / f'tools/spec-kit/media-hub/templates/{name}-context.md').read_text(encoding='utf-8')
        core = (ROOT / f'.specify/templates/{key}.md').read_text(encoding='utf-8')
        require(context.strip() in content and core.strip() in content, f'Lost context or upstream template: {key}')
    return {'templates': names, 'upstream_content_preserved': True}


def helpers() -> dict:
    parent = (ROOT / 'dev-tools/spec-kit').resolve()
    pointer = ROOT / '.specify/feature.json'
    pointer_before = pointer.read_bytes() if pointer.exists() else None
    with tempfile.TemporaryDirectory(prefix='qualification-', dir=parent) as temporary:
        feature = Path(temporary).resolve()
        require(feature.is_relative_to(parent), 'Scratch directory escaped tool directory')
        env = os.environ.copy()
        env.update(SPECIFY_INIT_DIR=str(ROOT), SPECIFY_FEATURE_DIRECTORY=str(feature), SPECIFY_FEATURE_NO_PERSIST='1')
        (feature / 'spec.md').write_text('# Local tooling qualification\n', encoding='utf-8')
        plan = json.loads(cli('--script', 'setup_plan.py', '--json', env=env))
        require(Path(plan['IMPL_PLAN']).resolve() == feature / 'plan.md', 'Plan escaped scratch feature')
        require('Media Hub' in (feature / 'plan.md').read_text(encoding='utf-8'), 'Missing composed plan')
        tasks = json.loads(cli('--script', 'setup_tasks.py', '--json', env=env))
        require('Media Hub' in tasks['TASKS_TEMPLATE_CONTENT'], 'Missing composed tasks')
        sentinel = '# Owned qualification tasks\n- [x] Preserved on repeat\n'
        (feature / 'tasks.md').write_text(sentinel, encoding='utf-8')
        cli('--script', 'setup_tasks.py', '--json', env=env)
        require((feature / 'tasks.md').read_text(encoding='utf-8') == sentinel, 'Existing tasks overwritten')
        result = json.loads(cli('--script', 'check_prerequisites.py', '--json', '--require-tasks', '--include-tasks', env=env))
        require(Path(result['FEATURE_DIR']).resolve() == feature, 'Prerequisites used another feature')
        env['SPECIFY_FEATURE_DIRECTORY'] = str(feature / 'missing')
        cli('--script', 'check_prerequisites.py', '--json', expected=1, env=env)
    require((pointer.read_bytes() if pointer.exists() else None) == pointer_before, 'Active feature pointer changed')
    cli('--script', '../ci.py', expected=2)
    cli('definitely-not-a-command', expected=2)
    return {'plan': True, 'tasks': True, 'prerequisites': True, 'existing_tasks_preserved': True,
            'missing_feature_rejected': True, 'invalid_helper_rejected': True, 'unknown_cli_command_rejected': True,
            'active_feature_unchanged': True, 'scratch_removed': not feature.exists()}


def main() -> int:
    for name, action in [('local environment and lock', environment), ('Codex and preset configuration', configuration),
                         ('nine composed skills', skills), ('four composed templates', templates),
                         ('helpers and negative cases', helpers)]:
        check(name, action)
    report = {'checked_at': datetime.now(timezone.utc).isoformat(), 'passed': all(c['passed'] for c in CHECKS),
              'scope': 'Local developer tooling; no AI agent, application build, native review or product stage executed',
              'checks': CHECKS}
    path = ROOT / 'validation/spec-kit-integration.json'
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    return 0 if report['passed'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
