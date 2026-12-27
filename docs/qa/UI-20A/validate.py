"""Validate the public-operation coverage inventory against this checkout."""
import argparse
import collections
import json
from pathlib import Path
import re
import yaml
import zipfile

HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
p=argparse.ArgumentParser()
p.add_argument('--write',action='store_true',help='Regenerate the readable Markdown matrix from the reviewed JSON.')
a=p.parse_args()
rows=json.loads((HERE/'coverage.json').read_text(encoding='utf-8'))
spec=yaml.safe_load((ROOT/'docs/api/public-api.yaml').read_text(encoding='utf-8'))
registry=json.loads((ROOT/'docs/api/operations.json').read_text(encoding='utf-8'))
ops={}
for path,methods in spec['paths'].items():
    for method,operation in methods.items():
        if isinstance(operation,dict) and 'operationId' in operation:
            opid=operation['operationId']
            assert opid not in ops,opid
            ops[opid]=(method.upper(),path,operation)
archive=ROOT/'docs/reference/Разбивка на микросервисы.zip'
with zipfile.ZipFile(archive) as z:
    archived=yaml.safe_load(z.read(next(n for n in z.namelist() if n.endswith('C-01_Web_UI/appendices/openapi/public-api.yaml'))))
a_entries={(method.upper(),path,o['operationId']) for path,methods in archived['paths'].items() for method,o in methods.items() if isinstance(o,dict) and 'operationId' in o}
current_entries={(m,path,opid) for opid,(m,path,_) in ops.items()}
assert len(a_entries)==86 and not a_entries-current_entries, 'Historical archive drift'
assert current_entries-a_entries=={('GET','/admin/chats/filter-options','listAdminChatFilterOptions'),('GET','/security/incidents/filter-options','listIncidentFilterOptions')},'Unexpected difference between archive and current OpenAPI'
ids={r['operation_id']:r for r in rows}
assert len(ids)==len(rows),'Duplicate operation IDs'
assert set(ids)==set(ops),f'Matrix drift: missing={set(ops)-set(ids)} stale={set(ids)-set(ops)}'
index={o['operation_id']:o for o in registry}
assert len(index)==len(registry) and set(index)==set(ops),'Operation registry differs from YAML'
route_file=(ROOT/'frontend/src/api/generated/routes.ts').read_text(encoding='utf-8')
route_keys=re.findall(r'\["((?:GET|POST|DELETE|PUT|PATCH) /[^"\n]+)",\s*\{',route_file)
assert len(route_keys)==len(set(route_keys)) and set(route_keys)=={f'{m} {path}' for m,path,_ in ops.values()},'Generated frontend registry differs'
pat=re.compile(r"\bapi\.(get|post|patch|put|delete)\(\s*['\"]([^'\"]+)['\"]")
actual={}
for path in (ROOT/'frontend/src/features').glob('*/api/*.ts'):
    for method,route in pat.findall(path.read_text(encoding='utf-8')):
        actual[method.upper(),route]=str(path.relative_to(ROOT))
assert set(actual)=={(r['method'],r['path']) for r in rows if r['adapter_file']},'API adapter matrix differs from source'
fr_text=next((ROOT/'frontend/docs/C-01_Web_UI').glob('01_*.md')).read_text(encoding='utf-8')
for r in rows:
    opid=r['operation_id'];method,path,operation=ops[opid];entry=index[opid]
    assert (r['method'],r['path'])==(method,path)==(entry['method'],entry['path']),opid
    assert r['success']==[str(k) for k in operation['responses'] if str(k).startswith('2')],opid
    assert r['errors']==[str(k) for k in operation['responses'] if str(k).startswith(('4','5'))],opid
    assert r['required_headers']==entry['required_headers'] and r['groups']==entry['groups'],opid
    assert r['access']==operation['description'].split('Доступ:')[-1].strip().replace('\n',' '),opid
    assert r['ui_scope'] in {'connected','partial','adapter_only','missing'} and r['live_status']=='not_run',opid
    assert r['screen'] and r['notes'] and r['fr_group'],opid
    for fr in r['fr_group'].split(' / '): assert re.search(re.escape(fr)+r'-\d{3}',fr_text),fr
    if r['adapter_file']:
        assert actual[method,path]==r['adapter_file'],opid
        assert r['adapter_symbol']
        assert bool(r['call_sites'])==(r['ui_scope'] in {'connected','partial'}),opid
    else: assert r['ui_scope']=='missing' and not r['call_sites'],opid
    for path in r['call_sites']+r['test_references']:
        assert (ROOT/path).is_file(),path
counts=collections.Counter(r['ui_scope'] for r in rows)
label={'connected':'UI','partial':'Частично','adapter_only':'Обёртка','missing':'Нет UI'}
def cell(s): return str(s).replace('|','\\|').replace('\n',' ')
def link(path): return f'[{Path(path).name}](../../../{path})'
header=[ '# Матрица публичных операций Frontend', '', f'Всего **{len(rows)}** операций: UI — **{counts["connected"]}**, частично — **{counts["partial"]}**, только обёртка — **{counts["adapter_only"]}**, нет UI — **{counts["missing"]}**.', '', 'Источник: актуальные OpenAPI, реестр, TypeScript-адаптеры и ссылки на тесты. Подключение UI не означает прохождение всех требований или стендовой проверки. Все строки имеют `live_status=not_run`. Точные права, статусы ошибок, заголовки и call sites — в [coverage.json](coverage.json). Ссылка на тест означает связь с операцией, а не исчерпывающий тест всех кодов/ролей.', '', '| # | Операция / группы | Экран / действие | Статус UI | Клиент / локальные проверки | Ограничение |', '|---:|---|---|---|---|---|']
for n,r in enumerate(rows,1):
    api=f'`{r["method"]} {r["path"]}`<br>`{r["operation_id"]}` ({", ".join(r["groups"])})'
    screen=f'{r["screen"]}<br>{r["fr_group"]}'
    refs=[]
    if r['adapter_file']:refs.append(f'`{r["adapter_symbol"]}` — {link(r["adapter_file"])}')
    if r['test_references']:refs.append('Связь: '+', '.join(link(x) for x in r['test_references']))
    if r['local_e2e']:refs.append(r['local_e2e'])
    if r['schema_fixture']:refs.append('Форма HTTP-фикстур: LK-15A')
    if not refs:refs=['Нет целевого теста UI']
    header.append('| '+' | '.join(map(cell,[n,api,screen,label[r['ui_scope']],'<br>'.join(refs),r['notes']]))+' |')
markdown='\n'.join(header)+'\n'
path=HERE/'coverage.md'
if a.write:path.write_text(markdown,encoding='utf-8')
else:assert path.read_text(encoding='utf-8')==markdown,'Regenerate coverage.md with --write after reviewing changes'
print(f'PASS: archive 86 + 2 filter-options = {len(ops)} current; {len(ops)} OpenAPI = {len(registry)} registry = {len(route_keys)} frontend route entries; {len(actual)} adapters; UI {counts["connected"]}, partial {counts["partial"]}, adapter-only {counts["adapter_only"]}, missing {counts["missing"]}; no live results.')
