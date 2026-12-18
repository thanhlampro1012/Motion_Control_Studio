"""Static blueprint check, developer-only (stdlib Python 3.10+).
Validates references and seed configuration, not application functionality.
"""
from pathlib import Path
import csv, json, re, sys
root=Path(__file__).resolve().parents[1]
errors=[]
def check(ok,msg):
    if not ok: errors.append(msg)
def read(rel): return (root/rel).read_text(encoding='utf-8-sig')
def table(rel): return list(csv.DictReader(read(rel).splitlines()))
def unique(ids,label): check(len(ids)==len(set(ids)),f'Duplicate {label}'); return set(ids)
def tokens(s): return [x.strip() for x in s.split(',') if x.strip() and x.strip()!='-']
def expand(s):
    out=[]
    for x in tokens(s):
        m=re.fullmatch(r'([A-Z]+-)(\d+)\.\.(?:[A-Z]+-)?(\d+)',x)
        if m:
            prefix,start,end=m.groups(); check(int(start)<=int(end),f'Invalid range {x}'); out.extend(prefix+str(n).zfill(len(start)) for n in range(int(start),int(end)+1))
        else: out.append(x)
    return set(out)
required=['README.md','AGENTS.md','CLAUDE.md','GEMINI.md','codex.md','planning/BACKLOG.csv','planning/TRACEABILITY.csv','planning/ACCEPTANCE_CHECKLIST.md','planning/TASK_CLAIM_TEMPLATE.md','planning/BETA_TEMPLATE.csv','prompts/START_HERE.md','planning/AGENT_ROLES.json','planning/REVIEW_REPORT_TEMPLATE.md']
for rel in required: check((root/rel).is_file(),f'Missing {rel}')
for n in range(1,13): check(len(list((root/'docs').glob(f'{n:02d}_*.md')))==1,f'Missing or duplicated doc {n:02d}')
if errors: print('\n'.join(errors)); sys.exit(1)
for wrapper in ['CLAUDE.md','GEMINI.md','codex.md']: check('AGENTS.md' in read(wrapper),f'{wrapper} missing shared rules')
check('## Ba agent ngang quyền (bắt buộc)' in read('AGENTS.md'),'Missing equal-authority policy')
# v3 role/workflow checks; this verifies static policy, not agent actions.
try:
    roles=json.loads(read('planning/AGENT_ROLES.json'))
    check(roles.get('primaryDeveloper')=='Antigravity','Incorrect primary developer')
    check(roles.get('independentReviewers')==['Codex','Claude Code'],'Incorrect reviewer pair')
    for key in ['equalTechnicalAuthority','reviewerFixRequiresConfirmedClaim','separateWorktrees','independentReviewRequired','roleOverrideRequiresOwner','milestonesRequireAtLeastOneIndependentReviewer']:
        check(roles.get(key) is True,f'Invalid role policy: {key}')
    check(roles.get('selfApprovalAllowed') is False,'Self approval must be forbidden')
    check(roles.get('reviewMode')=='read_only_production_by_default','Unsafe review default')
    check(roles.get('primaryIntegrationCoordinator')=='Antigravity','Incorrect integration coordinator')
    check(roles.get('mergeAndReleaseAuthority')=='Owner','Owner approval required')
    check(roles.get('bothReviewersPreferredAt')==['M1','M5','M6'],'Missing high-risk review preference')
except Exception as e: errors.append(f'Invalid role manifest: {e}')
for rel, markers in {
    'AGENTS.md':['Antigravity là primary developer','Codex và Claude Code là independent reviewer/fixer','claim fix'],
    'GEMINI.md':['primary developer','prompt A'],
    'codex.md':['independent reviewer / fixer','prompt B','claim fix'],
    'CLAUDE.md':['independent reviewer / fixer','prompt C','claim fix'],
    'prompts/START_HERE.md':['## A — Antigravity','## B — Codex','## C — Claude Code','## D — Antigravity','## E — Reviewer'],
    'docs/10_AGENT_COLLABORATION.md':['candidate SHA','claim fix','integrated SHA','Owner'],
    'planning/REVIEW_REPORT_TEMPLATE.md':['FIXED PENDING RETEST','VERIFIED','NOT RUN','Candidate SHA'],
}.items():
    for marker in markers: check(marker in read(rel),f'{rel}: missing {marker}')
for rel in ['README.md','AGENTS.md','docs/10_AGENT_COLLABORATION.md','CLAUDE.md','GEMINI.md','codex.md','prompts/START_HERE.md']:
    check('Không có agent lead' not in read(rel) and 'không phân vai cố định theo công cụ' not in read(rel),f'{rel}: obsolete v2 role rule')

features=unique(re.findall(r'^\| (F-[A-Z]\d+) \|',read('docs/01_PRODUCT.md'),re.M),'feature IDs')
qa=unique(re.findall(r'^\| ((?:SYS|[VPM])-\d+) \|',read('docs/06_QA.md'),re.M),'QA IDs')
checklist=unique(re.findall(r'^- \[[ xX]\] ((?:SYS|[VPM])-\d+) —',read('planning/ACCEPTANCE_CHECKLIST.md'),re.M),'checklist IDs')
check(qa==checklist,f'QA/checklist mismatch: {sorted(qa^checklist)}')
rows=table('planning/BACKLOG.csv'); ids=unique([r['task_id'] for r in rows],'task IDs'); byid={r['task_id']:r for r in rows}
covered=set(); seen=set(); stages=[]; task_tests={}
for r in rows:
    task=r['task_id']; ms=r['milestone']; stages.append(ms); deps=set(tokens(r['depends_on'])); tests=expand(r['acceptance_test_ids']); task_tests[task]=tests; covered|=tests
    check(deps<=ids,f'{task}: missing dependencies {sorted(deps-ids)}'); check(deps<=seen,f'{task}: dependency not earlier in ordered backlog {sorted(deps-seen)}'); seen.add(task)
    check(bool(tests) and tests<=qa,f'{task}: invalid tests {sorted(tests-qa)}'); check(r['priority'] in {'P0','P1','P2'},f'{task}: invalid priority')
    check(r['status'] in {'NOT STARTED','CLAIMED','IN PROGRESS','IN REVIEW','DONE','BLOCKED','FAIL'},f'{task}: invalid status')
    if r['status']=='DONE': check(bool(r['evidence']),f'{task}: DONE lacks evidence')
check(stages==sorted(stages) and set(stages)=={f'M{i}' for i in range(7)},'Milestones must be ordered M0-M6')
check(covered==qa,f'Backlog QA coverage mismatch: {sorted(qa-covered)}')
trace=table('planning/TRACEABILITY.csv'); tids=unique([r['feature_id'] for r in trace],'trace features')
check(tids==features,f'PRD/trace mismatch: {sorted(tids^features)}')
for r in trace:
    fid=r['feature_id']; ts=set(tokens(r['task_ids'])); qs=expand(r['test_ids']); check(bool(ts) and ts<=ids,f'{fid}: invalid task references {sorted(ts-ids)}'); check(bool(qs) and qs<=qa,f'{fid}: invalid QA references {sorted(qs-qa)}')
    # Feature tests may include cross-cutting M5 regression, so require that feature-linked tasks collectively include at least one relevant test.
    check(bool(qs & set().union(*(task_tests.get(t,set()) for t in ts))),f'{fid}: no related task-test intersection')
for p in (root/'contracts').glob('*.json'):
    try:
        obj=json.loads(p.read_text(encoding='utf-8'),parse_constant=lambda x: (_ for _ in ()).throw(ValueError(x))); check(isinstance(obj,dict) and obj.get('schemaVersion')==1,f'{p.name}: expected v1 schema example')
        if p.name=='default-profile.json':
            check(obj['wallet']['welcomeGiftClaimed'] is False and obj['wallet']['coins']==0,'Pet gift/wallet defaults'); check(obj['settings']['startWithWindows'] is False,'Pet startup default')
        elif p.name=='default-settings.json' and 'voice' in obj:
            check(not obj['monitorEnabled'] and not obj['virtualRouteEnabled'] and not obj['startWithWindows'],'Voice privacy defaults'); check(not obj['voice']['correction']['enabled'],'Correction default off')
        elif p.name=='default-settings.json' and 'camera' in obj:
            check(obj['hotkey']=={'modifiers':['Ctrl','Alt'],'key':'M'} and not obj['startWithWindows'],'Motion global hotkey/startup defaults')
        elif p.name=='default-profiles.json':
            profiles=obj['profiles']; check(len({x['id'] for x in profiles})==len(profiles),'Duplicate profile ID'); check(all(x['enabled'] is False for x in profiles if x['id']!='safe'),'Unsafe default profile'); check(not next(x for x in profiles if x['id']=='browser')['browserMediaEnabled'],'Browser media must be opt-in')
    except Exception as e: errors.append(f'{p.name}: {e}')
if errors:
    print('FAIL (blueprint static validation)'); print('\n'.join('- '+x for x in errors)); sys.exit(1)
print(f'PASS static blueprint checks: {len(features)} feature IDs, {len(rows)} ordered tasks, {len(qa)} QA IDs, {len(trace)} trace rows, {len(list((root/"contracts").glob("*.json")))} JSON examples; dependency order, checklist, coverage and defaults verified.')
print('PASS static v3 role manifest and instruction markers; not a test of agent behavior.')
print('NOT RUN: Windows app build, hardware, runtime, performance, beta. This script is not an app test.')
