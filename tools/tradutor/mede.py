# 7. python mede.py MODELO.npz... Quanto a traducao se parece com a de referencia (chrF), por tipo de texto, e a perda media.
import sys,collections,torch
from modelo import Aluno,go
def grams(s,n): s=s.replace(' ',''); return collections.Counter(s[i:i+n] for i in range(len(s)-n+1))
def chrf(H,Y):
    P=[];Q=[]
    for n in range(1,7):
        m=h=r=0
        for a,b in zip(H,Y): x,y=grams(a,n),grams(b,n); m+=sum((x&y).values()); h+=sum(x.values()); r+=sum(y.values())
        P.append(m/max(1,h)); Q.append(m/max(1,r))
    p,q=sum(P)/6,sum(Q)/6; return 100*5*p*q/(4*p+q)
torch.set_num_threads(2)
V={}
for l in open('val.tsv'): k,e,p=l.rstrip('\n').split('\t'); V.setdefault(k,[]).append((e,p))
for f in sys.argv[1:]:
    m=Aluno(f); o=[]
    for k,L in V.items():
        L=sorted(L,key=lambda x:len(x[0])); H=[]
        with torch.autocast('cpu',torch.bfloat16):
            for i in range(0,len(L),50): H+=go(m,[e for e,_ in L[i:i+50]],False)
        o.append(f'{k} {chrf(H,[p for _,p in L]):.1f}')
    print(f.split("/")[-1],o,flush=True)
