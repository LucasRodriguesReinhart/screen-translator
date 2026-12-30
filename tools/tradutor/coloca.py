"""Poe um modelo novo dentro dos dois aplicativos: copia os arquivos para dados/idiomas/en-pt e escreve tamanho e soma nos dois
catalogos (LanguagePacks.cs e LanguagePacks.kt). O numero no nome tem de mudar a cada modelo: e por ele que um aparelho que ja tem
o anterior sabe que precisa trocar.

    python coloca.py NUMERO MODELO.bin LISTA.bin VOCABULARIO.spm
"""
import hashlib, pathlib, re, shutil, sys

raiz = pathlib.Path(__file__).resolve().parents[2]
pasta = raiz / 'dados/idiomas/en-pt'
numero, *origens = sys.argv[1:]
nomes = [f'model.enpt.{numero}.bin', f'lex.enpt.{numero}.bin', 'vocab.enpt.spm']

pasta.mkdir(parents=True, exist_ok=True)
for velho in pasta.iterdir():
    if velho.suffix in ('.bin', '.spm') and velho.name not in nomes: velho.unlink()
somas = {}
for origem, nome in zip(origens, nomes, strict=True):
    if pathlib.Path(origem).resolve() != (pasta / nome).resolve(): shutil.copyfile(origem, pasta / nome)
    dados = (pasta / nome).read_bytes()
    somas[nome.split('.')[0]] = (nome, f'{len(dados):_}', hashlib.sha256(dados).hexdigest())

for arquivo in ('src/TelaTradutor.Core/Translation/Local/LanguagePacks.cs', 'android/nucleo/src/main/kotlin/com/lnstudios/telatradutor/nucleo/LanguagePacks.kt'):
    caminho = raiz / arquivo
    texto = caminho.read_bytes().decode()
    for comeco, (nome, tamanho, soma) in somas.items():
        texto, vezes = re.subn(rf'"{comeco}\.enpt[.\w]*", [\d_]+, [\d_]+, "\w*"', f'"{nome}", {tamanho}, {tamanho}, "{soma}"', texto)
        if vezes != 1: sys.exit(f'{arquivo}: {comeco} aparece {vezes} vezes')
    caminho.write_bytes(texto.encode())
print(*somas.values(), sep='\n')
