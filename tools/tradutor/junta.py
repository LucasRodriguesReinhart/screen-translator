# 5. O que fica para o treino: o que soa a Brasil. Guarda 300 pares de cada tipo, que o treino nunca ve, para medir.
import os,random
from mar import load,score
from dados import LA,novo
R=random.Random(5)
G=[l.rstrip('\n').split('\t') for l in open('gente.tsv')]; G=[(x[2],novo(x[3])) for x in G if len(x)==4 and float(x[0])>-1.2 and float(x[1])>-.1]
D={}
for l in open('treino.tsv'):
    k,e,p=l.rstrip('\n').split('\t'); D.setdefault(k,[]).append((e,p))
m=load()
for k,q in (('prof',.35),('geral',.2)):
    s=score(m,[p for _,p in D[k]]); c=sorted(s)[int(len(s)*q)]; D[k]=[x for x,v in zip(D[k],s) if v>=c]; print(k,len(D[k]),'corte %.2f'%c)
# frase inteira diferente no numero de sinais e quase sempre legenda desalinhada
G=[(e,p) for e,p in G if .4<len(p)/len(e)<2.2 and e.count('?')==p.count('?') and not LA.search(p)]
for L in (G,D['prof'],D['geral']): R.shuffle(L)
# Numa segunda rodada a prova e a mesma: so assim as notas se comparam.
if os.path.exists('val.tsv'): V=[tuple(l.rstrip('\n').split('\t')) for l in open('val.tsv')]
else:
    V=[('gente',)+x for x in G[:300]]+[('prof',)+x for x in D['prof'][:300]]+[('geral',)+x for x in D['geral'][:300]]
    open('val.tsv','w').writelines('\t'.join(v)+'\n' for v in V)
no={v[1] for v in V}; G=[x for x in G if x[0] not in no]; D={k:[x for x in v if x[0] not in no] for k,v in D.items()}
open('gente2.tsv','w').writelines(e+'\t'+p+'\n' for e,p in G)
open('treino2.tsv','w').writelines('\t'.join((k,)+x)+'\n' for k in D for x in D[k]); print(len(G),{k:len(v) for k,v in D.items()})
