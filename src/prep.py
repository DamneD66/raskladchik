import re, sys, gzip
d='/home/claude/data/'
def load(fn, rx, mincount):
    out=[]; tot=0
    for line in open(d+fn, encoding='utf-8'):
        p=line.split()
        if len(p)!=2: continue
        w,c=p[0].lower(),int(p[1])
        tot+=c
        if c>=mincount and rx.match(w): out.append((w,c))
    return out,tot
ru,rt=load('ru_full.txt', re.compile(r'^[а-яё]+(-[а-яё]+)?$'), 3)
en,et=load('en_full.txt', re.compile(r'^[a-z]+(-[a-z]+)?$'), 4)
# merge duplicates
def merge(l):
    m={}
    for w,c in l: m[w]=m.get(w,0)+c
    return sorted(m.items(), key=lambda x:-x[1])
ru=merge(ru)[:300000]; en=merge(en)[:150000]
enmap=dict(en)
contr="don't i'm it's can't won't didn't isn't you're we're they're that's i'll i've i'd you'll you've you'd we'll we've he's she's there's what's let's doesn't wasn't weren't haven't hasn't couldn't wouldn't shouldn't aren't who's here's he'll she'll they'll they've where's how's ain't y'all o'clock"
for c in contr.split():
    a,b=c.split("'")
    cnt=max(enmap.get(b,0)//20, 1000) if b!='' else 1000
    cnt=min(enmap.get(a,1000), enmap.get(b,1000))//2 or 1000
    en.append((c,cnt))
en=sorted(en,key=lambda x:-x[1])
print(len(ru),rt,len(en),et)
for name,l,t in (('ru',ru,rt),('en',en,et)):
    with gzip.open(f'/home/claude/build/{name}.dic.gz','wt',encoding='utf-8') as f:
        f.write(f'#total {t}\n')
        for w,c in l: f.write(f'{w} {c}\n')
