"""Motor parametrizado do estilo Explicativo Científico (HyperFrames + WebGL 3D + cenas 2D por palavra).

Lê do episódio:
- `voz/falas.json` e `voz/palavras.json`
- `06-mapa-de-cenas.json` (lista declarativa de cenas + chaves opcionais do globo)
- Opcional: `cenas_custom.py` na pasta do episódio (funções `c_<id>(cena_obj, spec)` para diagramas SVG sob medida)

Gera:
- `video/hyperframes.json`
- `video/index.html`
- `video/compositions/terra.html` + `video/compositions/<id>.html`

Uso:
    python gen.py --ep CAMINHO_DO_EPISODIO
"""
import argparse
import json
import math
import os
import random
import re
import unicodedata
from html import escape

XF = 0.28  # crossfade curto com leve desfoque entre cenas
OR, AZ, AM, BR = '#e8551a', '#1d6fc9', '#ffd166', '#f4f7fb'


def norm(s):
    s = unicodedata.normalize('NFD', str(s).lower())
    return ''.join(c for c in s if unicodedata.category(c) != 'Mn' and c.isalnum())


def resolve_ep(arg_ep):
    if arg_ep:
        return os.path.abspath(arg_ep)
    aqui = os.path.dirname(os.path.abspath(__file__))
    if os.path.basename(aqui).lower() == 'video':
        return os.path.dirname(aqui)
    return aqui


def palavra_na_janela(palavras, tok, ini_s, fim_s, n=1):
    """Busca palavra INTEIRA normalizada estritamente dentro da janela [ini_s, fim_s] da cena."""
    alvos = [norm(x) for x in str(tok).split() if norm(x)]
    if not alvos:
        raise KeyError(f'âncora vazia: {tok!r}')
    k_achados = 0
    tam = len(alvos)
    for idx in range(0, len(palavras) - tam + 1):
        p0 = palavras[idx]
        if p0['ini'] < ini_s - 0.08:
            continue
        if p0['ini'] > fim_s + 0.15:
            break
        seq = [norm(palavras[idx + j]['w']) for j in range(tam)]
        if seq == alvos:
            k_achados += 1
            if k_achados == n:
                return float(p0['ini'])
    raise KeyError(f'âncora {tok!r} (n={n}) não encontrada dentro da janela [{ini_s:.2f}s, {fim_s:.2f}s]')


def K(t, cx=960, cy=560, R=420, lat=-12, lon=-48, op=1, spin=3.0, mx=2300, my=540, mr=110, mo=0, eq=0, fix=False):
    return dict(
        t=round(float(t), 3), cx=cx, cy=cy, R=R, lat=lat, lon=lon,
        op=op, spin=spin, mx=mx, my=my, mr=mr, mo=mo, eq=eq, fix=bool(fix),
    )


def monta_chaves_globo(cenas_resolvidas, chaves_explicitas, total_s):
    if chaves_explicitas:
        ks = [K(**k) for k in chaves_explicitas]
    else:
        # Gera câmera automática do globo a partir da visibilidade/lugar de cada cena
        ks = [K(0.0, 960, 560, 340, op=0, spin=3.5, fix=True)]
        for c in cenas_resolvidas:
            spec = c.spec
            globo = spec.get('globo') or {}
            op = 0.0 if c.opaca else float(globo.get('op', 1.0))
            cx = float(globo.get('cx', 640 if spec.get('elementos') else 960))
            cy = float(globo.get('cy', 560))
            raio = float(globo.get('R', 420))
            lat = float(globo.get('lat', -14.0))
            lon = float(globo.get('lon', -48.0))
            spin = float(globo.get('spin', 0.0 if 'lat' in globo else 3.2))
            fix = bool(globo.get('fix', 'lat' in globo))
            eq = float(globo.get('eq', 0))
            ks.append(K(max(0.0, c.ini_abs - 0.25), cx, cy, raio * 0.94, lat, lon, op, spin, eq=eq, fix=fix))
            ks.append(K(max(0.05, c.fim_abs - 0.25), cx, cy, raio, lat, lon, op, spin, eq=eq, fix=fix))
        ks.append(K(total_s, 520, 580, 340, op=1, spin=3.0))

    ks.sort(key=lambda item: item['t'])
    for i, k in enumerate(ks):
        if i == 0:
            k['fix'] = True
            continue
        ant = ks[i - 1]
        if k['fix']:
            alvo = k['lon']
            while alvo - ant['lon'] > 180:
                alvo -= 360
            while ant['lon'] - alvo > 180:
                alvo += 360
            k['lon'] = round(alvo, 3)
        else:
            k['lon'] = round(ant['lon'] - (ant['spin'] + k['spin']) / 2.0 * (k['t'] - ant['t']), 3)
    return ks


TERRA_HTML = r'''<template>
<style>
@FONT_CSS
#root{position:absolute;inset:0;overflow:hidden;background:radial-gradient(ellipse at 50% 45%,#0f2240 0%,#070f1d 60%,#02050b 100%)}
#terra-stars{position:absolute;inset:0}
#terra-cv{position:absolute;left:0;top:0;width:1920px;height:1080px}
.terra-mk{position:absolute;left:0;top:0;opacity:0;font-family:@FONT_SANS;color:#fff;white-space:nowrap}
.terra-mk .d{position:absolute;left:-13px;top:-13px;width:26px;height:26px;border-radius:50%;background:#e8551a;border:5px solid #fff;box-shadow:0 0 24px rgba(255,106,43,.9)}
.terra-mk .t{position:absolute;left:30px;top:-48px;font-weight:800;font-size:30px;letter-spacing:.06em;text-shadow:0 3px 14px rgba(0,0,0,.9)}
.terra-mk .v{position:absolute;left:30px;top:-12px;font-weight:900;font-size:58px;text-shadow:0 4px 20px rgba(0,0,0,.9)}
#terra-credit{position:absolute;left:36px;bottom:22px;font:400 18px @FONT_SANS;color:#fff;opacity:.55}
</style>
<div id="root" data-composition-id="terra" data-width="1920" data-height="1080">
 <svg id="terra-stars" viewBox="0 0 1920 1080">@ESTRELAS</svg>
 <canvas id="terra-cv" width="1920" height="1080"></canvas>
 @MARCAS_HTML
 <div id="terra-credit">@CREDITO_TERRA</div>
 <div id="terra-drv" class="clip" data-start="0" data-duration="@TOTAL" data-track-index="0" style="position:absolute;width:1px;height:1px;opacity:0"></div>
</div>
<script>
(function(){
var KEYS=@KEYS, MARK=@MARK, TOTAL=@TOTAL;
var cv=document.getElementById('terra-cv');
var gl=cv.getContext('webgl',{alpha:true,premultipliedAlpha:true,preserveDrawingBuffer:true,antialias:true});
var VS='attribute vec2 a;void main(){gl_Position=vec4(a,0.,1.);}';
var FS=[
'precision highp float;',
'uniform vec2 uRes;uniform sampler2D uTex;uniform sampler2D uMoon;',
'uniform vec2 uC;uniform float uR;uniform float uLat;uniform float uLon;uniform float uOp;uniform float uEq;',
'uniform vec2 uMC;uniform float uMR;uniform float uMO;uniform float uMLon;uniform vec3 uSun;',
'const float PI=3.14159265;',
'vec4 esfera(vec2 f,vec2 c,float R,float lat0,float lon0,float terra){',
' vec2 p=(f-c)/R;p.y=-p.y;float r=length(p);float aa=1.6/R;vec4 o=vec4(0.);',
' if(r<1.0+aa){',
'  float rr=min(r,0.9999);float z=sqrt(1.0-rr*rr);vec3 n=vec3(p,z);',
'  float lat=asin(clamp(z*sin(lat0)+p.y*cos(lat0),-1.,1.));',
'  float lon=lon0+atan(p.x,z*cos(lat0)-p.y*sin(lat0));',
'  vec2 uv=vec2(fract((lon+PI)/(2.0*PI)),(PI*0.5-lat)/PI);',
'  vec3 col=terra>0.5?texture2D(uTex,uv).rgb:texture2D(uMoon,uv).rgb;',
'  vec3 s=normalize(uSun);float d=dot(n,s);float day=smoothstep(-0.14,0.30,d);',
'  vec3 noite=col*0.07+vec3(0.0,0.012,0.035);',
'  vec3 c3=mix(noite,col*(0.62+0.55*max(d,0.0)),day);',
'  if(terra>0.5){',
'   float oc=smoothstep(0.015,0.10,col.b-max(col.r,col.g));',
'   vec3 h=normalize(s+vec3(0.,0.,1.));',
'   c3+=vec3(1.,.96,.86)*pow(max(dot(n,h),0.),70.)*0.5*oc*day;',
'   float fr=pow(1.0-z,2.4);c3+=vec3(.32,.58,1.)*fr*(0.22+0.78*day)*0.9;',
'   float px=abs(degrees(lat))*R*0.01745;float lin=1.0-smoothstep(1.2,2.6,px);',
'   float dash=step(0.45,fract(degrees(lon)/1.2));',
'   c3=mix(c3,vec3(1.,.82,.40),lin*dash*uEq*0.95);',
'  }',
'  float a=1.0-smoothstep(1.0-aa,1.0+aa,r);o=vec4(c3*a,a);',
' }',
' if(terra>0.5&&r>1.0){float g=exp(-(r-1.0)*11.0)*0.42;o.rgb+=vec3(.30,.56,1.)*g*(1.0-o.a);o.a+=g*(1.0-o.a);}',
' return o;}',
'void main(){vec2 f=vec2(gl_FragCoord.x,uRes.y-gl_FragCoord.y);',
' vec4 m=uMO>0.001?esfera(f,uMC,uMR,0.0,uMLon,0.0)*uMO:vec4(0.);',
' vec4 e=uOp>0.001?esfera(f,uC,uR,radians(uLat),radians(uLon),1.0)*uOp:vec4(0.);',
' gl_FragColor=e+m*(1.0-e.a);}'
].join('\n');
function sh(t,s){var x=gl.createShader(t);gl.shaderSource(x,s);gl.compileShader(x);if(!gl.getShaderParameter(x,gl.COMPILE_STATUS))throw new Error('terra: '+gl.getShaderInfoLog(x));return x;}
var pr=gl.createProgram();gl.attachShader(pr,sh(gl.VERTEX_SHADER,VS));gl.attachShader(pr,sh(gl.FRAGMENT_SHADER,FS));gl.linkProgram(pr);gl.useProgram(pr);
var b=gl.createBuffer();gl.bindBuffer(gl.ARRAY_BUFFER,b);gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([-1,-1,3,-1,-1,3]),gl.STATIC_DRAW);
var al=gl.getAttribLocation(pr,'a');gl.enableVertexAttribArray(al);gl.vertexAttribPointer(al,2,gl.FLOAT,false,0,0);
var U={};['uRes','uTex','uMoon','uC','uR','uLat','uLon','uOp','uEq','uMC','uMR','uMO','uMLon','uSun'].forEach(function(n){U[n]=gl.getUniformLocation(pr,n);});
gl.viewport(0,0,1920,1080);gl.uniform2f(U.uRes,1920,1080);gl.uniform3f(U.uSun,-0.55,0.38,0.74);
gl.enable(gl.BLEND);gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);
var pront=0;
function texFallback(unit,uni,r,g,b_){
 gl.activeTexture(gl.TEXTURE0+unit);var t=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,t);
 gl.texImage2D(gl.TEXTURE_2D,0,gl.RGB,1,1,0,gl.RGB,gl.UNSIGNED_BYTE,new Uint8Array([r,g,b_]));
 gl.uniform1i(uni,unit);
}
function tex(unit,src,uni,fr,fg,fb){
 return new Promise(function(ok,err){
  if(!src){texFallback(unit,uni,fr,fg,fb);ok();return;}
  var im=new Image();
  im.onload=function(){
   gl.activeTexture(gl.TEXTURE0+unit);var t=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,t);
   gl.texImage2D(gl.TEXTURE_2D,0,gl.RGB,gl.RGB,gl.UNSIGNED_BYTE,im);gl.generateMipmap(gl.TEXTURE_2D);
   gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
   gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.REPEAT);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
   gl.uniform1i(uni,unit);ok();
  };
  im.onerror=function(){err(new Error('Falha ao carregar textura obrigatoria: '+src));};
  im.src=src;
 });
}
function ease(x){return x<.5?4*x*x*x:1-Math.pow(-2*x+2,3)/2;}
function estado(t){var i=0;while(i<KEYS.length-2&&KEYS[i+1].t<=t)i++;var a=KEYS[i],c=KEYS[i+1];var x=Math.max(0,Math.min(1,(t-a.t)/Math.max(1e-6,c.t-a.t)));var e=ease(x);var s={};
 ['cx','cy','R','lat','op','mx','my','mr','mo','eq'].forEach(function(k){s[k]=a[k]+(c[k]-a[k])*e;});
 if(a.fix||c.fix){s.lon=a.lon+(c.lon-a.lon)*e;}else{var rr=a.spin+(c.spin-a.spin)*x;s.lon=a.lon-(a.spin+rr)/2*(t-a.t);}
 if(t<a.t)s.lon=a.lon;return s;}
var mk=MARK.map(function(m){return document.getElementById('terra-mk-'+m.id);});
function proj(s,lat,lon){var p=Math.PI/180,la=lat*p,l0=s.lat*p,dl=(lon-s.lon)*p;
 var x=Math.cos(la)*Math.sin(dl),y=Math.cos(l0)*Math.sin(la)-Math.sin(l0)*Math.cos(la)*Math.cos(dl),cc=Math.sin(l0)*Math.sin(la)+Math.cos(l0)*Math.cos(la)*Math.cos(dl);
 return [s.cx+s.R*x,s.cy-s.R*y,cc];}
function draw(t){if(!pront)return;var s=estado(t);
 gl.uniform2f(U.uC,s.cx,s.cy);gl.uniform1f(U.uR,s.R);gl.uniform1f(U.uLat,s.lat);gl.uniform1f(U.uLon,s.lon);gl.uniform1f(U.uOp,s.op);gl.uniform1f(U.uEq,s.eq);
 gl.uniform2f(U.uMC,s.mx,s.my);gl.uniform1f(U.uMR,s.mr);gl.uniform1f(U.uMO,s.mo);gl.uniform1f(U.uMLon,t*0.02);
 gl.clearColor(0,0,0,0);gl.clear(gl.COLOR_BUFFER_BIT);gl.drawArrays(gl.TRIANGLES,0,3);
 MARK.forEach(function(m,i){var el=mk[i];if(!el)return;var q=proj(s,m.lat,m.lon);var vis=Math.min(1,Math.max(0,(t-m.t0)/0.35))*Math.min(1,Math.max(0,(m.t1-t)/0.3));
  if(q[2]<0.05)vis=0;var k=Math.min(1,Math.max(0,(t-m.t0)/0.5));var sc=0.4+0.6*(1+2.2*Math.pow(k-1,3)+1.2*Math.pow(k-1,2));
  el.style.opacity=(vis*s.op).toFixed(3);el.style.transform='translate('+q[0].toFixed(1)+'px,'+q[1].toFixed(1)+'px) scale('+sc.toFixed(3)+')';
  var v=el.querySelector('.v');if(v){v.style.opacity=t>=m.tv?1:0;}});}
var drv={_t:0};Object.defineProperty(drv,'t',{get:function(){return this._t;},set:function(v){this._t=v;draw(v);}});
var tl=gsap.timeline({paused:true});tl.fromTo(drv,{t:0},{t:TOTAL,duration:TOTAL,ease:'none'},0);
window.__hf=window.__hf||{};window.__hf.buildReady=window.__hf.buildReady||{};
window.__hf.buildReady['terra']=Promise.all([
 tex(0,@TEX_TERRA,U.uTex,31,93,140),
 tex(1,@TEX_LUA,U.uMoon,160,164,170)
]).then(function(){pront=1;draw(drv._t);});
window.__timelines['terra']=tl;
})();
</script>
</template>
'''

CSS_BASE = '''
@FONT_CSS
#root{position:absolute;inset:0;overflow:hidden;font-family:@FONT_SANS;color:#fff}
#@S-wrap{position:absolute;inset:0}
#@S-cam{position:absolute;inset:0;transform-origin:50% 50%}
#@S-title{position:absolute;left:80px;right:80px;top:52px;text-align:center;font-weight:900;font-size:56px;letter-spacing:.015em;text-shadow:0 4px 26px rgba(0,0,0,.85)}
#@S-title span{display:inline-block;margin:0 .14em}
.@S-tag{position:absolute;font-weight:800;font-size:30px;letter-spacing:.08em;padding:10px 18px;border-left:6px solid #e8551a;background:rgba(3,8,16,.76);max-width:1200px}
.@S-num{position:absolute;font-weight:900;letter-spacing:-.02em;text-shadow:0 8px 34px rgba(0,0,0,.75);line-height:1}
.@S-lbl{position:absolute;font-weight:800;font-size:32px;letter-spacing:.05em;text-shadow:0 3px 14px rgba(0,0,0,.9);max-width:900px}
.@S-credit{position:absolute;right:36px;bottom:22px;font-size:18px;opacity:.6;font-weight:400}
.@S-chip{position:absolute;font-weight:900;font-size:34px;padding:14px 26px;border-radius:44px;background:#e8551a;color:#fff;box-shadow:0 10px 30px rgba(0,0,0,.4)}
.@S-dark{position:absolute;inset:0;background:radial-gradient(ellipse at 50% 45%,#0f2240 0%,#070f1d 60%,#02050b 100%)}
'''

VARIANTES = ['blur', 'cinza', 'linha', 'blur', 'letra']


def resolve_fontes_css(pasta_video):
    """Evita erro `font_family_without_font_face` no HyperFrames: só declara fonte nomeada se o woff2 existir."""
    f_sans = os.path.join(pasta_video, 'assets', 'fonts', 'Montserrat-ExtraBold.woff2')
    if os.path.exists(f_sans):
        css = "@font-face{font-family:'BrandSans';src:url('assets/fonts/Montserrat-ExtraBold.woff2') format('woff2');font-weight:100 900;font-display:block;}"
        return css, "'BrandSans',sans-serif"
    return '', 'sans-serif'


def clamp_xy(x, y, max_x=1720, max_y=980):
    return max(60, min(int(x), max_x)), max(50, min(int(y), max_y))


class Cena:
    def __init__(self, sid, ini, fim, titulo, k, opaca, palavras, total_s, spec, font_css='', font_sans='sans-serif'):
        self.sid, self.ini_abs, self.fim_abs, self.titulo, self.k, self.opaca = sid, ini, fim, titulo, k, opaca
        self.palavras = palavras
        self.total_s = total_s
        self.spec = spec
        self.font_css = font_css
        self.font_sans = font_sans
        self.host = 0.0 if k == 0 else round(ini - XF, 3)
        self.dur = round(fim - self.host + (0 if fim >= total_s else XF), 3)
        self.html, self.css, self.js = [], [], []
        self.sem_saida = False

    def L(self, t_abs):
        return round(max(0.0, min(self.dur - 0.1, float(t_abs) - self.host)), 3)

    def A(self, tok, n=1):
        if isinstance(tok, (int, float)):
            return self.T0(float(tok))
        s = str(tok).strip()
        if s.startswith('~'):
            return self.T0(float(s[1:]))
        if s.startswith('@'):
            return self.L(float(s[1:]))
        off = 0.0
        m = re.match(r'^(.*?)([+-]\d*\.?\d+)$', s)
        if m:
            s, off = m.group(1).strip(), float(m.group(2))
        t_abs = palavra_na_janela(self.palavras, s, self.ini_abs, self.fim_abs, n) + off
        return self.L(t_abs)

    def T0(self, d=0.0):
        return round(self.L(self.ini_abs) + d, 3)

    def tw(self, sel, a, b, at):
        if 'duration' in b:
            b = dict(b, duration=round(max(0.12, float(b['duration'])), 3))
        self.js.append(f'tl.fromTo({json.dumps(sel)},{json.dumps(a)},{json.dumps(b)},{at:.3f});')

    def to(self, sel, b, at):
        if 'duration' in b:
            b = dict(b, duration=round(max(0.12, float(b['duration'])), 3))
        self.js.append(f'tl.to({json.dumps(sel)},{json.dumps(b)},{at:.3f});')

    def chega(self, sel, at, y=0, x=0, d=0.55):
        self.tw(sel, {'opacity': 0, 'y': y, 'x': x, 'filter': 'blur(10px)'}, {'opacity': 1, 'y': 0, 'x': 0, 'filter': 'blur(0px)', 'duration': d, 'ease': 'expo.out'}, at)

    def slam(self, sel, at, d=0.5, rot=0):
        ini = {'opacity': 0, 'scale': 1.55, 'filter': 'blur(12px)'}
        fim = {'opacity': 1, 'scale': 1, 'filter': 'blur(0px)', 'duration': d, 'ease': 'power4.out'}
        if rot:
            ini['rotation'] = rot
            fim['rotation'] = rot
        self.tw(sel, ini, fim, at)

    def pop(self, sel, at, d=0.5):
        self.tw(sel, {'opacity': 0, 'scale': 0.5}, {'opacity': 1, 'scale': 1, 'duration': d, 'ease': 'back.out(1.6)'}, at)

    def draw(self, sel, at, d=1.0, ease='power2.inOut'):
        self.tw(sel, {'strokeDashoffset': 1}, {'strokeDashoffset': 0, 'duration': d, 'ease': ease}, at)

    def count(self, sel, a, b, at, d=1.1, casas=0, suf='', ease='expo.out', sep='.'):
        self.js.append(
            f'(function(){{var e=document.querySelector({json.dumps(sel)});var o={{_v:{a}}};'
            f'Object.defineProperty(o,"v",{{get:function(){{return this._v;}},set:function(x){{this._v=x;'
            f'var s=x.toFixed({casas}).split(".");s[0]=s[0].replace(/\\B(?=(\\d{{3}})+(?!\\d))/g,{json.dumps(sep)});'
            f'e.textContent=s.join(",")+{json.dumps(suf)};}}}});'
            f'tl.fromTo(o,{{v:{a}}},{{v:{b},duration:{max(0.2, float(d)):.3f},ease:"{ease}"}},{at:.3f});}})();'
        )

    def add(self, h):
        self.html.append(h.replace('@S', self.sid))

    def tag(self, nome, txt, x, y, at):
        x, y = clamp_xy(x, y, 1400, 960)
        self.add(f'<div id="@S-{nome}" class="@S-tag" style="left:{x}px;top:{y}px;opacity:0">{escape(str(txt))}</div>')
        self.chega(f'#{self.sid}-{nome}', at, x=-30)

    def lbl(self, nome, txt, x, y, at, extra=''):
        x, y = clamp_xy(x, y, 1650, 960)
        self.add(f'<div id="@S-{nome}" class="@S-lbl" style="left:{x}px;top:{y}px;opacity:0;{extra}">{escape(str(txt))}</div>')
        self.chega(f'#{self.sid}-{nome}', at, y=14)

    def chip(self, nome, txt, x, y, at, cor=OR):
        x, y = clamp_xy(x, y, 1550, 960)
        self.add(f'<div id="@S-{nome}" class="@S-chip" style="left:{x}px;top:{y}px;opacity:0;background:{cor}">{escape(str(txt))}</div>')
        self.pop(f'#{self.sid}-{nome}', at)

    def credit(self, txt):
        if txt:
            self.add(f'<div class="@S-credit">{escape(str(txt))}</div>')

    def titulo_js(self):
        sid, v, t0 = self.sid, VARIANTES[self.k % len(VARIANTES)], (0.12 if self.k == 0 else XF + 0.05)
        if v == 'blur':
            return f'tl.fromTo("#{sid}-title span",{{opacity:0,filter:"blur(8px)"}},{{opacity:1,filter:"blur(0px)",duration:.16,stagger:.07,ease:"power2.out"}},{t0});'
        if v == 'cinza':
            return f'tl.fromTo("#{sid}-title span",{{opacity:1,color:"#5d6b80"}},{{color:"#ffffff",duration:.12,stagger:.09,ease:"none"}},{t0});'
        if v == 'linha':
            return f'tl.fromTo("#{sid}-title",{{opacity:0,filter:"blur(10px)"}},{{opacity:1,filter:"blur(0px)",duration:.2,ease:"power2.out"}},{t0});'
        return f'tl.fromTo("#{sid}-title span",{{opacity:.25,filter:"blur(3px)"}},{{opacity:1,filter:"blur(0px)",duration:.12,stagger:.1,ease:"none"}},{t0});'

    def build(self):
        sid = self.sid
        css = (
            CSS_BASE.replace('@FONT_CSS', self.font_css)
            .replace('@FONT_SANS', self.font_sans)
            .replace('@S', sid)
            + '\n'
            + '\n'.join(self.css).replace('@S', sid)
        )
        js = ['const tl = gsap.timeline({ paused: true });']
        if self.k:
            js.append(f'tl.fromTo("#{sid}-wrap",{{opacity:0,filter:"blur(10px)"}},{{opacity:1,filter:"blur(0px)",duration:{XF},ease:"power2.out"}},0);')
        if not self.sem_saida and self.fim_abs < self.total_s:
            js.append(f'tl.to("#{sid}-wrap",{{opacity:0,filter:"blur(8px)",duration:{XF},ease:"power2.in"}},{max(0.1, self.dur - XF):.3f});')
        if self.titulo:
            js.append(self.titulo_js())
        js += self.js
        js.append(f'window.__timelines["{sid}"] = tl;')
        palavras_tit = ' '.join(f'<span>{escape(w)}</span>' for w in self.titulo.split())
        fundo = f'<div class="{sid}-dark"></div>' if self.opaca else ''
        div_tit = f'<div id="{sid}-title">{palavras_tit}</div>' if self.titulo else ''
        return f'''<template>
<style>{css}</style>
<div id="root" data-composition-id="{sid}" data-width="1920" data-height="1080">
 <div id="{sid}-wrap">
  {fundo}
  <div id="{sid}-cam">
{chr(10).join(self.html)}
  </div>
  {div_tit}
 </div>
</div>
<script>
{chr(10).join(js)}
</script>
</template>
'''


# ==================== arquétipos declarativos de cena ====================
def renderiza_elementos_extras(c, spec):
    for idx, el in enumerate(spec.get('elementos', [])):
        tp = el.get('tipo', 'lbl')
        at = c.A(el.get('em', '~0.3'), int(el.get('ocorrencia', 1)))
        x, y = int(el.get('x', 140)), int(el.get('y', 780))
        if tp == 'tag':
            c.tag(f'tg{idx}', el['texto'], x, y, at)
        elif tp == 'chip':
            c.chip(f'ch{idx}', el['texto'], x, y, at, el.get('cor', OR))
        elif tp == 'numero':
            nid = f'nm{idx}'
            x, y = clamp_xy(x, y, 1500, 880)
            tam = int(el.get('tam', 140))
            un = escape(str(el.get('unidade', '')))
            c.add(
                f'<div id="@S-{nid}" class="@S-num" style="left:{x}px;top:{y}px;font-size:{tam}px;opacity:0;color:{el.get("cor", "#fff")}">'
                f'<span id="@S-{nid}v">0</span>'
                + (f' <span style="font-size:{max(32, tam // 3)}px">{un}</span>' if un else '')
                + '</div>'
            )
            c.slam(f'#{c.sid}-{nid}', at)
            c.count(f'#{c.sid}-{nid}v', float(el.get('de', 0)), float(el['valor']), at, float(el.get('dura', 1.1)), int(el.get('casas', 0)))
        else:
            c.lbl(f'lb{idx}', el.get('texto', ''), x, y, at, el.get('estilo', ''))


def cena_declarativa(c, spec):
    tipo = spec.get('tipo', 'globo')
    if tipo == 'foto':
        arq = escape(str(spec['arquivo']))
        c.add(
            f'<div id="@S-pw" style="position:absolute;inset:0;overflow:hidden">'
            f'<img id="@S-ph" src="assets/{arq}" style="position:absolute;left:-90px;top:-60px;width:2100px;height:1200px;object-fit:cover">'
            f'</div>'
            f'<div style="position:absolute;inset:0;background:linear-gradient(180deg,rgba(3,8,16,.78) 0%,rgba(3,8,16,0) 28%,rgba(3,8,16,0) 68%,rgba(3,8,16,.74) 100%)"></div>'
        )
        # Movimento com intenção em 2 estágios (entrada decisiva + reenquadramento no beat), nunca zoom linear morto
        foco_at = c.A(spec['foco_em']) if spec.get('foco_em') else round(c.dur * 0.45, 3)
        c.tw('#@S-ph'.replace('@S', c.sid), {'scale': 1.04, 'x': 0, 'y': 0}, {'scale': 1.16, 'x': -50, 'y': 15, 'duration': max(0.6, foco_at), 'ease': 'power2.out'}, 0.0)
        c.to('#@S-ph'.replace('@S', c.sid), {'scale': 1.26, 'x': 40, 'y': -20, 'duration': max(0.6, c.dur - foco_at), 'ease': 'power2.inOut'}, foco_at)
        c.credit(spec.get('credito', ''))

    elif tipo == 'video':
        arq = escape(str(spec['arquivo']))
        c.add(
            f'<div style="position:absolute;inset:0;overflow:hidden">'
            f'<video id="@S-vid" class="clip" src="assets/{arq}" muted playsinline data-start="0" data-duration="{c.dur:.3f}" '
            f'style="position:absolute;left:0;top:0;width:1920px;height:1080px;object-fit:cover"></video></div>'
            f'<div style="position:absolute;inset:0;background:linear-gradient(180deg,rgba(3,8,16,.75) 0%,rgba(3,8,16,0) 28%,rgba(3,8,16,0) 70%,rgba(3,8,16,.65) 100%)"></div>'
        )
        c.credit(spec.get('credito', ''))

    elif tipo == 'perguntas':
        perguntas = spec.get('perguntas', [])
        for k, item in enumerate(perguntas):
            txt = item['texto'] if isinstance(item, dict) else str(item)
            at = c.A(item.get('em', f'~{0.2 + k * 1.1:.2f}')) if isinstance(item, dict) else c.T0(0.2 + k * 1.1)
            c.add(
                f'<div id="@S-q{k}" style="position:absolute;left:130px;top:{270 + k * 200}px;display:flex;align-items:center;gap:34px;opacity:0">'
                f'<div style="flex:none;width:100px;height:100px;border-radius:50%;background:{OR};font-weight:900;font-size:56px;display:flex;align-items:center;justify-content:center">{k + 1}</div>'
                f'<div id="@S-qt{k}" style="font-weight:800;font-size:48px;max-width:1250px;line-height:1.14">{escape(txt)}</div></div>'
            )
            c.chega(f'#{c.sid}-q{k}', at, x=-60, d=0.5)
            if k:
                c.to(f'#{c.sid}-qt{k - 1}', {'opacity': 0.4, 'duration': 0.3, 'ease': 'power1.out'}, at)

    elif tipo == 'comparacao_barras':
        barras = spec.get('barras', [])
        max_val = max((float(b['valor']) for b in barras), default=1.0)
        for k, b in enumerate(barras):
            y = 300 + k * 185
            larg = max(90, round(1150 * (float(b['valor']) / max_val)))
            at = c.A(b.get('em', f'~{0.2 + k * 0.9:.2f}'))
            cor = b.get('cor', [ '#cfd8e3', AZ, OR ][k % 3])
            un = escape(str(b.get('unidade', '')))
            c.add(
                f'<div id="@S-bn{k}" class="@S-lbl" style="left:150px;top:{y}px;opacity:0;font-size:28px">{escape(str(b["nome"]))}</div>'
                f'<div id="@S-bb{k}" style="position:absolute;left:150px;top:{y + 42}px;height:68px;width:{larg}px;background:{cor};border-radius:0 34px 34px 0;transform-origin:0 50%"></div>'
                f'<div id="@S-bv{k}" class="@S-num" style="left:{min(175 + larg, 1340)}px;top:{y + 40}px;font-size:62px;opacity:0">'
                f'<span id="@S-bvv{k}">0</span> <span style="font-size:30px">{un}</span></div>'
            )
            c.chega(f'#{c.sid}-bn{k}', at, x=-20)
            c.tw(f'#{c.sid}-bb{k}', {'scaleX': 0}, {'scaleX': 1, 'duration': 0.9, 'ease': 'expo.out'}, at)
            c.slam(f'#{c.sid}-bv{k}', at + 0.3)
            c.count(f'#{c.sid}-bvv{k}', 0, float(b['valor']), at + 0.3, 0.85, int(b.get('casas', 0)))

    elif tipo == 'numero':
        at = c.A(spec.get('em', '~0.15'))
        un = escape(str(spec.get('unidade', '')))
        c.add(
            f'<div id="@S-big" class="@S-num" style="left:160px;top:360px;font-size:220px;opacity:0;color:{spec.get("cor", "#fff")}">'
            f'<span id="@S-bigv">0</span> <span style="font-size:74px">{un}</span></div>'
        )
        c.slam(f'#{c.sid}-big', at)
        c.count(f'#{c.sid}-bigv', float(spec.get('de', 0)), float(spec.get('valor', 0)), at, 1.2, int(spec.get('casas', 0)))
        if spec.get('comparacao'):
            c.chip('cmp', spec['comparacao'], 165, 650, at + 0.55, AZ)

    elif tipo == 'tela_final':
        chamada = escape(str(spec.get('chamada', 'ASSISTA TAMBÉM')))
        c.add(f'<div id="@S-p" style="position:absolute;left:140px;top:900px;font-weight:800;font-size:34px;opacity:0">{chamada}</div>')
        c.chega(f'#{c.sid}-p', c.T0(0.5))
        for k in range(2):
            c.add(
                f'<div id="@S-b{k}" style="position:absolute;left:920px;top:{260 + k * 340}px;width:860px;height:290px;'
                f'border-radius:20px;border:3px dashed rgba(255,255,255,.28);opacity:0"></div>'
            )
            c.chega(f'#{c.sid}-b{k}', c.T0(0.6 + k * 0.18), x=40)

    renderiza_elementos_extras(c, spec)


def main():
    ap = argparse.ArgumentParser(description='Gera projeto HyperFrames a partir de 06-mapa-de-cenas.json.')
    ap.add_argument('--ep', help='Pasta raiz do episódio')
    a = ap.parse_args()

    ep = resolve_ep(a.ep)
    pasta_video = os.path.join(ep, 'video')
    comp = os.path.join(pasta_video, 'compositions')
    os.makedirs(comp, exist_ok=True)
    os.makedirs(os.path.join(pasta_video, 'assets'), exist_ok=True)

    falas = {f['id']: f for f in json.load(open(os.path.join(ep, 'voz', 'falas.json'), encoding='utf-8'))}
    palavras = json.load(open(os.path.join(ep, 'voz', 'palavras.json'), encoding='utf-8'))
    mapa_raw = json.load(open(os.path.join(ep, '06-mapa-de-cenas.json'), encoding='utf-8'))

    if isinstance(mapa_raw, dict):
        lista_specs = mapa_raw['cenas']
        chaves_explicitas = mapa_raw.get('globo_chaves')
        marcas_spec = mapa_raw.get('globo_marcas', [])
    else:
        lista_specs = mapa_raw
        chaves_explicitas = None
        marcas_spec = []

    fim_fala = max(float(f['fim']) for f in falas.values())
    total_s = round(fim_fala + 5.6, 2)
    font_css, font_sans = resolve_fontes_css(pasta_video)

    # Suporte opcional a diagramas SVG sob medida no episódio (`cenas_custom.py`)
    custom_mod = {}
    arq_custom = os.path.join(ep, 'cenas_custom.py')
    if os.path.exists(arq_custom):
        exec(compile(open(arq_custom, encoding='utf-8').read(), arq_custom, 'exec'), custom_mod)  # noqa: S102

    # Resolve início/fim de cada cena (por tempo explícito ou por id da fala `fala_ini`)
    inicios = []
    for idx, sp in enumerate(lista_specs):
        if 'ini' in sp:
            ini = float(sp['ini'])
        elif 'fala' in sp:
            ini = float(falas[sp['fala']]['ini'])
        elif sp.get('tipo') == 'tela_final':
            ini = round(fim_fala + 0.6, 3)
        else:
            raise ValueError(f'Cena {sp.get("id", idx)} precisa de "ini" ou "fala"')
        inicios.append(ini)

    cenas = []
    for i, sp in enumerate(lista_specs):
        sid = sp.get('id', f's{i + 1:02d}')
        ini = inicios[i]
        fim = float(sp.get('fim', inicios[i + 1] if i + 1 < len(lista_specs) else total_s))
        opaca = bool(sp.get('opaca', sp.get('tipo', 'globo') not in ('globo', 'tela_final')))
        c = Cena(sid, ini, fim, sp.get('titulo', ''), i, opaca, palavras, total_s, sp, font_css, font_sans)
        fn_custom = custom_mod.get(f'c_{sid}')
        if fn_custom:
            fn_custom(c, sp)
        else:
            cena_declarativa(c, sp)
        cenas.append(c)

    for fn in os.listdir(comp):
        if fn.endswith('.html'):
            os.remove(os.path.join(comp, fn))

    ks = monta_chaves_globo(cenas, chaves_explicitas, total_s)
    rnd = random.Random(7)
    estrelas = ''.join(
        f'<circle cx="{rnd.uniform(0, 1920):.0f}" cy="{rnd.uniform(0, 1080):.0f}" '
        f'r="{rnd.choice([0.8, 1.0, 1.2, 1.7]):.1f}" fill="#fff" opacity="{rnd.uniform(0.2, 0.8):.2f}"/>'
        for _ in range(190)
    )
    mh = ''.join(
        f'<div id="terra-mk-{escape(str(m["id"]))}" class="terra-mk"><div class="d"></div>'
        f'<div class="t">{escape(str(m["txt"]))}</div>'
        + (f'<div class="v">{escape(str(m["val"]))}</div>' if m.get('val') else '')
        + '</div>'
        for m in marcas_spec
    )

    tex_terra = "'assets/terra4k.jpg'" if os.path.exists(os.path.join(pasta_video, 'assets', 'terra4k.jpg')) else 'null'
    tex_lua = "'assets/lua.jpg'" if os.path.exists(os.path.join(pasta_video, 'assets', 'lua.jpg')) else 'null'
    cred_terra = 'Terra: NASA Blue Marble' + (' · Lua: Solar System Scope (CC BY 4.0)' if tex_lua != 'null' else '')

    terra_out = (
        TERRA_HTML.replace('@FONT_CSS', font_css)
        .replace('@FONT_SANS', font_sans)
        .replace('@ESTRELAS', estrelas)
        .replace('@MARCAS_HTML', mh)
        .replace('@CREDITO_TERRA', cred_terra)
        .replace('@KEYS', json.dumps(ks))
        .replace('@MARK', json.dumps(marcas_spec))
        .replace('@TEX_TERRA', tex_terra)
        .replace('@TEX_LUA', tex_lua)
        .replace('@TOTAL', f'{total_s}')
    )
    open(os.path.join(comp, 'terra.html'), 'w', encoding='utf-8').write(terra_out)

    hosts = [
        f'      <div id="terra" data-composition-id="terra" data-composition-src="compositions/terra.html" '
        f'data-start="0" data-duration="{total_s}" data-track-index="0" data-track-kind="graphics" '
        f'data-width="1920" data-height="1080" style="z-index:1"></div>'
    ]
    for z, c in enumerate(cenas):
        open(os.path.join(comp, f'{c.sid}.html'), 'w', encoding='utf-8').write(c.build())
        hosts.append(
            f'      <div id="{c.sid}" data-composition-id="{c.sid}" data-composition-src="compositions/{c.sid}.html" '
            f'data-start="{c.host}" data-duration="{c.dur}" data-track-index="1" data-track-kind="graphics" '
            f'data-width="1920" data-height="1080" style="z-index:{z + 2}"></div>'
        )

    idx_html = f'''<!doctype html>
<html lang="pt-BR">
  <head>
    <meta charset="UTF-8" />
    <meta name="viewport" content="width=1920, height=1080" />
    <script src="https://cdn.jsdelivr.net/npm/gsap@3.14.2/dist/gsap.min.js"></script>
    <style>
      * {{ margin: 0; padding: 0; box-sizing: border-box; }}
      html, body {{ margin: 0; width: 100%; height: 100%; overflow: hidden; background: #070f1d; }}
      #root {{ position: relative; width: 100%; height: 100%; }}
    </style>
  </head>
  <body>
    <div id="root" data-composition-id="main" data-start="0" data-duration="{total_s}" data-width="1920" data-height="1080">
{chr(10).join(hosts)}
      <audio id="mix" src="assets/mix.wav" data-start="0" data-duration="{total_s}" data-track-index="2" data-volume="1"></audio>
    </div>
    <script>
      const tl = gsap.timeline({{ paused: true }});
      window.__timelines["main"] = tl;
    </script>
  </body>
</html>
'''
    open(os.path.join(pasta_video, 'index.html'), 'w', encoding='utf-8').write(idx_html)
    hf_json = os.path.join(pasta_video, 'hyperframes.json')
    if not os.path.exists(hf_json):
        open(hf_json, 'w', encoding='utf-8').write('{"$schema":"https://hyperframes.heygen.com/schema/hyperframes.json"}\n')

    # Atualiza host/dur calculados de volta em 06-mapa-de-cenas.json preservando metadados
    for sp, c in zip(lista_specs, cenas):
        sp['ini'] = round(c.ini_abs, 3)
        sp['fim'] = round(c.fim_abs, 3)
        sp['host'] = c.host
        sp['dur'] = c.dur
    json.dump(mapa_raw, open(os.path.join(ep, '06-mapa-de-cenas.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print(f'Geradas {len(cenas)} cenas em {pasta_video} | duração total: {total_s}s')


if __name__ == '__main__':
    main()
