"""Check synthetic data and expected DTOs, not a live service."""
import argparse
import json
from datetime import datetime
from pathlib import Path
from uuid import UUID
import yaml
from jsonschema import Draft202012Validator, FormatChecker

ROOT = Path(__file__).parent
p = argparse.ArgumentParser()
p.add_argument('--spec', type=Path, default=ROOT.parents[1] / 'api/public-api.yaml')
args = p.parse_args()
spec = yaml.safe_load(args.spec.read_text(encoding='utf-8'))
data = json.loads((ROOT / 'seed-data.json').read_text(encoding='utf-8'))
expected = json.loads((ROOT / 'expected-api.json').read_text(encoding='utf-8'))

def check(schema, obj):
    Draft202012Validator({'$ref': '#/components/schemas/' + schema, 'components': spec['components']}, format_checker=FormatChecker()).validate(obj)

def index(rows, name):
    result = {x[name]: x for x in rows}
    assert len(result) == len(rows)
    for key in result: assert str(UUID(key)) == key
    return result

users = index(data['users'], 'user_id')
projects = index(data['projects'], 'project_id')
chats = index(data['chats'], 'chat_id')
models = index(data['models'], 'model_id')
requests = index(data['requests'], 'request_id')
invites = index(data['invitations'], 'invite_id')
messages = index(data['messages'], 'message_id')
assert len({u['login'] for u in users.values()}) == len(users)
assert sum(u['is_primary_admin'] for u in users.values()) == 1
for u in users.values(): check('Account', u)
for m in models.values(): check('PublicModel', m)
for project in projects.values(): assert project['owner_id'] in users
for member in data['members']:
    assert member['user_id'] in users and member['project_id'] in projects
    assert member['role'] in ('editor', 'viewer') and member['user_id'] != projects[member['project_id']]['owner_id']
for chat in chats.values():
    assert (chat['project_id'] is None) != (chat['personal_owner_id'] is None)
    assert chat['created_by'] in users
    assert chat['project_id'] in projects if chat['project_id'] else chat['personal_owner_id'] in users
    assert chat['created_at'] <= chat['updated_at']
for invite in invites.values():
    assert invite['project_id'] in projects and invite['created_by'] == projects[invite['project_id']]['owner_id']
    assert invite['created_at'] < invite['expires_at']
    state = 'revoked' if invite['revoked_at'] else 'expired' if invite['expires_at'] <= data['reference_clock'] else 'active'
    assert state == invite['expected_state']
    check('Invitation', {k:invite[k] for k in ('invite_id','project_id','role','expires_at','revoked_at')})
for r in requests.values():
    assert r['actor_id'] in users and r['chat_id'] in chats
    assert r['finished_at'] >= r['accepted_at'] >= chats[r['chat_id']]['created_at']
    assert (r['selection_mode']=='manual') == (r['selected_model_id'] is not None)
    if r['status']=='completed':
        assert r['model_id'] in models and r['usage_kind'] in ('actual','estimated')
        assert r['charged_tokens'] == r['input_tokens'] + r['output_tokens']
        assert r['dispatch_id'] and r['dispatch_at'] and r['dispatch_check_id']
    else:
        assert not r['attempted'] and r['model_id'] is None and r['charged_tokens']==0
        assert r['error_code']=='NO_ELIGIBLE_MODEL' and r['usage_kind']=='unknown'
    assert len([m for m in messages.values() if m['request_id']==r['request_id']]) == (2 if r['status']=='completed' else 1)
for m in messages.values():
    check('Message',m); assert m['request_id'] in requests and m['chat_id']==requests[m['request_id']]['chat_id']
    if m['role']=='user': assert m['author']['user_id']==requests[m['request_id']]['actor_id']
incident_ids = set()
for item in data['incidents']:
    obj=item['public']; check('IncidentSummary',obj); incident_ids.add(obj['incident_id']); UUID(obj['incident_id'])
    r=requests[obj['request_id']]; assert obj['user_id']==r['actor_id'] and obj['chat_id']==r['chat_id'] and obj['model_id']==r['model_id']
    assert item['db_kind']=='dlp_detection' and obj['kind']=='masking' and item['expires_at']>data['reference_clock']
assert expected['incident']==data['incidents'][0]['public']
for recipient, rows in expected['notifications_by_recipient'].items():
    for n in rows:
        check('Notification',n); assert n['incident_id'] in incident_ids and users[recipient]['role'] in ('administrator','moderator')
        assert n['read_at'] is None or n['read_at']>=n['created_at']
    assert rows==[{k:v for k,v in n.items() if k!='recipient_id'} for n in data['notifications'] if n['recipient_id']==recipient]
assert len({(n['incident_id'],n['recipient_id']) for n in data['notifications']})==len(data['notifications'])
for item in expected['project_views']:
    check('Project',item['body'])
    actor=item['actor_id']; body=item['body']; assert actor in users
    role='owner' if body['owner_id']==actor else next(m['role'] for m in data['members'] if m['project_id']==body['project_id'] and m['user_id']==actor)
    assert role==body['my_role']
for item in expected['chat_views']:
    check('Chat',item['body']); role=next(x['body']['my_role'] for x in expected['project_views'] if x['actor_id']==item['actor_id'])
    assert item['body']['can_write']==(role!='viewer')
for report in expected['usage_reports'].values(): check('UsageReport',report)
for name,rows in [('user',[r for r in requests.values() if r['actor_id']==data['users'][0]['user_id']]),('organization',list(requests.values()))]:
    totals=expected['totals'][name]; report=expected['usage_reports'][name]['items']
    assert totals['charged']==sum(r['charged_tokens'] for r in rows)
    for kind in ('actual','estimated'):
        assert totals[kind]==sum((r['input_tokens'] or 0)+(r['output_tokens'] or 0) for r in rows if r['usage_kind']==kind)
        assert totals[kind]==sum(b[kind+'_input_tokens']+b[kind+'_output_tokens'] for b in report)
    for status in ('completed','failed'):
        assert totals[status]==sum(r['status']==status for r in rows)==sum(b[status+'_requests'] for b in report)
    assert totals['accepted']==len(rows)==sum(b['accepted_requests'] for b in report)
    unknown = sum(r['attempted'] and r['usage_kind']=='unknown' for r in rows)
    assert totals['unknown']==unknown==sum(b['unknown_usage_requests'] for b in report)
for report in expected['usage_reports'].values():
    failed_auto, = [b for b in report['items'] if b['model_id'] is None]
    assert failed_auto['unknown_usage_requests']==0
    assert failed_auto['accepted_requests']==failed_auto['failed_requests']==1
print('PASS: 9 users, 2 projects, 4 chats, 3 invitations, 4 requests, references, roles, dates, usage and public DTOs. No live server tests.')
