# Erzeugt Varianten von DLSS5_Feed.fx zum Vergleichen der Übersetzungszeit
import sys
s = open('feeder/shaders/DLSS5_Feed.fx', encoding='utf-8').read().replace('\r\n', '\n')
v = sys.argv[1]
def sub(a, b, n=1):
    global s
    assert s.count(a) >= 1, a
    s = s.replace(a, b) if n == 0 else s.replace(a, b, n)
if 'w' in v:   # Gewichte nur, wenn BASE_DW an ist (sonst überall 1)
    sub('float tex, float w[13], float dc, bool dz)', 'float tex, float dc, bool dz)')
    sub(', tex, w, dc, dz)', ', tex, dc, dz)', 0)
    sub('ma += w[i] * a[i]; mb += w[i] * b[i]; ws += w[i];', 'ma += a[i]; mb += b[i];')
    sub('ma /= ws; mb /= ws;', 'ma /= 13.0; mb /= 13.0;')
    sub('e += w[j] * abs((a[j] - ma) - (b[j] - mb));\n    e = e / ws', 'e += abs((a[j] - ma) - (b[j] - mb));\n    e = e / 13.0')
if 'p' in v:
    s = '#pragma reshade skipoptimization\n' + s
open('variante.fx', 'w', encoding='utf-8').write(s)
