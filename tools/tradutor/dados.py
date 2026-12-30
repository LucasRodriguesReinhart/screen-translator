# 3. Os pares de treino, em treino.tsv: tipo, ingles, portugues. "mao" = escritos por nos (maos.txt) e os que as pessoas mandarem
# (caderno-de-treino*.txt, do que elas permitiram e exportaram); "prof" = do modelo grande; "geral" = noticias, artigos, livros, paginas.
import glob,json,os,re,random
AQUI=os.path.dirname(os.path.abspath(__file__))
from falas import PT,BR,KEEP
import moldes
R=random.Random(11)
MORE=re.compile(r"-(me|te|lhe|lhes|se|nos|o|a|os|as|no|na|lo|la|los|las)\b|\b(gostava|gostavas|gostávamos|raio|raios|chamo-me|foda-se|toda a gente|apetece|apetecia|estar a \w+r|a gente do|cá|ora bem|pá|se calhar|demasiado|imenso|imensa|giro|gira|parvo|parva|malta|puto|bué|chatice|asneira|sr\. dr|casa de banho|mãe natureza|guarda-redes|hás-de|hei-de|nalgum|nalguma|dum|duma|pensei que tivesses|vossemecê|registo|registado|húmido|desporto|planear|planeado|frigorífico|sanita|cancro|esquadra|bebida espirituosa|autoestrada|metro|a pé coxinho|secretária|durante a noite|de certeza|com certeza que|até já|adeus|tens de|temos de|tenho de|tem de|têm de|tinha de|terei de|teremos de|ter de)\b",re.I)
def eu(s): return sum(1 for x in PT.finditer(s) if x.group(0).lower() not in KEEP)+len(MORE.findall(s))
def fix(s):
    s=re.sub(r"\b(tenho|temos|tem|têm|tinha|tínhamos|tinham|terei|teremos|terá|teria|ter|teve|tive) de (?=\w+[aeio]r(-|\b))",r"\1 que ",s,flags=re.I); s=re.sub(r'\bpolícias?\b',lambda m:m[0],s)
    return s
# A escrita de antes do acordo de 2009, que as legendas velhas trazem.
VELHO=dict(zip('idéia assembléia platéia jóia heróico heróica paranóico paranóica vôo enjôo crêem vêem lêem dêem estréia européia geléia colméia bóia jibóia'.split(),'ideia assembleia plateia joia heroico heroica paranoico paranoica voo enjoo creem veem leem deem estreia europeia geleia colmeia boia jiboia'.split()))
VELHO.update({a+'s':b+'s' for a,b in list(VELHO.items()) if a[-1] in 'ao'})
def novo(s):
    s=re.sub(r'\w+',lambda m:(lambda b:(b.capitalize() if m[0][0].isupper() and not m[0].isupper() else b.upper() if m[0].isupper() else b) if b else m[0])(VELHO.get(m[0].lower())),s)
    return re.sub(r'(?<=[qg])ü',"u",s.replace('Pára ','Para ').replace(' pára ',' para '))
# O que ainda denuncia Portugal: "estao a fazer", "para ficares", e palavras de la.
LA=re.compile(r"\b(est|and|fic|continu)\w+( \w+)? a \w+[aei]r\b|\b(para|por|de|sem|até|ao|em) (?!mulheres|lugares|militares|andares)\w+[aei]res\b|\b(sítios?|miúd\w+|raparig\w+|autocarros?|percebes?|chávenas?|malta|gajos?|gajas?)\b|\b(me|te|lhe|nos|o|a) tinha \w+do\b",re.I)
def tidy(s): return re.sub(r'\s+',' ',s.replace('“','"').replace('”','"').replace('’',"'").replace('…','...').replace('. . .','...')).strip()
if __name__=='__main__':
    out=open('treino.tsv','w'); n={}
    def put(k,e,p):
        e,p=tidy(e),novo(tidy(p))
        if k in ('prof','geral') and LA.search(p): return
        if p.endswith('?'): p=re.sub(r'^(\W*)Porque\b',r'\1Por que',p)
        n[k]=n.get(k,0)+1; out.write(f'{k}\t{e}\t{p}\n')
    test=set(l.strip().lower() for l in open(AQUI+'/prova.txt'))
    for l in open(AQUI+'/maos.txt'):
        e,p=l.rstrip('\n').split('|')
        if e.lower() not in test: put('mao',e,p)
    for e,p in moldes.frases(): put('molde',e,p)
    # Do caderno so entra o que a pessoa corrigiu ("c"): o resto e o que o proprio modelo ja diz.
    for f in glob.glob('caderno-de-treino*.txt'):
        for l in open(f):
            x=json.loads(l)
            if x.get('c') and x['de']=='en' and x['para'].startswith('pt'): put('mao',x['o'],x['c'])
    for l in open('prof.tsv'):
        _,near,e,o,b,h=l.rstrip('\n').split('\t'); h=fix(re.sub(r'\s+([,.!?])',r'\1',h)); o=fix(o)
        # A fala do modelo grande; quando ela e de Portugal e a legenda humana nao, fica a humana se as duas dizem o mesmo.
        if eu(o)==0: put('prof',e,o)
        elif eu(h)==0 and float(near)>.5: put('prof',e,h)
    # Geral: noticias, artigos, livros, paginas.
    k=0
    for e,p in zip(open('en.txt'),open('pt.txt')):
        e,p=e.strip(),fix(p.strip()); w=len(e.split())
        if not 2<=w<=45 or R.random()>.13 or eu(p) or not .6<len(p)/len(e)<1.8: continue
        put('geral',e,p); k+=1
        if k>=330000: break
    out.close(); print(n)
