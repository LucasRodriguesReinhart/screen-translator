# 9. python dita.py MODELO.npz SAIDA.tsv PARTE DE MINUTOS. O que o modelo pronto diz, com o vocabulario inteiro, para lista.py saber que palavras
# ele escolheria. Um processo por processador: PARTE vai de 0 a DE-1.
import random,sys,time,torch
from modelo import Aluno,go
torch.set_num_threads(1)
part,of,end=int(sys.argv[3]),int(sys.argv[4]),time.time()+60*float(sys.argv[5])
gente=[l.split('\t')[0] for l in open('gente2.tsv')]; rest=[l.split('\t') for l in open('treino2.tsv')]
kinds=[gente,[e for k,e,_ in rest if k!='geral'],[e for k,e,_ in rest if k=='geral']]
for v in kinds: random.Random(5).shuffle(v)
lines=[e for three in zip(*kinds) for e in three if len(e)<260][part::of]
m=Aluno(sys.argv[1])
with open(sys.argv[2],'w') as out,torch.no_grad(),torch.autocast('cpu',torch.bfloat16):
    for a in range(0,len(lines),2048):
        near=sorted(lines[a:a+2048],key=len)
        for i in range(0,len(near),64):
            if time.time()>end: sys.exit()
            for e,p in zip(near[i:i+64],go(m,near[i:i+64])): out.write(e+'\t'+p+'\n')
