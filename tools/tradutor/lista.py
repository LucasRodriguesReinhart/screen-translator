# 9. python lista.py LISTA.bin SAIDA.bin PARES.tsv... [-- DITAS.tsv...]. O motor so considera, em cada frase, as 8 mil palavras mais usadas e as
# que a lista de atalhos liga as palavras de entrada. A lista da Mozilla nao conhece as falas novas ("cala a boca" para "shut up"): aqui entram
# as ligacoes que faltam. Dos pares (ingles, portugues nas duas ultimas colunas), as que se repetem. Das DITAS, o que o proprio modelo disse
# sem lista nenhuma (dita.py), todas: sem uma palavra que ele escolheria, ele monta outra com os pedacos que sobram ("estou desfazido disso").
import collections,math,struct,sys
import numpy as np
from modelo import sp,calm
MAX=60 # novas por palavra de entrada, tiradas dos pares: a lista cresce pouco, e o motor continua rapido
b=open(sys.argv[1],'rb').read()
magic,check,first,best,nw,nl=struct.unpack_from('<6Q',b,0)
off=np.frombuffer(b,'<u8',nw,48).copy(); L=np.frombuffer(b,'<u4',nl,48+8*nw)
assert 48+8*nw+4*nl==len(b) and off[-1]==nl,'a lista tem outro formato'
S=[set(L[off[i]:off[i+1]].tolist()) for i in range(nw-1)]
common=set(range(8000)) # as mais usadas valem sempre, no motor dos dois aplicativos
N=0; cs=collections.Counter(); ct=collections.Counter(); pair=collections.Counter(); lack=collections.Counter(); tot=collections.Counter(); said=[]; own=False
for f in sys.argv[3:]:
    if f=='--': own=True; continue
    for l in open(f):
        e,p=l.rstrip('\n').split('\t')[-2:]; s=set(sp.encode(calm(e))); t=set(sp.encode(p)); N+=1; cs.update(s); ct.update(t)
        have=common.union(s,*(S[i] for i in s)); tot[own]+=len(t); miss=[y for y in t if y not in have]; lack[own]+=len(miss)
        for y in miss:
            for x in s: pair[x,y]+=1
        if own and miss: said.append((s,miss))
for k in tot: print(('ditas' if k else 'pares')+f': {100*lack[k]/tot[k]:.2f}% das palavras de saida fora da lista')
def pull(x,y): return pair[x,y]*math.log(pair[x,y]*N/(cs[x]*ct[y]))
new=collections.defaultdict(list); k=0
for (x,y),c in pair.items():
    if c>1 and pull(x,y)>4: new[x].append((pull(x,y),y))
for x,v in new.items():
    v.sort(reverse=True)
    for _,y in v[:MAX]: S[x].add(y); k+=1
for s,miss in said:
    for y in miss:
        # A palavra que mais a chama e, se for rara, a segunda tambem: a mesma ideia volta com outras palavras em volta.
        for x in sorted(s,key=lambda x:-pull(x,y))[:2]:
            if y not in S[x]: S[x].add(y); k+=1
out=np.concatenate([np.array(sorted(s),'<u4') for s in S]); off=np.cumsum([0]+[len(s) for s in S]).astype('<u8')
corpo=struct.pack('<4Q',first,best,len(off),len(out))+off.tobytes()+out.tobytes()
size=np.diff(off); print(f'{k} ligacoes novas; a maior lista tem {size.max()}, e a media {size.mean():.0f}')
# A soma de conferencia, a mesma conta do Marian.
h=0
for x in np.frombuffer(corpo,'<u8',len(corpo)//8).tolist(): h=(h^(x+0x9e3779b9+(h<<6&(1<<64)-1)+(h>>2)))&(1<<64)-1
open(sys.argv[2],'wb').write(struct.pack('<QQ',magic,h)+corpo)
