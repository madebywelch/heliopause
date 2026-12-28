# maps.py DIR : one labelled sheet, ore-maps.svg, from the pictures and tables that ore-map wrote
import base64,csv,html,sys
d=sys.argv[1]; names=['vesper','ochre','lumen','rime']
W,H,L=1240,620,470; row=H+70; out=[]
out.append(f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="{W+L+60}" height="{4*row+110}" font-family="Helvetica"><rect width="{W+L+60}" height="{4*row+110}" fill="#15171b"/>')
t=lambda x,y,s,size=20,fill='#e8e6e1',w='normal',a='start': out.append(f'<text x="{x}" y="{y}" font-size="{size}" fill="{fill}" font-weight="{w}" text-anchor="{a}">{html.escape(s)}</text>')
t(20,44,'Ore on four worlds, one coast of each, 240 by 120 km',30,w='bold')
t(20,76,'Ring: country of small showings. Disc or line: main body that meets the surface, at true size. Hours: mean ride at 32 km/h between two finds in country that suits the ore.',18,'#b9b6ae')
for i,n in enumerate(names):
    y=100+i*row
    img=base64.b64encode(open(f'{d}/ore-region-{n}.png','rb').read()).decode()
    out.append(f'<image x="20" y="{y+34}" width="{W}" height="{H}" xlink:href="data:image/png;base64,{img}"/>')
    t(20,y+24,n.upper(),24,w='bold')
    ink={r[1]:(r[2],'rgb(%s,%s,%s)'%tuple(r[3:6])) for r in csv.reader(open(f'{d}/ore-camps-{n}.csv.txt'))}
    rates={r[0]:r for r in list(csv.reader(open(f'{d}/ore-rates-{n}.csv.txt')))[1:]}
    x=W+45; yy=y+58
    t(x+30,yy-14,'ore',15,'#8f8c85'); t(x+305,yy-14,'camps on world',15,'#8f8c85',a='end'); t(x+415,yy-14,'hours',15,'#8f8c85',a='end')
    for name,(count,c) in sorted(ink.items(),key=lambda k:float(rates.get(k[0],[0]*7)[6]) if rates.get(k[0]) else 1e9):
        yy+=34
        out.append(f'<circle cx="{x+10}" cy="{yy-6}" r="9" fill="{c}" stroke="#777"/>')
        t(x+30,yy,name); t(x+305,yy,f'{int(count):,}',20,a='end')
        h=rates.get(name); t(x+415,yy,h[6] if h and h[6]!='Infinity' else 'over 500',20,a='end')
out.append('</svg>'); open(f'{d}/ore-maps.svg','w').write('\n'.join(out))
