import json,re,sys
sys.path.insert(0,'.')
from lewd_ru import RU
src,out=sys.argv[1],sys.argv[2]
nom=re.compile(r'(^|[.:;!—,]\s|как |пока |а |и )$')
def personal(l):
    # names outside the nominative read wrong undeclined: there they become "партнёра"
    res=''; last=0
    for m in re.finditer(r'%(TARGET|USER)%',l):
        pre=l[:m.start()]
        res+=l[last:m.start()]+(m.group(0) if (pre=='' or nom.search(pre)) else 'партнёра')
        last=m.end()
    return res+l[last:]
d=json.load(open(src,encoding='utf-8'))
miss=[]
for r in d['interactions']:
    t=RU.get(r['id'])
    if not t: miss.append(r['id']); continue
    name,desc,m,u,tg=t
    for l in m: assert '%USER%' in l,(r['id'],l)
    r['name_ru']=name; r['description_ru']=desc
    r['messages_ru']=m
    r['userMessages_ru']=[personal(x) for x in u]
    r['targetMessages_ru']=[personal(x) for x in tg]
print('missing',miss)
json.dump(d,open(out,'w',encoding='utf-8'),ensure_ascii=False,indent=1)
