# Mistura dois modelos, peso a peso: mistura.py A.npz B.npz PARTE saida.npz da A*(1-PARTE) + B*PARTE. O que so treinou fala esquece um
# pouco de noticia e de texto comum; misturado com o de antes ele fica com o melhor dos dois.
import numpy as np,sys
a=np.load(sys.argv[1]); b=np.load(sys.argv[2]); f=float(sys.argv[3])
np.savez(sys.argv[4],**{k:b[k] if k=='special:model.yml' else (a[k]*(1-f)+b[k]*f).astype(b[k].dtype) for k in b.files})
