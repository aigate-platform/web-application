"""Validate LK-15A synthetic fixtures against the repository OpenAPI contract."""
import argparse
import json
from datetime import datetime, timedelta
from email.utils import parsedate_to_datetime
from pathlib import Path

import yaml
from jsonschema import Draft202012Validator, FormatChecker

HERE = Path(__file__).resolve().parent


def check(condition, message):
    if not condition:
        raise ValueError(message)


def validate_json(document, schema, value):
    # The OpenAPI schema references document-local components.
    root = {**schema, 'components': document['components']}
    validator = Draft202012Validator(root, format_checker=FormatChecker())
    validator.validate(value)


def validate_case(spec, case):
    req, resp = case['request'], case['response']
    op = spec['paths'][req['path_template']][req['method'].lower()]
    check(op['operationId'] == req['operation_id'], 'operationId mismatch')
    schema = op.get('requestBody', {}).get('content', {}).get('application/json', {}).get('schema')
    if case['request_schema'] == 'malformed':
        check(schema is not None, 'expected JSON request schema')
        try:
            json.loads(req['raw_body'])
        except json.JSONDecodeError:
            pass
        else:
            raise ValueError('malformed input is valid JSON')
    elif case['request_schema'] == 'multipart-metadata':
        schema = op['requestBody']['content']['multipart/form-data']['schema']
        validate_json(spec, schema, req['multipart_metadata'])
    elif schema:
        from jsonschema.exceptions import ValidationError
        check('json' in req, 'missing body')
        try:
            validate_json(spec, schema, req['json'])
        except ValidationError:
            if case['request_schema'] != 'invalid':
                raise
        else:
            check(case['request_schema'] == 'valid', 'negative input unexpectedly passes schema')
    else:
        check('json' not in req and 'raw_body' not in req, 'unexpected request body')
    for param in op.get('parameters', []):
        if param.get('in') == 'path' and param.get('required'):
            validate_json(spec, param['schema'], req['path_params'][param['name']])
    response_spec = op['responses'][str(resp['status'])]
    content = response_spec.get('content', {}).get('application/json')
    headers = resp['headers']
    if content:
        validate_json(spec, content['schema'], resp['json'])
        check(headers.get('Content-Type') == 'application/json', 'wrong content type')
    else:
        check(resp['json'] is None, 'body must not exist')
    check(headers.get('Cache-Control') == 'no-store', 'no-store missing')
    check(bool(headers.get('X-Trace-Id')), 'trace missing')
    if resp['status'] >= 400:
        check(resp['json']['trace_id'] == headers['X-Trace-Id'], 'trace mismatch')
        check('Set-Cookie' not in headers, 'non-success fixture must not issue a cookie')
    if resp['status'] < 400:
        for param in op.get('parameters', []):
            if param.get('in') == 'header' and param.get('required'):
                check(bool(req['headers'].get(param['name'])), 'required request header absent')
        for name in response_spec.get('headers', {}):
            check(name in headers, f'missing response header {name}')
    if 'Set-Cookie' in headers:
        parts = [p.strip().lower() for p in headers['Set-Cookie'].split(';')]
        check(parts[0].startswith('__host-gateway_session='), 'cookie name mismatch')
        check({'path=/', 'secure', 'httponly', 'samesite=lax'} <= set(parts), 'cookie attributes missing')
        check(not any(p.startswith('domain=') for p in parts), 'Domain not allowed')
        expires = next(p.split('=', 1)[1] for p in parts if p.startswith('expires='))
        if resp['status'] == 204:
            check(parts[0] == '__host-gateway_session=' and parsedate_to_datetime(expires).year < 2026, 'cookie not cleared')
        else:
            check(parsedate_to_datetime(expires) == datetime.fromisoformat(resp['json']['expires_at']), 'cookie/body expiration mismatch')


def validate_suite(document, data):
    ids = set()
    for case in data['cases']:
        check(case['id'] not in ids, 'duplicate case ' + case['id'])
        ids.add(case['id'])
        try:
            validate_case(document, case)
        except Exception as exc:
            raise ValueError(f"{case['id']}: {exc}") from exc
    by_id = {c['id']: c for c in data['cases']}
    response = lambda case: by_id[case]['response']['json']
    request = lambda case: by_id[case]['request']['headers']
    clock = datetime.fromisoformat(data['test_clock'])
    check(datetime.fromisoformat(response('login-ok')['expires_at']) - clock == timedelta(days=7), 'session not seven days')
    check(response('login-ok') == response('me-ok'), 'restoration changed session')
    old, new = response('login-first'), response('password-ok')
    check(old['account']['must_change_password'] and not new['account']['must_change_password'], 'password flag not changed')
    check(old['account']['user_id'] == new['account']['user_id'], 'account changed on password rotation')
    check(old['csrf_token'] != new['csrf_token'], 'CSRF not rotated')
    check(request('old-csrf-new-session')['X-CSRF-Token'] == old['csrf_token'], 'wrong old CSRF')
    check(response('me-after-password') == new, 'new session restoration mismatch')
    check(request('old-session-after-password')['Cookie'] != request('old-csrf-new-session')['Cookie'], 'cookie not rotated')
    check(request('me-after-logout')['Cookie'] == request('logout-ok')['Cookie'], 'logout replay must use same cookie')
    return len(ids)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--spec', type=Path, default=HERE.parents[1] / 'api/public-api.yaml')
    args = parser.parse_args()
    spec = yaml.safe_load(args.spec.read_text(encoding='utf-8'))
    data = json.loads((HERE / 'http-cases.json').read_text(encoding='utf-8'))
    count = validate_suite(spec, data)
    print(f'PASS: {count} HTTP fixtures; OpenAPI schemas, statuses, headers and cross-case invariants. No live server tests.')
