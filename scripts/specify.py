"""Run the project-local Spec Kit CLI or one of its bundled Python helpers."""

from __future__ import annotations

import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
HELPERS = {
    'check_prerequisites.py',
    'create_new_feature.py',
    'resolve_template.py',
    'setup_plan.py',
    'setup_tasks.py',
}


def main(argv: list[str] | None = None) -> int:
    args = list(sys.argv[1:] if argv is None else argv)
    venv = ROOT / 'dev-tools/spec-kit/venv'
    python = venv / ('Scripts/python.exe' if os.name == 'nt' else 'bin/python')
    if not python.is_file():
        print('Spec Kit environment is missing. Follow docs/SPEC-KIT.md to install it.', file=sys.stderr)
        return 2
    if args and args[0] == '--script':
        if len(args) < 2 or args[1] not in HELPERS:
            print('Use --script with a bundled helper filename: ' + ', '.join(sorted(HELPERS)), file=sys.stderr)
            return 2
        command = [str(python), str(ROOT / '.specify/scripts/python' / args[1]), *args[2:]]
    else:
        command = [str(python), '-c', 'from specify_cli import main; main()', *args]
    env = os.environ.copy()
    env['PATH'] = str(python.parent) + os.pathsep + env.get('PATH', '')
    env['SPECKIT_PYTHON_EXECUTABLE'] = str(python)
    env['PYTHONIOENCODING'] = 'utf-8'
    try:
        return subprocess.call(command, cwd=ROOT, env=env)
    except OSError as exc:
        print(f'Cannot start project-local Spec Kit: {exc}', file=sys.stderr)
        return 2


if __name__ == '__main__':
    raise SystemExit(main())
