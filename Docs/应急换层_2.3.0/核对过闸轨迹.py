"""从每次演练的实际导出轨迹复核释放后的闸机通行。可在验收目录独立运行。"""
from pathlib import Path
import csv,sys
from collections import Counter
d=Path(__file__).resolve().parent
src=d/'数据' if len(sys.argv)==1 else Path(sys.argv[1])
files=sorted(src.rglob("evacuation_2*_trace.csv"))
events=[]
for f in files:
    prev={}
    with f.open(encoding='utf-8-sig')as fp:
        for r in csv.DictReader(fp):
            k=r["id"]
            t,x,y,z=map(float,(r["time_s"],r["x"],r["y"],r["z"]))
            if k in prev:
                t0,x0,y0,z0=prev[k]
                if abs(y)<.42 and abs(y0)<.42 and z!=z0:
                    for sign in (1,-1):
                        edge=22.65*sign
                        if min(z0,z)<edge<=max(z0,z):
                            ratio=(edge-z0)/(z-z0)
                            xc=x0+(x-x0)*ratio
                            idx=round(xc/1.9)
                            enter=3<=abs(idx)<=5 or abs(idx) in (9,10)
                            direction='进站' if (z-z0)*sign<0 else '出站'
                            offset=abs(xc-1.9*idx)
                            valid=offset<.71
                            events.append([f.stem,k,round(t0+ratio*(t-t0),3),'北' if sign>0 else '南',idx,round(xc,3),direction,round(offset,3),"原进站" if enter else "原出站",'通过' if valid else '复查'])
            prev[k]=t,x,y,z
print('runs',len(files),'events',len(events),Counter((r[6],r[-1])for r in events),'max offset',max([r[7] for r in events]or[0]))
suspect=[r for r in events if r[-1]!='通过']
if suspect:print(suspect[:5])
if len(files)==72:
    with (d/'汇总/逐次过闸.csv').open('w',encoding='utf-8-sig',newline='')as fp:
        w=csv.writer(fp)
        w.writerow(['轨迹文件','乘客编号','估算经过时刻_s','站厅端','通道编号','交点X_m','移动方向','中心偏差_m','平时用途','复核'])
        w.writerows(events)
assert not suspect
