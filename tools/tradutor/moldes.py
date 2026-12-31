# Frases montadas: o modelo grande responde "tu" na maior parte das falas com "you", e essas ficam fora do treino. Sem elas o pequeno nunca ve
# a construcao certa. Aqui cada molde se junta com cada acao. Formas: e = base, i = -ing, p = passado | F = infinitivo, G = gerundio,
# P = passado, S = subjuntivo, U = futuro do subjuntivo.
import random
A='''stay away from her|staying away from her|stayed away from her|ficar longe dela|ficando longe dela|ficou longe dela|fique longe dela|ficar longe dela
leave me alone|leaving me alone|left me alone|me deixar em paz|me deixando em paz|me deixou em paz|me deixe em paz|me deixar em paz
lie to me|lying to me|lied to me|mentir pra mim|mentindo pra mim|mentiu pra mim|minta pra mim|mentir pra mim
come back alone|coming back alone|came back alone|voltar sozinho|voltando sozinho|voltou sozinho|volte sozinho|voltar sozinho
hide the truth from us|hiding the truth from us|hid the truth from us|esconder a verdade da gente|escondendo a verdade da gente|escondeu a verdade da gente|esconda a verdade da gente|esconder a verdade da gente
protect the princess|protecting the princess|protected the princess|proteger a princesa|protegendo a princesa|protegeu a princesa|proteja a princesa|proteger a princesa
fight that monster|fighting that monster|fought that monster|lutar contra aquele monstro|lutando contra aquele monstro|lutou contra aquele monstro|lute contra aquele monstro|lutar contra aquele monstro
help him|helping him|helped him|ajudar ele|ajudando ele|ajudou ele|ajude ele|ajudar ele
trust these people|trusting these people|trusted these people|confiar nessa gente|confiando nessa gente|confiou nessa gente|confie nessa gente|confiar nessa gente
wait here|waiting here|waited here|esperar aqui|esperando aqui|esperou aqui|espere aqui|esperar aqui
tell anyone about this|telling people about this|told someone about this|contar isso pra alguém|contando isso pros outros|contou isso pra alguém|conte isso pra ninguém|contar isso pra alguém
talk to me like that|talking to me like that|talked to me like that|falar assim comigo|falando assim comigo|falou assim comigo|fale assim comigo|falar assim comigo
touch my things|touching my things|touched my things|mexer nas minhas coisas|mexendo nas minhas coisas|mexeu nas minhas coisas|mexa nas minhas coisas|mexer nas minhas coisas
run away from me|running away from me|ran away from me|fugir de mim|fugindo de mim|fugiu de mim|fuja de mim|fugir de mim
look at me|looking at me|looked at me|olhar pra mim|olhando pra mim|olhou pra mim|olhe pra mim|olhar pra mim
steal the sword|stealing the sword|stole the sword|roubar a espada|roubando a espada|roubou a espada|roube a espada|roubar a espada
come in here|coming in here|came in here|entrar aqui|entrando aqui|entrou aqui|entre aqui|entrar aqui
kill my brother|killing my brother|killed my brother|matar o meu irmão|matando o meu irmão|matou o meu irmão|mate o meu irmão|matar o meu irmão
give up now|giving up now|gave up now|desistir agora|desistindo agora|desistiu agora|desista agora|desistir agora
use that skill|using that skill|used that skill|usar essa habilidade|usando essa habilidade|usou essa habilidade|use essa habilidade|usar essa habilidade
open that door|opening that door|opened that door|abrir aquela porta|abrindo aquela porta|abriu aquela porta|abra aquela porta|abrir aquela porta
take the kids home|taking the kids home|took the kids home|levar as crianças pra casa|levando as crianças pra casa|levou as crianças pra casa|leve as crianças pra casa|levar as crianças pra casa
follow me around|following me around|followed me around|ficar me seguindo|me seguindo por aí|ficou me seguindo|fique me seguindo|ficar me seguindo
make fun of me|making fun of me|made fun of me|zombar de mim|zombando de mim|zombou de mim|zombe de mim|zombar de mim
join our guild|joining our guild|joined our guild|entrar na nossa guilda|entrando na nossa guilda|entrou na nossa guilda|entre na nossa guilda|entrar na nossa guilda
get out of here|getting out of here|got out of here|sair daqui|saindo daqui|saiu daqui|saia daqui|sair daqui
go out with him|going out with him|went out with him|sair com ele|saindo com ele|saiu com ele|saia com ele|sair com ele
sleep on the couch|sleeping on the couch|slept on the couch|dormir no sofá|dormindo no sofá|dormiu no sofá|durma no sofá|dormir no sofá
call the police|calling the police|called the police|chamar a polícia|chamando a polícia|chamou a polícia|chame a polícia|chamar a polícia
break your promise|breaking your promise|broke your promise|quebrar a sua promessa|quebrando a sua promessa|quebrou a sua promessa|quebre a sua promessa|quebrar a sua promessa
do something that stupid|doing something that stupid|did something that stupid|fazer uma idiotice dessas|fazendo uma idiotice dessas|fez uma idiotice dessas|faça uma idiotice dessas|fizer uma idiotice dessas
go to the dungeon|going to the dungeon|went to the dungeon|ir pra masmorra|indo pra masmorra|foi pra masmorra|vá pra masmorra|for pra masmorra
say his name again|saying his name again|said his name again|dizer o nome dele de novo|dizendo o nome dele de novo|disse o nome dele de novo|diga o nome dele de novo|disser o nome dele de novo
be here|being here|were here|estar aqui|ficando aqui|esteve aqui|esteja aqui|estiver aqui
see the boss|seeing the boss|saw the boss|ver o chefe|vendo o chefe|viu o chefe|veja o chefe|vir o chefe
bring your friends|bringing your friends|brought your friends|trazer os seus amigos|trazendo os seus amigos|trouxe os seus amigos|traga os seus amigos|trouxer os seus amigos
drink that potion|drinking that potion|drank that potion|beber essa poção|bebendo essa poção|bebeu essa poção|beba essa poção|beber essa poção
save everyone|saving everyone|saved everyone|salvar todo mundo|salvando todo mundo|salvou todo mundo|salve todo mundo|salvar todo mundo
ignore my messages|ignoring my messages|ignored my messages|ignorar as minhas mensagens|ignorando as minhas mensagens|ignorou as minhas mensagens|ignore as minhas mensagens|ignorar as minhas mensagens
marry that man|marrying that man|married that man|se casar com aquele homem|se casando com aquele homem|se casou com aquele homem|se case com aquele homem|se casar com aquele homem'''
M='''I told you to {e}.|Eu mandei você {F}.
I told you not to {e}!|Eu falei pra você não {F}!
I thought I told you to {e}.|Achei que tinha mandado você {F}.
I thought I told you not to {e}.|Achei que tinha falado pra você não {F}.
Didn't I tell you not to {e}?|Eu não falei pra você não {F}?
Are you going to {e}?|Você vai {F}?
When are you going to {e}?|Quando você vai {F}?
Were you planning to {e}?|Você estava planejando {F}?
You have to {e}.|Você tem que {F}.
You don't have to {e}.|Você não precisa {F}.
You can't {e}!|Você não pode {F}!
You shouldn't {e}.|Você não devia {F}.
You should {e}.|Você devia {F}.
You'd better {e}.|É melhor você {F}.
You'd better not {e}.|É melhor você não {F}.
How dare you {e}!|Como você ousa {F}!
Are you trying to {e}?|Você está tentando {F}?
Do you really think you can {e}?|Você acha mesmo que pode {F}?
Did you really think you could {e}?|Você achou mesmo que podia {F}?
What makes you think you can {e}?|O que te faz pensar que você pode {F}?
I won't let you {e}.|Não vou deixar você {F}.
I'll never let you {e}!|Eu nunca vou deixar você {F}!
Can you {e}?|Você pode {F}?
Could you {e}, please?|Você poderia {F}, por favor?
Why would you {e}?|Por que você iria {F}?
Why do you want to {e}?|Por que você quer {F}?
Do you want to {e}?|Você quer {F}?
You wouldn't {e}, would you?|Você não iria {F}, né?
There's no way you can {e}.|Não tem como você {F}.
I never asked you to {e}.|Eu nunca pedi pra você {F}.
Who told you to {e}?|Quem mandou você {F}?
Who said you could {e}?|Quem disse que você podia {F}?
You promised to {e}!|Você prometeu {F}!
You guys have to {e}.|Vocês têm que {F}.
Are you guys going to {e}?|Vocês vão {F}?
Why did you {e}?|Por que você {P}?
How did you {e}?|Como você {P}?
Did you {e}?|Você {P}?
When did you {e}?|Quando foi que você {P}?
You {p}.|Você {P}.
So you {p}?|Então você {P}?
You're the one who {p}!|Foi você que {P}!
I can't believe you {p}.|Não acredito que você {P}.
I heard you {p}.|Fiquei sabendo que você {P}.
Thank you. You {p}.|Obrigado. Você {P}.
I know you {p}.|Eu sei que você {P}.
What are you doing, {i}?|O que você está fazendo, {G}?
Are you {i}?|Você está {G}?
Why are you {i}?|Por que você está {G}?
You're {i} again.|Você está {G} de novo.
Stop {i}!|Pare de {F}!
Would you stop {i}?|Dá pra você parar de {F}?
How long are you going to keep {i}?|Até quando você vai continuar {G}?
You're not {i}, are you?|Você não está {G}, está?
I need you to {e}.|Preciso que você {S}.
Do you want me to {e}?|Quer que eu {S}?
I don't want you to {e}.|Não quero que você {S}.
I want you to {e}.|Eu quero que você {S}.
He wants you to {e}.|Ele quer que você {S}.
Please don't {e}.|Por favor, não {S}.
Don't {e}!|Não {S}!
Don't you dare {e}!|Não se atreva a {F}!
If you {e}, I'll never forgive you.|Se você {U}, eu nunca vou te perdoar.
What will happen if you {e}?|O que vai acontecer se você {U}?
I'll be waiting for you to {e}.|Vou esperar você {F}.
I came here to {e}.|Eu vim aqui pra {F}.
I'm not here to {e}.|Não estou aqui pra {F}.
He tried to {e}, but I stopped him.|Ele tentou {F}, mas eu impedi.
We have no choice but to {e}.|Não temos escolha a não ser {F}.
I have to {e} before it's too late.|Tenho que {F} antes que seja tarde demais.'''
# Titulos e nomes de obras ficam como sao.
T="Solo Leveling|Tower of God|Attack on Titan|One Piece|Lookism|The Beginning After the End|Omniscient Reader|Demon Slayer|Jujutsu Kaisen|Chainsaw Man|Eleceed|Wind Breaker|Noblesse|Breaking Bad|Stranger Things|The Last of Us|Elden Ring|Hollow Knight|Dark Souls|Baldur's Gate|Red Dead Redemption|Harry Potter|The Witcher|Game of Thrones|Iron Man|Spider-Man|Black Clover|Blue Lock|Vinland Saga|Death Note".split('|')
O='''I just finished {t}|Acabei de terminar {t}
{t} is so good!|{t} é muito bom!
What did you think of {t}?|O que você achou de {t}?
Is {t} worth it?|{t} vale a pena?
{t} chapter 57|{t} capítulo 57
{t} season 2 trailer|Trailer da 2ª temporada de {t}
What should I read after {t}?|O que devo ler depois de {t}?
If you like {t}, try this one|Se você gosta de {t}, experimente este
The ending of {t} explained|O final de {t} explicado
Why {t} is a masterpiece|Por que {t} é uma obra-prima
{t}: everything we know so far|{t}: tudo o que sabemos até agora
Rewatching {t} for the third time|Revendo {t} pela terceira vez
{t} fans are furious|Os fãs de {t} estão furiosos
My {t} fan art|Minha fan art de {t}
The creator of {t} announces a new series|O criador de {t} anuncia uma nova série'''
def frases(R=random.Random(8)):
    o=[tuple(x.format(t=t) for x in l.split('|')) for l in O.split('\n') for t in T]
    for m in M.split('\n'):
        e,p=m.split('|')
        for a in A.split('\n'):
            x=dict(zip('eipFGPSU',a.split('|')))
            if 'alguém' in x['F'] and ('S}' in p or "n't {" in e or 'not to' in e or 'never' in e):
                if 'S}' in p and 'ão' not in p: continue
                x['F']=x['F'].replace('alguém','ninguém')
            if x['e'].startswith('go to') and 'iria' in p: continue
            if e.split()[0] in ('I','He','We',"I'm") and ' you' not in e and any(w in x['e'].split() for w in ('me','my','our','us','your')): continue
            if x['e'].startswith('be ') and ('{P}' in p or '{G}' in p): continue
            if x['e'].startswith('tell anyone') and '{e}' in e and '?' not in e and "n't" not in e and 'not' not in e and 'never' not in e: continue
            o.append((e.format(**x),p.format(**x)))
    R.shuffle(o); return o
if __name__=='__main__':
    L=frases(); print(len(L)); [print(*x,sep=' | ') for x in L[:60]]
