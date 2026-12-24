# Erzeugt Varianten von DLSS5_Feed.fx zum Vergleichen der Übersetzungszeit
import re, sys
s = open(sys.argv[2] if len(sys.argv) > 2 else 'feeder/shaders/DLSS5_Feed.fx', encoding='utf-8').read().replace('\r\n', '\n')
v = sys.argv[1]
def sub(a, b):
    global s
    assert s.count(a) == 1, (s.count(a), a)
    s = s.replace(a, b)
def between(a, b, new):
    global s
    i = s.index(a); assert s.count(a) == 1, a
    j = s.index(b, i); s = s[:i] + new + s[j:]
if 'a' in v:   # innere Schleifen ohne Attribut
    for n in ['col = 0', 'r0 = col + 1', 'r1 = 0', 'col3 = 0', 'r3 = col3 + 1', 'r4 = 0']:
        sub('[loop] for (int ' + n, 'for (int ' + n)
if 'b' in v:   # Zeilen als Vektoren
    between('        // Augmented 9 x (9 + 2) system', '        if (singular) break;\n', '''        // Augmented 9 x (9 + 2) system, Gauss-Jordan with partial pivoting, tiny ridge for
        // the degenerate cases (flat depth makes w collinear with 1; a still camera makes
        // everything zero). A row is three vectors (columns 0-3, 4-7, 8 and the two right-hand
        // sides), not eleven scalars: ReShade 6.9 hands [loop] to the compiler as [loop]
        // instead of [fastopt], and over 99 single array elements that took it minutes.
        float4 Ga[9], Gb[9], Gc[9];
        [unroll] for (int i = 0; i < 9; ++i)
        {
            float R[9];
            [unroll] for (int j = 0; j < 9; ++j)
            {
                const int lo = min(i, j), hi = max(i, j);
                R[j] = M[lo * 9 - lo * (lo - 1) / 2 + hi - lo];
            }
            R[i] += 1e-5 * n;
            Ga[i] = float4(R[0], R[1], R[2], R[3]);
            Gb[i] = float4(R[4], R[5], R[6], R[7]);
            Gc[i] = float4(R[8], ru[i], rv[i], 0.0);
        }
        bool singular = false;
        [loop] for (int col = 0; col < 9; ++col)
        {
            // picks column col out of a row
            const float4 ca = float4(col == 0, col == 1, col == 2, col == 3);
            const float4 cb = float4(col == 4, col == 5, col == 6, col == 7);
            const float4 cc = float4(col == 8, 0.0, 0.0, 0.0);
            int   piv  = col;
            float best = abs(dot(Ga[col], ca) + dot(Gb[col], cb) + dot(Gc[col], cc));
            [loop] for (int r0 = col + 1; r0 < 9; ++r0)
            {
                const float v0 = abs(dot(Ga[r0], ca) + dot(Gb[r0], cb) + dot(Gc[r0], cc));
                if (v0 > best) { best = v0; piv = r0; }
            }
            if (best < 1e-12) { singular = true; break; }
            float4 pa = Ga[piv], pb = Gb[piv], pc = Gc[piv];
            Ga[piv] = Ga[col]; Gb[piv] = Gb[col]; Gc[piv] = Gc[col];
            const float inv = 1.0 / (dot(pa, ca) + dot(pb, cb) + dot(pc, cc));
            pa *= inv; pb *= inv; pc *= inv;
            [loop] for (int r1 = 0; r1 < 9; ++r1)
            {
                const float f = dot(Ga[r1], ca) + dot(Gb[r1], cb) + dot(Gc[r1], cc);
                Ga[r1] -= f * pa; Gb[r1] -= f * pb; Gc[r1] -= f * pc;
            }
            Ga[col] = pa; Gb[col] = pb; Gc[col] = pc;
        }
''')
    sub('p[i2] = G[i2 * 11 + 9]; p[9 + i2] = G[i2 * 11 + 10];', 'p[i2] = Gc[i2].y; p[9 + i2] = Gc[i2].z;')
    between('            float H[63];\n', '            if (!bad)\n', '''            float4 Ha[7], Hb[7];   // columns 0-3 | 4-6 and nothing
            float2 Hc[7];          // the two right-hand sides
            [unroll] for (int i3 = 0; i3 < 7; ++i3)
            {
                float Q[7];
                [unroll] for (int j3 = 0; j3 < 7; ++j3)
                {
                    const int lo3 = min(i3, j3), hi3 = max(i3, j3);
                    Q[j3] = M[lo3 * 9 - lo3 * (lo3 - 1) / 2 + hi3 - lo3];
                }
                Q[i3] += 1e-5 * n;
                Ha[i3] = float4(Q[0], Q[1], Q[2], Q[3]);
                Hb[i3] = float4(Q[4], Q[5], Q[6], 0.0);
                Hc[i3] = float2(ru[i3] - tz * M[i3 * 9 - i3 * (i3 - 1) / 2 + 7 - i3],
                                rv[i3] - tz * M[i3 * 9 - i3 * (i3 - 1) / 2 + 8 - i3]);
            }
            bool bad = false;
            [loop] for (int col3 = 0; col3 < 7; ++col3)
            {
                const float4 da = float4(col3 == 0, col3 == 1, col3 == 2, col3 == 3);
                const float4 db = float4(col3 == 4, col3 == 5, col3 == 6, 0.0);
                int   piv3  = col3;
                float best3 = abs(dot(Ha[col3], da) + dot(Hb[col3], db));
                [loop] for (int r3 = col3 + 1; r3 < 7; ++r3)
                {
                    const float v3 = abs(dot(Ha[r3], da) + dot(Hb[r3], db));
                    if (v3 > best3) { best3 = v3; piv3 = r3; }
                }
                if (best3 < 1e-12) { bad = true; break; }
                float4 qa = Ha[piv3], qb = Hb[piv3];
                float2 qc = Hc[piv3];
                Ha[piv3] = Ha[col3]; Hb[piv3] = Hb[col3]; Hc[piv3] = Hc[col3];
                const float inv3 = 1.0 / (dot(qa, da) + dot(qb, db));
                qa *= inv3; qb *= inv3; qc *= inv3;
                [loop] for (int r4 = 0; r4 < 7; ++r4)
                {
                    const float f3 = dot(Ha[r4], da) + dot(Hb[r4], db);
                    Ha[r4] -= f3 * qa; Hb[r4] -= f3 * qb; Hc[r4] -= f3 * qc;
                }
                Ha[col3] = qa; Hb[col3] = qb; Hc[col3] = qc;
            }
''')
    sub('p[i4] = H[i4 * 9 + 7]; p[9 + i4] = H[i4 * 9 + 8];', 'p[i4] = Hc[i4].x; p[9 + i4] = Hc[i4].y;')
if 'c' in v or 'd' in v:   # Schleifenlänge erst zur Laufzeit bekannt
    sub('    const int total = DLSS5_FIT_W * DLSS5_FIT_H;\n\n    // Tracked', '    const int nil = uv.x > 8.0 ? 1 : 0;\n    const int total = DLSS5_FIT_W * DLSS5_FIT_H - nil;\n\n    // Tracked')
if 'd' in v:
    sub('it < 6; ++it)\n    {\n        if (it >= passes)', 'it < 6 - nil; ++it)\n    {\n        if (it >= passes)')
    for n, m in [('col', 9), ('r0', 9), ('r1', 9), ('col3', 7), ('r3', 7), ('r4', 7)]:
        s, k = re.subn(r'(\[loop\] for \(int %s = [^;]*; %s < )%d;' % (n, n, m), r'\g<1>%d - nil;' % m, s); assert k == 1, n
open(sys.argv[3] if len(sys.argv) > 3 else 'variante.fx', 'w', encoding='utf-8').write(s)
