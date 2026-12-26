"""Compone el claro con trozos de Farm_Foraging y lo audita. Pide numpy y scipy.

python3 quimera/mapas/componer.py CARPETA_VANILLA claro.json     # la carpeta la saca `exportvanilla` de tools/MapRenderer
"""
import json,sys
from collections import Counter
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parents[2]/'tools/TileAdvisor'))
from advisor import Advisor
from composer import Composer,Piece,Recipe,build,heal,seal_water
from mapkit import set_sheet_dirs
F=lambda *a,**k:Piece('Farm_Foraging',*a,**k)
def receta():
    return Recipe([F((8,26),(12,14),(8,6),pull=.01),
        F((3,20),(0,8),(5,18),grow=6),
        F((59,41),(21,13),(15,13),grow=5,lock=True),
        F((20,1),(6,0),(12,6),grow=6),
        F((20,0),(24,0),(8,4),grow=3),
        F((21,0),(33,0),(7,4),grow=3),
        F((8,55),(1,26),(6,6),grow=3),
        F((38,58),(10,25),(6,7),grow=3,lock=True),
        F((70,14),(30,4),(10,5),grow=4,lock=True),
        F((56,57),(18,27),(10,5),grow=4)],opening=((12,31),(13,31),(39,6),(39,7)),avoid=(('Farm_Foraging',69,27,9,9),))
if __name__=='__main__':
    set_sheet_dirs(sys.argv[1]); A=Advisor(sys.argv[1]); c=Composer(A,receta()); c.solve(); c.repair(['Farm_Foraging','Farm'],rounds=2); m=build(c,'P4E_Claro')
    for (l,x,y),q in heal(A,m,set()).items(): m.layers[l][y][x]=(*q,{})
    seal_water(m); R=m.reachable((12,31)); json.dump(dict(w=m.w,h=m.h,layers=m.layers,sheets=m.sheets),open(sys.argv[2],'w'),default=str)
    print('avisos',dict(Counter(i[0] for i in A.audit(m,(12,31)))),'| casillas a las que se llega',len(R),'| salida este',(39,6) in R and (39,7) in R)
