"""Per-stage scenario ledger. Static builds are preparation, never functional PASS."""
from pathlib import Path
from datetime import datetime, timezone
import argparse, json

ROOT = Path(__file__).resolve().parents[1]

def load(stage):
    path = ROOT / f'validation/stage{stage}/report.json'
    data = json.loads(path.read_text(encoding='utf-8'))
    return path, data

def save(path, data):
    temp = path.with_suffix('.tmp')
    temp.write_text(json.dumps(data, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
    temp.replace(path)

def begin(stage, scenario, variant, build):
    path, data = load(stage)
    if data['stage'] != stage or data['maximumExecutions'] != 100:
        raise ValueError('Invalid stage budget')
    if any(e['status'] == 'running' for e in data['executions']):
        raise ValueError('Finish or explicitly interrupt the running scenario first')
    if len(data['executions']) >= 100:
        raise ValueError('Stage execution limit reached')
    if not any(s['id'] == scenario for s in data['scenarios']):
        raise ValueError('Scenario must be planned before execution')
    number = len(data['executions'])+1
    data['executions'].append(dict(number=number, id=scenario, variant=variant, build=build,
        started=datetime.now(timezone.utc).isoformat(), status='running'))
    save(path, data)
    return number

def finish(stage, number, status, evidence):
    path, data = load(stage)
    entry = data['executions'][number-1]
    if entry['status'] != 'running':
        raise ValueError('Execution is already final')
    if status == 'passed' and not (ROOT/evidence).is_file():
        raise ValueError('Evidence file is required before PASS')
    entry.update(status=status, evidence=evidence, finished=datetime.now(timezone.utc).isoformat())
    save(path, data)

if __name__ == '__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('stage', type=int, choices=[9,10,11]); sub=p.add_subparsers(dest='action',required=True)
    b=sub.add_parser('begin'); b.add_argument('id');b.add_argument('variant');b.add_argument('build')
    f=sub.add_parser('finish');f.add_argument('number',type=int);f.add_argument('status',choices=['passed','failed','interrupted']);f.add_argument('evidence')
    sub.add_parser('status');a=p.parse_args()
    if a.action=='begin':print(begin(a.stage,a.id,a.variant,a.build))
    elif a.action=='finish':finish(a.stage,a.number,a.status,a.evidence)
    else:
        _,d=load(a.stage);print(json.dumps(dict(stage=a.stage,executions=len(d['executions']),maximum=100,running=[e['number'] for e in d['executions'] if e['status']=='running']),indent=2))
