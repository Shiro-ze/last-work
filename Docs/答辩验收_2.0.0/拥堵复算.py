"""用标准库离线检查西溪湿地南站二十轮配对轨迹中的拥堵格，输出到同级汇总目录。"""
from pathlib import Path
from collections import Counter, defaultdict
from itertools import product
from math import floor
import statistics, csv, json

root=Path(__file__).resolve().parent
dest=root/'汇总'
dest.mkdir(exist_ok=True)

def save(name, rows):
    with (dest/name).open('w',encoding='utf-8-sig',newline='') as f:
        table=csv.DictWriter(f, fieldnames=rows[0].keys())
        table.writeheader()
        table.writerows(rows)

def scan(frames, width, shift):
    # x、z 取自精度 0.01 m 的轨迹，时间精度为 0.001 s。
    start={}
    duration={}
    for ms, points in sorted(frames.items()):
        count=Counter((level, floor((x-shift)/width),floor((z-shift)/width)) for level,x,z in points)
        start={k:start.get(k,ms) for k,v in count.items() if v>=1.2*width*width}
        for k,t0 in start.items():
            duration[k]=max(duration.get(k,0),ms-t0)
    return duration

rows=[]
for p in sorted((root/'数据').glob('paired_*/evacuation_2*.json')):
    q=json.loads(p.read_text(encoding='utf-8-sig'))
    frames=defaultdict(list)
    with p.with_name(p.stem+'_trace.csv').open('r',encoding='utf-8-sig') as f:
        for r in csv.DictReader(f):
            frames[round(float(r['time_s'])*1000)].append((int(r['level']),float(r['x']),float(r['z'])))
    for width, offset in product([1,2],[0,.5]):
        shift=offset*width
        times=scan(frames,width,shift)
        for hold in (500,1000,1500):
            hot=Counter(k[0] for k,v in times.items() if v>=hold)
            rows.append(dict(seed=q['seed'],exits=q['open_exits'],cell_m=width,origin_xz_m=shift,hold_s=hold/1000,
                             cells=sum(hot.values()),ground=hot[1],concourse=hot[2],platform=hot[3],original_cells=len(q['congestion'])))
assert len(rows)==240
save('配对轨迹_拥堵复算.csv',rows)
summary=[]
for width,offset,hold in product([1,2],[0,.5],[.5,1,1.5]):
    group=[r for r in rows if r['cell_m']==width and r['origin_xz_m']==offset*width and r['hold_s']==hold]
    pairs={(r['seed'],r['exits']):r['cells'] for r in group}
    ds=[pairs[(k,'B')]-pairs[(k,'ABCDE')] for k in range(42,52)]
    def by_level(ex):
        return [sum(r[f] for r in group if r['exits']==ex) for f in ['ground','concourse','platform']]
    a,b=by_level('ABCDE'),by_level('B')
    summary.append(dict(cell_m=width,origin_xz_m=width*offset,hold_s=hold,ABCDE_total=sum(a),B_total=sum(b),
                        median_B_minus_all=statistics.median(ds),higher=sum(x>0 for x in ds),equal=ds.count(0),
                        lower=sum(x<0 for x in ds),B_ground=b[0],B_concourse=b[1],B_platform=b[2],
                        match_original=sum(r['cells']==r['original_cells'] for r in group) if (width,offset,hold)==(2,0,1) else ''))
save('拥堵参数对照.csv',summary)
