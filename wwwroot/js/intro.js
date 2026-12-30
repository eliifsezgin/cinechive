// Ziyaretçi açılışı: karanlıkta dönen film makarası (saf WebGL2, harici kütüphane yok).
// Kaydırma 0-4 arası bir zaman çizgisidir. Tek bir ışık vardır: önce makaranın ardında, sonra kişinin elinde,
// sonra film sarmalının içinde, en sonda karanlık odanın kırmızı lambası. Işığın değmediği kareler negatif görünür.
// Her kare: sahne (MSAA) -> ışık huzmeleri ve duman (düşük çözünürlük) -> birleştirme.
(function () {
    'use strict';
    const root = document.documentElement, intro = document.getElementById('intro');
    if (!intro || !root.classList.contains('intro-on')) return;
    const $ = s => intro.querySelector(s), $$ = s => Array.from(intro.querySelectorAll(s));
    const stage = $('[data-stage]'), canvas = $('[data-gl]'), nav = document.querySelector('.cc-navbar'), hint = $('[data-hint]'), skip = $('[data-skip]'), soundButton = $('[data-sound]');
    const gl = canvas.getContext('webgl2', { alpha: true, premultipliedAlpha: true, antialias: false, depth: false, powerPreference: 'high-performance' });
    const giveUp = () => root.classList.remove('intro-on', 'intro-live');   // sade tanıtıma dön
    if (!gl) { giveUp(); return; }

    // ---------- Yardımcılar ----------
    const PI = Math.PI, clamp = v => v < 0 ? 0 : v > 1 ? 1 : v, seg = (u, a, b) => clamp((u - a) / (b - a)), io = k => k * k * (3 - 2 * k), mix = (a, b, k) => a + (b - a) * k, mixv = (a, b, k) => a.map((x, i) => mix(x, b[i], k));
    const norm = v => { const l = Math.hypot(...v) || 1; return v.map(x => x / l); }, dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
    const mul = (a, b) => { const o = new Float32Array(16); for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) o[c * 4 + r] = a[r] * b[c * 4] + a[4 + r] * b[c * 4 + 1] + a[8 + r] * b[c * 4 + 2] + a[12 + r] * b[c * 4 + 3]; return o; };
    const M = (...m) => m.reduce(mul), T = (x, y, z) => new Float32Array([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, x, y, z, 1]);
    const RX = a => { const c = Math.cos(a), s = Math.sin(a); return new Float32Array([1, 0, 0, 0, 0, c, s, 0, 0, -s, c, 0, 0, 0, 0, 1]); };
    const RY = a => { const c = Math.cos(a), s = Math.sin(a); return new Float32Array([c, 0, -s, 0, 0, 1, 0, 0, s, 0, c, 0, 0, 0, 0, 1]); };
    const RZ = a => { const c = Math.cos(a), s = Math.sin(a); return new Float32Array([c, s, 0, 0, -s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]); };
    const look = (e, c) => { const f = norm([c[0] - e[0], c[1] - e[1], c[2] - e[2]]), r = norm(cross(f, [0, 1, 0])), v = cross(r, f); return new Float32Array([r[0], v[0], -f[0], 0, r[1], v[1], -f[1], 0, r[2], v[2], -f[2], 0, -dot(r, e), -dot(v, e), dot(f, e), 1]); };
    const path = (K, u) => { let i = 0; while (i < K.length - 2 && u > K[i + 1][0]) i++; const k = io(seg(u, K[i][0], K[i + 1][0])); return K[i].slice(1).map((x, j) => mix(x, K[i + 1][j + 1], k)); };

    const phone = Math.min(screen.width, screen.height) < 700 || matchMedia('(hover: none)').matches;
    const aniso = gl.getExtension('EXT_texture_filter_anisotropic'), maxSamples = gl.getInternalformatParameter(gl.RENDERBUFFER, gl.RGBA8, gl.SAMPLES)[0] || 0;

    // ---------- Gölgelendiriciler ----------
    const HEAD = '#version 300 es\nprecision highp float;precision highp int;precision highp sampler2DArray;\n';
    const NOISE = 'float h(vec2 p){return fract(sin(dot(p,vec2(12.9898,78.233)))*43758.5453);}float ns(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(h(i),h(i+vec2(1,0)),f.x),mix(h(i+vec2(0,1)),h(i+vec2(1,1)),f.x),f.y);}\n';
    const WORLD_V = HEAD + 'layout(location=0)in vec3 a;layout(location=1)in vec3 b;layout(location=2)in vec2 c;uniform mat4 M,VP;out vec3 w,n;out vec2 uv;void main(){vec4 p=M*vec4(a,1);w=p.xyz;n=mat3(M)*b;uv=c;gl_Position=VP*p;}';
    // kind: 0 düz malzeme, 5 fırçalanmış metal, 9 sarılı film, 10 film şeridi
    const WORLD_F = HEAD + NOISE + `
in vec3 w,n;in vec2 uv;uniform int kind;uniform vec3 col,cam,amb,gnd,light;uniform float metal,rough,coat,glow,power,rad,shown;uniform vec2 res,L2;
uniform vec3 LC[5],LT[5],LB[5],LK[5];uniform vec2 LS[5];uniform sampler2DArray tex;out vec4 o;
vec3 env(vec3 d,float r){vec3 c=mix(gnd,amb,smoothstep(-.25-r,.35+r,d.y));for(int i=0;i<5;i++){float z=dot(d,LC[i]);if(z<=-.2*r)continue;vec2 p=vec2(dot(d,LT[i]),dot(d,LB[i]))/max(z,.08);float s=.025+r*1.15;vec2 e=smoothstep(LS[i]+s,LS[i]-s*.8,abs(p));float en=LS[i].x*LS[i].y/((LS[i].x+r*.55)*(LS[i].y+r*.55));c+=LK[i]*e.x*e.y*en;}return c;}
vec3 dif(vec3 d){vec3 c=mix(gnd,amb,d.y*.5+.5)*.9;for(int i=0;i<5;i++){float k=max(dot(d,LC[i])*.8+.2,0.);c+=LK[i]*k*k*LS[i].x*LS[i].y*.62;}return c;}
void main(){vec3 N=normalize(n),V=normalize(cam-w);if(dot(N,V)<0.)N=-N;vec3 C=col,E=col*glow;float r=rough,ct=coat,A=1.;
vec2 sd=(gl_FragCoord.xy/res-L2)*vec2(res.x/res.y,1.);float near=exp(-dot(sd,sd)/(rad*rad*8.));
if(kind==5){float g=ns(vec2(length(uv)*260.,atan(uv.y,uv.x)*3.));vec3 q=vec3(uv,0.)+1e-4;N=normalize(N+(g-.5)*.16*normalize(q));r+=.06*g;C*=.75+.35*ns(uv*7.);}
if(kind==9){float g=ns(vec2(length(uv)*420.,1.))*.6+ns(vec2(length(uv)*130.,4.))*.4;C*=.6+.8*g;N=normalize(N+normalize(vec3(uv,.001))*(g-.5)*.5);}
if(kind==10){float y=uv.y,x=uv.x;vec2 p=vec2(fract(x*7.)-.5,(abs(y-.5)-.435)/.062);p/=vec2(.30,.62);vec2 q=abs(p);float hl=max(q.x,q.y),aw=fwidth(hl)+.02;A=1.-smoothstep(1.+aw,1.-aw,hl);if(A<.02)discard;
 float f=x/.56,fi=floor(f);vec2 g=vec2((fract(f)-.05)/.90,(y-.13)/.74);C=vec3(.014,.011,.010);r=.22;ct=.55;vec2 gd=min(g,1.-g)/(fwidth(vec2(f,g.y))+1e-4);float gm=clamp(min(gd.x,gd.y),0.,1.);
 if(gm>0.){vec3 a=texture(tex,vec3(g.x,1.-g.y,mod(fi+20.,10.))).rgb*shown;float lum=dot(a,vec3(.3,.6,.1)),on=smoothstep(.03,.42,near)*power;
  vec3 neg=pow(1.-lum,2.2)*vec3(.46,.17,.06)*(.16+.42*power*(.45+.55*smoothstep(.0,.3,near)))*(.5+.5*shown);
  E=mix(neg,a*(.62+.16*near)*mix(vec3(1.),light,.12),on)*gm;C*=1.-gm*.6;}
 E+=light*near*near*power*.012*(1.-gm);}
float nv=max(dot(N,V),.001);vec3 R=reflect(-V,N),F0=mix(vec3(.04),C,metal);
vec4 q=r*vec4(-1,-.0275,-.572,.022)+vec4(1,.0425,1.04,-.04);float a4=min(q.x*q.x,exp2(-9.28*nv))*q.x+q.y;vec2 ab=vec2(-1.04,1.04)*a4+q.zw;
vec3 L=dif(N)*C*(1.-metal)+env(R,r)*(F0*ab.x+ab.y);if(ct>0.){float f=(.04+.96*pow(1.-nv,5.))*ct;L=L*(1.-f)+env(R,.03)*f;}L+=E;
L=(L*(2.51*L+.03))/(L*(2.43*L+.59)+.14);L=pow(clamp(L,0.,1.),vec3(1./2.2));o=vec4(L*A,A);}`;
    const QUAD_V = HEAD + 'layout(location=0)in vec2 a;out vec2 uv;void main(){uv=a*.5+.5;gl_Position=vec4(a,0,1);}';
    // Işığın önündeki nesnelerin gölgesi, ışıktan dışarı doğru uzayan huzmelere dönüşür
    const RAY_F = HEAD + NOISE + `in vec2 uv;uniform sampler2D s;uniform vec2 L2;uniform float as,rad,t,steps;out vec4 o;
float fb(vec2 p){return ns(p)*.55+ns(p*2.1+3.)*.29+ns(p*4.3+7.)*.16;}
void main(){vec2 A=vec2(as,1.),d=(uv-L2)*A;float R=length(d),j=fract(52.9829189*fract(dot(gl_FragCoord.xy,vec2(.06711056,.00583715)))),k=0.;
for(float i=0.;i<steps;i++){float q=(i+j)/steps;vec2 p=mix(uv,L2,q);vec2 e=(p-L2)*A;k+=(1.-texture(s,p).a)*exp(-dot(e,e)/(rad*rad))*(.35+.65*q);}k/=steps;
vec2 P=uv*A*1.9;float f=fb(P+vec2(fb(P*1.3+t*.05),fb(P*1.1-t*.04))*1.6+vec2(t*.03,-t*.05));vec2 u=d/max(R,1e-3);float st=.55+.9*ns(u*6.+t*.12);
o=vec4(k*(.45+1.1*f)*st,exp(-R*1.5)*(f*f+.10),0,1);}`;
    const POST_F = HEAD + NOISE + `in vec2 uv;uniform sampler2D s,ray;uniform vec2 L2;uniform vec3 light;uniform float as,rad,t,power,fade,rays;out vec4 o;
void main(){vec4 S=texture(s,uv);vec2 k=vec2(0),e=1./vec2(textureSize(ray,0));for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++)k+=texture(ray,uv+vec2(x,y)*e).rg/9.;vec2 d=(uv-L2)*vec2(as,1.);float r2=dot(d,d),core=exp(-r2/(rad*rad*.30))*(1.-S.a);
vec3 l=light*(k.x*rays+k.y*.50)*power+mix(light,vec3(1.,.93,.82),.45)*core*.42*power;l=1.-exp(-l*1.25);
vec2 q=uv-.5;float v=1.-smoothstep(.20,.70,dot(q,q))*.5;v*=fade;vec3 c=S.rgb+l*(1.-S.rgb*.65);c+=(h(gl_FragCoord.xy+fract(t)*91.)-.5)*.030;o=vec4(max(c,0.)*v,1.-(1.-S.a)*v);}`;
    const DUST_V = HEAD + 'layout(location=0)in vec3 r;uniform vec2 L2;uniform float t,as,px,power;out float b;void main(){vec2 p=fract(r.xy+vec2(sin(t*.11+r.z*40.)*.05+t*.006*(r.z-.5),t*.010*(.3+r.z)));vec2 d=(p-L2)*vec2(as,1.);b=(exp(-dot(d,d)*5.)*.8+.03)*power*(.45+.55*sin(t*(.5+r.z)+r.x*50.));gl_PointSize=px*(1.2+4.5*r.z*r.z*r.z);gl_Position=vec4(p*2.-1.,0,1);}';
    const DUST_F = HEAD + 'in float b;uniform vec3 light;out vec4 o;void main(){vec2 p=gl_PointCoord*2.-1.;o=vec4(mix(light,vec3(1),.4)*max(b,0.)*smoothstep(1.,.1,dot(p,p)),0);}';

    // Derleme sürücünün arka plan iş parçacığında yapılır; sayfa bu sırada donmaz
    let failed = false; const parallel = gl.getExtension('KHR_parallel_shader_compile'), pending = [];
    function program(v, f) {
        const p = gl.createProgram(), o = { p, u: {} };
        [[gl.VERTEX_SHADER, v], [gl.FRAGMENT_SHADER, f]].forEach(x => { const s = gl.createShader(x[0]); gl.shaderSource(s, x[1]); gl.compileShader(s); gl.attachShader(p, s); });
        gl.linkProgram(p); pending.push(o); return o;
    }
    const compiled = () => !parallel || pending.every(o => gl.getProgramParameter(o.p, parallel.COMPLETION_STATUS_KHR));
    function finish(o) {
        if (!gl.getProgramParameter(o.p, gl.LINK_STATUS)) { failed = true; gl.getAttachedShaders(o.p).forEach(s => console.warn('intro:', gl.getShaderInfoLog(s))); return; }
        for (let i = 0; i < gl.getProgramParameter(o.p, gl.ACTIVE_UNIFORMS); i++) { const a = gl.getActiveUniform(o.p, i); o.u[a.name.replace('[0]', '')] = [gl.getUniformLocation(o.p, a.name), a.type]; }
    }
    const world = program(WORLD_V, WORLD_F), rayP = program(QUAD_V, RAY_F), post = program(QUAD_V, POST_F), dust = program(DUST_V, DUST_F);
    function set(p, vals) {
        for (const k in vals) { const u = p.u[k], v = vals[k]; if (!u) continue;
            switch (u[1]) { case gl.FLOAT: gl.uniform1f(u[0], v); break; case gl.FLOAT_VEC2: gl.uniform2fv(u[0], v); break; case gl.FLOAT_VEC3: gl.uniform3fv(u[0], v); break; case gl.FLOAT_MAT4: gl.uniformMatrix4fv(u[0], false, v); break; default: gl.uniform1i(u[0], v); } }
    }

    // ---------- Geometri: [konum 3, normal 3, uv 2] ----------
    function upload(v, ix, dynamic) {
        const o = { n: ix.length, va: gl.createVertexArray(), vb: gl.createBuffer() }; gl.bindVertexArray(o.va); gl.bindBuffer(gl.ARRAY_BUFFER, o.vb); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(v), dynamic ? gl.DYNAMIC_DRAW : gl.STATIC_DRAW);
        [[3, 0], [3, 12], [2, 24]].forEach(([n, f], k) => { gl.enableVertexAttribArray(k); gl.vertexAttribPointer(k, n, gl.FLOAT, false, 32, f); });
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint32Array(ix), gl.STATIC_DRAW); return o;
    }
    // Döndürme yüzeyi: [yarıçap, z] noktaları, keskin köşeli
    function lathe(pts, sg) {
        const v = [], ix = [];
        for (let i = 0; i < pts.length - 1; i++) {
            const A = pts[i], B = pts[i + 1], m = norm([B[1] - A[1], A[0] - B[0], 0]), s = v.length / 8;
            for (const p of [A, B]) for (let j = 0; j <= sg; j++) { const a = j / sg * 2 * PI, c = Math.cos(a), z = Math.sin(a); v.push(p[0] * c, p[0] * z, p[1], m[0] * c, m[0] * z, m[1], p[0] * c, p[0] * z); }
            for (let j = 0; j < sg; j++) { const a = s + j, b = a + sg + 1; ix.push(a, a + 1, b + 1, a, b + 1, b); }
        }
        return upload(v, ix);
    }
    // Kenarları pahlı düz halka ve kol
    const ring = (a, b, t = .022, e = .008) => lathe([[a, t - e], [a + e, t], [b - e, t], [b, t - e], [b, -t + e], [b - e, -t], [a + e, -t], [a, -t + e], [a, t - e]], 144);
    function bar(x, y, z, e) {
        const v = [], ix = [], face = (p, n) => { const s = v.length / 8; p.forEach(q => v.push(...q, ...n, q[0], q[1])); ix.push(s, s + 1, s + 2, s, s + 2, s + 3); };
        for (const k of [1, -1]) {
            face([[-x, -y + e, z * k], [x, -y + e, z * k], [x, y - e, z * k], [-x, y - e, z * k]], [0, 0, k]);
            face([[-x, k * y, -z + e], [x, k * y, -z + e], [x, k * y, z - e], [-x, k * y, z - e]], [0, k, 0]);
            for (const m of [1, -1]) face([[-x, k * (y - e), m * z], [x, k * (y - e), m * z], [x, k * y, m * (z - e)], [-x, k * y, m * (z - e)]], norm([0, k, m]));
        }
        return upload(v, ix);
    }
    const FILM = phone ? 260 : 420, filmBuf = new Float32Array((FILM + 1) * 16), filmIx = [];
    for (let i = 0; i < FILM; i++) { const k = i * 2; filmIx.push(k, k + 1, k + 3, k, k + 3, k + 2); }
    const G = {
        rim: ring(.86, 1), hub: ring(.075, .30), bead: lathe([[.985, .022], [1, .032], [1.018, .022], [1.022, 0], [1.018, -.022], [1, -.032], [.985, -.022]], 144), spoke: bar(.30, .062, .021, .010),
        roll: lathe([[.20, .135], [.54, .135], [.545, .13], [.545, -.13], [.54, -.135], [.20, -.135]], 128), cap: lathe([[.0001, .075], [.06, .073], [.10, .068], [.125, .055], [.14, .03], [.14, 0]], 64), bolt: lathe([[.0001, .018], [.018, .016], [.022, .008], [.022, 0]], 20), film: upload(filmBuf, filmIx, true)
    };
    const quadVao = gl.createVertexArray(); gl.bindVertexArray(quadVao); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    const DUST = phone ? 90 : 220, dustVao = gl.createVertexArray(); gl.bindVertexArray(dustVao); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, Float32Array.from({ length: DUST * 3 }, Math.random), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);

    // Şeridin iki hali: makaradan boşalan dalga ve ışığın çevresinde dönen sarmal
    const wave = (s, t) => [s, -.52 + .78 * io(seg(s, .6, 3.4)) + .16 * Math.sin(s * 1.1 - t * .5) * seg(s, 1, 3), .25 * Math.sin(s * .9 + t * .4) * seg(s, .8, 2.5)];
    const helix = (s, t) => { const a = s * .92 + t * .10; return [Math.cos(a) * 1.5, 1.75 - s * .205, Math.sin(a) * 1.5]; };
    function shapeFilm(t, k, off) {
        const len = mix(12, 18, k), pos = s => k <= 0 ? wave(s, t) : k >= 1 ? helix(s, t) : mixv(wave(s, t), helix(s, t), k);
        for (let i = 0; i <= FILM; i++) {
            const s = i / FILM * len, p = pos(s), d = norm(pos(s + .02).map((x, j) => x - p[j])), a = mix(io(seg(s, .3, 2.4)) * PI * .47, PI / 2, k), w0 = [0, Math.sin(a), Math.cos(a)], dd = dot(w0, d), w = norm(w0.map((x, j) => x - d[j] * dd)), n = cross(d, w), h = mix(mix(.13, .40, io(seg(s, .4, 2.6))), .40, k);
            for (let e = 0; e < 2; e++) { const g = e ? h : -h; filmBuf.set([p[0] + w[0] * g, p[1] + w[1] * g, p[2] + w[2] * g, n[0], n[1], n[2], (s - off) * (k > .5 ? -1 : 1) + 30, e], (i * 2 + e) * 8); }
        }
        gl.bindBuffer(gl.ARRAY_BUFFER, G.film.vb); gl.bufferSubData(gl.ARRAY_BUFFER, 0, filmBuf);
    }

    // ---------- Afişler: hepsi gelince kareler yavaşça belirir ----------
    const posters = gl.createTexture(); let shownAt = 0;
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D_ARRAY, posters);
    const PW = phone ? 256 : 500, PH = PW * 1.5; gl.texStorage3D(gl.TEXTURE_2D_ARRAY, Math.floor(Math.log2(PH)) + 1, gl.SRGB8_ALPHA8, PW, PH, 10);
    [[gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]].forEach(a => gl.texParameteri(gl.TEXTURE_2D_ARRAY, ...a));
    if (aniso) gl.texParameterf(gl.TEXTURE_2D_ARRAY, aniso.TEXTURE_MAX_ANISOTROPY_EXT, 8);
    async function loadPosters() {
        const pad = document.createElement('canvas'); pad.width = PW; pad.height = PH; const x = pad.getContext('2d');
        await Promise.all($$('[data-src]').slice(0, 10).map(async (e, i) => {
            const url = e.getAttribute('data-src'), m = new Image(); if (new URL(url, location.href).origin !== location.origin) m.crossOrigin = 'anonymous'; m.src = url;
            try { await m.decode(); x.drawImage(m, 0, 0, PW, PH); gl.activeTexture(gl.TEXTURE0); gl.texSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, i, PW, PH, 1, gl.RGBA, gl.UNSIGNED_BYTE, pad); } catch (_) { /* afişsiz kare karanlık kalır */ }
        }));
        gl.activeTexture(gl.TEXTURE0); gl.generateMipmap(gl.TEXTURE_2D_ARRAY); shownAt = performance.now();
    }

    // ---------- Hedefler ----------
    let W = 0, H = 0, RW = 0, RH = 0, tall = false, scale = Math.min(window.devicePixelRatio || 1, phone ? 1.4 : 1.5), samples = Math.min(4, maxSamples), tg = null;
    function target(w, h) {
        const t = { w, h, t: gl.createTexture(), f: gl.createFramebuffer() }; gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, t.t); gl.texStorage2D(gl.TEXTURE_2D, 1, gl.RGBA8, w, h);
        [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]].forEach(a => gl.texParameteri(gl.TEXTURE_2D, ...a));
        gl.bindFramebuffer(gl.FRAMEBUFFER, t.f); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t.t, 0); return t;
    }
    function layout() {
        W = stage.clientWidth; H = stage.clientHeight; tall = H > W; RW = canvas.width = Math.max(2, Math.round(W * scale)); RH = canvas.height = Math.max(2, Math.round(H * scale));
        if (tg) { [tg.scene, tg.ray].forEach(t => { gl.deleteTexture(t.t); gl.deleteFramebuffer(t.f); }); gl.deleteRenderbuffer(tg.c); gl.deleteRenderbuffer(tg.d); gl.deleteFramebuffer(tg.f); }
        tg = { scene: target(RW, RH), ray: target(Math.ceil(RW / 3), Math.ceil(RH / 3)), f: gl.createFramebuffer(), c: gl.createRenderbuffer(), d: gl.createRenderbuffer() };
        gl.bindFramebuffer(gl.FRAMEBUFFER, tg.f);
        gl.bindRenderbuffer(gl.RENDERBUFFER, tg.c); gl.renderbufferStorageMultisample(gl.RENDERBUFFER, samples, gl.RGBA8, RW, RH); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.RENDERBUFFER, tg.c);
        gl.bindRenderbuffer(gl.RENDERBUFFER, tg.d); gl.renderbufferStorageMultisample(gl.RENDERBUFFER, samples, gl.DEPTH_COMPONENT24, RW, RH); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, tg.d);
    }

    // ---------- Metin katmanı ----------
    const texts = $$('[data-text]').map(e => ({ e, t: e.getAttribute('data-text').split(',').map(Number), word: e.classList.contains('intro-word') }));
    function drawText(u, ms) {
        texts.forEach(x => {
            const [a, b, c, d] = x.t, on = b === 0 ? (x.word ? io(clamp((ms - 100) / 500)) : 1) : io(seg(u, a, b)), off = io(seg(u, c, d)), o = Math.min(on, 1 - off);
            x.e.style.opacity = o; x.e.style.visibility = o > .01 ? 'visible' : 'hidden';
            x.e.style.transform = x.word ? `translate(${(-6 * (u - b)).toFixed(2)}vw,-50%)` : `translateY(${((1 - on) * 26 - off * 26).toFixed(1)}px)`;
        });
        hint.style.opacity = Math.min(clamp((ms - 2600) / 900), 1 - seg(u, .05, .2)); skip.style.visibility = u > 3.75 ? 'hidden' : 'visible';
    }

    // ---------- Bir kare ----------
    const CAM = [[0, 1.5, .5, 7.4, .3, -.05, 0], [.6, .6, .3, 6.2, .6, -.05, 0], [1.15, 3.4, .35, 5, 3.4, .1, 0], [1.8, 6, .25, 4.7, 6, .15, 0], [2.35, 0, .6, 8.2, 0, -.05, 0], [2.95, 0, -.1, 7.6, 0, -.05, 0], [3.5, -1.4, .5, 7.6, .1, -.05, 0], [4, -1.7, .4, 7, .1, -.05, 0]];
    const LIGHT = [[0, .86, .56, .34], [.7, .86, .56, .34], [1.1, .82, .66, .48], [1.9, .82, .66, .48], [2.3, .34, .62, .60], [2.95, .34, .62, .60], [3.35, .72, .13, .09], [4, .72, .13, .09]];
    const DARK = [[0, 58, 35, 26], [.8, 58, 35, 26], [1.15, 52, 36, 28], [1.9, 52, 36, 28], [2.3, 14, 48, 48], [2.95, 14, 48, 48], [3.35, 66, 17, 15], [4, 66, 17, 15]];
    const STEEL = { kind: 5, col: [.46, .44, .42], metal: 1, rough: .16, coat: 0, glow: 0 };
    let VP, aim = [0, 0], mouse = [0, 0], handAt = -1e9, hand = 0, lampX = .5, lampY = .5;
    const project = p => { const v = VP, q = i => v[i] * p[0] + v[4 + i] * p[1] + v[8 + i] * p[2] + v[12 + i], w = q(3); return [.5 + q(0) / w / 2, .5 + q(1) / w / 2]; };
    function boxes(list) {
        const o = { LC: [], LT: [], LB: [], LS: [], LK: [] };
        list.forEach(l => { const c = norm(l[0]), a = norm(cross(Math.abs(c[1]) > .95 ? [0, 0, 1] : [0, 1, 0], c)); o.LC.push(...c); o.LT.push(...a); o.LB.push(...cross(c, a)); o.LS.push(l[1], l[2]); o.LK.push(...l[3]); }); return o;
    }
    // Lambanın gücü: açılışta yavaşça yanar, sahne aralarında kısılır; yanıp sönme yok (göz yorar)
    function lamp(u, ms, t) {
        const s = ms * .001, start = mix(.45, 1, io(seg(s, 0, 1.4)));
        const gap = (a, b, c, d) => 1 - io(seg(u, a, b)) * (1 - io(seg(u, c, d)));
        return start * mix(.45, 1, gap(.68, .84, .92, 1.08) * gap(1.86, 1.98, 2.12, 2.35) * gap(2.92, 3.04, 3.12, 3.3)) * (.97 + .03 * Math.sin(t * .8));
    }
    function mesh(g, m, o) { set(world, { M: m, ...o }); gl.bindVertexArray(g.va); gl.drawElements(gl.TRIANGLES, g.n, gl.UNSIGNED_INT, 0); }
    function screen2D(p, t, vals) { gl.bindFramebuffer(gl.FRAMEBUFFER, t ? t.f : null); gl.viewport(0, 0, t ? t.w : RW, t ? t.h : RH); gl.useProgram(p.p); set(p, vals); gl.bindVertexArray(quadVao); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4); }
    function draw(u, ms, dt) {
        const t = ms * .001, ease = 1 - Math.exp(-dt * .004); mouse = mixv(mouse, aim, ease);
        const k = io(seg(u, 1.94, 2.26)) * (1 - io(seg(u, 2.98, 3.2))), mid = seg(u, .8, 1.1) * (1 - seg(u, 1.88, 2.05)), as = W / H;
        const p = path(CAM, u), at = p.slice(3), far = tall ? mix(1.8, 1.4, mid) : 1, eye = p.slice(0, 3).map((x, i) => at[i] + (x - at[i]) * far);
        eye[0] += mouse[0] * .25; eye[1] -= mouse[1] * .12;
        const f = 1 / Math.tan(27 * PI / 360), sx = tall ? 0 : .34 * (1 - seg(u, .8, 1.1)) + .30 * seg(u, 1.9, 2.3), sy = tall ? .26 : .04;
        VP = mul(new Float32Array([f / as, 0, 0, 0, 0, f, 0, 0, -sx, -sy, -80.05 / 79.95, -1, 0, 0, -8 / 79.95, 0]), look(eye, at));

        // Tek ışığın yeri: makaranın ardı -> kişinin eli (dokunmatikte kendi gezinir) -> sarmalın içi -> makaranın ardı
        hand += ((performance.now() - handAt < 4000 && !phone ? 1 : 0) - hand) * ease;
        const back = project([0, 0, -.4]), drift = [.5 + .30 * Math.sin(t * .45), (tall ? .62 : .60) + .07 * Math.sin(t * .8)], free = mixv(drift, [aim[0] * .5 + .5, .5 - aim[1] * .5], hand);
        // Lamba hep şeridin arkasında kalır; açığa çıkarsa ekranı beyazlatır
        if (mid > 0) { let y = free[1], best = 9; for (let s = 1; s < 11; s += .15) { const q = project(wave(s, t)), e = Math.abs(q[0] - free[0]); if (e < best) { best = e; y = q[1]; } } const m = tall ? .035 : .07; free[1] = Math.max(y - m, Math.min(y + m, free[1])); }
        const goal = mixv(back, free, mid), snap = mid > 0 && mid < 1 || mid === 1 ? 1 - Math.exp(-dt * .008) : 1; lampX = mix(lampX, goal[0], snap); lampY = mix(lampY, goal[1], snap);
        const L2 = [lampX, lampY], light = path(LIGHT, u), power = lamp(u, ms, t), rad = mix(mix(.17, .15, mid), .13, k) * (tall ? .72 : 1), dark = path(DARK, u);

        const spin = -u * 2.6 - t * .16, rk = light.map(x => x * power);
        shapeFilm(t, k, -spin * .55);
        gl.bindFramebuffer(gl.FRAMEBUFFER, tg.f); gl.viewport(0, 0, RW, RH); gl.clearColor(0, 0, 0, 0); gl.depthMask(true); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
        gl.enable(gl.DEPTH_TEST); gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.useProgram(world.p);
        const g = Math.sin(t * .35) * 1.1;
        set(world, { VP, cam: eye, amb: rk.map(x => x * .09 + .03), gnd: rk.map(x => x * .035 + .010), light, power, rad, L2, res: [RW, RH], tex: 0, shown: shownAt ? io(clamp((performance.now() - shownAt) / 1200)) : 0,
            ...boxes([[[-1, .35, -.25], .30, 1.1, rk.map(x => x * 3.0)], [[1, .1, -.3], .26, 1.2, rk.map(x => x * 2.4)], [[-.1, 1, -.35], .8, .22, rk.map(x => x * 2.6)], [[g, .75, 1], .16, .55, rk.map(x => x * 2.2 + .35)], [[-.8, -.5, .9], .20, .7, [.35, .42, .50]]]) });
        if (k < .97) {
            const m = M(T(0, 4 * k, 0), RY(mouse[0] * .14 - .1), RX(mouse[1] * .08), RZ(spin));
            for (const z of [-.16, .16]) {
                const s = M(m, T(0, 0, z)); mesh(G.rim, s, STEEL); mesh(G.bead, s, { ...STEEL, kind: 0, rough: .10 }); mesh(G.hub, s, STEEL);
                for (let i = 0; i < 5; i++) { const q = M(s, RZ(i * PI * .4 + PI / 2)); mesh(G.spoke, M(q, T(.58, 0, 0)), { ...STEEL, kind: 0, rough: .24 }); if (z > 0) mesh(G.bolt, M(q, T(.235, 0, .02)), { ...STEEL, kind: 0, rough: .12 }); }
            }
            mesh(G.roll, m, { kind: 9, col: [.050, .030, .020], metal: 0, rough: .30, coat: .6, glow: 0 }); mesh(G.cap, M(m, T(0, 0, .18)), { kind: 0, col: [.62, .025, .016], metal: 0, rough: .2, coat: 1, glow: .08 + .14 * power });
        }
        mesh(G.film, T(0, 0, 0), { kind: 10, metal: 0, rough: .25, coat: 0, glow: 0 });
        gl.disable(gl.BLEND); gl.disable(gl.DEPTH_TEST);
        gl.bindFramebuffer(gl.READ_FRAMEBUFFER, tg.f); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, tg.scene.f); gl.blitFramebuffer(0, 0, RW, RH, 0, 0, RW, RH, gl.COLOR_BUFFER_BIT, gl.NEAREST);

        gl.activeTexture(gl.TEXTURE2); gl.bindTexture(gl.TEXTURE_2D, null); gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, tg.scene.t);
        screen2D(rayP, tg.ray, { s: 1, L2, as, rad, t, steps: phone ? 22 : 36 });
        gl.activeTexture(gl.TEXTURE2); gl.bindTexture(gl.TEXTURE_2D, tg.ray.t);
        screen2D(post, null, { s: 1, ray: 2, L2, light, as, rad, t, power, rays: mix(2.3, 1.9, mid) * (1 - 3.1 * k * (1 - k)), fade: io(clamp(ms / 350)) });
        gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE); gl.useProgram(dust.p); set(dust, { L2, t, as, light, power, px: RH / 700 }); gl.bindVertexArray(dustVao); gl.drawArrays(gl.POINTS, 0, DUST); gl.disable(gl.BLEND);

        // Dev harfler ve arka plan da aynı lambayla aydınlanır
        const st = stage.style; st.setProperty('--lx', (L2[0] * 100).toFixed(2) + '%'); st.setProperty('--ly', ((1 - L2[1]) * H).toFixed(1) + 'px'); st.setProperty('--on', power.toFixed(3)); st.setProperty('--room', `rgb(${dark.map(x => Math.round(x * (.35 + .65 * power)))})`);
        drawText(u, ms); if (audio) audio(u, power);
    }

    // ---------- Döngü: ekranda değilken durur, yavaş cihazda çözünürlüğü düşürür ----------
    const END = 4; let cur = 0, running = false, visible = true, start = 0, last = 0, slow = 0, count = 0, audio = null, ready = false, leaving = false;
    const scrollU = () => clamp(((nav ? nav.offsetHeight : 0) - intro.getBoundingClientRect().top) / (intro.offsetHeight - H)) * END;
    function tick(now) {
        if (!visible || document.hidden || gl.isContextLost()) { running = false; last = 0; return; }
        if (!start) start = now;
        const dt = last ? Math.min(now - last, 60) : 16, real = last ? now - last : 16; last = now;
        if (real < 250 && now - start > 2500) { slow += real; if (++count === 40) { if (slow / count > 21 && (samples > 2 || scale > .7)) { if (samples > 2) samples = 2; else scale = Math.max(.7, scale * .85); layout(); } slow = count = 0; } }
        const g = scrollU(), d = g - cur; cur = Math.abs(d) < .0005 ? g : cur + d * (1 - Math.exp(-dt * .0065));
        draw(cur, now - start, dt); requestAnimationFrame(tick);
    }
    function kick() { if (ready && !running && visible && !document.hidden) { running = true; requestAnimationFrame(tick); } }

    // ---------- Ses: yalnızca kişi isterse; uğultu ve makine tıkırtısı tarayıcıda üretilir ----------
    let ctx = null, master = null;
    function buildSound() {
        ctx = new (window.AudioContext || window.webkitAudioContext)(); master = ctx.createGain(); master.gain.value = 0; master.connect(ctx.destination);
        const low = ctx.createBiquadFilter(), hum = ctx.createGain(); low.type = 'lowpass'; low.frequency.value = 180; hum.gain.value = .32; low.connect(hum); hum.connect(master);
        [41.2, 41.5, 61.9, 82.1].forEach((f, i) => { const o = ctx.createOscillator(), g = ctx.createGain(); o.type = i < 2 ? 'sawtooth' : 'sine'; o.frequency.value = f; g.gain.value = i < 2 ? .28 : .2; o.connect(g); g.connect(low); o.start(); });
        const len = ctx.sampleRate * 2, buf = ctx.createBuffer(1, len, ctx.sampleRate), d = buf.getChannelData(0), every = ctx.sampleRate / 18;
        for (let i = 0; i < len; i++) { const ph = (i % every) / every; d[i] = (Math.random() * 2 - 1) * (.05 + Math.exp(-ph * 22) * .9 + Math.exp(-Math.abs(ph - .45) * 40) * .35); }
        const reel = ctx.createBufferSource(), band = ctx.createBiquadFilter(), rg = ctx.createGain(); reel.buffer = buf; reel.loop = true; band.type = 'bandpass'; band.frequency.value = 1500; band.Q.value = .7; rg.gain.value = 0; reel.connect(band); band.connect(rg); rg.connect(master); reel.start();
        audio = (u, power) => { const n = ctx.currentTime; low.frequency.setTargetAtTime(150 + 220 * power, n, .2); rg.gain.setTargetAtTime(.02 + .09 * power * (1 - .7 * seg(u, 1.9, 2.3) * (1 - seg(u, 3, 3.3))), n, .1); };
    }
    soundButton.addEventListener('click', () => {
        const on = soundButton.getAttribute('aria-pressed') !== 'true'; if (!ctx) buildSound(); ctx.resume();
        master.gain.setTargetAtTime(on ? .5 : 0, ctx.currentTime, .4); soundButton.setAttribute('aria-pressed', on); soundButton.textContent = on ? 'Sesi kapat' : 'Sesi aç';
    });
    const hush = () => { if (ctx) { if (visible && !document.hidden) ctx.resume(); else ctx.suspend(); } };

    new IntersectionObserver(e => { visible = e[e.length - 1].isIntersecting; root.classList.toggle('intro-live', visible); hush(); kick(); }, { rootMargin: '-70px 0px 0px 0px' }).observe(intro);
    window.addEventListener('pointermove', e => { const r = stage.getBoundingClientRect(); aim = [(e.clientX - r.left) / W * 2 - 1, (e.clientY - r.top) / H * 2 - 1].map(v => Math.max(-1, Math.min(1, v))); handAt = performance.now(); }, { passive: true });
    document.addEventListener('visibilitychange', () => { hush(); kick(); });
    window.addEventListener('resize', () => { if (stage.clientWidth !== W || Math.abs(stage.clientHeight - H) > 1) layout(); });
    canvas.addEventListener('webglcontextlost', () => { if (!leaving) giveUp(); if (ctx) ctx.suspend(); });
    // Sayfadan çıkarken ekran kartı belleğini hemen bırak; yoksa sonraki sayfa birkaç saniye bekler
    window.addEventListener('pagehide', () => { leaving = true; const x = gl.getExtension('WEBGL_lose_context'); if (x) x.loseContext(); });
    window.addEventListener('pageshow', e => { if (e.persisted) location.reload(); });
    skip.addEventListener('click', () => { window.scrollTo({ top: window.scrollY + intro.getBoundingClientRect().top - (nav ? nav.offsetHeight : 0) + intro.offsetHeight - H, behavior: 'instant' }); cur = END; });

    // Düğmeler sahne derlenirken de kullanılabilir; ışık sonra yanar
    cur = scrollU(); layout(); drawText(cur, 900); loadPosters();
    (function wait() {
        if (!compiled()) { setTimeout(wait, 60); return; }
        pending.forEach(finish); if (failed) { giveUp(); return; }
        ready = true; kick();
    })();
})();
