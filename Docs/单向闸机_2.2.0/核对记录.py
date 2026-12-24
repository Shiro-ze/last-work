"""在验收目录运行，核对实际测试摘要、到达记录、轨迹和出口。Python 3.9+，无需第三方包。"""
import csv, json, hashlib, statistics as st, collections as co
from pathlib import Path
base=Path(__file__).resolve().parent
def rows(p,suffix):
    with p.with_name(p.stem+suffix+'.csv').open(encoding='utf-8-sig') as f:
        return list(csv.DictReader(f))
def write(fn, results):
    with (base/'汇总'/fn).open('w',encoding='utf-8-sig',newline='')as f:
        out=csv.DictWriter(f,fieldnames=results[0].keys())
        out.writeheader()
        out.writerows(results)
def sha(f):return hashlib.sha256(f.read_bytes()).hexdigest()
def same(a,b):return abs(float(a)-float(b))<=.002
def check(p):
    t=json.loads(p.read_text('utf-8-sig'))
    n=t['crowd_total']
    assert t['test_run'] and t['simulation_version']=='2.2.0' and n==t['crowd_requested']
    first,agents,arr,trace,floors,hot,planned,events=[rows(p,x)for x in ('_initial','_agents','','_trace','_floors','_hotspots','_routes','_events')]
    ids={str(i)for i in range(n)}
    assert n==len(first)==len(agents)
    assert ids=={r['agent_id'] for r in agents}=={r['agent_id'] for r in first}
    a=len(arr)
    assert a==t['crowd_evacuated']==len({r['agent_id'] for r in arr})
    assert t['remaining']==n-a
    assert all(r['exit'] in t['open_exits'] for r in arr)
    assert {r['agent_id'] for r in arr}=={r['agent_id'] for r in agents if r['state']=='arrived'}
    assert len(floors)==len(t['levels'])*t['samples']
    timeline=co.Counter((r['time_s'],r['level']) for r in trace)
    assert len(trace)==sum(int(r['occupants']) for r in floors)
    assert all(timeline[(r['seconds'],r['level'])]==int(r['occupants']) for r in floors)
    assert sum(int(r['occupants'])for r in floors[-len(t['levels']):])==n-a
    assert all(same(v,max(float(r['peak_density'])for r in floors if r['level']==k))for k,v in t['floor_peak'].items())
    assert len(hot)==len(t['congestion']) and all(float(r['qualified_s'])>=.999 for r in hot)
    times=[float(r['seconds_since_clearance'])for r in arr]
    assert times==sorted(times)
    if a:assert same(st.mean(times),t['individual_avg'])and same(times[-1],t['individual_max'])
    if a==n:assert same(times[-1],t['all_arrived_seconds'])and t['end_reason']=='all_arrived'
    else:assert t['all_arrived_seconds'] is None and t['player_exit'] in t['open_exits']
    for pc in (50,90):
        k='t'+str(pc)
        if a>=n*pc//100:assert same(times[n*pc//100-1],t[k])
    if t['scenario']=='暴雨内涝':assert 'A' not in t['open_exits']
    return dict(group=p.parent.name.split('_')[0],stem=p.stem,station=t['station'].split(' ')[0],scenario=t['scenario'],seed=t['seed'],
        exits=t['open_exits'],route=t['route_policy'],layout=t['spawn_distribution'],control=t['no_smoke_control'],
        count=n,arrived=a,remaining=n-a,end=t['end_reason'],first_s=times[0] if times else None,t50_s=t['t50'],t90_s=t['t90'],
        last10_s=round(times[-1]-t['t90'],3) if a==n else None,all_s=t['all_arrived_seconds'],player_s=t['player_seconds'],player_exit=t['player_exit'],
        mean_walk_m=round(st.mean(float(r['walk_m']) for r in agents),2),mean_wait_s=round(st.mean(float(r['wait_s']) for r in agents),2),
        changes=sum(int(r['changes'])for r in agents),hot=len(hot),episodes=sum(int(r['episodes'])for r in hot),cell_seconds=round(sum(float(r['qualified_s'])for r in hot),3),
        trace=len(trace),clock=t['analysis_clock'],fps=t['runtime_fps'] if t['analysis_clock']=='realtime' else None,
        p95_ms=t['p95_frame_ms'] if t['analysis_clock']=='realtime' else None,zone=t.get('restricted_area'),initial_hash=sha(p.with_name(p.stem+'_initial.csv')))
data=[check(p) for p in sorted((base/'数据').rglob('evacuation_2*.json'))]
assert len(data)==66
assert len({(r['station'],r['scenario'])for r in data if r['group']=='matrix'})==21
diff=[]
for seed in range(42,52):
    a,b=[next(r for r in data if r['group']=='paired'and r['seed']==seed and r['exits']==mask)for mask in ('ABCDE','B')]
    assert a['zone']==b['zone']and a['initial_hash']==b['initial_hash']and a['count']==b['count']==80
    diff.append(round(b['all_s']-a['all_s'],3))
write('66轮核对明细.csv',data)
print('rounds',len(data),'agents',sum(r['count'] for r in data),'arrived',sum(r['arrived']for r in data),'points',sum(r['trace']for r in data))
print('paired median',round(st.median(diff),3),'min',min(diff),'max',max(diff))
