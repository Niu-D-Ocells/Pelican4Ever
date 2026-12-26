"""Del mapa compuesto a un TMX de Tiled, con los caminos propios en Back2 y Back3. Con el Python de Quimera y su carpeta en PYTHONPATH.

python3 quimera/mapas/escribir.py claro.json CARPETA_VANILLA SALIDA
La salida lleva las hojas del juego para poder abrirla en Tiled: no se sube. Al repositorio solo va el TMX.
"""
import json,sys,types
from pathlib import Path
from PIL import Image
from quimera.medio import medio
P=Path(__file__).parents[1]/'losetas'; V,S=Path(sys.argv[2]),Path(sys.argv[3]); M=medio('nivel'); H={k:v['fn'] for k,v in M.herramientas.items()}
g=types.SimpleNamespace(**json.load(open(sys.argv[1])))
m=M.vacio({'ancho':g.w,'alto':g.h,'celda':16})
usadas=sorted({c[0] for l in g.layers.values() for f in l for c in f if c})
inst=[(l,x,y,c[2]) for l,f in g.layers.items() for y,r in enumerate(f) for x,c in enumerate(r) if c and c[2]]
for n in usadas: m=H['hoja'](m,n,Image.open(V/f'{n}.png').convert('RGBA'))
for n in ('losas','tablas'): m=H['hoja'](m,f'spring_p4e_{n}',Image.open(P/f'spring_p4e_{n}.png'))
d={j.attrs['name']:int(j.attrs['firstgid']) for j in m.juegos}
for l in g.layers: m=H['capa'](m,l); m=H['pintar'](m,l,[[0 if c is None else d[c[0]]+c[1] for c in f] for f in g.layers[l]])
for n in usadas:
    for i in sorted({c[1] for l in g.layers.values() for f in l for c in f if c and c[0]==n}):
        for k,v in (g.sheets[n]['props'].get(str(i)) or g.sheets[n]['props'].get(i) or {}).items(): m=H['propiedad'](m,k,str(v),de='loseta',hoja=n,cual=i)
for l,x,y,p in inst:
    m=H['objeto'](m,capa=l,x=x*16,y=y*16,ancho=16,alto=16,nombre='TileData'); i=max(int(o.attrs['id']) for o in m.objetos)
    for k,v in p.items(): m=H['propiedad'](m,k,str(v),de='objeto',cual=i)
m=H['capa'](m,'Back2',tras='Back'); m=H['capa'](m,'Back3',tras='Back2')
# el plano: [x, y, ancho, alto] en casillas
m=H['camino'](m,'spring_p4e_losas','Back2',zonas=[[12,20,2,12],[8,14,9,6],[17,14,4,2],[19,6,2,10],[21,6,19,2]])
m=H['camino'](m,'spring_p4e_tablas','Back3',zonas=[[16,17,5,4]])
S.mkdir(parents=True,exist_ok=True)
for n,b in M.corriente(m,'P4E_Claro').items(): (S/n).write_bytes(b)
print(S/'P4E_Claro.tmx',list(m.capas))
