"""Materiales propios del mod: piedra por regla y madera del modelo local, en rampas de la casa, y sus cuatro estaciones.

Con el Python de Quimera y su carpeta en PYTHONPATH: python3 quimera/losetas/losetas.py [CARPETA]
"""
import random,sys
from math import hypot
from pathlib import Path
from PIL import Image
from quimera.losetas import costuras,juego
N=32
PIEDRA=[(74,58,66),(112,94,96),(146,130,122),(176,162,144),(204,194,170),(226,220,196)]
MADERA=[(70,34,26),(112,60,34),(146,84,42),(176,108,54),(204,136,72),(224,164,98)]
NIEVE=[(92,96,140),(128,142,184),(170,190,220),(206,222,240),(232,242,250),(250,253,255)]
def losas(sem,cols=3,filas=4):
    r=random.Random(sem); P=[((c+.5*(f%2)+r.uniform(-.16,.16))*N/cols,(f+.5+r.uniform(-.14,.14))*N/filas,r.choice((2,3,3,3,4))) for f in range(filas) for c in range(cols)]; Q=[[0]*N for _ in range(N)]
    def q(x,y):
        d=sorted((hypot(min(abs(x+.5-a)%N,N-abs(x+.5-a)%N)*.8,min(abs(y+.5-b)%N,N-abs(y+.5-b)%N)),i) for i,(a,b,_) in enumerate(P)); return d[0][1],d[1][0]-d[0][0]<1.25
    G=[[q(x,y) for x in range(N)] for y in range(N)]; R=[[0]*N for _ in range(N)]
    for y in range(N):
        for x in range(N):
            i,j=G[y][x]; v=0 if j else P[i][2]
            if not j:
                if G[y-1][x][1]: v+=1
                elif G[(y+1)%N][x][1]: v-=1
                elif r.random()<.05: v-=1
            R[y][x]=max(0,min(5,v))
    return R
def niveles(img,n=6):
    """De una imagen a los escalones de una rampa, por cuánta luz tiene cada píxel frente al resto."""
    L=[sum(p) for p in img.convert('RGB').get_flattened_data()]; o=sorted(L); c=[o[int(len(o)*f)] for f in (.11,.2,.36,.66,.9)]; return [[sum(L[y*N+x]>k for k in c) for x in range(N)] for y in range(N)]
def ruido(sem,paso=8):
    r=random.Random(sem); k=N//paso; g=[[r.random() for _ in range(k)] for _ in range(k)]
    def v(x,y):
        a,b=x/paso,y/paso; i,j=int(a),int(b); s,t=a-i,b-j; s,t=s*s*(3-2*s),t*t*(3-2*t); f=lambda p,q:g[q%k][p%k]; return (f(i,j)*(1-s)+f(i+1,j)*s)*(1-t)+(f(i,j+1)*(1-s)+f(i+1,j+1)*s)*t
    return [[v(x,y) for x in range(N)] for y in range(N)]
def vaiven(sem): r=ruido(sem,4); i=Image.new('L',(N,N)); i.putdata([255*(r[y][x]>.55) for y in range(N) for x in range(N)]); return i
def mezcla(a,b,t): return tuple(round(p*(1-t)+q*t) for p,q in zip(a,b))
def pinta(R,rampa,est,sem=3,nieve=.42):
    n=ruido(sem); i=Image.new('RGB',(N,N)); tono={'spring':None,'summer':((255,226,150),.10),'fall':((176,92,48),.16),'winter':((120,132,176),.30)}[est]; C=[mezcla(c,*tono) if tono else c for c in rampa]; r=random.Random(sem)
    for y in range(N):
        for x in range(N): v=R[y][x]; i.putpixel((x,y),NIEVE[v] if est=='winter' and v and n[y][x]>nieve else C[v])
    if est=='fall':
        for _ in range(7):
            x,y=r.randrange(N),r.randrange(N); c=r.choice([(214,96,34),(236,160,44),(178,58,34)]); [i.putpixel(((x+a)%N,(y+b)%N),c if (a,b)!=(1,1) else mezcla(c,(60,20,20),.4)) for a,b in ((0,0),(1,0),(1,1))]
    return i
EST=('spring','summer','fall','winter')
if __name__=='__main__':
    A=Path(__file__).parent; S=Path(sys.argv[1]) if len(sys.argv)>1 else A; S.mkdir(parents=True,exist_ok=True)
    for m,R,rampa,nieve,op in (('losas',losas(5),PIEDRA,(3,.42),dict(vaiven=vaiven(2),radio=5)),('tablas',niveles(Image.open(A/'madera-modelo.png')),MADERA,(8,.3),dict(radio=2))):
        for e in EST:
            h=juego(pinta(R,rampa,e,*nieve),borde=NIEVE[0] if e=='winter' else rampa[0],**op); h.save(S/f'{e}_p4e_{m}.png'); print(e,m,h.size,'parejas que no casan:',len(costuras(h)))
