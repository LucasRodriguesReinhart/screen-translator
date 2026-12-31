# Paginas parecidas com as que se le num celular (1080x2340), com o texto certo de cada balao em verdade.json. Tudo inventado aqui.
import json,random,math,sys
from PIL import Image,ImageDraw,ImageFont,ImageFilter,ImageOps,ImageEnhance
import numpy as np
from skimage import data
F='/home/claude/lab/f/ttf/%s.ttf'
def font(n,s): return ImageFont.truetype(F%n.replace('@','-latin-') if '@' in n else F%n,s)
NAMES=dict(neue='comic-neue-latin-700-normal',neuei='comic-neue-latin-700-italic',relief='comic-relief-latin-700-normal',reliefn='comic-relief-latin-400-normal',hand='patrick-hand-latin-400-normal',kalam='kalam-latin-700-normal',bang='bangers-latin-400-normal',lucky='luckiest-guy-latin-400-normal',marker='permanent-marker-latin-400-normal',turn='walter-turncoat-latin-400-normal',short='short-stack-latin-400-normal',soon='coming-soon-latin-400-normal',arch='architects-daughter-latin-400-normal',anton='anton-latin-400-normal',rob='roboto-latin-400-normal',robm='roboto-latin-500-normal',robb='roboto-latin-700-normal',serif='noto-serif-latin-400-normal',serifb='noto-serif-latin-700-normal',play='playpen-sans-latin-600-normal',carter='carter-one-latin-400-normal',gochi='gochi-hand-latin-400-normal',russo='russo-one-latin-400-normal',bal='balsamiq-sans-latin-700-normal',bali='balsamiq-sans-latin-700-italic',mali='mali-latin-600-normal',boo='boogaloo-latin-400-normal',sri='sriracha-latin-400-normal',cree='creepster-latin-400-normal',osw='oswald-latin-600-normal',ind='indie-flower-latin-400-normal',open='open-sans-latin-400-normal',openb='open-sans-latin-700-normal',mer='merriweather-latin-400-normal',merb='merriweather-latin-700-normal')
W,H=1080,2340
R=random.Random(7)
ART=[data.astronaut(),data.coffee(),data.chelsea(),data.rocket(),data.cat() if hasattr(data,'cat') else data.astronaut()]
def art(i,w,h,tint=None,gray=False,k=5):
    a=Image.fromarray(ART[i%len(ART)]).convert('RGB'); a=ImageOps.fit(a,(w,h),centering=(.5,.3)); a=a.filter(ImageFilter.MedianFilter(7)); a=ImageOps.posterize(a,4).filter(ImageFilter.SMOOTH)
    e=ImageOps.invert(ImageOps.grayscale(a).filter(ImageFilter.FIND_EDGES)).point(lambda v:0 if v<205 else 255).convert('RGB')
    a=Image.blend(a,Image.composite(a,Image.new('RGB',a.size,(20,20,30)),e.convert('L')),.7)
    if tint: a=Image.blend(a,Image.new('RGB',a.size,tint),.35)
    if gray:
        g=ImageOps.grayscale(a); n=np.array(g).astype(int); y,x=np.mgrid[:h,:w]; t=((x%6<3)==(y%6<3))*40-20; g=Image.fromarray(np.clip(n+t*(n<190)*(n>60),0,255).astype('uint8')); a=g.convert('RGB')
    return a
class Page:
    def __init__(s,name,bg=(255,255,255)): s.name=name; s.im=Image.new('RGB',(W,H),bg); s.d=ImageDraw.Draw(s.im); s.t=[]
    def panel(s,x,y,w,h,i,**k): s.im.paste(art(i,w,h,**k),(x,y)); s.d=ImageDraw.Draw(s.im)
    def lines(s,cx,cy,text,f,fill,gap=1.12,stroke=0,sf=None,align='c',kind='fala',angle=0,note=True,x0=None):
        ls=text.split('\n'); asc,desc=f.getmetrics(); lh=int(f.size*gap); hh=lh*len(ls); ww=max(f.getlength(l) for l in ls)
        if angle:
            t=Image.new('RGBA',(int(ww)+80,hh+80),(0,0,0,0)); d=ImageDraw.Draw(t)
            for n,l in enumerate(ls): d.text((t.width/2,40+n*lh+lh/2),l,font=f,fill=fill,anchor='mm',stroke_width=stroke,stroke_fill=sf)
            t=t.rotate(angle,expand=True,resample=Image.BICUBIC); s.im.paste(t,(int(cx-t.width/2),int(cy-t.height/2)),t); s.d=ImageDraw.Draw(s.im)
        else:
            for n,l in enumerate(ls):
                y=cy-hh/2+n*lh+lh/2
                if align=='c': s.d.text((cx,y),l,font=f,fill=fill,anchor='mm',stroke_width=stroke,stroke_fill=sf)
                else: s.d.text((x0,y),l,font=f,fill=fill,anchor='lm',stroke_width=stroke,stroke_fill=sf)
        tall=hh-max(0,lh-int(f.size*1.25)); b=(cx-ww/2 if align=='c' else x0,cy-tall/2,ww,tall)
        if note: s.t.append(dict(text=text.replace('-\n','').replace('\n',' '),lines=len(ls),box=[int(v) for v in b],kind=kind))
        return b
    def balloon(s,cx,cy,text,f,fill=(255,255,255),ink=(0,0,0),line=(0,0,0),shape='oval',tail=None,gap=1.12,pad=None,**k):
        ls=text.split('\n'); lh=int(f.size*gap); hh=lh*len(ls); ww=max(f.getlength(l) for l in ls); p=pad or f.size*.9
        rx=ww/2*1.2+p; ry=hh/2*1.25+p; o=5
        if tail: s.d.polygon([(cx-26,cy+ry*.6),(cx+26,cy+ry*.6),tail],fill=fill,outline=line)
        if shape=='oval': s.d.ellipse((cx-rx,cy-ry,cx+rx,cy+ry),fill=fill,outline=line,width=o)
        elif shape=='box': s.d.rectangle((cx-ww/2-p,cy-hh/2-p*.7,cx+ww/2+p,cy+hh/2+p*.7),fill=fill,outline=line,width=o)
        elif shape=='round': s.d.rounded_rectangle((cx-ww/2-p,cy-hh/2-p*.8,cx+ww/2+p,cy+hh/2+p*.8),radius=int(p*1.3),fill=fill,outline=line,width=o)
        elif shape=='spike':
            q=[]; n=26
            for i in range(n*2):
                a=math.pi*i/n; r=1.34 if i%2 else 1.02; r*=R.uniform(.93,1.07); q.append((cx+rx*r*math.cos(a),cy+ry*r*math.sin(a)))
            s.d.polygon(q,fill=fill,outline=line); s.d.line(q+[q[0]],fill=line,width=o)
        s.lines(cx,cy,text,f,ink,gap,**k)
    def save(s,q=82,small=None):
        im=s.im
        if small: im=im.resize((small,H*small//W),Image.LANCZOS)
        im.save(f'{OUT}/{s.name}.jpg',quality=q); im=Image.open(f'{OUT}/{s.name}.jpg').convert('RGB')
        if small: im=im.resize((W,H),Image.BICUBIC); im.save(f'{OUT}/{s.name}.jpg',quality=92)
        ALL[s.name]=s.t
    def bars(s,dark=False):
        c=(18,18,20) if dark else (255,255,255); i=(230,230,230) if dark else (40,40,40)
        s.d.rectangle((0,0,W,170),fill=c); f=font(NAMES['robm'],34); s.d.text((40,28),'14:32',font=f,fill=i); g=font(NAMES['rob'],38)
        s.d.rounded_rectangle((90,82,870,156),radius=37,fill=(45,45,50) if dark else (238,240,243)); s.d.text((130,97),'manhwalivre.net/ler/cap-12',font=g,fill=i); s.t.append(dict(text='manhwalivre.net/ler/cap-12',lines=1,box=[130,97,500,40],kind='url'))
def n(k,s): return font(NAMES[k],s)
OUT=sys.argv[1]; ALL={}
# 1 baloes brancos comuns, maiusculas
p=Page('01-comum'); p.panel(0,170,W,1000,0); p.panel(0,1230,W,1110,1); p.bars()
p.balloon(300,360,"WHERE HAVE\nYOU BEEN?\nI LOOKED FOR\nYOU ALL NIGHT!",n('neue',40),tail=(420,620)); p.balloon(820,640,"I'M FINE.\nIT'S JUST\nA SCRATCH.",n('neue',40)); p.balloon(760,1010,"HUH?",n('neue',44))
p.balloon(310,1450,"YOU'RE STILL\nAN E-RANK,\nAREN'T YOU?",n('relief',38)); p.balloon(790,1720,"SO WHAT\nIF I AM?",n('relief',38)); p.balloon(330,2050,"THERE'S NO WAY\nI'D LOSE TO\nSOMEONE LIKE\nYOU.",n('relief',38)); p.balloon(860,2110,"TCH.",n('relief',40)); p.save()
# 2 baloes pretos, grito, tremido
p=Page('02-grito',(12,12,16)); p.panel(0,170,W,1500,3,tint=(60,0,60)); p.bars(True)
p.balloon(560,420,"GET AWAY\nFROM HER!!",n('lucky',84),shape='spike'); p.balloon(320,960,"YOU SHOULD\nHAVE STAYED\nIN THE GATE,\nHUMAN...",n('turn',40),fill=(8,8,12),ink=(255,255,255),line=(180,30,30)); p.balloon(800,1300,"W-WAIT!\nPLEASE\nSPARE ME!",n('neuei',44)); 
p.lines(540,1850,"THAT DAY, I MADE A PROMISE\nI COULD NEVER TAKE BACK.",n('neue',44),(255,255,255)); p.lines(540,2150,"DAMN IT...",n('neuei',40),(200,200,200)); p.save()
# 3 janelas de sistema
p=Page('03-sistema',(6,8,20)); p.panel(0,170,W,2170,3,tint=(0,10,60)); p.bars(True)
def window(y,h,title,body,f=36):
    a=Image.new('RGBA',(920,h),(10,40,90,205)); d=ImageDraw.Draw(a); d.rectangle((0,0,919,h-1),outline=(90,200,255,255),width=4); d.rectangle((10,10,909,h-11),outline=(90,200,255,120),width=2); p.im.paste(a,(80,y),a); p.d=ImageDraw.Draw(p.im)
    if title: p.lines(540,y+70,title,n('russo',46),(150,225,255),kind='titulo')
    p.lines(540,y+h/2+(45 if title else 0),body,n('robm',f),(235,248,255),1.45,kind='sistema')
window(300,420,"QUEST INFO","DAILY QUEST: STRENGTH TRAINING\nHAS ARRIVED.\nFAILURE TO COMPLETE IT WILL\nRESULT IN A PENALTY."); window(860,200,None,"[YOU HAVE LEVELED UP!]",44); window(1200,320,None,"YOU HAVE ACQUIRED THE\nQUALIFICATIONS TO BE A PLAYER.\nWILL YOU ACCEPT?",38)
p.lines(330,1720,"YES",n('russo',44),(150,225,255),kind='botao'); p.lines(750,1720,"NO",n('russo',44),(150,225,255),kind='botao'); p.balloon(540,2020,"COULD IT BE...\nTHAT I'M THE\nONLY ONE WHO\nCAN SEE THIS?",n('neue',40)); p.save()
# 4 narracao direto no desenho com contorno
p=Page('04-narracao'); p.panel(0,170,W,2170,1); p.bars()
p.lines(540,420,"IT'S BEEN TEN YEARS SINCE\nTHE GATES FIRST APPEARED.",n('neue',46),(255,255,255),stroke=6,sf=(0,0,0),kind='narracao'); p.lines(330,980,"AND YET\nNOTHING HAS\nCHANGED.",n('kalam',50),(0,0,0),stroke=6,sf=(255,255,255),kind='narracao'); p.lines(720,1500,"MY NAME IS SEO-JUN.",n('neue',42),(255,255,255),stroke=5,sf=(20,20,60),kind='narracao')
p.balloon(400,1880,"HYUNG, WHAT\nARE WE GOING\nTO DO?",n('neue',40),shape='round'); p.lines(830,2140,"BOOM!",n('bang',170),(255,220,60),stroke=12,sf=(160,20,0),kind='som',angle=12); p.save()
# 5 letra miuda e imagem ruim
p=Page('05-miudo'); p.panel(30,190,1020,700,0); p.panel(30,930,500,680,4); p.panel(550,930,500,680,1); p.panel(30,1650,1020,660,3); p.bars()
p.balloon(270,360,"MY LADY, THE DUKE\nHAS ARRIVED.",n('neue',27)); p.balloon(820,520,"ALREADY? TELL HIM\nI'M NOT FEELING\nWELL TODAY.",n('neue',27)); p.balloon(280,1090,"I'VE BEEN REBORN\nAS THE VILLAINESS\nIN A NOVEL I READ\nBEFORE I DIED.",n('neue',25)); p.balloon(800,1420,"THIS TIME,\nI WON'T LET\nTHEM USE ME.",n('neue',26)); p.balloon(300,1830,"THE NORTHERN DUKE IS\nSAID TO BE A MONSTER\nON THE BATTLEFIELD.",n('neue',26)); p.balloon(830,2150,"...I SEE.",n('neue',26)); p.save(60,640)
# 6 letra de mao, minusculas
p=Page('06-mao',(255,250,245)); p.panel(0,170,W,900,4); p.panel(0,1150,W,1190,0); p.bars()
p.balloon(320,420,"Wait, are you\nserious right\nnow?",n('hand',50),shape='round'); p.balloon(780,800,"I never said\nI liked him!",n('gochi',52)); p.balloon(300,1400,"Mother is in the\nhospital and we're\nout of money.",n('arch',38)); p.balloon(800,1700,"Leave it\nto me!",n('kalam',50)); p.lines(300,1960,"(he's so annoying...)",n('soon',36),(20,20,20),stroke=5,sf=(255,255,255),kind='aparte'); p.balloon(720,2160,"See you tomorrow\nat school!",n('short',36),shape='round'); p.save()
# 7 baloes colados, duplos e na beira
p=Page('07-colados'); p.panel(0,170,W,1080,1); p.panel(0,1300,W,1040,0); p.bars()
p.balloon(330,400,"THE GUILD MASTER\nWANTS TO SEE YOU.",n('neue',38)); p.balloon(560,590,"NOW.",n('neue',42)); p.balloon(210,900,"WHY ARE\nYOU\nCRYING?",n('neue',40),shape='oval'); p.balloon(830,880,"IT'S NONE\nOF YOUR\nBUSINESS.",n('neue',40)); p.balloon(860,1110,"GO HOME.",n('neue',40)); p.balloon(300,1500,"YOU SAVED\nMY LIFE.",n('relief',40)); p.balloon(470,1690,"I OWE\nYOU ONE.",n('relief',40)); p.balloon(840,1960,"KNOCK\nIT OFF.",n('relief',42)); p.balloon(280,2300,"STAY BACK!\nIT'S A TRAP!",n('relief',40)); p.save()
# 8 manga preto e branco
p=Page('08-manga'); p.panel(30,200,1020,640,0,gray=True); p.panel(30,870,500,700,4,gray=True); p.panel(560,870,490,700,3,gray=True); p.panel(30,1600,1020,710,1,gray=True); p.bars()
for a in ((30,200,1050,840),(30,870,530,1570),(560,870,1050,1570),(30,1600,1050,2310)): p.d.rectangle(a,outline=(0,0,0),width=6)
p.balloon(880,400,"DID YOU\nREALLY\nTHINK YOU\nCOULD GET\nAWAY\nWITH IT?",n('neue',32)); p.balloon(180,330,"HE TOOK\nTHE BAIT.",n('neue',32)); p.balloon(170,1060,"SORRY,\nI OVER-\nSLEPT.",n('neue',34)); p.balloon(920,1090,"YOU'RE\nLATE.",n('neue',34)); p.balloon(690,1450,"WHAT DO YOU\nTAKE ME FOR?",n('neue',32)); p.balloon(840,1800,"IS THAT ALL\nYOU'VE GOT?",n('neue',36),shape='spike'); p.balloon(230,2150,"THE SWORD IS\nREACTING TO\nHIS BLOOD.",n('neue',34),shape='box'); p.save()
# 9 rede social com titulos, telefone em portugues
def ui(p,x,y,t,k='rob',s=34,c=(110,110,115),kind='menu'): p.lines(0,y,t,n(k,s),c,1.3,align='l',x0=x,kind=kind)
p=Page('09-posts',(244,245,247)); p.d.rectangle((0,0,W,190),fill=(255,255,255)); ui(p,60,60,'14:32','robm',34,(30,30,30)); ui(p,60,140,'Início','robb',50,(20,20,20)); ui(p,720,140,'Pesquisar'); 
y=220
for who,when,title,body in (("r/manhwa","há 3 h","Season 2 release date confirmed",None),("r/pics","há 5 h","Homemade ramen from scratch","Took me two days, but the broth\nwas worth it."),("r/news","há 1 h","Breaking: Strong earthquake hits\nnorthern Japan",None),("r/books","há 8 h","10 books everyone should read\nbefore turning 30","Number four completely changed the way\nI see my own family."),("r/gaming","há 2 h","Top 5 hidden gems on Steam",None)):
    nl=title.count('\n')+1; bl=body.count('\n')+1 if body else 0; hh=230+nl*62+bl*50; p.d.rectangle((0,y,W,y+hh),fill=(255,255,255)); p.d.ellipse((40,y+30,96,y+86),fill=(R.randrange(255),120,200)); ui(p,116,y+58,who+' • '+when,'rob',32); ui(p,40,y+100+nl*31,title,'robb',46,(20,22,26),'titulo')
    if body: ui(p,40,y+115+nl*62+bl*25,body,'rob',36,(60,62,66),'texto')
    ui(p,60,y+hh-50,'Curtir'); ui(p,330,y+hh-50,'Comentar'); ui(p,680,y+hh-50,'Compartilhar'); y+=hh+16
p.save(92)
# 10 rede social escura e texto dentro das fotos
p=Page('10-imagens',(0,0,0)); ui(p,60,60,'14:32','robm',34,(240,240,240)); ui(p,60,130,'Para você','robb',46,(255,255,255)); p.panel(0,190,W,900,2)
p.lines(540,290,"WHEN YOU SAY ONE MORE EPISODE",n('anton',64),(255,255,255),stroke=6,sf=(0,0,0),kind='meme'); p.lines(540,1000,"AND SUDDENLY IT'S 5 AM",n('anton',70),(255,255,255),stroke=6,sf=(0,0,0),kind='meme'); ui(p,40,1140,'Curtido por ana e outras pessoas','robm',34,(240,240,240)); ui(p,40,1195,'maya  Story of my life','rob',36,(240,240,240),'texto')
a=art(3,W,900); g=Image.new('L',(W,900)); g.putdata([int(210*max(0,(yy-350)/550)) for yy in range(900) for _ in range(W)]); a.paste(Image.new('RGB',a.size,(0,0,0)),(0,0),g); p.im.paste(a,(0,1260)); p.d=ImageDraw.Draw(p.im)
p.lines(0,1890,"NASA reveals stunning images\nof Jupiter",n('serifb',62),(255,255,255),1.25,align='l',x0=50,kind='titulo'); p.lines(0,2060,"The photos took eleven years to arrive.",n('rob',40),(225,225,225),align='l',x0=50,kind='texto'); ui(p,40,2220,'Curtir','rob',34,(200,200,200)); ui(p,330,2220,'Enviar','rob',34,(200,200,200)); p.save(85)
# 11 quadrinho colorido americano: caixas amarelas, letra apertada
p=Page('11-caixas'); p.panel(0,170,W,1080,0,tint=(120,20,20)); p.panel(0,1280,W,1060,3,tint=(0,60,60)); p.bars()
p.balloon(330,300,"MEANWHILE, ON THE\nOTHER SIDE OF TOWN...",n('neuei',36),fill=(255,236,150),shape='box',gap=1.02); p.balloon(760,620,"EVERYONE, GET\nDOWN! THE WHOLE\nBUILDING IS\nCOMING APART!",n('neue',38),gap=1.0); p.balloon(280,1010,"MY HEAD\nIS KILLING\nME...",n('neue',36),gap=1.0); p.balloon(760,1430,"LONG TIME\nNO SEE,\nOLD FRIEND.",n('neue',38),gap=1.0); p.balloon(330,1780,"HOLD ON... SOMETHING'S\nNOT RIGHT.",n('neue',36),gap=1.0); p.balloon(740,2130,"I'LL TAKE IT\nFROM HERE.",n('neue',40),gap=1.0); p.save()
# 12 inclinado, colorido, degrade
p=Page('12-estilo'); p.panel(0,170,W,2170,4,tint=(200,120,220)); p.bars()
def grad(cx,cy,text,f,c1,c2,ink):
    ww=max(f.getlength(l) for l in text.split('\n')); w=int(ww*1.35+120); h=int(f.size*1.15*len(text.split('\n'))*1.5+110); b=Image.new('RGB',(w,h)); b.putdata([tuple(int(c1[k]+(c2[k]-c1[k])*yy/h) for k in range(3)) for yy in range(h) for _ in range(w)]); m=Image.new('L',(w,h)); ImageDraw.Draw(m).ellipse((0,0,w-1,h-1),fill=255); m=m.filter(ImageFilter.GaussianBlur(7)); p.im.paste(b,(int(cx-w/2),int(cy-h/2)),m); p.d=ImageDraw.Draw(p.im); p.lines(cx,cy,text,f,ink)
grad(330,420,"I LIKE YOU.\nI ALWAYS HAVE.",n('play',42),(255,220,235),(255,170,205),(120,20,70)); grad(770,800,"...WHAT DID\nYOU JUST SAY?",n('play',40),(225,240,255),(150,190,250),(20,40,110)); p.lines(300,1180,"ARE YOU PICKING\nA FIGHT WITH ME?!",n('marker',54),(255,255,255),stroke=8,sf=(180,0,30),angle=8,kind='grito'); p.balloon(780,1500,"LET GO\nOF ME!",n('bang',80)); p.balloon(330,1830,"THAT BASTARD IS\nSTRONGER THAN\nHE LOOKS.",n('carter',38)); p.lines(720,2150,"HOW DARE YOU LAY A HAND\nON THE YOUNG MASTER!",n('neuei',44),(255,60,60),stroke=6,sf=(255,255,255),angle=-6,kind='grito'); p.save()
# As oito daqui em diante foram feitas depois de o programa acertar todas as de cima, com outras letras e outros assuntos, para ver se ele so tinha
# decorado as primeiras.
def ui2(p,x,y,t,f,c=(110,110,115),kind='menu',gap=1.3): p.lines(0,y,t,f,c,gap,align='l',x0=x,kind=kind)
# 13 webtoon branco com vaos largos, baloes atravessando o quadro, um balao duplo e um cortado em cima e embaixo
p=Page('13-webtoon'); p.panel(120,330,840,560,2); p.panel(0,1180,W,620,3); p.panel(200,2010,680,330,0)
p.balloon(420,60,"...AND THAT'S WHY\nYOU CAN NEVER\nGO BACK THERE.",n('bal',40)); p.balloon(800,560,"UNDERSTOOD.",n('bal',38)); p.balloon(170,850,"BUT WHAT ABOUT\nMY SISTER?\nSHE'S STILL\nINSIDE!",n('bali',38))
p.balloon(700,1210,"WE'LL FIND HER.\nI GIVE YOU\nMY WORD.",n('bal',40)); p.balloon(840,1390,"SO TRUST ME,\nOKAY?",n('bal',40)); p.balloon(330,1690,"YOU ALWAYS\nSAY THAT...",n('bal',34)); p.lines(540,1920,"BUT THIS TIME, I WANTED TO BELIEVE HIM.",n('sri',40),(40,40,40),kind='narracao'); p.balloon(540,2290,"LET'S MOVE\nBEFORE THE SUN\nGOES DOWN.",n('bal',40)); p.save()
# 14 rede de textos curtos, toda em ingles
p=Page('14-curtas',(255,255,255)); ui2(p,60,60,'9:41',n('robm',34),(20,20,20)); y=130
for who,at,body in (("Nora Bell","@norabell · 2h","I finally finished the book and\nI don't know what to do with\nmyself now."),("Daily Science","@dailysci · 4h","Octopuses have three hearts, and two\nof them stop beating when they swim."),("Theo","@theo_draws · 6h","New comic page is up! This one took\nme three weeks. Link in bio."),("The Weather Desk","@weatherdesk · 7h","Heavy rain expected tomorrow. If you\nlive near the river, please move your\ncar tonight."),("Mira","@mira.reads · 9h","unpopular opinion: the villain\nwas right the whole time")):
    p.d.line((0,y,W,y),fill=(230,230,232),width=2); p.d.ellipse((40,y+36,136,y+132),fill=(R.randrange(255),150,170)); ui2(p,164,y+62,who,n('openb',36),(15,20,25),'nome'); ui2(p,164+int(n('openb',36).getlength(who))+16,y+62,at,n('open',34),(95,105,115),'nome')
    k=body.count('\n')+1; ui2(p,164,y+100+k*27,body,n('open',38),(15,20,25),'texto',1.42)
    for j,t in enumerate(('12','48','302')): ui2(p,200+j*280,y+140+k*54,t,n('open',30),(95,105,115))
    y+=200+k*54
ui2(p,60,y+50,"Who to follow",n('openb',44),(15,20,25),'titulo'); ui2(p,60,y+140,"Show more",n('open',36),(29,120,220),'botao'); p.save(90)
# 15 lista de videos
p=Page('15-videos',(15,15,15)); ui2(p,60,60,'9:41',n('robm',34),(240,240,240)); y=110
for i,(t,sub,d) in enumerate((("I Survived 7 Days in the World's\nSmallest House","Max Rivera · 3.2M views · 2 days ago","18:24"),("Why Nobody Lives on This Island","Lost Places · 890K views · 1 year ago","11:07"),("How to fix a leaky faucet in\nfive minutes","Home Basics · 45K views · 3 weeks ago","5:12"))):
    p.panel(0,y,W,520,i); p.d.rounded_rectangle((930,y+450,1050,y+505),radius=8,fill=(0,0,0)); ui2(p,942,y+477,d,n('robm',32),(255,255,255)); p.d.ellipse((30,y+550,110,y+630),fill=(120,R.randrange(255),200)); k=t.count('\n')+1
    if i==0: p.lines(400,y+380,"DAY 5",n('osw',150),(255,235,60),stroke=12,sf=(0,0,0),kind='som')
    ui2(p,136,y+550+k*28,t,n('robm',44),(241,241,241),'titulo'); ui2(p,136,y+580+k*58,sub,n('rob',32),(170,170,170),'texto'); y+=640+k*58
p.save(85)
# 16 livro escuro, letra com serifa
p=Page('16-livro',(24,24,26)); ui2(p,60,60,'9:41',n('robm',34),(150,150,150)); p.lines(540,230,"CHAPTER TWELVE",n('mer',34),(150,145,135),kind='titulo'); p.lines(540,330,"The Empty Station",n('merb',62),(225,220,210),kind='titulo')
y=470
for body in ("The last train had left an hour ago, and\nstill she sat on the bench with the small\nsuitcase on her knees.","\"Are you waiting for someone?\" asked the\nstationmaster. He had already turned off half\nof the lights.","\"I was,\" she said. \"I think I have been waiting\nfor the wrong person all my life.\"","He did not know what to say to that, so he\nsat down beside her and offered her the\nother half of his sandwich. Outside, the snow\ncovered the tracks one by one, until nobody\ncould have said where they led.","It was a good sandwich."):
    k=body.count('\n')+1; hh=k*66; ui2(p,70,y+hh/2,body,n('mer',41),(205,200,190),'texto',66/41); y+=hh+46
p.lines(540,2270,"Page 143 of 310",n('mer',28),(120,118,110),kind='menu'); p.save(90)
# 17 conversa
p=Page('17-conversa',(236,229,221)); p.d.rectangle((0,0,W,200),fill=(0,95,84)); ui2(p,60,50,'9:41',n('robm',34),(255,255,255)); ui2(p,150,135,'Grandma Rose',n('robm',46),(255,255,255),'nome'); y=250
for me,t in ((0,"Hi sweetheart, are you coming\nfor dinner on Sunday?"),(1,"Of course! What should I bring?"),(0,"Just yourself 🙂".replace(' 🙂','.')),(0,"And maybe some bread, the good one\nfrom the bakery near your place"),(1,"Got it. I'll be there around six."),(0,"Your grandfather wants to know if you\nstill have his fishing rod"),(1,"Oops... I was hoping he forgot"),(0,"He never forgets anything about\nfishing, only birthdays!")):
    f=n('rob',42); k=t.count('\n')+1; w=int(max(f.getlength(l) for l in t.split('\n')))+70; hh=k*56+80; x=W-40-w if me else 40; p.d.rounded_rectangle((x,y,x+w,y+hh),radius=26,fill=(217,253,211) if me else (255,255,255)); ui2(p,x+34,y+22+k*28,t,f,(17,27,33),'texto'); ui2(p,x+w-110,y+hh-26,'18:%02d'%(10+y%49),n('rob',26),(120,130,135)); y+=hh+22
p.save(90)
# 18 fantasia escura: balao preto de letra vermelha, balao transparente, letra de terror
p=Page('18-sombras',(5,5,8)); p.panel(0,170,W,2170,3,tint=(30,0,40)); p.bars(True)
p.balloon(330,430,"WHO DARES TO\nWAKE ME FROM\nMY SLUMBER?",n('cree',60),fill=(6,4,8),ink=(230,30,40),line=(230,30,40)); 
a=Image.new('RGBA',(W,H),(0,0,0,0)); d=ImageDraw.Draw(a); d.ellipse((530,740,1050,1040),fill=(255,255,255,185)); p.im.paste(a,(0,0),a); p.d=ImageDraw.Draw(p.im); p.lines(790,890,"MASTER, WE SHOULD\nLEAVE THIS PLACE\nAT ONCE.",n('boo',48),(10,10,20))
p.lines(300,1260,"RUN!",n('bang',190),(255,70,40),stroke=10,sf=(255,240,200),angle=-9,kind='som'); p.balloon(740,1560,"TOO LATE.",n('cree',66),fill=(6,4,8),ink=(230,30,40),line=(230,30,40)); p.lines(540,1900,"The door behind us had never been there.",n('ind',50),(235,235,245),stroke=4,sf=(20,10,40),kind='narracao'); p.balloon(560,2150,"I'VE GOT A BAD\nFEELING ABOUT THIS.",n('boo',46),fill=(235,235,240)); p.save()
# 19 imagem ruim de verdade: 480 de largura e muito comprimida
p=Page('19-ruim'); p.panel(0,170,W,1060,2); p.panel(0,1290,W,1050,1); p.bars()
p.balloon(310,390,"THE KING IS\nDEAD. LONG LIVE\nTHE QUEEN.",n('mali',42)); p.balloon(780,700,"YOU POISONED\nHIM, DIDN'T YOU?",n('mali',38)); p.balloon(300,1040,"CAREFUL WITH\nYOUR WORDS.",n('mali',40)); p.balloon(720,1480,"GUARDS!\nSEIZE HIM!",n('mali',56),shape='spike'); p.balloon(330,1860,"I HAVE SERVED\nTHIS FAMILY FOR\nTHIRTY YEARS!",n('mali',38)); p.balloon(800,2140,"AND NOT ONE\nDAY MORE.",n('mali',40)); p.save(45,480)
# 20 fala comum com minusculas, balao com sombra e letra fina
p=Page('20-leve',(252,250,255)); p.panel(60,240,960,860,0,tint=(255,220,230)); p.panel(60,1200,960,1000,4,tint=(220,230,255)); p.bars()
for cx,cy,t in ((330,420,"Do you remember\nthe day we met?"),(760,880,"It was raining, and you\nlent me your umbrella."),(320,1330,"You never\ngave it back."),(760,1640,"I was waiting for\nan excuse to\nsee you again."),(380,2060,"...That's so unfair.")):
    s=Image.new('RGBA',(W,H),(0,0,0,0)); f=n('reliefn',40); d=ImageDraw.Draw(s); ls=t.split('\n'); ww=max(f.getlength(l) for l in ls)/2*1.2+50; hh=len(ls)*46/2*1.25+46; d.ellipse((cx-ww+8,cy-hh+12,cx+ww+8,cy+hh+12),fill=(60,40,80,120)); s=s.filter(ImageFilter.GaussianBlur(10)); p.im.paste(s,(0,0),s); p.d=ImageDraw.Draw(p.im); p.d.ellipse((cx-ww,cy-hh,cx+ww,cy+hh),fill=(255,255,255)); p.lines(cx,cy,t,f,(70,60,80))
p.save()
# E mais seis, feitas depois de acertar tambem as oito de cima: noticia, forum, jogo, romance com janelas de sistema, historia com etiquetas e tirinha.
def label(p,cx,cy,t,f,ink,back,kind='texto',gap=1.5,pad=22,r=14):
    ls=t.split('\n'); lh=int(f.size*gap); hh=lh*len(ls)
    for i,l in enumerate(ls):
        w=f.getlength(l)/2+pad; y=cy-hh/2+i*lh; p.d.rounded_rectangle((cx-w,y+2,cx+w,y+lh+2),radius=r,fill=back)
    p.lines(cx,cy,t,f,ink,gap,kind=kind)
# 21 noticia
p=Page('21-noticia',(255,255,255)); ui2(p,60,60,'9:41',n('robm',34),(20,20,20)); p.d.line((0,150,W,150),fill=(220,220,220),width=2); ui2(p,50,215,"SCIENCE",n('openb',30),(190,30,45),'texto')
ui2(p,50,390,"Scientists Discover a River\nHidden Two Miles Beneath\nthe Antarctic Ice",n('merb',62),(15,15,15),'titulo',1.3); ui2(p,50,570,"The water has not seen sunlight for\nmore than a million years.",n('open',40),(90,90,95),'texto',1.4); ui2(p,50,670,"By Anna Reyes  |  5 min read",n('open',30),(120,120,125),'menu')
p.panel(0,720,W,600,1); ui2(p,50,1355,"The drilling camp at sunrise. Photo: Leo Marsh",n('open',28),(120,120,125),'texto'); y=1420
for body in ("For decades, researchers believed that\nnothing could survive under so much ice.\nLast winter, a small team proved them wrong.","\"We heard it before we saw it,\" said Marsh,\nwho led the expedition. \"It sounded like\nrain falling inside a cathedral.\""): k=body.count('\n')+1; hh=k*64; ui2(p,50,y+hh/2,body,n('mer',40),(35,35,38),'texto',1.6); y+=hh+44
p.d.rectangle((50,y+10,58,y+150),fill=(190,30,45)); ui2(p,90,y+80,"What else is waiting for us\ndown there?",n('merb',46),(35,35,38),'texto',1.4); label(p,540,y+260,"Subscribe to keep reading",n('openb',38),(255,255,255),(190,30,45),'botao',2.2,60,40); p.save(88)
# 22 forum escuro com respostas dentro de respostas
p=Page('22-forum',(11,20,22)); ui2(p,60,60,'9:41',n('robm',34),(235,235,235)); ui2(p,40,150,"u/oldreader • 5h",n('robm',32),(140,155,160),'nome'); ui2(p,40,250,"My neighbor has been stealing my\nWi-Fi, so I renamed the network",n('robb',48),(235,240,242),'titulo',1.3)
ui2(p,40,470,"It now says \"I can see what you watch\".\nThis morning he left a cake at my door\nand won't look me in the eyes. Should I\ntell him the truth?",n('rob',40),(200,210,214),'texto',1.4); ui2(p,60,640,"2.3K",n('robm',32),(200,210,214)); ui2(p,300,640,"418 comments",n('robm',32),(200,210,214),'texto'); ui2(p,800,640,"Share",n('robm',32),(200,210,214),'botao'); p.d.rectangle((0,700,W,712),fill=(0,0,0)); ui2(p,40,760,"Sort by: Best",n('robm',32),(140,155,160),'botao'); y=820
for lv,who,t in ((0,"u/tinyviolin • 4h","Never tell him. You get free cake now."),(1,"u/oldreader • 4h","It was a really good cake, to be fair."),(2,"u/mossandstone • 3h","Then rename it again and see if\nyou get cookies."),(0,"u/kdramafan • 2h","Plot twist: he bakes for everyone and\nhas no idea what you are talking about."),(1,"u/notalawyer • 1h","This is how the best friendships start.\nInvite him over for coffee."),(0,"u/quietstorm • 12m","I tried this once. My neighbor changed\nhis own network to \"No you can't\".")):
    x=40+lv*56; k=t.count('\n')+1; hh=74+k*54
    for j in range(lv): p.d.line((40+j*56+10,y,40+j*56+10,y+hh),fill=(50,65,70),width=3)
    ui2(p,x,y+24,who,n('robm',30),(140,155,160),'nome'); ui2(p,x,y+60+k*27,t,n('rob',38),(215,223,226),'texto',1.42); ui2(p,x,y+hh+26,"Reply",n('robm',28),(140,155,160),'botao'); y+=hh+80
p.save(90)
# 23 jogo de celular: caixa de fala transparente, missao, aviso de comando
p=Page('23-jogo',(30,40,30)); p.im.paste(ImageEnhance.Brightness(art(3,W,H,tint=(40,90,50))).enhance(1.15),(0,0)); p.d=ImageDraw.Draw(p.im)
def glass(x,y,w,h,c,r=24):
    a=Image.new('RGBA',(w,h),(0,0,0,0)); ImageDraw.Draw(a).rounded_rectangle((0,0,w-1,h-1),radius=r,fill=c); p.im.paste(a,(x,y),a); p.d=ImageDraw.Draw(p.im)
glass(560,120,480,190,(0,0,0,130)); ui2(p,590,170,"MAIN QUEST",n('osw',34),(255,205,90),'titulo'); ui2(p,590,245,"Find the healer before\nthe moon rises",n('open',34),(255,255,255),'texto',1.35); p.lines(540,560,"The Whispering Forest",n('merb',66),(255,255,255),stroke=3,sf=(20,30,20),kind='titulo')
p.lines(330,980,"-248",n('osw',80),(255,90,60),stroke=6,sf=(255,255,255),kind='som'); p.lines(720,1130,"CRITICAL HIT!",n('russo',64),(255,220,60),stroke=6,sf=(120,30,0),kind='grito'); glass(240,1400,600,96,(0,0,0,150),48); p.lines(540,1448,"Hold to climb",n('openb',40),(255,255,255),kind='botao')
glass(40,1700,1000,430,(12,16,28,215)); glass(80,1660,330,80,(200,150,60,255),16); p.lines(245,1700,"Elder Mara",n('merb',38),(30,20,5),kind='nome'); ui2(p,90,1880,"You carry your father's sword, but not\nhis anger. Good. The forest does not\nopen its doors to angry men.",n('mer',42),(245,240,228),'fala',1.55); ui2(p,780,2075,"Continue",n('openb',34),(255,205,90),'botao'); label(p,250,2230,"I need your help.",n('openb',36),(255,255,255),(60,80,120),'botao',2.2,50,20); label(p,770,2230,"Who told you that?",n('openb',36),(255,255,255),(60,80,120),'botao',2.2,50,20); p.save(86)
# 24 romance da web, folha sepia, com janelas de sistema no meio
p=Page('24-romance',(244,236,216)); ui2(p,60,60,'9:41',n('robm',34),(90,75,55)); p.lines(540,190,"Chapter 87: The Weakest Hero",n('serifb',54),(60,45,30),kind='titulo'); y=280
for k0,body in ((0,"The dungeon shook. Dust fell from the\nceiling, and somewhere in the dark, a\nthousand eyes opened at once."),(0,"Kai didn't run. He was too tired to run."),(1,"[Ding! You have been noticed by the\nDungeon Master.]"),(0,"'Great,' he thought. 'As if my day couldn't\nget any worse.'"),(1,"[Hidden quest unlocked: Survive for ten\nminutes. Reward: ???]"),(0,"\"Ten minutes?\" He laughed until his ribs\nhurt. \"I couldn't even survive high school!\""),(0,"Then the first pair of eyes blinked, and\nthe laughter died in his throat."),(0,"To be continued...")):
    k=body.count('\n')+1; hh=k*68
    if k0: p.d.rectangle((60,y-4,1020,y+hh+20),fill=(228,216,188),outline=(150,120,80),width=3); ui2(p,90,y+hh/2+8,body,n('robm',38),(90,60,20),'sistema',68/38); y+=hh+60
    else: ui2(p,70,y+hh/2,body,n('serif',42),(60,48,35),'texto',68/42); y+=hh+42
label(p,280,2240,"Previous",n('robm',36),(255,250,240),(150,120,80),'botao',2.4,70,20); label(p,800,2240,"Next chapter",n('robm',36),(255,250,240),(150,120,80),'botao',2.4,70,20); p.save(90)
# 25 historia: etiquetas coloridas, letra solta na foto
p=Page('25-historia',(0,0,0)); p.im.paste(art(1,W,H),(0,0)); p.d=ImageDraw.Draw(p.im); p.d.rectangle((0,0,W,150),fill=(0,0,0)); ui2(p,150,90,"lena.travels  3h",n('robm',34),(255,255,255),'nome')
label(p,540,420,"I quit my job to\ntravel the world",n('robb',64),(20,20,20),(255,255,255),'titulo',1.45,30,16); label(p,420,800,"Best decision ever.",n('play',46),(255,255,255),(230,60,120),'texto',1.7,30,20); p.lines(620,1240,"three months, eleven countries,\nand only one lost suitcase",n('kalam',50),(255,255,255),1.3,stroke=2,sf=(40,20,10),kind='narracao'); p.lines(540,1560,"no regrets",n('marker',96),(255,225,70),stroke=5,sf=(60,20,0),angle=7,kind='grito')
p.d.rounded_rectangle((190,1760,890,2030),radius=36,fill=(255,255,255)); p.lines(540,1830,"Ask me anything",n('robb',46),(25,25,25),kind='titulo'); p.d.rounded_rectangle((230,1890,850,1990),radius=24,fill=(238,238,240)); p.lines(540,1940,"Type something...",n('rob',38),(140,140,145),kind='texto'); ui2(p,60,2260,"Send message",n('rob',38),(230,230,230),'botao'); p.save(84)
# 26 tirinha de quatro quadros, cores chapadas, fala sem balao
p=Page('26-tirinha',(255,255,255)); p.bars()
for i,(c,x,y0) in enumerate((((255,214,120),30,200),((150,215,225),550,200),((245,170,160),30,1270),((190,175,230),550,1270))):
    p.d.rectangle((x,y0,x+500,y0+1030),fill=c,outline=(20,20,20),width=6); p.d.ellipse((x+150,y0+520,x+350,y0+720),fill=(255,240,225),outline=(20,20,20),width=6); p.d.rectangle((x+170,y0+720,x+330,y0+1020),fill=((90,130,200),(220,90,80),(80,160,110),(70,70,90))[i],outline=(20,20,20),width=6); p.d.ellipse((x+205,y0+595,x+225,y0+615),fill=(20,20,20)); p.d.ellipse((x+275,y0+595,x+295,y0+615),fill=(20,20,20))
p.lines(280,330,"I'm going to sleep\nearly tonight!",n('gochi',54),(20,20,20),1.05); p.lines(800,330,"But first, just one\nquick look at\nmy phone.",n('gochi',54),(20,20,20),1.05); p.balloon(280,1450,"Did you know that\npenguins have\nknees?",n('gochi',48),gap=1.05); p.lines(800,1400,"Good morning!",n('gochi',60),(20,20,20)); p.lines(800,1540,"Why do you look\nlike a ghost?",n('gochi',50),(110,20,20),1.05); p.lines(280,2170,"3:47 A.M.",n('osw',56),(255,255,255),stroke=5,sf=(20,20,20),kind='menu'); p.save(88)
json.dump(ALL,open(f'{OUT}/verdade.json','w'),indent=0)
print({k:len(v) for k,v in ALL.items()})
