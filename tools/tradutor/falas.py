# 1. Falas de legenda, do corpus publico com que a Mozilla treinou o modelo dela: pares curtos, limpos, sem marcas de Portugal.
# Saida: leg.tsv (marca do Brasil 0 ou 1, ingles, portugues). E uma amostra de
# 4 milhoes de pares de texto geral (noticias, artigos, livros, paginas), linha a linha, em en.txt e pt.txt.
import subprocess,re
U='https://storage.googleapis.com/moz-fx-translations-data--303e-prod-translations-data/corpus/en-pt/retrain_hr_aVKqP2DxQ7m60IRacm5sRg/corpus-align-parallel/corpus.tok-icu.%s.zst'
PT=re.compile(r"\b(tu|ti|teu|tua|teus|tuas|contigo|és|tens|estás|podes|queres|vais|sabes|fazes|deves|vês|dizes|achas|precisas|gostas|pensas|vós|vosso|vossa|vossos|vossas|convosco|connosco|facto|factos|equipa|telemóvel|autocarro|comboio|ecrã|ficheiro|rapariga|raparigas|miúdo|miúdos|miúda|controlo|acção|actual|projecto|direcção|óptimo|eléctrico|bebé|gajo|gajos|pequeno-almoço|está[sv]?-?|polícias|fixe|percebes|percebeu|percebo|liceu|casa de banho|ténis|António|prémio|género|irónico|económico|cómico|cómoda|quilómetros?|te preocupes|sítio|desculpa lá|deita|apanhar?|apanhou|apanhei|carrinha|camião|boleia|telefonema|chávena|sandes|talho|montra|rés-do-chão)\b|\w+(aste|este|iste)s?\b|\bestou a \w+[aei]r\b|\b(está|estão|estava|estavam|estamos|ando|anda|andam|andas|continua|continuam|ficou|fica|ficar) a \w+[aei]r\b|-(te|me|lhe|nos|lhes)\b|-(lo|la|los|las)\b|mos-|\b(si|consigo)\b|\bhá-de\b|\bo (senhor|sr)\b",re.I)
OK=re.compile(r"\w+(este|aste|iste)$")
BR=re.compile(r"\b(você|vocês|cê|tá|pra|pro|cara|caras|garota|garotas|garoto|garotos|celular|ônibus|trem|bebê|time|legal|xícara|banheiro|a gente|né|moça|moço|bunda|droga|polícia|ele está|ela está)\b|\b(estou|está|estão|estava|estavam|estamos) \w+[aei]ndo\b",re.I)
KEEP=set('este deste neste leste oeste teste peste triste existe insiste resiste desiste assiste veste reste celeste faroeste'.split())
def join(s): return s.decode('utf8','ignore').replace(' ','').replace('▁',' ').strip()
def baixa(corte): return [subprocess.Popen(f"curl -s --retry 5 {U%l} | zstd -dc --long=31 | {corte}",shell=True,stdout=subprocess.PIPE,bufsize=1<<22) for l in ('en','pt')]
if __name__=='__main__':
    p=baixa("tail -n +109000001 | head -n 29500000") # as legendas ficam no fim
    n=k=b=0; fo=open('leg.tsv','w')
    for e,t in zip(p[0].stdout,p[1].stdout):
        n+=1
        if len(e)<16 or len(e)>520: continue
        e=join(e); t=join(t)
        if not(6<=len(e)<=170) or not(4<=len(t)<=200): continue
        r=len(t)/len(e)
        if r<.55 or r>1.9: continue
        if any(c in e+t for c in '♪#{}<>|_=\\@') or 'http' in e: continue
        m=[x for x in PT.finditer(t) if x.group(0).lower() not in KEEP]
        if m: continue
        br=bool(BR.search(t)); b+=br
        fo.write(f"{int(br)}\t{e}\t{t}\n"); k+=1
    print(n,k,b)
    for q,f in zip(baixa("head -n 108000000 | awk 'NR%27==7'"),('en.txt','pt.txt')):
        with open(f,'w') as o:
            for l in q.stdout: o.write(join(l)+'\n')
