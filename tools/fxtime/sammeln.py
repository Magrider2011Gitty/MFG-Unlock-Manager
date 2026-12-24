# Schreibweisen der Aufsummierung in PS_FitSolve
import sys
src = open(sys.argv[1], encoding='utf-8').read().replace('\r\n', '\n')
A = '        [loop] for (int s = 0; s < total; ++s)\n'
i = src.index(A); j = src.index('        if (n < 40) break;', i)
old = src[i:j]
head = '''            const float4 a = tex2Dfetch(sDLSS5_FitA, cell);
            const float4 b = tex2Dfetch(sDLSS5_FitB, cell);
            float B[9]; DLSS5_BASIS(B, a.x, a.y, (a.z - wlo) * wk)
            float pu = 0.0, pv = 0.0;
            [unroll] for (int i0 = 0; i0 < 9; ++i0) { pu += p[i0] * B[i0]; pv += p[9 + i0] * B[i0]; }
            const float r  = length((float2(pu, pv) - b.xy) * BUFFER_SCREEN_SIZE);
            const bool  ok = a.w > 0.0 && (it == 0 || r <= limit);
            const float w  = ok ? a.w : 0.0;
            if (it == 0) valid += a.w > 0.0 ? 1.0 : 0.0;
            se += ok && it > 0 ? r * r : 0.0;
            n  += ok ? 1 : 0;
'''
acc = '''            int k = 0;
            [unroll] for (int i = 0; i < 9; ++i)
            {
                ru[i] += w * B[i] * b.x;
                rv[i] += w * B[i] * b.y;
                [unroll] for (int j = i; j < 9; ++j) { M[k] += w * B[i] * B[j]; ++k; }
            }
'''
cell = '            const int2   cell = int2(s % DLSS5_FIT_W, s / DLSS5_FIT_W);\n'
V = {}
V['flach'] = A + '        {\n' + cell + head + acc + '        }\n'
V['gitter'] = '''        [loop] for (int sy = 0; sy < DLSS5_FIT_H; ++sy)
        [loop] for (int sx = 0; sx < DLSS5_FIT_W; ++sx)
        {
            const int2   cell = int2(sx, sy);
''' + head + acc + '        }\n'
# M als 12 Vektoren: 45 Dreieckswerte + 18 rechte Seiten = 63 -> 16 Vektoren
vec = '''            float T[64]; int k = 0;
            [unroll] for (int i = 0; i < 9; ++i)
            {
                [unroll] for (int j = i; j < 9; ++j) { T[k] = B[i] * B[j]; ++k; }
                T[45 + i] = B[i] * b.x; T[54 + i] = B[i] * b.y;
            }
            T[63] = 0.0;
            [unroll] for (int t = 0; t < 16; ++t) S[t] += w * float4(T[t * 4], T[t * 4 + 1], T[t * 4 + 2], T[t * 4 + 3]);
'''
pre = '        float4 S[16]; [unroll] for (int t0 = 0; t0 < 16; ++t0) S[t0] = 0.0;\n'
post = '''        [unroll] for (int t1 = 0; t1 < 45; ++t1) M[t1] = S[t1 / 4][t1 % 4];
        [unroll] for (int t2 = 0; t2 < 9; ++t2) { ru[t2] = S[(45 + t2) / 4][(45 + t2) % 4]; rv[t2] = S[(54 + t2) / 4][(54 + t2) % 4]; }
'''
V['vektor'] = pre + A + '        {\n' + cell + head + vec + '        }\n' + post
V['vektorgitter'] = pre + V['gitter'].split(head)[0] + head + vec + '        }\n' + post
V['ende'] = '''        int s = 0;
        [loop] while (true)
        {
            if (s >= total) break;
''' + cell + '            ++s;\n' + head + acc + '        }\n'
# Ende kommt aus einer Textur: der Compiler kann es nicht kennen
V['textur'] = '        const int last = tex2Dfetch(sDLSS5_FitB, int2(0, 0)).w > 0.5 ? 0 : total;\n' + A.replace('total', 'last') + '        {\n' + cell + head + acc + '        }\n'
V['alttextur'] = '        const int last = tex2Dfetch(sDLSS5_FitB, int2(0, 0)).w > 0.5 ? 0 : total;\n' + old.replace('s < total', 's < last')
name = sys.argv[2]
if name == '-': print(' '.join(V)); sys.exit()
open(sys.argv[3], 'w', encoding='utf-8').write(src[:i] + V[name] + src[j:])
