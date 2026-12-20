"""Generates the illustrations of PROMPTSHOW's first-run introduction (assets/intro/*.svg → src/PromptShow/Assets/Intro/*.png)."""
import os
import cairosvg

W, H = 1200, 620
BG, PANEL, PANEL2, LINE = '#12161F', '#1B1F29', '#232834', '#2F3542'
TEXT, MUTED, ACC, YEL, BLUE, GREEN = '#E8EAF0', '#8C93A3', '#FF4D6D', '#FFB020', '#3DA9FC', '#3DDC84'
FONT = "DM Sans, Fira Sans, DejaVu Sans, sans-serif"
import sys, json
HERE = os.path.dirname(os.path.abspath(__file__))
LANG = sys.argv[1] if len(sys.argv) > 1 else 'pt'
OUT = os.path.join(HERE, '..', '..', 'src', 'PromptShow', 'Assets', 'Intro', *([] if LANG == 'pt' else [LANG]))
EN = json.load(open(os.path.join(HERE, 'labels_en.json'), encoding='utf-8')) if LANG == 'en' else {}
SEEN = []


def tr(s):
    if s not in SEEN: SEEN.append(s)
    return EN.get(s, s)


def svg(body):
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}">
<defs>
 <radialGradient id="glow" cx="50%" cy="40%" r="70%"><stop offset="0" stop-color="#1D2330"/><stop offset="1" stop-color="{BG}"/></radialGradient>
 <linearGradient id="accent" x1="0" x2="1"><stop offset="0" stop-color="{ACC}"/><stop offset="1" stop-color="{YEL}"/></linearGradient>
</defs>
<rect width="{W}" height="{H}" rx="24" fill="url(#glow)"/>
{body}
</svg>'''


def t(x, y, s, size=22, fill=TEXT, weight=600, anchor='start', family=FONT, ls=0):
    s = tr(s)
    s = s.replace('&', '&amp;').replace('<', '&lt;')
    return f'<text x="{x}" y="{y}" font-family="{family}" font-size="{size}" font-weight="{weight}" fill="{fill}" text-anchor="{anchor}" letter-spacing="{ls}">{s}</text>'


def rect(x, y, w, h, r=10, fill=PANEL, stroke=None, sw=2, op=1):
    st = f' stroke="{stroke}" stroke-width="{sw}"' if stroke else ''
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}"{st} opacity="{op}"/>'


def key(x, y, label, w=70, h=64, fill='#2A3040', fg=TEXT, size=24, hi=False):
    top = ACC if hi else fill
    return (rect(x, y + 6, w, h, 12, '#0B0E14') + rect(x, y, w, h, 12, top, LINE if not hi else None) +
            t(x + w / 2, y + h / 2 + size * .36, label, size, '#fff' if hi else fg, 700, 'middle'))


def chip(x, y, label, fill=PANEL2, fg=TEXT, size=20, pad=18):
    label = tr(label)
    w = len(label) * size * .56 + pad * 2
    return rect(x, y, w, size + 22, (size + 22) / 2, fill, LINE) + t(x + w / 2, y + size + 5, label, size, fg, 600, 'middle')


def lines(x, y, widths, gap=34, h=14, fill='#FFFFFF', op=.9, first=None):
    out = []
    for i, w in enumerate(widths):
        c = first if (first and i == 0) else fill
        out.append(rect(x, y + i * gap, w, h, h / 2, c, op=op if i else 1))
    return ''.join(out)


def arrow(x1, y1, x2, y2, color=YEL, w=4, head=14):
    import math
    a = math.atan2(y2 - y1, x2 - x1)
    hx1, hy1 = x2 - head * math.cos(a - .45), y2 - head * math.sin(a - .45)
    hx2, hy2 = x2 - head * math.cos(a + .45), y2 - head * math.sin(a + .45)
    return (f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{color}" stroke-width="{w}" stroke-linecap="round"/>'
            f'<polygon points="{x2},{y2} {hx1},{hy1} {hx2},{hy2}" fill="{color}"/>')


def logo(x, y, s):
    return f'''<g transform="translate({x},{y}) scale({s})">
 <rect width="512" height="512" rx="104" fill="#0E1118" stroke="{LINE}" stroke-width="6"/>
 <line x1="256" y1="70" x2="256" y2="442" stroke="#5B6475" stroke-width="6" stroke-dasharray="18 16" stroke-linecap="round"/>
 <g opacity="0.62" fill="none" stroke="{ACC}" stroke-width="44" stroke-linejoin="round"><line x1="218" y1="118" x2="218" y2="394" stroke-linecap="round"/><path d="M218 140 H170 A62 62 0 0 0 170 264 H218"/></g>
 <g fill="none" stroke="#FFFFFF" stroke-width="44" stroke-linejoin="round"><line x1="294" y1="118" x2="294" y2="394" stroke-linecap="round"/><path d="M294 140 H342 A62 62 0 0 1 342 264 H294"/></g>
 <polygon points="92,330 92,382 134,356" fill="{YEL}"/></g>'''


def prompter(x, y, w, h, words=None, mirror=False, hl=1):
    words = words or ['Boa noite e bem-vindos', 'ao grande final', 'da temporada.', 'Esta noite temos', 'três convidados.']
    g = [rect(x, y, w, h, 14, '#000', LINE, 3)]
    tr = f' transform="translate({2 * x + w},0) scale(-1,1)"' if mirror else ''
    g.append(f'<g{tr}>')
    lh = h / (len(words) + 1.2)
    fs = lh * .58
    for i, s in enumerate(words):
        g.append(t(x + w * .14, y + lh * (i + 1.05), s, fs, '#fff' if i == hl else '#7E8592', 700))
    g.append(f'<rect x="{x + w * .1}" y="{y + 14}" width="4" height="{h - 28}" fill="{ACC}"/>')
    g.append('</g>')
    ay = y + lh * (hl + 1.05) - fs * .35
    ax = x + w - 30 if mirror else x + 14
    pts = f'{ax},{ay - 12} {ax},{ay + 12} {ax + 18},{ay}' if not mirror else f'{ax + 16},{ay - 12} {ax + 16},{ay + 12} {ax - 2},{ay}'
    g.append(f'<polygon points="{pts}" fill="{YEL}"/>')
    return ''.join(g)


def doc_icon(x, y, label, color):
    return (f'<path d="M{x} {y} h70 l26 26 v96 h-96 z" fill="#F1F3F6"/><path d="M{x + 70} {y} v26 h26" fill="#C9CED6"/>'
            + rect(x - 8, y + 66, 82, 32, 6, color) + t(x + 33, y + 89, label, 19, '#fff', 800, 'middle')
            + lines(x + 12, y + 30, [50, 62, 40], 11, 5, '#C9CED6', 1))


# ---------------------------------------------------------------- pages
pages = {}

pages['01'] = svg(
    logo(110, 150, .62)
    + prompter(520, 120, 570, 380)
    + arrow(450, 310, 505, 310, ACC, 5)
    + chip(520, 530, 'Eventos  ·  conferências  ·  televisão', size=19)
)

pages['02'] = svg(
    rect(80, 70, 760, 480, 16, PANEL, LINE)
    + rect(80, 70, 760, 52, 16, PANEL2) + rect(80, 104, 760, 18, 0, PANEL2)
    + ''.join(key(100 + i * 58, 80, s, 48, 34, size=16) for i, s in enumerate(['A−', 'A+', 'B', 'I', 'U']))
    + ''.join(rect(400 + i * 34, 86, 24, 24, 6, c) for i, c in enumerate(['#FFFFFF', YEL, ACC, BLUE, GREEN]))
    + chip(590, 80, 'Chave', size=16, fg=ACC) + chip(690, 80, 'Nota', size=16, fg=BLUE)
    + rect(100, 140, 520, 390, 10, '#000')
    + t(130, 190, 'Boa noite e bem-vindos.', 30, YEL, 800) + t(130, 240, 'Hoje temos três convidados', 30, '#fff', 700)
    + t(130, 290, 'e muita música ao vivo.', 30, '#fff', 400) + rect(118, 320, 490, 60, 8, BLUE, op=.18) + t(130, 358, 'Nota: câmara 2 no fecho', 24, '#9fd3ff', 500)
    + t(130, 430, 'Vamos começar!', 30, '#fff', 700)
    + rect(640, 140, 180, 110, 8, '#000', LINE) + lines(656, 162, [120, 140, 90], 22, 8)
    + t(730, 278, 'pré-visualização', 16, MUTED, 500, 'middle')
    + doc_icon(930, 90, 'DOCX', '#2B579A') + doc_icon(1050, 190, 'PDF', '#D93025') + doc_icon(930, 300, 'RTF', '#6B7280') + doc_icon(1050, 400, 'TXT', '#374151')
    + arrow(915, 300, 860, 300, YEL, 5)
)

blocks = [('ABERTURA', ACC, 'A'), ('ENTREVISTA', YEL, 'B'), ('FECHO', GREEN, 'C')]
pg3 = ''
for i, (name, col, k) in enumerate(blocks):
    y = 70 + i * 165
    pg3 += rect(80, y, 600, 140, 12, PANEL, LINE) + rect(80, y, 10, 140, 4, col)
    pg3 += t(116, y + 38, name, 18, col, 800, ls=2) + lines(116, y + 62, [460, 380], 34, 14)
    pg3 += rect(560, y + 18, 100, 34, 8, PANEL2) + t(610, y + 41, 'Shift+' + k, 17, TEXT, 700, 'middle')
pages['03'] = svg(
    pg3
    + key(800, 250, 'Shift', 150, 80, size=28) + t(975, 302, '+', 40, MUTED, 600, 'middle') + key(1010, 250, 'B', 90, 80, size=34, hi=True)
    + '<path d="M900 360 C 860 430, 760 330, 700 285" stroke="#FFB020" stroke-width="5" fill="none" stroke-linecap="round"/>'
    + '<polygon points="690,280 712,276 704,296" fill="#FFB020"/>'
    + chip(800, 120, 'Ctrl + K  cria a chave', size=20) + chip(800, 410, 'ao vivo: salta logo para lá', size=20, fg=YEL)
)

pages['04'] = svg(
    prompter(260, 40, 680, 250, ['Boa noite e bem-vindos', 'ao grande final da temporada.', 'Esta noite temos três', 'convidados e muita música.'], hl=1)
    + key(60, 360, 'F5', 96, 72, size=26, hi=True) + t(108, 470, 'Ao vivo', 19, MUTED, 600, 'middle')
    + key(190, 360, 'Espaço', 230, 72, size=24) + t(305, 470, 'Andar / parar', 19, MUTED, 600, 'middle')
    + ''.join(key(450 + i * 52, 360, str(i + 1), 44, 72, size=24, hi=(i == 3)) for i in range(9)) + t(682, 470, 'Velocidades 1 – 9 (ou numpad)', 19, MUTED, 600, 'middle')
    + key(940, 360, '←', 80, 72, size=30) + key(1035, 360, '→', 80, 72, size=30) + t(1027, 470, 'Trás / frente', 19, MUTED, 600, 'middle')
    + chip(250, 520, 'B  ecrã negro', size=18) + chip(450, 520, 'Home / End  início e fim', size=18) + chip(745, 520, 'Esc  sair do ao vivo', size=18)
)

pages['05'] = svg(
    # rig
    rect(70, 450, 300, 30, 6, '#15171B', '#6F747C') + '<line x1="70" y1="430" x2="360" y2="160" stroke="#9FD3FF" stroke-width="6"/>'
    + f'<g transform="translate(440,0) scale(-1,1)">{lines(110, 458, [140, 90], 9, 5)}</g>'
    + rect(400, 270, 120, 80, 12, '#2A2D33', '#80858C') + '<circle cx="395" cy="310" r="28" fill="#111" stroke="#80858C" stroke-width="4"/>'
    + t(220, 520, 'Monitor espelhado + vidro', 20, MUTED, 600, 'middle') + t(320, 150, 'vidro', 18, '#9FD3FF', 600)
    + key(150, 80, '↔', 70, 56, size=28, hi=True) + t(235, 116, 'espelho', 20, TEXT, 600)
    # PC → outputs
    + rect(560, 250, 150, 100, 10, PANEL2, LINE) + rect(545, 350, 180, 14, 6, '#3A404D') + t(635, 312, 'PC', 30, TEXT, 800, 'middle')
    + arrow(720, 300, 800, 140) + arrow(720, 300, 800, 300) + arrow(720, 300, 800, 460)
    + rect(820, 90, 300, 100, 14, PANEL, LINE) + rect(845, 112, 80, 52, 6, '#000', MUTED) + t(950, 135, 'Ecrã / HDMI', 24, TEXT, 700) + t(950, 165, 'ecrã inteiro', 18, MUTED, 500)
    + rect(820, 250, 300, 100, 14, PANEL, LINE) + '<circle cx="885" cy="300" r="30" fill="none" stroke="#3DA9FC" stroke-width="5"/><circle cx="885" cy="300" r="8" fill="#3DA9FC"/>' + t(950, 295, 'NDI', 24, TEXT, 700) + t(950, 325, 'OBS · vMix · tablet', 18, MUTED, 500)
    + rect(820, 410, 300, 100, 14, PANEL, LINE) + '<circle cx="885" cy="460" r="26" fill="#C9CED6"/><circle cx="885" cy="460" r="12" fill="#22262E"/><rect x="879" y="424" width="12" height="14" fill="#C9CED6"/>' + t(950, 455, 'Blackmagic', 24, TEXT, 700) + t(950, 485, 'SDI / HDMI', 18, MUTED, 500)
    + chip(470, 540, 'F8  liga todas as saídas', size=19, fg=YEL)
)

phone = rect(90, 70, 230, 470, 34, '#08090A', '#70757D', 4) + rect(106, 86, 198, 438, 24, '#0F1115')
phone += rect(122, 110, 166, 64, 12, PANEL2) + t(136, 140, '01:24', 26, YEL, 800) + t(274, 140, '75', 26, TEXT, 800, 'end') + rect(136, 154, 138, 6, 3, '#2A2F3B') + rect(136, 154, 80, 6, 3, ACC)
phone += rect(122, 186, 166, 70, 14, ACC) + t(205, 230, '❚❚ PAUSA', 22, '#fff', 800, 'middle', family='DejaVu Sans')
phone += rect(122, 268, 80, 52, 10, PANEL2) + t(162, 301, '◀', 22, TEXT, 700, 'middle', family='DejaVu Sans') + rect(208, 268, 80, 52, 10, PANEL2) + t(248, 301, '▶', 22, TEXT, 700, 'middle', family='DejaVu Sans')
phone += ''.join(rect(122 + (i % 5) * 34, 334 + (i // 5) * 40, 28, 32, 6, YEL if i == 3 else PANEL2) + t(136 + (i % 5) * 34, 356 + (i // 5) * 40, str(i + 1), 15, '#111' if i == 3 else TEXT, 700, 'middle') for i in range(9))
phone += rect(122, 420, 166, 40, 10, PANEL2) + t(205, 446, 'Shift+B  Entrevista', 15, TEXT, 600, 'middle')
deck = rect(420, 110, 340, 260, 18, '#0B0D12', LINE)
cols = [ACC, PANEL2, PANEL2, YEL, BLUE, PANEL2, GREEN, PANEL2, '#B57BFF', PANEL2, PANEL2, ACC]
labs = ['PLAY', '◀', '▶', '1', '5', '9', 'A', 'B', 'C', 'NEG', '+', 'LIVE']
for i in range(12):
    x, y = 440 + (i % 4) * 78, 130 + (i // 4) * 76
    deck += rect(x, y, 66, 64, 10, cols[i]) + t(x + 33, y + 39, labs[i], 15, '#fff' if cols[i] != YEL else '#111', 800, 'middle', family='DejaVu Sans' if labs[i] in '◀▶' else FONT)
pad = '<path d="M880 200 h200 a70 70 0 0 1 60 105 l-30 55 a40 40 0 0 1 -60 0 l-25-30 h-90 l-25 30 a40 40 0 0 1 -60 0 l-30-55 a70 70 0 0 1 60-105 z" fill="#2A2F3B" stroke="#4A5160" stroke-width="3"/>'
pad += '<circle cx="1075" cy="250" r="14" fill="#3DDC84"/><circle cx="1105" cy="225" r="14" fill="#FF4D6D"/><circle cx="1045" cy="225" r="14" fill="#3DA9FC"/><circle cx="1075" cy="200" r="14" fill="#FFB020"/>'
pad += '<rect x="900" y="235" width="48" height="16" rx="3" fill="#C9CED6"/><rect x="916" y="219" width="16" height="48" rx="3" fill="#C9CED6"/>'
pages['06'] = svg(
    phone + deck + pad
    + t(205, 580, 'Telemóvel · http://IP:8095', 20, MUTED, 600, 'middle') + t(590, 410, 'Companion · HTTP / OSC', 20, MUTED, 600, 'middle') + t(1000, 410, 'Comando de jogos', 20, MUTED, 600, 'middle')
    + chip(420, 470, 'na mesma rede, sem instalar nada', size=19, fg=YEL)
)

mic = rect(110, 160, 90, 160, 45, '#C9CED6') + '<path d="M80 270 a75 75 0 0 0 150 0" stroke="#C9CED6" stroke-width="10" fill="none"/>' + rect(150, 350, 10, 50, 3, '#C9CED6') + rect(110, 398, 90, 12, 6, '#C9CED6')
bars = ''.join(rect(280 + i * 16, 290 - h / 2, 9, h, 4, ACC if i % 5 else YEL) for i, h in enumerate([20, 44, 70, 32, 90, 60, 110, 40, 76, 24, 58, 96, 30, 66, 18]))
voice_text = (rect(560, 110, 560, 360, 14, '#000', LINE, 3)
              + t(610, 190, 'Boa noite e bem-vindos', 34, '#7E8592', 700)
              + t(610, 250, 'ao grande ', 34, '#fff', 700) + t(790, 250, 'final', 34, YEL, 800) + rect(790, 260, 86, 5, 2, YEL)
              + t(610, 310, 'da temporada. Esta noite', 34, '#7E8592', 700) + t(610, 370, 'temos três convidados.', 34, '#7E8592', 700)
              + '<polygon points="575,226 575,250 593,238" fill="#FFB020"/>')
pages['07'] = svg(
    mic + bars + arrow(520, 290, 548, 290, YEL, 5) + voice_text
    + t(155, 460, 'microfone do', 19, MUTED, 600, 'middle') + t(155, 484, 'apresentador', 19, MUTED, 600, 'middle')
    + chip(560, 500, '↓ só descarrega (~60 MB) quando ativar', size=19, fg=YEL) + chip(110, 530, 'sem internet depois de instalado', size=17)
)

eye_off = '<path d="M130 300 q60 -60 120 0 q-60 60 -120 0 z" fill="none" stroke="#9FD3FF" stroke-width="6"/><circle cx="190" cy="300" r="16" fill="#9FD3FF"/><line x1="135" y1="345" x2="245" y2="255" stroke="#9FD3FF" stroke-width="7" stroke-linecap="round"/>'
pages['08'] = svg(
    rect(80, 110, 340, 380, 18, PANEL, LINE) + eye_off + t(250, 420, 'Notas técnicas', 26, TEXT, 800, 'middle') + t(250, 455, 'Ctrl+M · só tu as vês', 19, MUTED, 600, 'middle')
    + rect(440, 110, 340, 380, 18, PANEL, LINE)
    + '<path d="M610 160 l80 30 v62 c0 54 -36 90 -80 108 c-44 -18 -80 -54 -80 -108 v-62 z" fill="none" stroke="#3DDC84" stroke-width="7"/><path d="M578 262 l24 24 l46 -52" stroke="#3DDC84" stroke-width="9" fill="none" stroke-linecap="round" stroke-linejoin="round"/>'
    + t(610, 420, 'Guarda sozinho', 26, TEXT, 800, 'middle') + t(610, 455, 'recupera depois de uma falha', 19, MUTED, 600, 'middle')
    + rect(800, 110, 340, 380, 18, PANEL, LINE) + rect(880, 190, 180, 120, 10, '#000', MUTED, 3) + key(930, 330, 'B', 80, 64, size=30)
    + t(970, 440, 'Ecrã negro', 26, TEXT, 800, 'middle') + t(970, 470, 'esconde o texto num toque', 19, MUTED, 600, 'middle')
)

pages['09'] = svg(
    '<circle cx="600" cy="230" r="120" fill="none" stroke="url(#accent)" stroke-width="12"/>'
    '<path d="M545 232 l38 38 l78 -86" stroke="#fff" stroke-width="16" fill="none" stroke-linecap="round" stroke-linejoin="round"/>'
    + key(250, 420, 'F5', 96, 72, size=26, hi=True) + t(298, 530, 'Ao vivo', 20, MUTED, 600, 'middle')
    + key(460, 420, 'F8', 96, 72, size=26) + t(508, 530, 'Saídas', 20, MUTED, 600, 'middle')
    + key(660, 420, 'Ctrl+K', 140, 72, size=24) + t(730, 530, 'Chave', 20, MUTED, 600, 'middle')
    + key(890, 420, 'F7', 96, 72, size=26) + t(938, 530, 'Seguir a voz', 20, MUTED, 600, 'middle')
)

os.makedirs(OUT, exist_ok=True)
for name, s in pages.items():
    if LANG == 'pt':
        with open(os.path.join(HERE, f'{name}.svg'), 'w', encoding='utf-8') as f:
            f.write(s)
    cairosvg.svg2png(bytestring=s.encode('utf-8'), write_to=os.path.join(OUT, f'{name}.png'), output_width=W, output_height=H)
print('ok', LANG, len(pages))
if LANG == 'pt': json.dump(SEEN, open('/tmp/intro_labels.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=0)
